/*
 *   _____                                ______
 *  /_   /  ____  ____  ____  _________  / __/ /_
 *    / /  / __ \/ __ \/ __ \/ ___/ __ \/ /_/ __/
 *   / /__/ /_/ / / / / /_/ /\_ \/ /_/ / __/ /_
 *  /____/\____/_/ /_/\__  /____/\____/_/  \__/
 *                   /____/
 *
 * Authors:
 *   钟峰(Popeye Zhong) <zongsoft@qq.com>
 *
 * Copyright (c) Zongsoft Studio. All rights reserved.
 *
 * Licensed under the MIT License (see LICENSE).
 */

using System;
using System.Linq;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;

using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Common;

public abstract class DataMutateExecutor<TStatement> : IDataExecutor<TStatement> where TStatement : IMutateStatement
{
	#region 异步执行
	public ValueTask<bool> ExecuteAsync(IDataAccessContext context, TStatement statement, CancellationToken cancellation) =>
		DataExecutorUtility.ExecuteAsync(context, statement, token => this.ExecuteCoreAsync(context, statement, token), cancellation);

	internal ValueTask<bool> ExecuteCoreAsync(IDataAccessContext context, TStatement statement, CancellationToken cancellation)
	{
		if(context is IDataMutateContext mutation)
			return this.OnExecuteAsync(mutation, statement, cancellation);

		throw new DataException(string.Format(Properties.Resources.DataExecutor_UnsupportedContext_Message, this.GetType().Name, context.GetType().Name));
	}

	protected virtual async ValueTask<bool> OnExecuteAsync(IDataMutateContext context, TStatement statement, CancellationToken cancellation)
	{
		var data = context.Data;

		if(statement.Schema != null)
			context.Data = GetContextData(data, statement.Schema);

		try
		{
			if(statement is not IBatchStatement batchStatement)
				return await this.MutateAsync(context, statement, cancellation);

			var continued = false;

			var batches = StatementBatch.Split(batchStatement, context.Data).GetEnumerator();

			try
			{
				while(batches.MoveNext())
				{
					cancellation.ThrowIfCancellationRequested();
					context.Data = batches.Current;
					continued |= await this.MutateAsync(context, statement, cancellation);
				}
			}
			catch(Exception exception)
			{
				DataSession.ReleaseInputAfterFailure(batches, exception);
				throw;
			}

			batches.Dispose();
			return continued;
		}
		finally
		{
			context.Data = data;
		}
	}
	#endregion

	#region 保护方法
	/// <summary>收集主实体的返回行，在操作成功后发布。</summary>
	/// <param name="context">当前写入上下文。</param>
	/// <param name="statement">正在执行的写入语句。</param>
	/// <param name="record">已读取的数据行。</param>
	protected void Populate(IDataMutateContext context, TStatement statement, IDataRecord record)
	{
		if(statement.Schema == null && statement.Table?.Entity == context.Entity)
			DataReturning.Populate(context, record);
	}

	protected virtual async ValueTask<bool> OnMutatedAsync(IDataMutateContext context, TStatement statement, DbDataReader reader, CancellationToken cancellation)
	{
		var schema = context switch
		{
			DataInsertContext insertion => insertion.Schema,
			DataUpsertContext upsertion => upsertion.Schema,
			_ => null,
		};
		var sequences = schema == null ? [] : GetSequences(schema)
			.Select(member => new SequenceToken(member, reader.GetOrdinal(member.Name)))
			.ToArray();
		var returning = DataReturning.TryGet(context, out _);

		if(returning || sequences.Length > 0)
		{
			var enumerator = sequences.Length > 0 && Utility.IsMultiple(context.Data, out var enumerable) ? enumerable.GetEnumerator() : null;

			try
			{
				using var scope = new DataSession.Reading(reader);

				while(await scope.ReadAsync(cancellation).ConfigureAwait(false))
				{
					cancellation.ThrowIfCancellationRequested();
					if(returning)
						this.Populate(context, statement, reader);

					if(sequences.Length > 0)
					{
						var current = enumerator != null && enumerator.MoveNext() ? enumerator.Current : context.Data;

						foreach(var sequence in sequences)
							sequence.Member.Token.SetValue(ref current, reader.GetValue(sequence.Ordinal));
					}
				}
			}
			catch(Exception exception)
			{
				DataSession.ReleaseInputAfterFailure(enumerator, exception, reader);
				throw;
			}

			(enumerator as IDisposable)?.Dispose();
		}

		if(reader.RecordsAffected > 0)
			context.Count += reader.RecordsAffected;

		return context.Count > 0;
	}
	protected virtual ValueTask<bool> OnMutatedAsync(IDataMutateContext context, TStatement statement, int count, CancellationToken cancellation) => ValueTask.FromResult(count > 0);
	protected virtual ValueTask OnMutatingAsync(IDataMutateContext context, TStatement statement, CancellationToken cancellation) => ValueTask.CompletedTask;

	/// <summary>执行当前写入语句并处理参数绑定、返回结果和关联数据。</summary>
	/// <param name="context">当前写入上下文。</param>
	/// <param name="statement">正在执行的写入语句。</param>
	/// <param name="cancellation">操作的取消令牌。</param>
	/// <returns>返回是否继续执行从属语句。</returns>
	protected virtual ValueTask<bool> MutateAsync(IDataMutateContext context, TStatement statement, CancellationToken cancellation)
	{
		if(statement.Returning != null && context.Source.Features.Get<IReturningFeature>() is { } feature)
		{
			return this.ExecuteReturningAsync(feature, context, statement, cancellation);
		}

		return this.MutateCoreAsync(context, statement, false, cancellation);
	}
	#endregion

	#region 私有方法
	private async ValueTask<bool> ExecuteReturningAsync(IReturningFeature feature, IDataMutateContext context, TStatement statement, CancellationToken cancellation)
	{
		// 标准实现自行保护直接调用。派生类可能重新实现接口，仍须覆盖整个分派过程。
		using var scope = feature.GetType() == typeof(ReturningFeature) ? null : context.Session.GuardReturning();
		return await feature.ExecuteAsync(context, statement,
			token => this.MutateCoreAsync(context, statement, true, token),
			PopulateAsync, cancellation).ConfigureAwait(false);

		async ValueTask<bool> PopulateAsync(DbDataReader reader, CancellationToken token)
		{
			using var guard = DataSession.GuardReader(reader);
			if(guard == null)
				return await this.OnMutatedAsync(context, statement, reader, token).ConfigureAwait(false);

			bool continued;

			try
			{
				continued = await this.OnMutatedAsync(context, statement, reader, token).ConfigureAwait(false);
			}
			catch(Exception exception)
			{
				await DataSession.FinishReadAsync(reader, exception).ConfigureAwait(false);
				throw;
			}

			await DataSession.FinishReadAsync(reader).ConfigureAwait(false);
			return continued;
		}
	}

	private async ValueTask<bool> MutateCoreAsync(IDataMutateContext context, TStatement statement, bool returning, CancellationToken cancellation)
	{
		bool continued;

		//调用写入操作开始方法
		await this.OnMutatingAsync(context, statement, cancellation);

		var command = context.Session.BuildCommand(context, statement, returning);
		DbDataReader reader = null;

		try
		{
			StatementSlotter.Evaluate(context, statement, command);
			await statement.BindAsync(context, command, cancellation).ConfigureAwait(false);

			if(statement.Returning != null && statement.Returning.Table == null)
			{
				reader = await command.ExecuteReaderAsync(cancellation).ConfigureAwait(false);

				using(DataSession.GuardReader(reader))
					continued = await this.OnMutatedAsync(context, statement, reader, cancellation).ConfigureAwait(false);
			}
			else
			{
				var count = await command.ExecuteNonQueryAsync(cancellation).ConfigureAwait(false);
				context.Count += count;
				continued = await this.OnMutatedAsync(context, statement, count, cancellation).ConfigureAwait(false);
			}
		}
		catch(Exception exception)
		{
			await DataSession.ReleaseReaderAsync(reader, command, exception).ConfigureAwait(false);
			throw;
		}

		await DataSession.ReleaseReaderAsync(reader, command).ConfigureAwait(false);

		if(continued && statement.HasSlaves)
			Bind(context.Data, statement.Slaves);

		return continued;
	}

	private static void Bind(object data, IEnumerable<IStatementBase> statements)
	{
		if(data == null)
			return;

		foreach(var statement in DataExecutorUtility.Unwrap(statements))
		{
			if(statement is IMutateStatement mutation && mutation.Schema != null)
			{
				if(data is IEnumerable enumerable && data is not IDataDictionary)
				{
					foreach(var item in enumerable)
						SetLinkedParameters(mutation, item);
				}
				else
					SetLinkedParameters(mutation, data);
			}
		}
	}

	private static void SetLinkedParameters(IMutateStatement statement, object data)
	{
		if(statement.Schema == null || statement.Schema.Token.Property.IsSimplex)
			return;

		var complex = (IDataEntityComplexProperty)statement.Schema.Token.Property;
		UpdateStatement updation = null;

		for(int i = 0; i < complex.Links.Length; i++)
		{
			var link = complex.Links[i];

			if(statement.Parameters.Count == 0 || !statement.Parameters.TryGetValue(link.ForeignKey.Name, out var parameter))
				continue;

			if(link.ForeignKey.Sequence == null)
			{
				object refer = data;

				foreach(var anchor in link.GetAnchors())
				{
					if(Utility.TryGetMemberValue(ref refer, anchor.Name, out var value))
						refer = value;
				}

				parameter.Value = refer;
			}
			else if(statement.Schema.HasChildren && statement.Schema.Children.TryGetValue(link.ForeignKey.Name, out var member))
			{
				/*
				 * 如果复合属性的外链字段含序号器(自增)，链接参数值不能直接绑定必须通过执行器动态绑定
				 * 如果当前语句为新增或增改并且含有主键，则在该语句执行之后由其从属语句再更新对应的外链字段的序号器(自增)值
				 */

				parameter.Schema = member;

				if(complex.Entity.Key.Length > 0 && (statement is InsertStatement || statement is UpsertStatement))
				{
					if(updation == null)
					{
						updation = new UpdateStatement(complex.Entity, member.Parent);
						statement.Slaves.Add(updation);

						foreach(var key in complex.Entity.Key)
						{
							var equals = Expression.Equal(
								updation.Table.CreateField(key),
								Expression.Constant(Utility.GetMemberValue(ref data, key.Name) ?? Utility.GetDefaultValue(key.Type, key.Nullable)));

							if(updation.Where == null)
								updation.Where = equals;
							else
								updation.Where = Expression.AndAlso(updation.Where, equals);
						}
					}

					var field = updation.Table.CreateField(link.GetAnchors()[0]);
					var fieldValue = Expression.Parameter(field, new SchemaMember(member.Token));
					updation.Fields.Add(new FieldValue(field, fieldValue));
					updation.Parameters.Add(fieldValue);
				}
			}
		}
	}

	private static LinkToken[] GetLinkTokens(object data, SchemaMember member)
	{
		if(member == null || member.Token.Property.IsSimplex)
			return [];

		var complex = (IDataEntityComplexProperty)member.Token.Property;
		var tokens = new LinkToken[complex.Links.Length];

		for(int i = 0; i < complex.Links.Length; i++)
		{
			var link = complex.Links[i];
			var anchors = link.GetAnchors();

			if(anchors.Length > 1)
				throw new DataException(string.Format(Properties.Resources.Mutation_MultiLevelLinkAnchorUnsupported_Message, member.FullPath));

			if(Utility.TryGetMemberValue(ref data, anchors[0].Name, out var value))
				tokens[i] = new LinkToken(link.ForeignKey, value);
			else
				tokens[i] = new LinkToken(link.ForeignKey, null);
		}

		return tokens;
	}

	private static object GetContextData(object data, SchemaMember schema)
	{
		if(Utility.IsMultiple(data, out var items))
		{
			IList list = null;

			foreach(var item in items)
			{
				var result = SetLinkValue(item, schema);

				if(result is IEnumerable enumerable)
				{
					list ??= Utility.CreateList(enumerable);

					foreach(var entry in enumerable)
						list.Add(entry);
				}
				else if(result != null)
				{
					list ??= Utility.CreateList(result.GetType());
					list.Add(result);
				}
			}

			return list;
		}

		return SetLinkValue(data, schema);
	}

	private static object SetLinkValue(object container, SchemaMember schema)
	{
		//获取当前语句的附属对象
		var data = schema.Token.GetValue(container);

		if(data == null)
			return data;

		if(schema.Token.IsMultiple)
		{
			//获取当前导航属性的链接成员标记
			var tokens = GetLinkTokens(container, schema);

			var elementType = Zongsoft.Common.TypeExtension.GetElementType(data.GetType());
			IList result = elementType != null && elementType.IsValueType ? (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType)) : null;

			//依次同步当前集合元素中的导航属性值
			foreach(var item in (IEnumerable)data)
			{
				var current = item;

				for(int i = 0; i < tokens.Length; i++)
					tokens[i].SetForeignValue(ref current);

				if(result != null)
					result.Add(current);
			}

			if(result != null)
				schema.Token.SetValue(ref container, data = result);
		}
		else
		{
			//获取当前导航属性的链接成员标记
			var tokens = GetLinkTokens(container, schema);

			for(int i = 0; i < tokens.Length; i++)
				tokens[i].SetForeignValue(ref data);
		}

		return data;
	}

	private static IEnumerable<SchemaMember> GetSequences(Schema schema)
	{
		foreach(var member in schema.Members)
		{
			if(member.Ignored)
				continue;

			if(member.Token.Property.IsSimplex(out var simplex) && simplex.Sequence != null && simplex.Sequence.IsBuiltin)
				yield return member;
		}
	}
	#endregion

	#region 私有结构
	private readonly struct SequenceToken(SchemaMember member, int ordinal)
	{
		public readonly SchemaMember Member = member;
		public readonly int Ordinal = ordinal;
	}

	private readonly struct LinkToken
	{
		public LinkToken(IDataEntitySimplexProperty foreign, object value)
		{
			this.ForeignProperty = foreign;
			this.PrincipalValue = value;
		}

		public readonly object PrincipalValue;
		public readonly IDataEntitySimplexProperty ForeignProperty;

		public void SetForeignValue(ref object data)
		{
			if(data == null)
				return;

			if(this.PrincipalValue == null && !this.ForeignProperty.Nullable)
				return;

			Utility.TrySetMemberValue(ref data, this.ForeignProperty.Name, this.PrincipalValue);
		}
	}
	#endregion
}

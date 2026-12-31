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
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.Concurrent;

using Microsoft.Data.Sqlite;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Features;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.SQLite;

public partial class SQLiteDriver : DataDriverBase
{
	#region 公共常量
	/// <summary>驱动程序的标识：SQLite。</summary>
	public const string NAME = "SQLite";
	#endregion

	#region 单例字段
	public static readonly SQLiteDriver Instance = new();
	#endregion

	#region 私有构造
	private SQLiteDriver()
	{
		this.Getter = new SQLiteGetter();
		this.Setter = new SQLiteSetter();
		this.Features.Set<IProberFeature>(new SQLiteProberFeature());
		this.Features.Set<Func<DbColumn, Field>>(SQLiteProberFeature.GetField);
		this.Features.Set<IReturningFeature>(new ReturningFeature(older: false));
	}
	#endregion

	#region 公共属性
	public override string Name => NAME;
	public override IStatementBuilder Builder => SQLiteStatementBuilder.Default;
	#endregion

	#region 公共方法
	public override ValueTask<Exception> OnErrorAsync(IDataAccessContext context, Exception exception, CancellationToken cancellation = default) =>
		ValueTask.FromResult(MapError(exception));

	internal static Exception MapError(Exception exception)
	{
		if(exception is SqliteException { SqliteErrorCode: SQLitePCL.raw.SQLITE_CONSTRAINT } error)
		{
			var code = error.SqliteExtendedErrorCode;
			exception = code switch
			{
				SQLitePCL.raw.SQLITE_CONSTRAINT_PRIMARYKEY or SQLitePCL.raw.SQLITE_CONSTRAINT_ROWID =>
					new DataConstraintException(NAME, code, DataConstraintKind.PrimaryKey, null, null, null, error),
				SQLitePCL.raw.SQLITE_CONSTRAINT_UNIQUE =>
					new DataConstraintException(NAME, code, DataConstraintKind.Unique, null, null, null, error),
				SQLitePCL.raw.SQLITE_CONSTRAINT_FOREIGNKEY =>
					new DataConflictException(NAME, code, null, null, error),
				_ => exception,
			};
		}

		return exception;
	}

	public override DbCommand CreateCommand() => new SqliteCommand();
	public override DbCommand CreateCommand(string text, CommandType commandType = CommandType.Text) => new Command(text)
	{
		CommandType = commandType,
	};

	public override DbCommand CreateCommand(IDataAccessContextBase context, IStatementBase statement)
	{
		var write = statement is ExecutionStatement { Command.Mutability: not Metadata.DataCommandMutability.None };
		var command = (Command)base.CreateCommand(context, statement);
		command.DrainResults = write;
		return command;
	}

	public override DbConnection CreateConnection(string connectionString = null) => new SqliteConnector(connectionString);

	/// <summary>创建 SQLite 连接字符串生成器。</summary>
	/// <param name="connectionString">用于初始化生成器的连接字符串。</param>
	/// <returns>返回解析了数据库名称及其别名的连接字符串生成器。</returns>
	/// <exception cref="ArgumentException">提供了连接字符串，但未指定数据库，或者数据库别名的值互相冲突。</exception>
	public override DbConnectionStringBuilder CreateConnectionBuilder(string connectionString = null) => GetSettings(connectionString).GetOptions();
	#endregion

	#region 保护方法
	protected override IDataImporter CreateImporter() => new SQLiteImporter();
	protected override ExpressionVisitorBase CreateVisitor() => new SQLiteExpressionVisitor();
	#endregion

	#region 私有方法
	private static Configuration.SQLiteConnectionSettings GetSettings(string connectionString)
	{
		var settings = Configuration.SQLiteConnectionSettingsDriver.Instance.GetSettings(connectionString);

		if(!string.IsNullOrEmpty(connectionString) && string.IsNullOrWhiteSpace(settings.Database))
			throw new ArgumentException(null, nameof(connectionString));

		return settings;
	}
	#endregion

	#region 嵌套子类
	// SQLite 的默认标量和非查询方法关闭首个读取器时可能忽略后续语句的错误。
	// 可写命名命令在原命令租约内推进到脚本末尾，成功后才返回首个标量或累计影响行数。
	private sealed class Command(string text) : SqliteCommand(text)
	{
		public bool DrainResults { get; set; }

		public override Task<object> ExecuteScalarAsync(CancellationToken cancellation) =>
			this.DrainResults ? this.ExecuteBatchAsync(true, cancellation) : base.ExecuteScalarAsync(cancellation);

		public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellation) =>
			this.DrainResults ? this.ExecuteBatchNonQueryAsync(cancellation) : base.ExecuteNonQueryAsync(cancellation);

		private async Task<int> ExecuteBatchNonQueryAsync(CancellationToken cancellation) =>
			(int)await this.ExecuteBatchAsync(false, cancellation).ConfigureAwait(false);

		private async Task<object> ExecuteBatchAsync(bool scalar, CancellationToken cancellation)
		{
			var reader = await this.ExecuteReaderAsync(cancellation).ConfigureAwait(false);
			object value = null;

			try
			{
				var first = scalar;
				do
				{
					cancellation.ThrowIfCancellationRequested();
					while(await reader.ReadAsync(cancellation).ConfigureAwait(false))
					{
						if(first)
						{
							value = reader.GetValue(0);
							first = false;
						}

						cancellation.ThrowIfCancellationRequested();
					}

					first = false;
					cancellation.ThrowIfCancellationRequested();
				}
				while(await reader.NextResultAsync(cancellation).ConfigureAwait(false));

				if(!scalar)
					value = reader.RecordsAffected;
			}
			catch(Exception cause)
			{
				try
				{
					await reader.DisposeAsync().ConfigureAwait(false);
				}
				catch(Exception cleanup)
				{
					throw new AggregateException(cause, cleanup);
				}

				throw;
			}

			await reader.DisposeAsync().ConfigureAwait(false);
			return value;
		}
	}

	private sealed class SqliteConnector : SqliteConnection
	{
		private static readonly ConcurrentDictionary<string, Pragma[]> _pragmas = new();
		private StateChangeEventArgs _opened;

		public SqliteConnector(string connectionString)
		{
			if(string.IsNullOrEmpty(connectionString))
				base.ConnectionString = string.Empty;
			else
			{
				var settings = GetSettings(connectionString);
				this.ConnectionString = settings.GetOptions().ConnectionString;

				if(!_pragmas.ContainsKey(this.ConnectionString))
					_pragmas.TryAdd(this.ConnectionString, [.. GetPragmas(settings)]);
			}

			static IEnumerable<Pragma> GetPragmas(Zongsoft.Configuration.IConnectionSettings settings)
			{
				const string PRAGMA_PREFIX = "PRAGMA:";

				foreach(var setting in settings.Properties)
				{
					if(setting.Key.StartsWith(PRAGMA_PREFIX, StringComparison.OrdinalIgnoreCase))
						yield return new(setting.Key[PRAGMA_PREFIX.Length..], setting.Value);
				}
			}
		}

		public override void Open() => throw new NotSupportedException();
		protected override void OnStateChange(StateChangeEventArgs args)
		{
			if(args.CurrentState == ConnectionState.Open)
				_opened = args;
			else
				base.OnStateChange(args);
		}

		public override async Task OpenAsync(CancellationToken cancellation)
		{
			cancellation.ThrowIfCancellationRequested();

			if(this.State == ConnectionState.Open)
				return;

			//Microsoft.Data.Sqlite 的连接打开由底层同步实现。
			base.Open();

			try
			{
				if(_pragmas.TryGetValue(this.ConnectionString, out var pragmas) && pragmas != null && pragmas.Length > 0)
				{
					var text = new System.Text.StringBuilder();

					foreach(var pragma in pragmas)
					{
						if(pragma.HasValue)
							text.AppendLine($"PRAGMA {pragma.Name}={pragma.Value};");
						else
							text.AppendLine($"PRAGMA {pragma.Name};");
					}

					await using var command = this.CreateCommand();
					command.CommandText = text.ToString();
					await command.ExecuteNonQueryAsync(cancellation).ConfigureAwait(false);

					//重置已经执行过的 PRAGMA 集连接
					_pragmas[this.ConnectionString] = default;
				}

				if(_opened != null)
					base.OnStateChange(_opened);
			}
			finally
			{
				_opened = null;
			}
		}
	}

	private sealed class Pragma(string name, string value = null)
	{
		public readonly string Name = name?.Trim();
		public readonly string Value = value?.Trim();

		public bool HasValue => !string.IsNullOrEmpty(this.Value);
		public override string ToString() => string.IsNullOrEmpty(this.Value) ? this.Name : $"{this.Name}={this.Value}";
	}
	#endregion
}

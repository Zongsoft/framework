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
using System.IO;
using System.Linq;
using System.Threading;
using System.Globalization;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

using MySqlConnector;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.MySql;

public class MySqlImporter : DataImporterBase
{
	#region 常量定义
	private const string LINE_TERMINATOR = "\n";
	private const string FIELD_TERMINATOR = "</>";
	#endregion

	#region 重写方法
	/// <summary>使用本地文件批量导入 MySQL 数据。</summary>
	/// <param name="context">当前导入上下文。</param>
	/// <param name="members">按导入顺序排列的成员集合。</param>
	/// <param name="cancellation">用于取消导入操作的令牌。</param>
	/// <returns>表示异步导入操作的任务。</returns>
	protected override async ValueTask OnImportAsync(DataImportContext context, MemberCollection members, CancellationToken cancellation = default)
	{
		cancellation.ThrowIfCancellationRequested();
		var settings = context.GetFeature<DataImportOptions>() ?? throw new InvalidOperationException();
		var acquire = context.GetFeature<Func<bool, CancellationToken, ValueTask<DataSession.ConnectionLease>>>() ?? throw new InvalidOperationException();
		var suppressed = settings.TransactionSuppressed;
		var ignored = settings.ConstraintIgnored;
		var options = new FileStreamOptions
		{
			Mode = FileMode.CreateNew,
			Access = FileAccess.ReadWrite,
			Share = FileShare.None,
			Options = FileOptions.Asynchronous | FileOptions.DeleteOnClose,
		};

		if(!OperatingSystem.IsWindows())
			options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

		var path = Path.Combine(Path.GetTempPath(), $"Zongsoft.MySql.{Environment.ProcessId}.{Path.GetRandomFileName()}");
		var file = new FileStream(path, options);
		StreamWriter writer = null;
		IAsyncEnumerator<object> input = null;
		DataSession.ConnectionLease lease = null;
		List<Exception> failures = null;

		try
		{
			// 独立连接可在输入回调终结环境事务后继续使用，须在回调前取得。
			if(context.Session.InTransaction && (suppressed || context.Source.Features.Get<ITransactionFeature>()?.Suppressed == true))
				lease = await acquire(suppressed, cancellation).ConfigureAwait(false);

			writer = new StreamWriter(file, System.Text.Encoding.UTF8, leaveOpen: true);

			// 写入表头。
			for(int i = 0; i < members.Count; i++)
			{
				if(i > 0)
					await writer.WriteAsync(" | ".AsMemory(), cancellation).ConfigureAwait(false);

				await writer.WriteAsync(members[i].Name.AsMemory(), cancellation).ConfigureAwait(false);
			}

			await writer.WriteAsync(LINE_TERMINATOR.AsMemory(), cancellation).ConfigureAwait(false);

			input = GetRecordsAsync(context).GetAsyncEnumerator(cancellation);
			while(await input.MoveNextAsync().ConfigureAwait(false))
			{
				var target = input.Current;
				for(int i = 0; i < members.Count; i++)
				{
					if(i > 0)
						await writer.WriteAsync(FIELD_TERMINATOR.AsMemory(), cancellation).ConfigureAwait(false);

					var prepared = await members[i].GetValueAsync(target, cancellation).ConfigureAwait(false);
					target = prepared.Target;
					await writer.WriteAsync(FormatValue(prepared.Value).AsMemory(), cancellation).ConfigureAwait(false);
				}

				await writer.WriteAsync(LINE_TERMINATOR.AsMemory(), cancellation).ConfigureAwait(false);
			}

			await writer.FlushAsync(cancellation).ConfigureAwait(false);
		}
		catch(Exception exception)
		{
			failures = [exception];
		}

		await ReleaseAsync(input).ConfigureAwait(false);
		await ReleaseAsync(writer).ConfigureAwait(false);

		// 枚举、验证或释放输入时可能在同一事务内执行命令。加载前才取得共享租约，确保事务仍然有效。
		if(failures == null)
		{
			try
			{
				file.Position = 0;
				lease ??= await acquire(suppressed, cancellation).ConfigureAwait(false);
				var bulker = GetBulker(context.Entity.GetTableName(), file, (MySqlConnection)lease.Connection, ignored);
				bulker.Columns.AddRange(members.Select(member => $"`{member.Name}`"));
				context.Count = await MySqlDriver.ExecuteAsync(context, lease, bulker.LoadAsync, cancellation).ConfigureAwait(false);
			}
			catch(Exception exception)
			{
				failures = [exception];
			}
		}

		await ReleaseAsync(file).ConfigureAwait(false);
		await ReleaseAsync(lease).ConfigureAwait(false);

		if(failures != null)
		{
			if(failures.Count == 1)
				ExceptionDispatchInfo.Throw(failures[0]);

			throw new AggregateException(failures);
		}

		async ValueTask ReleaseAsync(IAsyncDisposable resource)
		{
			if(resource == null)
				return;

			try { await resource.DisposeAsync().ConfigureAwait(false); }
			catch(Exception exception)
			{
				if(failures?.Contains(exception, ReferenceEqualityComparer.Instance) != true)
					(failures ??= []).Add(exception);
			}
		}
	}
	#endregion

	#region 私有方法
	private static string FormatValue(object value) => value switch
	{
		null or DBNull => @"\N",
		DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
		TimeOnly time => time.ToString("HH:mm:ss.ffffff", CultureInfo.InvariantCulture),
		DateTime timestamp => timestamp.ToString("yyyy-MM-ddTHH:mm:ss.fffK", CultureInfo.InvariantCulture),
		bool boolean => boolean ? "1" : "0",
		string text => text.ReplaceLineEndings(string.Empty),
		_ => value.ToString(),
	};

	private static MySqlBulkLoader GetBulker(string name, Stream source, MySqlConnection connection, bool ignored) => new MySqlBulkLoader(connection)
	{
		TableName = $"`{name.Replace("`", "``")}`",
		SourceStream = source,
		CharacterSet = "UTF8",
		LineTerminator = LINE_TERMINATOR,
		FieldTerminator = FIELD_TERMINATOR,
		NumberOfLinesToSkip = 1,
		Local = true,
		ConflictOption = ignored ? MySqlBulkLoaderConflictOption.Ignore : MySqlBulkLoaderConflictOption.None,
	};
	#endregion
}

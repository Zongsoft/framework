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

using MySqlConnector;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.MySql;

public class MySqlImporter : DataImporterBase
{
	#region 重写方法
	/// <summary>使用本地文件批量导入 MySQL 数据。</summary>
	/// <param name="context">当前导入上下文。</param>
	/// <param name="members">按导入顺序排列的成员集合。</param>
	/// <param name="cancellation">用于取消导入操作的令牌。</param>
	/// <returns>表示异步导入操作的任务。</returns>
	protected override async ValueTask OnImportAsync(DataImportContext context, MemberCollection members, CancellationToken cancellation = default)
	{
		await using var lease = await context.Session.AcquireLeaseAsync(context.Options.TransactionSuppressed, cancellation);
		var filePath = Path.GetTempFileName();

		try
		{
			var bulker = GetBulker(
				context.Entity.GetTableName(),
				filePath,
				(MySqlConnection)lease.Connection,
				context.Options);

			//添加导入的列名
			bulker.Columns.AddRange(members.Select(member => $"`{member.Name}`"));

			await using(var file = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
			await using(var writer = new StreamWriter(file, System.Text.Encoding.UTF8))
			{
				//写入表头（字段名列表）
				for(int i = 0; i < members.Count; i++)
				{
					if(i > 0)
						await writer.WriteAsync((" | ").AsMemory(), cancellation).ConfigureAwait(false);

					await writer.WriteAsync(members[i].Name.AsMemory(), cancellation).ConfigureAwait(false);
				}

				//写入表头与表体的分隔行符
				await writer.WriteAsync((bulker.LineTerminator).AsMemory(), cancellation).ConfigureAwait(false);

				//写入表体
				await foreach(var item in GetRecordsAsync(context).WithCancellation(cancellation).ConfigureAwait(false))
				{
					var target = item;

					for(int i = 0; i < members.Count; i++)
					{
						if(i > 0)
							await writer.WriteAsync((bulker.FieldTerminator).AsMemory(), cancellation).ConfigureAwait(false);

						var prepared = await members[i].GetValueAsync(target, cancellation).ConfigureAwait(false);
						target = prepared.Target;
						var value = prepared.Value;

						if(bulker.FieldQuotationCharacter != '\0')
							await writer.WriteAsync((bulker.FieldQuotationCharacter.ToString()).AsMemory(), cancellation).ConfigureAwait(false);

						await writer.WriteAsync(FormatValue(value).AsMemory(), cancellation).ConfigureAwait(false);

						if(bulker.FieldQuotationCharacter != '\0')
							await writer.WriteAsync((bulker.FieldQuotationCharacter.ToString()).AsMemory(), cancellation).ConfigureAwait(false);
					}

					//写入表体的分隔行符
					await writer.WriteAsync((bulker.LineTerminator).AsMemory(), cancellation).ConfigureAwait(false);
				}

				await writer.FlushAsync(cancellation);
			}

			context.Count = await bulker.LoadAsync(cancellation).ConfigureAwait(false);
		}
		finally
		{
			DeleteFile(filePath);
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

	private static MySqlBulkLoader GetBulker(string name, string filePath, MySqlConnection connection, IDataImportOptions options) => new MySqlBulkLoader(connection)
	{
		TableName = $"`{name.Replace("`", "``")}`",
		FileName = filePath,
		CharacterSet = "UTF8",
		LineTerminator = "\n",
		FieldTerminator = "</>",
		NumberOfLinesToSkip = 1,
		Local = true,
		ConflictOption = options.ConstraintIgnored ? MySqlBulkLoaderConflictOption.Ignore : MySqlBulkLoaderConflictOption.None,
	};

	private static void DeleteFile(string filePath)
	{
		try
		{
			File.Delete(filePath);
		}
		catch { }
	}
	#endregion
}

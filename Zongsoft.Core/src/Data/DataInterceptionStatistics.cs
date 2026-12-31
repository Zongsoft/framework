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

namespace Zongsoft.Data;

/// <summary>单次数据库命令的统计快照。</summary>
public readonly struct DataInterceptionStatistics(int? recordsAffected, long? recordsRead, bool isExhausted, DataInterceptionDuration duration)
{
	/// <summary>获取本命令影响的行数，不适用或未知时为空。</summary>
	public int? RecordsAffected { get; } = recordsAffected;

	/// <summary>获取已读取的行数。直接通过会话命令读取多个结果集时按命令累计，未统计时为空。</summary>
	public long? RecordsRead { get; } = recordsRead;

	/// <summary>获取一个值，指示是否已读到当前结果集末尾。提前结束枚举或切换到新结果集时为假。</summary>
	public bool IsExhausted { get; } = isExhausted;

	/// <summary>获取驱动调用的累计耗时。</summary>
	public DataInterceptionDuration Duration { get; } = duration;
}

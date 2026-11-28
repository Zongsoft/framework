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

namespace Zongsoft.Scheduling;

public static class SchedulerOptionsExtension
{
	public static ISchedulerOptions Identifier(this ISchedulerOptions options, string id)
	{
		if(options == null)
			return string.IsNullOrEmpty(id) ? null : new SchedulerOptions(id);

		options.Identifier = id;
		return options;
	}

	public static SchedulerOptions.Cron Cron(this ISchedulerOptions options, string expression, TimeZoneInfo timezone = null)
	{
		if(options is SchedulerOptions.Cron cron)
		{
			cron.Expression = expression;
			cron.Timezone = timezone;
			return cron;
		}

		return options is null ? new(expression, timezone) : new(options.Identifier, expression, timezone);
	}

	public static SchedulerOptions.Latency Delay(this ISchedulerOptions options, TimeSpan duration)
	{
		if(options is SchedulerOptions.Latency latency)
		{
			latency.Duration = duration;
			return latency;
		}

		return options is null ? new(duration) : new(options.Identifier, duration);
	}
}

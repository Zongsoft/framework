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
using System.Threading;
using System.Threading.Tasks;
using System.Security.Claims;

using Zongsoft.Data;
using Zongsoft.Services;
using Zongsoft.Configuration;
using Zongsoft.Configuration.Options;
using Zongsoft.Security.Privileges.Models;

namespace Zongsoft.Security.Privileges;

partial class Authenticators
{
	public class SecretorAuthenticator() : Authentication.SecretorAuthenticatorBase(Module.Current.Services)
	{
		#region 成员字段
		private Configuration.AuthenticationOptions _options;
		#endregion

		#region 公共属性
		[Options("Security/Authentication")]
		public Configuration.AuthenticationOptions Options
		{
			get => _options ??= ApplicationContext.Current.Configuration.GetOption<Configuration.AuthenticationOptions>("Security/Authentication");
			set => _options = value;
		}
		#endregion

		#region 重写属性
		protected override IDataAccessor Accessor => Module.Current.Accessor;
		#endregion

		#region 重写方法
		protected override async ValueTask<ClaimsIdentity> IssueIdentityAsync(IUser user, string scenario, CancellationToken cancellation) =>
			await IssueRolesAsync(user, await base.IssueIdentityAsync(user, scenario, cancellation), cancellation);

		protected override async ValueTask<IUser> GetUserAsync(string identifier, CancellationToken cancellation)
		{
			var result = this.Accessor.SelectAsync<UserModel>(this.GetCriteria(identifier), cancellation);
			await using var enumerator = result.GetAsyncEnumerator(cancellation);
			return await enumerator.MoveNextAsync() ? enumerator.Current : null;
		}

		protected override TimeSpan GetPeriod(string scenario)
		{
			var period = TimeSpan.Zero;

			//获取指定场景对应的凭证有效期
			if(this.Options != null && this.Options.Expiration.TryGetValue(scenario, out var option))
				period = option.Period;

			return period > TimeSpan.Zero ? period : TimeSpan.FromHours(8);
		}
		#endregion
	}
}

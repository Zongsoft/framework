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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.TDengine;

internal sealed class TDengineProberFeature : ProberFeature
{
	public override ValueTask<Procedure> ProbeAsync(IDataSource source, DataCommandMutability? mutability, string script, IReadOnlyList<Procedure.Parameter> parameters, CancellationToken cancellation = default)
	{
		var detected = new List<Procedure.Parameter>();
		var index = 0;

		foreach(var token in new Scanner(script).ScanTokens(cancellation))
		{
			if(token.IsParameter)
				detected.Add(new($"p{++index}", DataType.Object) { Alias = "?" });
		}

		return ValueTask.FromResult(new Procedure(ResolveParameters(parameters, detected, positional: "?")) { Mutability = mutability });
	}

	#region 嵌套子类
	private sealed class Scanner(string script) : ScriptScanner(script)
	{
		protected override bool ReadToken(ref int index)
		{
			if(this.Script[index] == '\x60')
			{
				index++;
				this.SkipQuoted(ref index, '\x60');
				return false;
			}

			if(this.Script[index] != '?')
				return base.ReadToken(ref index);

			index++;
			if(this.IsName(this.Peek(index)))
				throw InvalidParameter("?");

			return true;
		}
	}
	#endregion
}

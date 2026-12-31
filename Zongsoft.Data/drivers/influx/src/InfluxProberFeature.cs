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

namespace Zongsoft.Data.Influx;

internal sealed class InfluxProberFeature : ProberFeature
{
	public override ValueTask<Procedure> ProbeAsync(IDataSource source, DataCommandMutability? mutability, string script, IReadOnlyList<Procedure.Parameter> parameters, CancellationToken cancellation = default)
	{
		var detected = new List<Procedure.Parameter>();

		foreach(var token in new Scanner(script).ScanParameters(cancellation))
		{
			detected.Add(new(InfluxUtility.GetParameterName(token), DataType.Object));
		}

		return ValueTask.FromResult(new Procedure(ResolveParameters(parameters, detected, "$@")) { Mutability = mutability });
	}

	#region 嵌套子类
	private sealed class Scanner(string script) : ScriptScanner(script)
	{
		protected override bool ReadToken(ref int index)
		{
			if(this.Script[index] != '$')
				return base.ReadToken(ref index);

			var start = ++index;
			while(index < this.Script.Length && this.IsName(this.Script[index]))
				index++;

			return index > start ? true : throw UnsupportedScript();
		}
	}
	#endregion
}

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

namespace Zongsoft.Common;

/// <summary>管理可以随逻辑执行流传播的嵌套作用域。</summary>
/// <remarks>同一实例允许并发和嵌套进入。退出时，已捕获该次登记的派生执行流也会观察到它失效。作用域不提供互斥。</remarks>
public sealed class Scoper
{
	#region 静态字段
	private static readonly AsyncLocal<Scope> _current = new();
	#endregion

	#region 公共属性
	/// <summary>获取一个值，指示当前逻辑执行流是否已进入此作用域。</summary>
	public bool IsEntered
	{
		get
		{
			for(var scope = _current.Value; scope != null; scope = scope.Parent)
			{
				if(scope.Contains(this))
					return true;
			}

			return false;
		}
	}
	#endregion

	#region 公共方法
	/// <summary>在当前逻辑执行流中进入此作用域。</summary>
	/// <returns>用于退出本次作用域的处置对象。</returns>
	public IDisposable Enter() => new Scope(this);

	/// <summary>在当前逻辑执行流中同时进入多个作用域。</summary>
	/// <param name="scopers">要同时进入的作用域，必须至少指定一个且每项均不能为空。</param>
	/// <returns>用于同时退出本次登记的所有作用域的处置对象。</returns>
	/// <exception cref="ArgumentException">未指定作用域。</exception>
	/// <exception cref="ArgumentNullException">作用域集合包含空项。</exception>
	public static IDisposable Enter(params ReadOnlySpan<Scoper> scopers)
	{
		if(scopers.IsEmpty)
			throw new ArgumentException(null, nameof(scopers));

		foreach(var scoper in scopers)
			ArgumentNullException.ThrowIfNull(scoper, nameof(scopers));

		return new Scope(scopers[0], scopers[1..]);
	}
	#endregion

	#region 内部方法
	//一次遍历当前调用链。成员由完成结果在构造时校验并保存快照。
	internal static bool IsAnyEntered(ReadOnlySpan<Scoper> scopers)
	{
		if(scopers.IsEmpty)
			return false;

		for(var scope = _current.Value; scope != null; scope = scope.Parent)
		{
			foreach(var scoper in scopers)
			{
				if(scope.Contains(scoper))
					return true;
			}
		}

		return false;
	}
	#endregion

	#region 嵌套子类
	private sealed class Scope : IDisposable
	{
		//前三项直接保存引用，更多成员使用数组快照。
		private volatile Scoper _first;
		private volatile Scoper _second;
		private volatile object _others;

		public Scope(Scoper first, ReadOnlySpan<Scoper> remaining = default)
		{
			_first = first;
			_second = remaining.IsEmpty ? null : remaining[0];
			_others = remaining.Length switch
			{
				< 2 => null,
				2 => remaining[1],
				_ => remaining[1..].ToArray(),
			};
			this.Parent = Skip(_current.Value);
			_current.Value = this;
		}

		public Scope Parent { get; }

		public bool Contains(Scoper scoper)
		{
			//首项是整组登记的有效标志，所有捕获副本共用同一个节点。
			var first = _first;

			if(first == null)
				return false;

			if(ReferenceEquals(first, scoper) || ReferenceEquals(_second, scoper))
				return true;

			var others = _others;
			return ReferenceEquals(others, scoper) || others is Scoper[] items && Array.IndexOf(items, scoper) >= 0;
		}

		//只撤销本次登记。异步方法返回时由运行时恢复调用方上下文，同步进入时跳过已退出的节点。
		public void Dispose()
		{
			_first = null;
			_second = null;
			_others = null;
		}

		//派生执行流中的上层登记也可能已退出，恢复时跳过失效的节点。
		private static Scope Skip(Scope scope)
		{
			while(scope != null && scope._first == null)
				scope = scope.Parent;

			return scope;
		}
	}
	#endregion
}

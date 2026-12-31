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
using System.Text;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;

namespace Zongsoft.Data.Metadata;

public class DataCommandCollection : ICollection<IDataCommand>
{
	#region 成员字段
	private readonly Mapping _mapping;
	private readonly Collections.SynchronizedDictionary<string, IDataCommand> _dictionary = new(StringComparer.OrdinalIgnoreCase);
	#endregion

	#region 构造函数
	public DataCommandCollection() { }
	internal DataCommandCollection(Mapping mapping) => _mapping = mapping;
	#endregion

	#region 公共属性
	public int Count => _dictionary.Count;
	public IDataCommand this[string qualifiedName] => _dictionary[qualifiedName];
	public IDataCommand this[string name, string @namespace] => _dictionary[DataUtility.Qualify(name, @namespace)];
	#endregion

	#region 集合方法
	public void Add(IDataCommand command)
	{
		ArgumentNullException.ThrowIfNull(command);
		if(!this.TryAdd(command))
			throw new InvalidOperationException(string.Format(Properties.Resources.DataCommand_Duplicate_Message, command.QualifiedName));
	}

	public bool TryAdd(IDataCommand command)
	{
		if(command == null)
			return false;

		this.Register(command, out var added);
		return added;
	}

	public IDataCommand GetOrAdd(IDataCommand command) => command == null ? null : this.Register(command, out _);
	private IDataCommand Register(IDataCommand command, out bool added)
	{
		bool inserted = false;
		var result = _dictionary.GetOrAdd(command.QualifiedName, _ =>
		{
			if(_mapping != null)
			{
				if(command is Mapping.IMember member)
					member.Bind(_mapping);
				else if(command.Mapping != _mapping)
					throw new InvalidOperationException(Properties.Resources.Mapping_OwnerReadOnly_Message);
			}

			inserted = true;
			return command;
		});

		added = inserted;
		return result;
	}

	public bool Contains(string qualifiedName) => qualifiedName != null && _dictionary.ContainsKey(qualifiedName);
	public bool Contains(string name, string @namespace) => name != null && _dictionary.ContainsKey(DataUtility.Qualify(name, @namespace));

	public void Clear() => _dictionary.Clear();
	public bool Remove(string qualifiedName) => qualifiedName != null && _dictionary.Remove(qualifiedName);
	public bool Remove(string name, string @namespace) => name != null && _dictionary.Remove(DataUtility.Qualify(name, @namespace));
	public bool Remove(string qualifiedName, out IDataCommand command) => _dictionary.Remove(qualifiedName, out command);
	public bool Remove(string name, string @namespace, out IDataCommand command) => _dictionary.Remove(DataUtility.Qualify(name, @namespace), out command);
	public bool TryGetValue(string qualifiedName, out IDataCommand command) => _dictionary.TryGetValue(qualifiedName, out command);
	public bool TryGetValue(string name, string @namespace, out IDataCommand command) => _dictionary.TryGetValue(DataUtility.Qualify(name, @namespace), out command);
	#endregion

	#region 公共方法
	/// <summary>定义一个匿名的数据命令并加入到当前命令集中。</summary>
	/// <param name="driver">指定的数据驱动名。</param>
	/// <param name="script">指定的数据命令脚本。</param>
	/// <param name="parameters">指定的数据命令参数集。</param>
	/// <returns>返回定义的数据命令。</returns>
	public IDataCommand Script(string driver, string script, params IEnumerable<DataCommandParameter> parameters) => this.Script(driver, DataCommandMutability.None, script, parameters);

	/// <summary>使用操作描述的变化性和参数声明登记匿名命令。</summary>
	/// <param name="driver">指定的数据驱动名。</param>
	/// <param name="script">指定的数据命令脚本。</param>
	/// <param name="procedure">已知数据变化性的操作描述。</param>
	/// <returns>已登记的命令。</returns>
	/// <exception cref="ArgumentException">指定的操作描述缺少数据变化性。</exception>
	public IDataCommand Script(string driver, string script, Exploring.Procedure procedure)
	{
		ArgumentNullException.ThrowIfNull(procedure);

		if(procedure.Mutability is not DataCommandMutability mutability)
			throw new ArgumentException(Properties.Resources.DataCommand_MissingMutability_Message, nameof(procedure));

		return this.Script(driver, mutability, script, procedure.Parameters);
	}

	/// <summary>使用探查得到的参数声明登记匿名命令。</summary>
	/// <param name="driver">指定的数据驱动名。</param>
	/// <param name="script">指定的数据命令脚本。</param>
	/// <param name="parameters">探查得到的参数声明。</param>
	/// <returns>已登记的命令。</returns>
	public IDataCommand Script(string driver, string script, Collections.ReadOnlyNamedCollection<Exploring.Procedure.Parameter> parameters) =>
		this.Script(driver, DataCommandMutability.None, script, ConvertParameters(parameters));

	/// <summary>使用探查得到的参数声明登记匿名命令。</summary>
	/// <param name="driver">指定的数据驱动名。</param>
	/// <param name="mutability">命令的读写特性。</param>
	/// <param name="script">指定的数据命令脚本。</param>
	/// <param name="parameters">探查得到的参数声明。</param>
	/// <returns>已登记的命令。</returns>
	public IDataCommand Script(string driver, DataCommandMutability mutability, string script, Collections.ReadOnlyNamedCollection<Exploring.Procedure.Parameter> parameters) =>
		this.Script(driver, mutability, script, ConvertParameters(parameters));

	private static IEnumerable<DataCommandParameter> ConvertParameters(IEnumerable<Exploring.Procedure.Parameter> parameters)
	{
		ArgumentNullException.ThrowIfNull(parameters);
		foreach(var parameter in parameters)
			yield return parameter;
	}

	/// <summary>定义一个匿名的数据命令并加入到当前命令集中。</summary>
	/// <param name="driver">指定的数据驱动名。</param>
	/// <param name="mutable">指定的命令可变性，如果为真(<c>True</c>)则表示命令为写操作。</param>
	/// <param name="script">指定的数据命令脚本。</param>
	/// <param name="parameters">指定的数据命令参数集。</param>
	/// <returns>返回定义的数据命令。</returns>
	public IDataCommand Script(string driver, bool mutable, string script, params IEnumerable<DataCommandParameter> parameters) => this.Script(driver, mutable ? DataCommandMutability.Delete | DataCommandMutability.Insert | DataCommandMutability.Update : DataCommandMutability.None, script, parameters);

	/// <summary>定义一个匿名的数据命令并加入到当前命令集中。</summary>
	/// <param name="driver">指定的数据驱动名。</param>
	/// <param name="mutability">指定的命令可变性。</param>
	/// <param name="script">指定的数据命令脚本。</param>
	/// <param name="parameters">指定的数据命令参数集。</param>
	/// <returns>返回定义的数据命令。</returns>
	public IDataCommand Script(string driver, DataCommandMutability mutability, string script, params IEnumerable<DataCommandParameter> parameters)
	{
		ArgumentException.ThrowIfNullOrEmpty(driver);
		ArgumentException.ThrowIfNullOrEmpty(script);

		// 可变性决定读写路由和结果读取时机，相同脚本的不同声明不能共享命令。
		var key = GetKey($"{(int)mutability:X}:{driver.Length}:{driver.ToUpperInvariant()}:{script}");

		IEnumerable<IDataCommandParameter> declarations = parameters;

		if(!_dictionary.TryGetValue(key, out var command))
		{
			// 在锁外登记参数。若已有其他调用率先登记，使用候选命令的参数核对，避免再次枚举输入。
			var candidate = new DataCommand(null, key, mutability) { IsAnonymous = true }.Script(driver, script, parameters);
			command = this.GetOrAdd(candidate);

			if(ReferenceEquals(command, candidate))
				return command;

			declarations = candidate.Parameters;
		}

		// 无声明时允许按键检索后再链式登记。参数枚举可能重入，结束后再核对命令。
		var count = DataCommandExtension.ForEachParameter(command, declarations, CheckParameter);

		if((count > 0 && count != command.Parameters.Count) || command.Type != DataCommandType.Text ||
			command.Mutability != mutability || command.Scriptor?.GetScript(driver) != script)
			throw Duplicate(key);

		return command;

		static InvalidOperationException Duplicate(string name) => new(string.Format(Properties.Resources.DataCommand_Duplicate_Message, name));

		static void CheckParameter(IDataCommand command, IDataCommandParameter parameter, int index)
		{
			var existing = command.Parameters;
			if(index >= existing.Count)
				throw Duplicate(command.QualifiedName);

			var current = existing[index];
			// 无别名时名称还承担 SQL 占位符的绑定，拼写必须完全相同。
			if((string.IsNullOrEmpty(current.Alias) ? current.Name != parameter.Name : !existing.Comparer.Equals(current.Name, parameter.Name)) ||
				current.Type != parameter.Type ||
				current.Direction != parameter.Direction ||
				current.Length != parameter.Length ||
				current.Precision != parameter.Precision ||
				current.Scale != parameter.Scale ||
				current.Nullable != parameter.Nullable ||
				current.HasDefaultValue != parameter.HasDefaultValue ||
				current.Alias != parameter.Alias ||
				!EqualsDefault(current.Value, parameter.Value))
				throw Duplicate(command.QualifiedName);
		}

		// 日期时间的种类和偏移量、浮点数的位表示及十进制数的小数位数和符号均会影响驱动绑定。
		static bool EqualsDefault(object left, object right) => left switch
		{
			DateTime date => right is DateTime other && date.Ticks == other.Ticks && date.Kind == other.Kind,
			DateTimeOffset timestamp => right is DateTimeOffset other && timestamp.EqualsExact(other),
			float number => right is float other && BitConverter.SingleToInt32Bits(number) == BitConverter.SingleToInt32Bits(other),
			double number => right is double other && BitConverter.DoubleToInt64Bits(number) == BitConverter.DoubleToInt64Bits(other),
			decimal number => right is decimal other && number.Scale == other.Scale && decimal.IsNegative(number) == decimal.IsNegative(other) && number == other,
			_ => object.Equals(left, right),
		};

		static string GetKey(string text)
		{
			var count = Encoding.UTF8.GetMaxByteCount(text.Length);

			if(count <= 1024)
			{
				Span<byte> data = stackalloc byte[count];
				var size = Encoding.UTF8.GetBytes(text, data);
				return Hash(data[..size]);
			}

			var bytes = ArrayPool<byte>.Shared.Rent(count);

			try
			{
				var data = bytes.AsSpan(0, count);
				var size = Encoding.UTF8.GetBytes(text, data);
				return Hash(data[..size]);
			}
			finally
			{
				ArrayPool<byte>.Shared.Return(bytes);
			}

			static string Hash(ReadOnlySpan<byte> data)
			{
				Span<byte> code = stackalloc byte[System.Security.Cryptography.SHA1.HashSizeInBytes];
				System.Security.Cryptography.SHA1.HashData(data, code);
				return $"#{Convert.ToHexString(code)}";
			}
		}
	}
	#endregion

	#region 显式实现
	bool ICollection<IDataCommand>.IsReadOnly => false;
	bool ICollection<IDataCommand>.Contains(IDataCommand command) => command != null && _dictionary.ContainsKey(command.QualifiedName);
	bool ICollection<IDataCommand>.Remove(IDataCommand command) => command != null && _dictionary.Remove(command.QualifiedName);
	void ICollection<IDataCommand>.CopyTo(IDataCommand[] array, int arrayIndex)
	{
		ArgumentNullException.ThrowIfNull(array);
		ArgumentOutOfRangeException.ThrowIfLessThan(arrayIndex, 0);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(arrayIndex, array.Length);

		using var enumerator = _dictionary.GetEnumerator();

		for(int i = arrayIndex; i < array.Length; i++)
		{
			if(enumerator.MoveNext())
				array[i] = enumerator.Current.Value;
			else
				break;
		}
	}
	#endregion

	#region 枚举遍历
	IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
	public IEnumerator<IDataCommand> GetEnumerator() => _dictionary.Values.GetEnumerator();
	#endregion
}

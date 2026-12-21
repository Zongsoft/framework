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
using System.Globalization;

namespace Zongsoft.IO.Compression;

public static partial class Compressor
{
	#region 嵌套结构
	/// <summary>表示压缩算法名称和起压阈值。默认值表示禁用压缩。</summary>
	/// <remarks>解析仅检查格式，使用前请调用 <see cref="IsSupported"/> 检查所需的压缩能力。</remarks>
	public readonly struct Options : IEquatable<Options>, ISpanParsable<Options>
	{
		#region 构造函数
		/// <summary>使用指定的算法名称和起压阈值初始化压缩设置。</summary>
		/// <param name="name">非空白的压缩算法名称，不能包含冒号。</param>
		/// <param name="threshold">以字节为单位的非负阈值。</param>
		public Options(string name, int threshold)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(name);
			ArgumentOutOfRangeException.ThrowIfNegative(threshold);

			if(name.Contains(':'))
				throw new ArgumentException(Properties.Resources.Compressor_InvalidName_Message, nameof(name));

			this.Name = name.Trim();
			this.Threshold = threshold;
		}
		#endregion

		#region 公共属性
		/// <summary>获取压缩算法名称，保留配置中的大小写和别名。</summary>
		public string Name { get; }

		/// <summary>获取起压阈值的字节数，零表示任意非空数据均可尝试压缩。</summary>
		public int Threshold { get; }

		/// <summary>获取一个值，指示是否未指定压缩算法。</summary>
		public bool IsEmpty => this.Name == null;
		#endregion

		#region 公共方法
		/// <summary>确定指定的字节数是否达到起压条件，不检查算法支持情况。</summary>
		/// <param name="length">指定的数据字节数。</param>
		/// <returns>设置有效且数据非空并达到阈值则返回真，否则返回假。</returns>
		public bool CanCompress(int length) => !this.IsEmpty && length > 0 && length >= this.Threshold;
		#endregion

		#region 解析方法
		/// <summary>解析“算法名称:字节数阈值”格式的文本，空白或 <c>none</c> 表示禁用。</summary>
		/// <param name="text">指定的压缩设置文本。</param>
		/// <returns>返回解析得到的压缩设置。</returns>
		/// <exception cref="FormatException">指定的文本格式无效。</exception>
		public static Options Parse(ReadOnlySpan<char> text) => TryParse(text, out var options) ? options : throw new FormatException(Properties.Resources.InvalidFormat_Message);

		/// <summary>尝试解析压缩设置字符串，失败时输出默认值。</summary>
		/// <param name="text">指定的压缩设置文本。</param>
		/// <param name="options">输出解析得到的压缩设置。</param>
		/// <returns>如果解析成功则返回真，否则返回假。</returns>
		public static bool TryParse(string text, out Options options) => TryParse(text.AsSpan(), out options);

		/// <summary>尝试解析压缩设置文本，失败时输出默认值。</summary>
		/// <param name="text">指定的压缩设置文本。</param>
		/// <param name="options">输出解析得到的压缩设置。</param>
		/// <returns>如果解析成功则返回真，否则返回假。</returns>
		public static bool TryParse(ReadOnlySpan<char> text, out Options options)
		{
			options = default;
			text = text.Trim();

			if(text.IsEmpty || text.Equals("none", StringComparison.OrdinalIgnoreCase))
				return true;

			int separator = text.IndexOf(':');
			if(separator <= 0 || !int.TryParse(text[(separator + 1)..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int threshold))
				return false;

			options = new Options(text[..separator].TrimEnd().ToString(), threshold);
			return true;
		}

		static Options IParsable<Options>.Parse(string text, IFormatProvider provider) => Parse(text.AsSpan());
		static bool IParsable<Options>.TryParse(string text, IFormatProvider provider, out Options result) => TryParse(text, out result);
		static Options ISpanParsable<Options>.Parse(ReadOnlySpan<char> text, IFormatProvider provider) => Parse(text);
		static bool ISpanParsable<Options>.TryParse(ReadOnlySpan<char> text, IFormatProvider provider, out Options result) => TryParse(text, out result);
		#endregion

		#region 重写方法
		public bool Equals(Options other) => this.Threshold == other.Threshold && string.Equals(this.Name, other.Name, StringComparison.OrdinalIgnoreCase);
		public override bool Equals(object obj) => obj is Options other && this.Equals(other);
		public override int GetHashCode() => HashCode.Combine(this.Name == null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(this.Name), this.Threshold);
		public override string ToString() => this.IsEmpty ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{this.Name}:{this.Threshold}");
		#endregion

		#region 符号重写
		public static bool operator ==(Options left, Options right) => left.Equals(right);
		public static bool operator !=(Options left, Options right) => !left.Equals(right);
		#endregion
	}
	#endregion
}

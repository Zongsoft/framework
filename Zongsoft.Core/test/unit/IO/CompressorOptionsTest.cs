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

using Zongsoft.Messaging;

namespace Zongsoft.IO.Compression.Tests;

public class CompressorOptionsTest
{
	#region 配置解析
	[Theory]
	[InlineData(null, null, 0, "")]
	[InlineData("", null, 0, "")]
	[InlineData("   ", null, 0, "")]
	[InlineData(" NONE ", null, 0, "")]
	[InlineData(" gzip : 0008 ", "gzip", 8, "gzip:8")]
	[InlineData("br:4096", "br", 4096, "br:4096")]
	[InlineData("Brotli:0", "Brotli", 0, "Brotli:0")]
	[InlineData("ZLib:2147483647", "ZLib", int.MaxValue, "ZLib:2147483647")]
	[InlineData("Unknown:1", "Unknown", 1, "Unknown:1")]
	[InlineData("none:0", "none", 0, "none:0")]
	public void ParseAndFormat(string text, string name, int threshold, string formatted)
	{
		Assert.True(Compressor.Options.TryParse(text, out var options));
		Assert.Equal(name, options.Name);
		Assert.Equal(threshold, options.Threshold);
		Assert.Equal(name == null, options.IsEmpty);
		Assert.Equal(formatted, options.ToString());
		Assert.Equal(options, Compressor.Options.Parse(formatted));
		Assert.Equal(options, Parse<Compressor.Options>(text.AsSpan()));
		Assert.True(MessageCompression.TryParse(text.AsSpan(), out var message));
		Assert.Equal(formatted, message.ToString());

		foreach(var size in new[] { -1, 0, 1, 7, 8, 4095, 4096, int.MaxValue })
		{
			Assert.Equal(name != null && size > 0 && size >= threshold, options.CanCompress(size));
			Assert.Equal(message.CanCompress(size), options.CanCompress(size));
		}

		static T Parse<T>(ReadOnlySpan<char> value) where T : ISpanParsable<T> => T.Parse(value, null);
	}

	[Theory]
	[InlineData("br")]
	[InlineData(" :1")]
	[InlineData("br:")]
	[InlineData("br:-1")]
	[InlineData("br:+1")]
	[InlineData("br:1.0")]
	[InlineData("br:1:2")]
	[InlineData("br:2147483648")]
	public void RejectsMalformedText(string text)
	{
		Assert.False(Compressor.Options.TryParse(text, out var options));
		Assert.Equal(default, options);
		Assert.Throws<FormatException>(() => Compressor.Options.Parse(text));
		Assert.False(Common.Convert.TryConvertValue<Compressor.Options>(text, out _));
		Assert.False(Common.Convert.TryConvertValue<MessageCompression>(text, out _));
	}
	#endregion

	#region 值语义
	[Fact]
	public void NamesPreserveAliasesAndIgnoreCase()
	{
		var options = new Compressor.Options(" br ", 4096);
		Assert.True(Common.Convert.TryConvertValue<Compressor.Options>("BR:4096", out var other));
		Assert.Equal("br", options.Name);
		Assert.True(options == other);
		Assert.Equal(options.GetHashCode(), other.GetHashCode());
		Assert.True(options != new Compressor.Options("Brotli", 4096));
		Assert.NotEqual(options, new Compressor.Options("br", 4095));
		Assert.True(default(Compressor.Options).IsEmpty);
		Assert.Equal(string.Empty, default(Compressor.Options).ToString());
	}

	[Fact]
	public void ConstructorRequiresRoundTrippableNameAndThreshold()
	{
		Assert.Throws<ArgumentNullException>("name", () => new Compressor.Options(null, 0));
		Assert.Throws<ArgumentException>("name", () => new Compressor.Options(" ", 0));
		Assert.Throws<ArgumentException>("name", () => new Compressor.Options("br:1", 0));
		Assert.Throws<ArgumentOutOfRangeException>("threshold", () => new Compressor.Options("br", -1));
	}
	#endregion
}

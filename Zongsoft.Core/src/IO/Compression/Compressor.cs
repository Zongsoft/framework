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
using System.IO.Compression;

namespace Zongsoft.IO.Compression;

/// <summary>提供数组、流和整块数据的压缩与解压操作。</summary>
public static partial class Compressor
{
	#region 常量定义
	public const string Brotli = nameof(Brotli);
	public const string GZip = nameof(GZip);
	public const string ZLib = nameof(ZLib);
	public const string Deflate = nameof(Deflate);
	#endregion

	#region 公共方法
	/// <summary>确定指定的压缩算法是否支持所需的操作。</summary>
	/// <param name="name">指定的压缩算法名称。</param>
	/// <param name="blocked">是否检查整块压缩和解压能力。默认为假，检查数组和流操作。</param>
	/// <returns>如果指定算法支持所需操作则返回真，否则返回假。</returns>
	public static bool IsSupported(string name, bool blocked = false)
	{
		var algorithm = GetAlgorithm(name);
		return blocked ? algorithm == Brotli : algorithm != null;
	}

	public static byte[] Compress(byte[] data, CompressionLevel level = CompressionLevel.Optimal) => Compress(null, data, level);
	public static byte[] Compress(string compressor, byte[] data, CompressionLevel level = CompressionLevel.Optimal)
	{
		if(data == null || data.Length == 0)
			return data;

		using var destination = new MemoryStream();
		Encode(compressor, data, destination, level);
		return destination.ToArray();
	}

	public static long Compress(byte[] data, Stream destination, CompressionLevel level = CompressionLevel.Optimal) => Compress(null, data, destination, level);
	public static long Compress(string compressor, byte[] data, Stream destination, CompressionLevel level = CompressionLevel.Optimal) => Compress(compressor, data.AsSpan(), destination, level);

	public static byte[] Decompress(byte[] data) => Decompress(null, data);
	public static byte[] Decompress(string compressor, byte[] data)
	{
		if(data == null || data.Length == 0)
			return data;

		using var source = new MemoryStream(data, false);
		using var destination = new MemoryStream();
		using(var decoder = CreateDecompressor(string.IsNullOrEmpty(compressor) ? Brotli : compressor, source))
			Copy(decoder, destination, long.MaxValue);

		return destination.ToArray();
	}

	public static long Decompress(byte[] data, Stream destination) => Decompress(null, data, destination);
	public static long Decompress(string compressor, byte[] data, Stream destination)
	{
		ArgumentNullException.ThrowIfNull(destination);

		if(data == null || data.Length == 0)
			return 0;

		using var source = new MemoryStream(data, false);
		return Decompress(string.IsNullOrEmpty(compressor) ? Brotli : compressor, source, destination, long.MaxValue);
	}
	#endregion

	#region 私有方法
	private static string GetAlgorithm(string name)
	{
		var text = name.AsSpan().Trim();

		if(text.Equals("br", StringComparison.OrdinalIgnoreCase) || text.Equals(Brotli, StringComparison.OrdinalIgnoreCase))
			return Brotli;
		if(text.Equals(GZip, StringComparison.OrdinalIgnoreCase))
			return GZip;
		if(text.Equals(ZLib, StringComparison.OrdinalIgnoreCase))
			return ZLib;
		if(text.Equals(Deflate, StringComparison.OrdinalIgnoreCase))
			return Deflate;

		return null;
	}

	private static Common.OperationException Unsupported(string name) => Common.OperationException.Unsupported(string.Format(Properties.Resources.Compressor_Undefined_Message, name));
	#endregion
}

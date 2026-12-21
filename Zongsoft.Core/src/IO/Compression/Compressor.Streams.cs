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
using System.Runtime.CompilerServices;

namespace Zongsoft.IO.Compression;

public static partial class Compressor
{
	#region 公共方法
	/// <summary>将指定的数据压缩到目标流。</summary>
	/// <param name="compressor">压缩算法名称，为空引用或空字符串时使用 Brotli。</param>
	/// <param name="data">要压缩的数据。空输入不写入数据。</param>
	/// <param name="destination">调用者持有的目标流。可定位时，成功后恢复原位置，保留未覆盖的尾部。</param>
	/// <param name="level">压缩级别。</param>
	/// <returns>包含编码头尾在内的实际写入字节数。</returns>
	[OverloadResolutionPriority(-1)]
	public static long Compress(string compressor, ReadOnlySpan<byte> data, Stream destination, CompressionLevel level = CompressionLevel.Optimal)
	{
		ArgumentNullException.ThrowIfNull(destination);

		if(data.IsEmpty)
			return 0;

		var seekable = destination.CanSeek;
		var position = seekable ? destination.Position : 0;
		using var counter = new CountingStream(destination);
		Encode(compressor, data, counter, level);

		if(seekable)
			destination.Position = position;

		return counter.Count;
	}

	/// <summary>从源流当前位置解压到目标流。</summary>
	/// <param name="compressor">指定的压缩算法名称。</param>
	/// <param name="source">调用者已限定输入范围的源流。解码器可能预读数据。</param>
	/// <param name="destination">与源流不同的目标流。可定位时，成功后恢复原位置，保留未覆盖的尾部。</param>
	/// <param name="maximumLength">允许写入的最大字节数，必须为非负数。</param>
	/// <returns>实际写入的字节数。</returns>
	/// <remarks>两个流均保持打开。失败时可能已写入部分数据，不保证恢复位置。</remarks>
	/// <exception cref="InvalidDataException">解码器报告数据损坏或解压结果超出指定上限。</exception>
	public static long Decompress(string compressor, Stream source, Stream destination, long maximumLength)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(destination);
		ArgumentOutOfRangeException.ThrowIfNegative(maximumLength);

		if(ReferenceEquals(source, destination))
			throw new ArgumentException(Properties.Resources.Compressor_SameStream_Message, nameof(destination));

		var seekable = destination.CanSeek;
		var position = seekable ? destination.Position : 0;
		long count;

		using(var decoder = CreateDecompressor(compressor, source))
			count = Copy(decoder, destination, maximumLength);

		if(seekable)
			destination.Position = position;

		return count;
	}
	#endregion

	#region 私有方法
	private static Stream CreateCompressor(string name, Stream destination, CompressionLevel level) => GetAlgorithm(name) switch
	{
		Brotli => new BrotliStream(destination, level, leaveOpen: true),
		GZip => new GZipStream(destination, level, leaveOpen: true),
		ZLib => new ZLibStream(destination, level, leaveOpen: true),
		Deflate => new DeflateStream(destination, level, leaveOpen: true),
		_ => throw Unsupported(name),
	};

	private static Stream CreateDecompressor(string name, Stream source) => GetAlgorithm(name) switch
	{
		Brotli => new BrotliStream(source, CompressionMode.Decompress, leaveOpen: true),
		GZip => new GZipStream(source, CompressionMode.Decompress, leaveOpen: true),
		ZLib => new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true),
		Deflate => new DeflateStream(source, CompressionMode.Decompress, leaveOpen: true),
		_ => throw Unsupported(name),
	};

	private static void Encode(string name, ReadOnlySpan<byte> data, Stream destination, CompressionLevel level)
	{
		//释放编码器时才写完尾部，调用方须在本方法返回后读取结果
		using var encoder = CreateCompressor(string.IsNullOrEmpty(name) ? Brotli : name, destination, level);
		encoder.Write(data);
	}

	private static long Copy(Stream decoder, Stream destination, long maximumLength)
	{
		long total = 0;
		Span<byte> buffer = stackalloc byte[4096];

		while(true)
		{
			//接近上限时多读一个字节，即使额度恰好用完也能检测超限
			var remaining = maximumLength - total;
			var size = remaining >= buffer.Length ? buffer.Length : (int)remaining + 1;
			var count = decoder.Read(buffer[..size]);

			if(count == 0)
				return total;

			if(count > remaining)
				throw new InvalidDataException(string.Format(Properties.Resources.Compressor_LengthExceeded_Message, maximumLength));

			destination.Write(buffer[..count]);
			total += count;
		}
	}
	#endregion

	#region 嵌套子类
	private sealed class CountingStream(Stream destination) : Stream
	{
		public long Count { get; private set; }
		public override bool CanRead => false;
		public override bool CanSeek => false;
		public override bool CanWrite => destination.CanWrite;
		public override long Length => throw new NotSupportedException();
		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override void Flush() => destination.Flush();
		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count)
		{
			var total = checked(this.Count + count);
			destination.Write(buffer, offset, count);
			this.Count = total;
		}

		public override void Write(ReadOnlySpan<byte> buffer)
		{
			var total = checked(this.Count + buffer.Length);
			destination.Write(buffer);
			this.Count = total;
		}
	}
	#endregion
}

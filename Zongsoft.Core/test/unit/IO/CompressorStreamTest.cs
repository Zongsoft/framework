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
using System.Buffers;
using System.Reflection;
using System.IO.Compression;
using System.Runtime.CompilerServices;

using Zongsoft.Common;

namespace Zongsoft.IO.Compression.Tests;

public class CompressorStreamTest
{
	#region 重载绑定
	[Fact]
	public void PreservesArrayCallsAndMethodGroups()
	{
		Func<string, bool, bool> supported = Compressor.IsSupported;
		Func<string, byte[], Stream, CompressionLevel, long> write = Compressor.Compress;
		Func<string, byte[], byte[]> expand = Compressor.Decompress;
		Assert.True(supported("br", true));
		Assert.True(supported("GZip", false));
		Assert.False(supported("GZip", true));

		byte[] data = [1, 2, 3];
		using var target = new MemoryStream();
		long length = write("br", data, target, CompressionLevel.Optimal);
		Assert.Equal(data, expand("br", target.ToArray()));
		Assert.Equal(length, Compressor.Compress(compressor: "br", data: data, destination: target));
		Assert.Equal(length, Compressor.Compress("br", [1, 2, 3], target));
		Assert.Equal(length, Compressor.Compress(default, [.. data], target));
		Assert.Equal(0, Compressor.Compress("br", [], target));
		Assert.Equal(0, Compressor.Compress("br", default, target));

		var method = typeof(Compressor).GetMethod(nameof(Compressor.Compress), [typeof(string), typeof(ReadOnlySpan<byte>), typeof(Stream), typeof(CompressionLevel)]);
		Assert.Equal(-1, method.GetCustomAttribute<OverloadResolutionPriorityAttribute>().Priority);
	}
	#endregion

	#region 写入计数
	[Theory]
	[InlineData(" BR ")]
	[InlineData("Brotli")]
	[InlineData(" gzip ")]
	[InlineData("ZLIB")]
	[InlineData(" Deflate\t")]
	public void OverwritePreservesPositionAndTail(string name)
	{
		Assert.True(Compressor.IsSupported(name));
		Assert.Equal(name.Trim() is "BR" or "Brotli", Compressor.IsSupported(name, blocked: true));

		byte[] data = [1, 2, 3];
		var encoded = Compressor.Compress(name, data);
		var buffer = new byte[256];
		using var destination = new MemoryStream(buffer) { Position = 17 };

		buffer.AsSpan().Fill(0xA5);
		Check(Compressor.Compress(name, data, destination), encoded);
		buffer.AsSpan().Fill(0xA5);
		Check(Compressor.Compress(name, data.AsSpan(), destination), encoded);
		buffer.AsSpan().Fill(0xA5);
		Check(Compressor.Decompress(name, encoded, destination), data);
		buffer.AsSpan().Fill(0xA5);
		using var source = new MemoryStream([0, 0, .. encoded]) { Position = 2 };
		Check(Compressor.Decompress(name, source, destination, long.MaxValue), data);
		Assert.True(source.CanRead);

		void Check(long count, byte[] expected)
		{
			Assert.Equal(expected.Length, count);
			Assert.Equal(17, destination.Position);
			Assert.Equal(buffer.Length, destination.Length);
			Assert.True(destination.CanWrite);
			Assert.True(buffer.AsSpan(0, 17).IndexOfAnyExcept((byte)0xA5) < 0);
			Assert.Equal(expected, buffer[17..(17 + expected.Length)]);
			Assert.True(buffer.AsSpan(17 + expected.Length).IndexOfAnyExcept((byte)0xA5) < 0);
		}
	}

	[Theory]
	[InlineData("br")]
	[InlineData("GZip")]
	[InlineData("ZLib")]
	[InlineData("Deflate")]
	public void SequentialStreamsAndLimits(string name)
	{
		var data = new byte[8193];
		new Random(89).NextBytes(data);
		var uncompressed = Compressor.Compress(name, data, CompressionLevel.NoCompression);
		Assert.Equal(data, Compressor.Decompress(name, uncompressed));

		using var target = new SequentialStream();
		long length = Compressor.Compress(name, data, target);
		var encoded = target.ToArray();
		Assert.Equal(encoded.Length, length);
		Assert.True(target.CanWrite);
		Assert.Equal(data, Compressor.Decompress(name, encoded));

		using var copy = new SequentialStream();
		Assert.Equal(data.Length, Compressor.Decompress(name, encoded, copy));
		Assert.Equal(data, copy.ToArray());

		using var source = new SequentialStream(encoded);
		Assert.Equal(data.Length, Compressor.Decompress(name, source, copy, data.Length));
		Assert.Equal(data, copy.ToArray()[data.Length..]);
		Assert.True(source.CanRead);
		Assert.True(copy.CanWrite);

		foreach(int limit in new[] { 0, 1, 4095, 4096, 4097, data.Length - 1 })
		{
			using var input = new SequentialStream(encoded);
			using var output = new SequentialStream();
			Assert.Throws<InvalidDataException>(() => Compressor.Decompress(name, input, output, limit));
			var prefix = output.ToArray();
			Assert.InRange(prefix.Length, 0, limit);
			Assert.Equal(data[..prefix.Length], prefix);
			Assert.True(input.CanRead);
			Assert.True(output.CanWrite);
		}
	}

	[Fact]
	public void ZeroLimitAcceptsEmptyOutput()
	{
		var buffer = new byte[16];
		Assert.Equal(OperationStatus.Done, Compressor.Compress("br", [], buffer, out int written));
		using var source = new MemoryStream(buffer, 0, written);
		using var target = new MemoryStream();
		Assert.Equal(0, Compressor.Decompress("br", source, target, 0));
		Assert.Empty(target.ToArray());
	}
	#endregion

	#region 参数检查
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("none")]
	[InlineData("br:4096")]
	[InlineData("Unknown")]
	public void DefaultAlgorithmOnlyAppliesToOptionalNames(string name)
	{
		byte[] data = [1, 2, 3];
		using var target = new MemoryStream();
		Assert.False(Compressor.IsSupported(name));
		Assert.True(Assert.Throws<OperationException>(() => Compressor.Decompress(name, Stream.Null, target, 1)).IsUnsupported);

		if(string.IsNullOrEmpty(name))
		{
			var encoded = Compressor.Compress(name, data);
			Assert.Equal(data, Compressor.Decompress("br", encoded));
			Assert.Equal(data, Compressor.Decompress(name, encoded));
			Assert.Equal(encoded.Length, Compressor.Compress(name, data.AsSpan(), target));
			Assert.Equal(encoded, target.ToArray());
			Assert.Equal(data.Length, Compressor.Decompress(name, encoded, target));
			Assert.Equal(data, target.ToArray()[..data.Length]);
		}
		else
		{
			Assert.True(Assert.Throws<OperationException>(() => Compressor.Compress(name, data)).IsUnsupported);
			Assert.True(Assert.Throws<OperationException>(() => Compressor.Decompress(name, data)).IsUnsupported);
			Assert.True(Assert.Throws<OperationException>(() => Compressor.Compress(name, data.AsSpan(), target)).IsUnsupported);
		}
	}

	[Fact]
	public void EmptyInputAndStreamArguments()
	{
		var empty = Array.Empty<byte>();
		Assert.Null(Compressor.Compress("unknown", null));
		Assert.Null(Compressor.Decompress("unknown", null));
		Assert.Same(empty, Compressor.Compress("unknown", empty));
		Assert.Same(empty, Compressor.Decompress("unknown", empty));
		Assert.Equal(0, Compressor.Compress("unknown", null, Stream.Null));
		Assert.Equal(0, Compressor.Compress("unknown", empty.AsSpan(), Stream.Null));
		Assert.Equal(0, Compressor.Decompress("unknown", null, Stream.Null));
		Assert.Throws<ArgumentNullException>("destination", () => Compressor.Compress("br", empty, null));
		Assert.Throws<ArgumentNullException>("destination", () => Compressor.Compress("br", empty.AsSpan(), null));
		Assert.Throws<ArgumentNullException>("destination", () => Compressor.Decompress("br", empty, null));
		Assert.Throws<ArgumentNullException>("source", () => Compressor.Decompress("br", null, Stream.Null, 1));
		Assert.Throws<ArgumentNullException>("destination", () => Compressor.Decompress("br", Stream.Null, null, 1));
		Assert.Throws<ArgumentOutOfRangeException>("maximumLength", () => Compressor.Decompress("br", Stream.Null, Stream.Null, -1));
		Assert.Throws<ArgumentException>("destination", () => Compressor.Decompress("br", Stream.Null, Stream.Null, 1));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void PropagatesWriteAndRestoreFailures(bool failWrite)
	{
		byte[] data = [1, 2, 3];
		using var destination = new BrokenStream(failWrite);
		using var source = new MemoryStream(Compressor.Compress(data));

		Assert.Throws<IOException>(() => Compressor.Compress(data, destination));
		Assert.Throws<IOException>(() => Compressor.Decompress("br", source, destination, data.Length));
		Assert.True(source.CanRead);
		Assert.True(destination.CanWrite);
		Assert.Equal(failWrite ? 0 : 2, destination.Restores);
	}
	#endregion

	#region 嵌套子类
	private sealed class SequentialStream : MemoryStream
	{
		public SequentialStream() : base(32 * 1024) { }
		public SequentialStream(byte[] data) : base(data, false) { }
		public override bool CanSeek => false;
		public override long Length => throw new NotSupportedException();
		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
	}

	private sealed class BrokenStream(bool failWrite) : MemoryStream
	{
		public int Restores { get; private set; }
		public override long Position
		{
			get => base.Position;
			set
			{
				this.Restores++;
				throw new IOException();
			}
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			if(failWrite)
				throw new IOException();

			base.Write(buffer, offset, count);
		}
	}
	#endregion
}

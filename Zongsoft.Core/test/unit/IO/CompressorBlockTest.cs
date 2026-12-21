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
using System.Buffers;
using System.IO.Compression;
using System.Threading.Tasks;

using Zongsoft.Common;

namespace Zongsoft.IO.Compression.Tests;

public class CompressorBlockTest
{
	#region 整块边界
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(7)]
	[InlineData(8)]
	[InlineData(31)]
	[InlineData(32)]
	[InlineData(63)]
	[InlineData(64)]
	[InlineData(255)]
	[InlineData(256)]
	[InlineData(1023)]
	[InlineData(4096)]
	[InlineData(65535)]
	[InlineData(131072)]
	[InlineData(262144)]
	public void ExactAndShortDestinations(int size)
	{
		var source = new byte[size];
		CheckBoundaries(source);
		new Random(8700).NextBytes(source);
		CheckBoundaries(source);
	}

	private static void CheckBoundaries(byte[] source)
	{
		var buffer = new byte[BrotliEncoder.GetMaxCompressedLength(source.Length) + 16];
		Assert.Equal(OperationStatus.Done, Compressor.Compress(" BR ", source, buffer, out int length));
		Assert.True(length > 0);

		var storage = new byte[length + 2];
		storage.AsSpan().Fill(0xA5);
		var encoded = storage.AsSpan(1, length);
		Assert.Equal(OperationStatus.Done, Compressor.Compress(Compressor.Brotli, source, encoded, out int written, CompressionLevel.Optimal));
		Assert.Equal(length, written);
		Assert.Equal(0xA5, storage[0]);
		Assert.Equal(0xA5, storage[^1]);
		Assert.Equal(OperationStatus.DestinationTooSmall, Compressor.Compress("br", source, buffer.AsSpan(0, length - 1), out written));
		Assert.Equal(0, written);

		var copy = new byte[source.Length + 2];
		copy.AsSpan().Fill(0xA5);
		var destination = copy.AsSpan(1, source.Length);
		Assert.Equal(OperationStatus.Done, Compressor.Decompress(" Brotli ", encoded, destination, out written));
		Assert.Equal(source.Length, written);
		Assert.True(source.AsSpan().SequenceEqual(destination));
		Assert.Equal(0xA5, copy[0]);
		Assert.Equal(0xA5, copy[^1]);
		Assert.Equal(OperationStatus.NeedMoreData, Compressor.Decompress("br", encoded[..^1], destination, out written));
		Assert.Equal(0, written);

		if(!destination.IsEmpty)
		{
			Assert.Equal(OperationStatus.DestinationTooSmall, Compressor.Decompress("br", encoded, destination[..^1], out written));
			Assert.Equal(0, written);
		}
	}

	[Fact]
	public void RequiresExactlyOneCompleteUnit()
	{
		var raw = new byte[4097];
		var encoded = Compressor.Compress("br", raw);
		var destination = new byte[raw.Length + 1];

		Assert.Equal(OperationStatus.Done, Compressor.Decompress("br", encoded, destination, out int written));
		Assert.Equal(raw.Length, written);
		Assert.Equal(OperationStatus.NeedMoreData, Compressor.Decompress("br", [], [], out written));
		Assert.Equal(0, written);
		Assert.Equal(OperationStatus.DestinationTooSmall, Compressor.Decompress("br", encoded, [], out written));
		Assert.Equal(0, written);
		Assert.Equal(OperationStatus.InvalidData, Compressor.Decompress("br", [0xFF, 0xFF], destination, out written));
		Assert.Equal(0, written);
		Assert.Equal(OperationStatus.InvalidData, Compressor.Decompress("br", [.. encoded, 0], raw, out written));
		Assert.Equal(0, written);
		Assert.Equal(OperationStatus.InvalidData, Compressor.Decompress("br", [.. encoded, .. encoded], raw, out written));
		Assert.Equal(0, written);

		Assert.Equal(OperationStatus.Done, Compressor.Compress("br", [], destination, out int length));
		Assert.Equal(OperationStatus.InvalidData, Compressor.Decompress("br", destination.AsSpan(0, length + 1), [], out written));
		Assert.Equal(0, written);
	}

	[Fact]
	public void RejectsOverlappingSlicesAndInvalidLevels()
	{
		var buffer = new byte[16];
		Assert.Throws<ArgumentException>("destination", () => Compressor.Compress("br", buffer, buffer, out _));
		Assert.Throws<ArgumentException>("destination", () => Compressor.Decompress("br", buffer.AsSpan(2), buffer.AsSpan(1, 2), out _));
		Assert.Throws<ArgumentOutOfRangeException>("level", () => Compressor.Compress("br", [], [], out _, CompressionLevel.NoCompression));
		Assert.Throws<ArgumentOutOfRangeException>("level", () => Compressor.Compress("br", [], [], out _, (CompressionLevel)99));
		Assert.Equal(OperationStatus.Done, Compressor.Compress("br", buffer.AsSpan(0, 1), buffer.AsSpan(1), out _));
	}
	#endregion

	#region 算法支持
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("none")]
	[InlineData("br:4096")]
	[InlineData("b r")]
	[InlineData("Unknown")]
	[InlineData(" gzip ")]
	[InlineData("ZLIB")]
	[InlineData("Deflate")]
	public void UnsupportedBlockAlgorithm(string name)
	{
		Assert.False(Compressor.IsSupported(name, blocked: true));
		Assert.True(Assert.Throws<OperationException>(() => Compressor.Compress(name, [], [], out _)).IsUnsupported);
		Assert.True(Assert.Throws<OperationException>(() => Compressor.Decompress(name, [], [], out _)).IsUnsupported);
	}

	[Fact]
	public void IndependentEncodersInteroperateWithStreams()
	{
		CompressionLevel[] levels = [CompressionLevel.Fastest, CompressionLevel.Optimal, CompressionLevel.SmallestSize];
		Parallel.For(0, 24, index =>
		{
			var raw = new byte[4097 + index];
			raw.AsSpan().Fill((byte)index);
			var buffer = new byte[raw.Length - (raw.Length + 7) / 8];
			var level = levels[index % levels.Length];

			Assert.Equal(OperationStatus.Done, Compressor.Compress("br", raw, buffer, out int length, level));
			Assert.Equal(raw, Compressor.Decompress("br", buffer[..length]));
			var encoded = Compressor.Compress("br", raw, level);
			var copy = new byte[raw.Length];
			Assert.Equal(OperationStatus.Done, Compressor.Decompress("br", encoded, copy, out int written));
			Assert.Equal(raw.Length, written);
			Assert.Equal(raw, copy);
		});
	}
	#endregion
}

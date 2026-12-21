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

namespace Zongsoft.IO.Compression;

public static partial class Compressor
{
	#region 公共方法
	/// <summary>将整块数据压缩为一个完整的编码单元。空输入也会生成有效编码。</summary>
	/// <param name="compressor">支持整块操作的压缩算法名称。</param>
	/// <param name="data">要压缩的数据。</param>
	/// <param name="destination">与源数据不重叠的目标缓冲区。</param>
	/// <param name="written">成功时为有效输出字节数，否则为零，目标内容不可用。</param>
	/// <param name="level">压缩级别，支持 Fastest、Optimal 和 SmallestSize。</param>
	/// <returns>成功返回 <see cref="OperationStatus.Done"/>，空间不足返回 <see cref="OperationStatus.DestinationTooSmall"/>。</returns>
	public static OperationStatus Compress(string compressor, ReadOnlySpan<byte> data, Span<byte> destination, out int written, CompressionLevel level = CompressionLevel.Optimal)
	{
		written = 0;
		ValidateBlock(compressor, data, destination);

		var quality = level switch
		{
			CompressionLevel.Fastest => 1,
			CompressionLevel.Optimal => 4,
			CompressionLevel.SmallestSize => 11,
			_ => throw new ArgumentOutOfRangeException(nameof(level)),
		};

		if(destination.IsEmpty)
			return OperationStatus.DestinationTooSmall;

		using var encoder = new BrotliEncoder(quality, 18);
		var status = encoder.Compress(data, destination, out var consumed, out var count, isFinalBlock: true);

		//目标恰好写满时，编码器可能仍需一次空输入才能确认结束
		if(status == OperationStatus.DestinationTooSmall && consumed == data.Length && count == destination.Length)
		{
			Span<byte> probe = stackalloc byte[1];
			status = encoder.Compress([], probe, out _, out var extra, isFinalBlock: true);

			if(extra != 0)
				return OperationStatus.DestinationTooSmall;
		}

		if(status != OperationStatus.Done)
			return status;

		if(consumed != data.Length || count == 0)
			return OperationStatus.InvalidData;

		written = count;
		return OperationStatus.Done;
	}

	/// <summary>解压且仅接受一个完整的编码单元。</summary>
	/// <param name="compressor">支持整块操作的压缩算法名称。</param>
	/// <param name="data">待解压的完整编码，不能包含尾随数据或第二个编码单元。</param>
	/// <param name="destination">与源数据不重叠的目标缓冲区。</param>
	/// <param name="written">成功时为有效输出字节数，否则为零，目标内容不可用。</param>
	/// <returns>完整消费输入后返回 <see cref="OperationStatus.Done"/>。输入不完整、数据无效或空间不足时返回对应的状态。</returns>
	public static OperationStatus Decompress(string compressor, ReadOnlySpan<byte> data, Span<byte> destination, out int written)
	{
		written = 0;
		ValidateBlock(compressor, data, destination);

		if(data.IsEmpty)
			return OperationStatus.NeedMoreData;

		//目标为空时仍须区分合法的零字节输出和空间不足
		Span<byte> probe = stackalloc byte[1];
		using var decoder = new BrotliDecoder();
		var status = decoder.Decompress(data, destination.IsEmpty ? probe : destination, out var consumed, out var count);

		if(count > destination.Length)
			return OperationStatus.DestinationTooSmall;

		if(status != OperationStatus.Done)
			return status;

		if(consumed != data.Length)
			return OperationStatus.InvalidData;

		written = count;
		return OperationStatus.Done;
	}
	#endregion

	#region 私有方法
	private static void ValidateBlock(string compressor, ReadOnlySpan<byte> data, Span<byte> destination)
	{
		var algorithm = GetAlgorithm(compressor) ?? throw Unsupported(compressor);

		if(algorithm != Brotli)
			throw Common.OperationException.Unsupported(string.Format(Properties.Resources.Compressor_BlockUnsupported_Message, compressor));
		if(data.Overlaps(destination))
			throw new ArgumentException(Properties.Resources.Compressor_Overlap_Message, nameof(destination));
	}
	#endregion
}

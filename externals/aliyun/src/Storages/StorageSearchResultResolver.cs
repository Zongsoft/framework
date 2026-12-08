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
using System.Xml;
using System.Xml.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Zongsoft.Externals.Aliyun.Storages;

internal sealed class StorageSearchResultResolver(StorageServiceCenter center, HttpClient client, Func<string, string> getUrl)
{
	public Func<string, string> UrlThunk => getUrl;

	public async Task<StorageSearchResult> ResolveAsync(string bucket, string prefix, CancellationToken cancellation)
	{
		var page = await this.ReadPageAsync(bucket, prefix, null, cancellation);
		var result = new StorageSearchResult(bucket, prefix, GetContinuationToken(page), this);
		AppendEntries(result, page);
		return result;
	}

	public async Task<string> ReloadAsync(StorageSearchResult owner, string continuationToken, CancellationToken cancellation)
	{
		var page = await this.ReadPageAsync(owner.Name, owner.Pattern, continuationToken, cancellation);
		var nextToken = GetContinuationToken(page);
		if(nextToken == continuationToken)
			throw new InvalidDataException();

		AppendEntries(owner, page);
		return nextToken;
	}

	private async Task<XElement> ReadPageAsync(string bucket, string prefix, string continuationToken, CancellationToken cancellation)
	{
		var url = center.GetListingUri(bucket, prefix, continuationToken);
		using var response = await client.GetAsync(url, cancellation);
		response.EnsureSuccessStatusCode();

		using var stream = await response.Content.ReadAsStreamAsync(cancellation);
		var document = await XDocument.LoadAsync(stream, LoadOptions.PreserveWhitespace, cancellation);
		if(document.Root?.Name.LocalName != "ListBucketResult")
			throw new InvalidDataException();

		return document.Root;
	}

	private static string GetContinuationToken(XElement page)
	{
		var ns = page.Name.Namespace;
		if((bool?)page.Element(ns + "IsTruncated") != true)
			return null;

		var token = (string)page.Element(ns + "NextContinuationToken");
		return string.IsNullOrEmpty(token) ? throw new InvalidDataException() : token;
	}

	private static void AppendEntries(StorageSearchResult result, XElement page)
	{
		var ns = page.Name.Namespace;
		foreach(var entry in page.Elements())
		{
			switch(entry.Name.LocalName)
			{
				case "Contents":
					result.Append((string)entry.Element(ns + "Key"),
						(long)entry.Element(ns + "Size"),
						XmlConvert.ToDateTimeOffset((string)entry.Element(ns + "LastModified")));
					break;
				case "CommonPrefixes":
					var prefix = (string)entry.Element(ns + "Prefix");
					if(!string.IsNullOrEmpty(prefix))
						result.Append(prefix, 0, DateTimeOffset.MinValue);
					break;
			}
		}
	}
}

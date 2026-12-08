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
using System.Linq;
using System.Text;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace Zongsoft.Externals.Aliyun.Storages;

internal sealed class StorageAuthenticator(StorageServiceCenter center, ICertificate certificate) : DelegatingHandler
{
	private const string ALGORITHM = "OSS4-HMAC-SHA256";
	private const string TERMINATOR = "aliyun_v4_request";
	private const string PAYLOAD = "UNSIGNED-PAYLOAD";
	private const string PAYLOAD_HEADER = "x-oss-content-sha256";
	private const string DATE_HEADER = "x-oss-date";

	protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
	{
		var uri = request.RequestUri;
		var suffix = "." + center.Path;
		if(uri.Scheme != Uri.UriSchemeHttps || !uri.Host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
			throw new InvalidOperationException();

		var bucket = uri.Host[..^suffix.Length];
		var time = (request.Headers.Date ?? DateTimeOffset.UtcNow).ToUniversalTime();
		var timestamp = time.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
		var date = timestamp[..8];
		var region = center.Alias;
		var scope = $"{date}/{region}/oss/{TERMINATOR}";

		request.Headers.Date = time;
		request.Headers.Remove(DATE_HEADER);
		request.Headers.Remove(PAYLOAD_HEADER);
		request.Headers.Add(DATE_HEADER, timestamp);
		request.Headers.Add(PAYLOAD_HEADER, PAYLOAD);

		var path = StorageServiceCenter.EncodePath("/" + bucket + Uri.UnescapeDataString(uri.AbsolutePath));
		var query = CanonicalizeQuery(uri.Query);
		var headers = CanonicalizeHeaders(request);
		// The empty line after the canonical headers is followed by an empty AdditionalHeaders line.
		var canonical = $"{request.Method.Method}\n{path}\n{query}\n{headers}\n\n{PAYLOAD}";
		var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
		var data = $"{ALGORITHM}\n{timestamp}\n{scope}\n{hash}";

		var key = Hmac(Encoding.UTF8.GetBytes("aliyun_v4" + certificate.Secret), date);
		key = Hmac(key, region);
		key = Hmac(key, "oss");
		key = Hmac(key, TERMINATOR);
		var signature = Convert.ToHexStringLower(Hmac(key, data));

		request.Headers.Authorization = new AuthenticationHeaderValue(ALGORITHM, $"Credential={certificate.Code}/{scope},Signature={signature}");
		return base.SendAsync(request, cancellation);
	}

	private static byte[] Hmac(byte[] key, string data) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(data));

	private static string CanonicalizeQuery(string query)
	{
		var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal);
		foreach(var parameter in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
		{
			var separator = parameter.IndexOf('=');
			if(separator < 0)
				parameters.Add(Encode(parameter), string.Empty);
			else
				parameters.Add(Encode(parameter[..separator]), Encode(parameter[(separator + 1)..]));
		}

		return string.Join('&', parameters.Select(parameter => parameter.Value.Length == 0 ? parameter.Key : parameter.Key + "=" + parameter.Value));

		static string Encode(string value) => Uri.EscapeDataString(Uri.UnescapeDataString(value));
	}

	private static string CanonicalizeHeaders(HttpRequestMessage request)
	{
		var headers = new SortedDictionary<string, string>(StringComparer.Ordinal);
		Collect(request.Headers);
		if(request.Content != null)
			Collect(request.Content.Headers);

		var result = new StringBuilder();
		foreach(var header in headers)
			result.Append(header.Key).Append(':').Append(header.Value).Append('\n');

		return result.ToString();

		void Collect(HttpHeaders source)
		{
			foreach(var header in source)
			{
				var name = header.Key.ToLowerInvariant();
				if(name is "content-type" or "content-md5" || name.StartsWith(StorageHeaders.OSS_PREFIX, StringComparison.Ordinal))
				{
					var value = string.Join(',', header.Value.Select(value => value.Trim()));
					headers[name] = headers.TryGetValue(name, out var prior) ? prior + "," + value : value;
				}
			}
		}
	}
}

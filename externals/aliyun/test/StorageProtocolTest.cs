using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Xml.Linq;

using Zongsoft.Externals.Aliyun.Storages;

namespace Zongsoft.Externals.Aliyun.Tests;

public class StorageProtocolTest
{
	private static readonly DateTimeOffset _timestamp = new(2025, 4, 11, 14, 41, 24, TimeSpan.FromHours(8));

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ListObjectsSignsForWuhan(bool intranet)
	{
		var center = StorageServiceCenter.GetInstance(ServiceCenterName.Wuhan, intranet);
		using var http = CreateHttpClient(center, new Transport((request, _) =>
		{
			Assert.Equal("examplebucket." + center.Path, request.RequestUri.Host);
			Assert.Equal("/?list-type=2&prefix=images%2F&delimiter=%2F&max-keys=100", request.RequestUri.PathAndQuery);
			Assert.Equal("20250411T064124Z", Assert.Single(request.Headers.GetValues("x-oss-date")));
			Assert.Equal("UNSIGNED-PAYLOAD", Assert.Single(request.Headers.GetValues("x-oss-content-sha256")));
			Assert.Equal("OSS4-HMAC-SHA256 Credential=test-id/20250411/cn-wuhan-lr/oss/aliyun_v4_request,Signature=3b55a0b50b2fdbbfe0c1c2eb1af1f8b057fc00188edf83efacbc35ef8a91dc1b", request.Headers.Authorization.ToString());
			return Task.FromResult(Response("<ListBucketResult><IsTruncated>false</IsTruncated></ListBucketResult>"));
		}));

		await using var result = await CreateStorageClient(center, http).SearchAsync("/examplebucket/images/", null, TestContext.Current.CancellationToken);
		Assert.False(await result.MoveNextAsync());
	}

	[Fact]
	public async Task PutSignsEscapedObjectAndContentHeaders()
	{
		var center = StorageServiceCenter.External.Wuhan;
		using var http = CreateHttpClient(center, new Transport((request, _) =>
		{
			Assert.Equal("/%E6%B5%8B%E8%AF%95//a%3Fb%23c%25%26%3D?uploadId=a%2Bb%2F%3D&partNumber=3", request.RequestUri.PathAndQuery);
			Assert.Equal("OSS4-HMAC-SHA256 Credential=test-id/20250411/cn-wuhan-lr/oss/aliyun_v4_request,Signature=a7b40a879ba64d7705a62b250af2282054c7b0e500f68df3d0332ce2a914bb07", request.Headers.Authorization.ToString());
			return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
		}));

		var url = center.GetRequestUrl("/examplebucket/测试//a?b#c%&=", true);
		using var request = new HttpRequestMessage(HttpMethod.Put, url + "?uploadId=a%2Bb%2F%3D&partNumber=3");
		request.Headers.Add("x-oss-meta-note", "test%20value");
		request.Content = new ByteArrayContent([1, 2, 3]);
		request.Content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
		request.Content.Headers.ContentMD5 = Convert.FromBase64String("ICy5YqxZB1uWSwcVLSNLcA==");

		using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
		Assert.True(response.IsSuccessStatusCode);
	}

	[Fact]
	public async Task ListingFollowsContinuationTokensAcrossEmptyPages()
	{
		var center = StorageServiceCenter.External.Wuhan;
		var page = 0;
		using var http = CreateHttpClient(center, new Transport((request, _) =>
		{
			var xml = ++page switch
			{
				1 => "<IsTruncated>true</IsTruncated><NextContinuationToken>a+/=</NextContinuationToken>",
				2 => "<IsTruncated>true</IsTruncated><NextContinuationToken>b+/=</NextContinuationToken>",
				3 => "<IsTruncated>false</IsTruncated><CommonPrefixes><Prefix>images/folder/</Prefix></CommonPrefixes>" +
					"<Contents><Key>images/file.txt</Key><Size>3</Size><LastModified>2025-04-11T06:41:24Z</LastModified></Contents>",
				_ => throw new InvalidOperationException(),
			};

			var token = page switch { 2 => "&continuation-token=a%2B%2F%3D", 3 => "&continuation-token=b%2B%2F%3D", _ => "" };
			Assert.Equal("?list-type=2&prefix=images%2F&delimiter=%2F&max-keys=100" + token, request.RequestUri.Query);
			return Task.FromResult(Response("<ListBucketResult xmlns=\"urn:oss\">" + xml + "</ListBucketResult>"));
		}));

		var cancellation = TestContext.Current.CancellationToken;
		await using var result = await CreateStorageClient(center, http).SearchAsync("/examplebucket/images/", null, cancellation);
		var items = new List<Zongsoft.IO.PathInfo>();

		await foreach(var item in result.WithCancellation(cancellation))
			items.Add(item);

		Assert.Collection(items, item => Assert.True(item.IsDirectory), item => Assert.True(item.IsFile));
		Assert.Equal(3, page);
	}

	[Fact]
	public async Task MultipartPreservesTheUploadIdAndEntityTag()
	{
		var center = StorageServiceCenter.External.Wuhan;
		var step = 0;
		using var http = CreateHttpClient(center, new Transport(async (request, cancellation) =>
		{
			Assert.Equal("/object%23%3F.txt", request.RequestUri.AbsolutePath);
			switch(++step)
			{
				case 1:
					Assert.Equal(HttpMethod.Post, request.Method);
					Assert.Equal("?uploads", request.RequestUri.Query);
					return Response("<InitiateMultipartUploadResult><UploadId>a+&amp;/=</UploadId></InitiateMultipartUploadResult>");
				case 2:
					Assert.Equal(HttpMethod.Put, request.Method);
					Assert.Equal("?partNumber=1&uploadId=a%2B%26%2F%3D", request.RequestUri.Query);
					Assert.Equal(2, (await request.Content.ReadAsByteArrayAsync(cancellation)).Length);
					var response = new HttpResponseMessage(HttpStatusCode.OK);
					response.Headers.ETag = new EntityTagHeaderValue("\"part-etag\"");
					return response;
				case 3:
					Assert.Equal(HttpMethod.Post, request.Method);
					Assert.Equal("?uploadId=a%2B%26%2F%3D", request.RequestUri.Query);
					var xml = XDocument.Parse(await request.Content.ReadAsStringAsync(cancellation));
					Assert.Equal("\"part-etag\"", (string)xml.Root.Element("Part").Element("ETag"));
					return Response("<CompleteMultipartUploadResult/>");
				default:
					throw new InvalidOperationException();
			}
		}));

		var client = CreateStorageClient(center, http);
		var factory = typeof(StorageClient).GetMethod("GetUploader", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(string), typeof(int)]);
		var uploader = factory.Invoke(client, ["/examplebucket/object#?.txt", 0]);
		var cancellation = TestContext.Current.CancellationToken;

		await using((IAsyncDisposable)uploader)
		{
			var type = uploader.GetType();
			await (ValueTask)type.GetMethod("WriteAsync", [typeof(byte[]), typeof(int), typeof(int), typeof(CancellationToken)])
				.Invoke(uploader, [new byte[] { 1 }, 0, 1, cancellation]);
			await (ValueTask<long>)type.GetMethod("FlushAsync", [typeof(CancellationToken)]).Invoke(uploader, [cancellation]);
			Assert.Equal(1, step);
			await (ValueTask)type.GetMethod("WriteAsync", [typeof(byte[]), typeof(int), typeof(int), typeof(CancellationToken)])
				.Invoke(uploader, [new byte[] { 2 }, 0, 1, cancellation]);
		}

		Assert.Equal(3, step);
	}

	private static HttpClient CreateHttpClient(StorageServiceCenter center, HttpMessageHandler transport)
	{
		var type = typeof(StorageClient).Assembly.GetType("Zongsoft.Externals.Aliyun.Storages.StorageAuthenticator", true);
		var handler = (DelegatingHandler)Activator.CreateInstance(type, center, new TestCertificate());
		handler.InnerHandler = transport;
		var http = new HttpClient(handler);
		http.DefaultRequestHeaders.Date = _timestamp;
		return http;
	}

	private static StorageClient CreateStorageClient(StorageServiceCenter center, HttpClient http)
	{
		var constructor = typeof(StorageClient).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, [typeof(StorageServiceCenter), typeof(ICertificate)]);
		var client = (StorageClient)constructor.Invoke([center, new TestCertificate()]);
		var transport = typeof(StorageClient).GetField("_http", BindingFlags.Instance | BindingFlags.NonPublic);
		((HttpClient)transport.GetValue(client)).Dispose();
		transport.SetValue(client, http);
		return client;
	}

	private static HttpResponseMessage Response(string xml) => new(HttpStatusCode.OK) { Content = new StringContent(xml) };

	private sealed class Transport(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation) => send(request, cancellation);
	}

	private sealed class TestCertificate : ICertificate
	{
		public string Name { get; set; } = "test";
		public string Code { get; set; } = "test-id";
		public string Secret { get; set; } = "test-secret";
	}
}

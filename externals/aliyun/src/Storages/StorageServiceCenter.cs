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

namespace Zongsoft.Externals.Aliyun.Storages;

/// <summary>表示存储服务中心的类。</summary>
public class StorageServiceCenter : ServiceCenterBase
{
	#region 构造函数
	private StorageServiceCenter(ServiceCenterName name, bool isInternal) : base(name, isInternal)
	{
		this.Path = name switch
		{
			ServiceCenterName.HangzhouFinance => isInternal ? "oss-cn-hzjbp-a-internal.aliyuncs.com" : "oss-cn-hzfinance.aliyuncs.com",
			ServiceCenterName.ShanghaiFinance => isInternal ? "oss-cn-shanghai-finance-1-internal.aliyuncs.com" : "oss-cn-shanghai-finance-1-pub.aliyuncs.com",
			ServiceCenterName.ShenzhenFinance => isInternal ? "oss-cn-shenzhen-finance-1-internal.aliyuncs.com" : "oss-cn-szfinance.aliyuncs.com",
			ServiceCenterName.BeijingFinance => isInternal ? "oss-cn-beijing-finance-1-internal.aliyuncs.com" : "oss-cn-beijing-finance-1-pub.aliyuncs.com",
			_ => "oss-" + this.Alias + (isInternal ? "-internal" : string.Empty) + ".aliyuncs.com",
		};
	}
	#endregion

	#region 公共方法
	public string GetRequestUrl(string path, bool secured = false) => this.GetRequestUrl(path, secured, out _);
	public string GetRequestUrl(string path, bool secured, out string resourcePath)
	{
		ResolvePath(path, out var bucketName, out resourcePath);

		var scheme = secured ? "https" : "http";
		return $"{scheme}://{bucketName}.{this.Path}/{EncodePath(resourcePath)}";
	}
	#endregion

	#region 内部方法
	internal Uri GetRequestUri(string path, string query = null)
	{
		var url = this.GetRequestUrl(path, true);
		if(!string.IsNullOrEmpty(query))
			url += "?" + query;

		// An OSS key can contain dot segments and repeated slashes.
		return new Uri(url, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
	}

	internal Uri GetListingUri(string bucket, string prefix, string continuationToken = null)
	{
		var query = "list-type=2&prefix=" + Uri.EscapeDataString(prefix ?? string.Empty) + "&delimiter=%2F&max-keys=100";
		if(!string.IsNullOrEmpty(continuationToken))
			query += "&continuation-token=" + Uri.EscapeDataString(continuationToken);

		return this.GetRequestUri(bucket, query);
	}

	internal static string EncodePath(string path) => Uri.EscapeDataString(path).Replace("%2F", "/", StringComparison.Ordinal);

	internal static string GetCopySource(string path)
	{
		ResolvePath(path, out var bucket, out var key);
		return $"/{bucket}/{Uri.EscapeDataString(key)}";
	}
	#endregion

	#region 静态方法
	public static StorageServiceCenter GetInstance(ServiceCenterName name, bool isInternal = true) => name switch
	{
		ServiceCenterName.Beijing => isInternal ? Internal.Beijing : External.Beijing,
		ServiceCenterName.Qingdao => isInternal ? Internal.Qingdao : External.Qingdao,
		ServiceCenterName.Hangzhou => isInternal ? Internal.Hangzhou : External.Hangzhou,
		ServiceCenterName.Shenzhen => isInternal ? Internal.Shenzhen : External.Shenzhen,
		ServiceCenterName.Wuhan => isInternal ? Internal.Wuhan : External.Wuhan,
		ServiceCenterName.Hongkong => isInternal ? Internal.Hongkong : External.Hongkong,
		ServiceCenterName.Zhangjiakou => isInternal ? Internal.Zhangjiakou : External.Zhangjiakou,
		ServiceCenterName.Hohhot => isInternal ? Internal.Hohhot : External.Hohhot,
		ServiceCenterName.Ulanqab => isInternal ? Internal.Ulanqab : External.Ulanqab,
		ServiceCenterName.Shanghai => isInternal ? Internal.Shanghai : External.Shanghai,
		ServiceCenterName.Heyuan => isInternal ? Internal.Heyuan : External.Heyuan,
		ServiceCenterName.Guangzhou => isInternal ? Internal.Guangzhou : External.Guangzhou,
		ServiceCenterName.Chengdu => isInternal ? Internal.Chengdu : External.Chengdu,
		ServiceCenterName.Zhongwei => isInternal ? Internal.Zhongwei : External.Zhongwei,
		ServiceCenterName.Singapore => isInternal ? Internal.Singapore : External.Singapore,
		ServiceCenterName.KualaLumpur => isInternal ? Internal.KualaLumpur : External.KualaLumpur,
		ServiceCenterName.Jakarta => isInternal ? Internal.Jakarta : External.Jakarta,
		ServiceCenterName.Manila => isInternal ? Internal.Manila : External.Manila,
		ServiceCenterName.Bangkok => isInternal ? Internal.Bangkok : External.Bangkok,
		ServiceCenterName.Johor => isInternal ? Internal.Johor : External.Johor,
		ServiceCenterName.Tokyo => isInternal ? Internal.Tokyo : External.Tokyo,
		ServiceCenterName.Seoul => isInternal ? Internal.Seoul : External.Seoul,
		ServiceCenterName.SiliconValley => isInternal ? Internal.SiliconValley : External.SiliconValley,
		ServiceCenterName.Virginia => isInternal ? Internal.Virginia : External.Virginia,
		ServiceCenterName.Frankfurt => isInternal ? Internal.Frankfurt : External.Frankfurt,
		ServiceCenterName.London => isInternal ? Internal.London : External.London,
		ServiceCenterName.Paris => isInternal ? Internal.Paris : External.Paris,
		ServiceCenterName.Dubai => isInternal ? Internal.Dubai : External.Dubai,
		ServiceCenterName.Mexico => isInternal ? Internal.Mexico : External.Mexico,
		ServiceCenterName.SaoPaulo => isInternal ? Internal.SaoPaulo : External.SaoPaulo,
		ServiceCenterName.HangzhouFinance => isInternal ? Internal.HangzhouFinance : External.HangzhouFinance,
		ServiceCenterName.ShanghaiFinance => isInternal ? Internal.ShanghaiFinance : External.ShanghaiFinance,
		ServiceCenterName.ShenzhenFinance => isInternal ? Internal.ShenzhenFinance : External.ShenzhenFinance,
		ServiceCenterName.BeijingFinance => isInternal ? Internal.BeijingFinance : External.BeijingFinance,
		ServiceCenterName.BeijingGovernment => isInternal ? Internal.BeijingGovernment : External.BeijingGovernment,
		_ => throw new NotSupportedException(),
	};
	#endregion

	#region 内部静态方法
	internal static void ResolvePath(string path, out string bucketName, out string resourcePath)
	{
		if(string.IsNullOrWhiteSpace(path))
			throw new ArgumentNullException(nameof(path));

		path = path.TrimStart('/');
		var separator = path.IndexOf('/');
		bucketName = (separator < 0 ? path : path[..separator]).Trim().ToLowerInvariant();
		resourcePath = separator < 0 ? string.Empty : path[(separator + 1)..];

		if(bucketName.Length is < 3 or > 63 || bucketName[0] == '-' || bucketName[^1] == '-')
			throw new ArgumentException(null, nameof(path));

		foreach(var character in bucketName)
		{
			if(character is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-'))
				throw new ArgumentException(null, nameof(path));
		}
	}
	#endregion

	#region 嵌套子类
	public static class External
	{
		/// <summary>北京存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Beijing = new(ServiceCenterName.Beijing, false);

		/// <summary>青岛存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Qingdao = new(ServiceCenterName.Qingdao, false);

		/// <summary>杭州存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Hangzhou = new(ServiceCenterName.Hangzhou, false);

		/// <summary>深圳存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Shenzhen = new(ServiceCenterName.Shenzhen, false);

		/// <summary>香港存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Hongkong = new(ServiceCenterName.Hongkong, false);

		/// <summary>武汉本地地域的外部访问地址</summary>
		public static readonly StorageServiceCenter Wuhan = new(ServiceCenterName.Wuhan, false);

		/// <summary>张家口存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Zhangjiakou = new(ServiceCenterName.Zhangjiakou, false);

		/// <summary>呼和浩特存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Hohhot = new(ServiceCenterName.Hohhot, false);

		/// <summary>乌兰察布存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Ulanqab = new(ServiceCenterName.Ulanqab, false);

		/// <summary>上海存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Shanghai = new(ServiceCenterName.Shanghai, false);

		/// <summary>河源存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Heyuan = new(ServiceCenterName.Heyuan, false);

		/// <summary>广州存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Guangzhou = new(ServiceCenterName.Guangzhou, false);

		/// <summary>成都存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Chengdu = new(ServiceCenterName.Chengdu, false);

		/// <summary>中卫存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Zhongwei = new(ServiceCenterName.Zhongwei, false);

		/// <summary>新加坡存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Singapore = new(ServiceCenterName.Singapore, false);

		/// <summary>吉隆坡存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter KualaLumpur = new(ServiceCenterName.KualaLumpur, false);

		/// <summary>雅加达存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Jakarta = new(ServiceCenterName.Jakarta, false);

		/// <summary>马尼拉存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Manila = new(ServiceCenterName.Manila, false);

		/// <summary>曼谷存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Bangkok = new(ServiceCenterName.Bangkok, false);

		/// <summary>柔佛州存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Johor = new(ServiceCenterName.Johor, false);

		/// <summary>东京存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Tokyo = new(ServiceCenterName.Tokyo, false);

		/// <summary>首尔存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Seoul = new(ServiceCenterName.Seoul, false);

		/// <summary>硅谷存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter SiliconValley = new(ServiceCenterName.SiliconValley, false);

		/// <summary>弗吉尼亚存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Virginia = new(ServiceCenterName.Virginia, false);

		/// <summary>法兰克福存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Frankfurt = new(ServiceCenterName.Frankfurt, false);

		/// <summary>伦敦存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter London = new(ServiceCenterName.London, false);

		/// <summary>巴黎存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Paris = new(ServiceCenterName.Paris, false);

		/// <summary>迪拜存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Dubai = new(ServiceCenterName.Dubai, false);

		/// <summary>墨西哥存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter Mexico = new(ServiceCenterName.Mexico, false);

		/// <summary>圣保罗存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter SaoPaulo = new(ServiceCenterName.SaoPaulo, false);

		/// <summary>杭州金融云存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter HangzhouFinance = new(ServiceCenterName.HangzhouFinance, false);

		/// <summary>上海金融云存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter ShanghaiFinance = new(ServiceCenterName.ShanghaiFinance, false);

		/// <summary>深圳金融云存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter ShenzhenFinance = new(ServiceCenterName.ShenzhenFinance, false);

		/// <summary>北京金融云存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter BeijingFinance = new(ServiceCenterName.BeijingFinance, false);

		/// <summary>北京政务云存储服务中心的外部访问地址</summary>
		public static readonly StorageServiceCenter BeijingGovernment = new(ServiceCenterName.BeijingGovernment, false);
	}

	public static class Internal
	{
		/// <summary>北京存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Beijing = new(ServiceCenterName.Beijing, true);

		/// <summary>青岛存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Qingdao = new(ServiceCenterName.Qingdao, true);

		/// <summary>杭州存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Hangzhou = new(ServiceCenterName.Hangzhou, true);

		/// <summary>深圳存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Shenzhen = new(ServiceCenterName.Shenzhen, true);

		/// <summary>香港存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Hongkong = new(ServiceCenterName.Hongkong, true);

		/// <summary>武汉本地地域的内部访问地址</summary>
		public static readonly StorageServiceCenter Wuhan = new(ServiceCenterName.Wuhan, true);

		/// <summary>张家口存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Zhangjiakou = new(ServiceCenterName.Zhangjiakou, true);

		/// <summary>呼和浩特存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Hohhot = new(ServiceCenterName.Hohhot, true);

		/// <summary>乌兰察布存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Ulanqab = new(ServiceCenterName.Ulanqab, true);

		/// <summary>上海存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Shanghai = new(ServiceCenterName.Shanghai, true);

		/// <summary>河源存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Heyuan = new(ServiceCenterName.Heyuan, true);

		/// <summary>广州存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Guangzhou = new(ServiceCenterName.Guangzhou, true);

		/// <summary>成都存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Chengdu = new(ServiceCenterName.Chengdu, true);

		/// <summary>中卫存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Zhongwei = new(ServiceCenterName.Zhongwei, true);

		/// <summary>新加坡存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Singapore = new(ServiceCenterName.Singapore, true);

		/// <summary>吉隆坡存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter KualaLumpur = new(ServiceCenterName.KualaLumpur, true);

		/// <summary>雅加达存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Jakarta = new(ServiceCenterName.Jakarta, true);

		/// <summary>马尼拉存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Manila = new(ServiceCenterName.Manila, true);

		/// <summary>曼谷存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Bangkok = new(ServiceCenterName.Bangkok, true);

		/// <summary>柔佛州存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Johor = new(ServiceCenterName.Johor, true);

		/// <summary>东京存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Tokyo = new(ServiceCenterName.Tokyo, true);

		/// <summary>首尔存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Seoul = new(ServiceCenterName.Seoul, true);

		/// <summary>硅谷存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter SiliconValley = new(ServiceCenterName.SiliconValley, true);

		/// <summary>弗吉尼亚存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Virginia = new(ServiceCenterName.Virginia, true);

		/// <summary>法兰克福存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Frankfurt = new(ServiceCenterName.Frankfurt, true);

		/// <summary>伦敦存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter London = new(ServiceCenterName.London, true);

		/// <summary>巴黎存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Paris = new(ServiceCenterName.Paris, true);

		/// <summary>迪拜存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Dubai = new(ServiceCenterName.Dubai, true);

		/// <summary>墨西哥存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter Mexico = new(ServiceCenterName.Mexico, true);

		/// <summary>圣保罗存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter SaoPaulo = new(ServiceCenterName.SaoPaulo, true);

		/// <summary>杭州金融云存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter HangzhouFinance = new(ServiceCenterName.HangzhouFinance, true);

		/// <summary>上海金融云存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter ShanghaiFinance = new(ServiceCenterName.ShanghaiFinance, true);

		/// <summary>深圳金融云存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter ShenzhenFinance = new(ServiceCenterName.ShenzhenFinance, true);

		/// <summary>北京金融云存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter BeijingFinance = new(ServiceCenterName.BeijingFinance, true);

		/// <summary>北京政务云存储服务中心的内部访问地址</summary>
		public static readonly StorageServiceCenter BeijingGovernment = new(ServiceCenterName.BeijingGovernment, true);
	}
	#endregion
}
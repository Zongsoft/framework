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
using System.ComponentModel;

namespace Zongsoft.Externals.Aliyun.Messaging;

/// <summary>表示消息队列服务中心的类。</summary>
public class ServiceCenter : ServiceCenterBase
{
	#region 构造函数
	private ServiceCenter(ServiceCenterName name, bool isIntranet) : base(name, isIntranet)
	{
		var region = name switch
		{
			ServiceCenterName.ShanghaiFinance => "cn-shanghai-finance",
			ServiceCenterName.ShenzhenFinance => "cn-shenzhen-finance",
			_ => this.Alias,
		};
		this.Path = (name == ServiceCenterName.Mexico && !isIntranet ? string.Empty : "mns.") + region + (isIntranet ? "-internal" : string.Empty) + ".aliyuncs.com";
	}
	#endregion

	#region 静态方法
	public static ServiceCenter GetInstance(ServiceCenterName name, bool isIntranet = false)
	{
		switch(name)
		{
			case ServiceCenterName.Beijing:
				return isIntranet ? Intranet.Beijing : Internet.Beijing;
			case ServiceCenterName.Qingdao:
				return isIntranet ? Intranet.Qingdao : Internet.Qingdao;
			case ServiceCenterName.Hangzhou:
				return isIntranet ? Intranet.Hangzhou : Internet.Hangzhou;
			case ServiceCenterName.Shenzhen:
				return isIntranet ? Intranet.Shenzhen : Internet.Shenzhen;
			case ServiceCenterName.Zhangjiakou:
				return isIntranet ? Intranet.Zhangjiakou : Internet.Zhangjiakou;
			case ServiceCenterName.Hohhot:
				return isIntranet ? Intranet.Hohhot : Internet.Hohhot;
			case ServiceCenterName.Ulanqab:
				return isIntranet ? Intranet.Ulanqab : Internet.Ulanqab;
			case ServiceCenterName.Shanghai:
				return isIntranet ? Intranet.Shanghai : Internet.Shanghai;
			case ServiceCenterName.Heyuan:
				return isIntranet ? Intranet.Heyuan : Internet.Heyuan;
			case ServiceCenterName.Guangzhou:
				return isIntranet ? Intranet.Guangzhou : Internet.Guangzhou;
			case ServiceCenterName.Chengdu:
				return isIntranet ? Intranet.Chengdu : Internet.Chengdu;
			case ServiceCenterName.Singapore:
				return isIntranet ? Intranet.Singapore : Internet.Singapore;
			case ServiceCenterName.KualaLumpur:
				return isIntranet ? Intranet.KualaLumpur : Internet.KualaLumpur;
			case ServiceCenterName.Jakarta:
				return isIntranet ? Intranet.Jakarta : Internet.Jakarta;
			case ServiceCenterName.Bangkok:
				return isIntranet ? Intranet.Bangkok : Internet.Bangkok;
			case ServiceCenterName.Tokyo:
				return isIntranet ? Intranet.Tokyo : Internet.Tokyo;
			case ServiceCenterName.Seoul:
				return isIntranet ? Intranet.Seoul : Internet.Seoul;
			case ServiceCenterName.SiliconValley:
				return isIntranet ? Intranet.SiliconValley : Internet.SiliconValley;
			case ServiceCenterName.Virginia:
				return isIntranet ? Intranet.Virginia : Internet.Virginia;
			case ServiceCenterName.Frankfurt:
				return isIntranet ? Intranet.Frankfurt : Internet.Frankfurt;
			case ServiceCenterName.London:
				return isIntranet ? Intranet.London : Internet.London;
			case ServiceCenterName.Dubai:
				return isIntranet ? Intranet.Dubai : Internet.Dubai;
			case ServiceCenterName.Riyadh:
				return isIntranet ? Intranet.Riyadh : Internet.Riyadh;
			case ServiceCenterName.Mexico:
				return isIntranet ? Intranet.Mexico : Internet.Mexico;
			case ServiceCenterName.BeijingGovernment:
				return isIntranet ? Intranet.BeijingGovernment : Internet.BeijingGovernment;
			case ServiceCenterName.HangzhouFinance:
			case ServiceCenterName.ShanghaiFinance:
			case ServiceCenterName.ShenzhenFinance:
				if(!isIntranet)
					throw new NotSupportedException();
				return name switch
				{
					ServiceCenterName.HangzhouFinance => Intranet.HangzhouFinance,
					ServiceCenterName.ShanghaiFinance => Intranet.ShanghaiFinance,
					_ => Intranet.ShenzhenFinance,
				};
			case ServiceCenterName.Hongkong:
				return isIntranet ? Intranet.Hongkong : Internet.Hongkong;
		}

		throw new NotSupportedException();
	}
	#endregion

	#region 嵌套子类
	public static class Internet
	{
		/// <summary>利雅得消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Riyadh = new(ServiceCenterName.Riyadh, false);

		/// <summary>北京消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Beijing = new ServiceCenter(ServiceCenterName.Beijing, false);

		/// <summary>青岛消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Qingdao = new ServiceCenter(ServiceCenterName.Qingdao, false);

		/// <summary>杭州消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Hangzhou = new ServiceCenter(ServiceCenterName.Hangzhou, false);

		/// <summary>深圳消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Shenzhen = new ServiceCenter(ServiceCenterName.Shenzhen, false);

		/// <summary>香港消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Hongkong = new ServiceCenter(ServiceCenterName.Hongkong, false);

		/// <summary>张家口消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Zhangjiakou = new(ServiceCenterName.Zhangjiakou, false);

		/// <summary>呼和浩特消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Hohhot = new(ServiceCenterName.Hohhot, false);

		/// <summary>乌兰察布消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Ulanqab = new(ServiceCenterName.Ulanqab, false);

		/// <summary>上海消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Shanghai = new(ServiceCenterName.Shanghai, false);

		/// <summary>河源消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Heyuan = new(ServiceCenterName.Heyuan, false);

		/// <summary>广州消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Guangzhou = new(ServiceCenterName.Guangzhou, false);

		/// <summary>成都消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Chengdu = new(ServiceCenterName.Chengdu, false);

		/// <summary>新加坡消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Singapore = new(ServiceCenterName.Singapore, false);

		/// <summary>吉隆坡消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter KualaLumpur = new(ServiceCenterName.KualaLumpur, false);

		/// <summary>雅加达消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Jakarta = new(ServiceCenterName.Jakarta, false);

		/// <summary>曼谷消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Bangkok = new(ServiceCenterName.Bangkok, false);

		/// <summary>东京消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Tokyo = new(ServiceCenterName.Tokyo, false);

		/// <summary>首尔消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Seoul = new(ServiceCenterName.Seoul, false);

		/// <summary>硅谷消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter SiliconValley = new(ServiceCenterName.SiliconValley, false);

		/// <summary>弗吉尼亚消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Virginia = new(ServiceCenterName.Virginia, false);

		/// <summary>法兰克福消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Frankfurt = new(ServiceCenterName.Frankfurt, false);

		/// <summary>伦敦消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter London = new(ServiceCenterName.London, false);

		/// <summary>迪拜消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Dubai = new(ServiceCenterName.Dubai, false);

		/// <summary>墨西哥消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter Mexico = new(ServiceCenterName.Mexico, false);

		/// <summary>北京政务云消息队列服务中心的外部访问地址</summary>
		public static readonly ServiceCenter BeijingGovernment = new(ServiceCenterName.BeijingGovernment, false);
	}

	public static class Intranet
	{
		/// <summary>利雅得消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Riyadh = new(ServiceCenterName.Riyadh, true);

		/// <summary>北京消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Beijing = new ServiceCenter(ServiceCenterName.Beijing, true);

		/// <summary>青岛消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Qingdao = new ServiceCenter(ServiceCenterName.Qingdao, true);

		/// <summary>杭州消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Hangzhou = new ServiceCenter(ServiceCenterName.Hangzhou, true);

		/// <summary>深圳消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Shenzhen = new ServiceCenter(ServiceCenterName.Shenzhen, true);

		/// <summary>香港消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Hongkong = new ServiceCenter(ServiceCenterName.Hongkong, true);

		/// <summary>张家口消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Zhangjiakou = new(ServiceCenterName.Zhangjiakou, true);

		/// <summary>呼和浩特消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Hohhot = new(ServiceCenterName.Hohhot, true);

		/// <summary>乌兰察布消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Ulanqab = new(ServiceCenterName.Ulanqab, true);

		/// <summary>上海消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Shanghai = new(ServiceCenterName.Shanghai, true);

		/// <summary>河源消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Heyuan = new(ServiceCenterName.Heyuan, true);

		/// <summary>广州消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Guangzhou = new(ServiceCenterName.Guangzhou, true);

		/// <summary>成都消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Chengdu = new(ServiceCenterName.Chengdu, true);

		/// <summary>新加坡消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Singapore = new(ServiceCenterName.Singapore, true);

		/// <summary>吉隆坡消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter KualaLumpur = new(ServiceCenterName.KualaLumpur, true);

		/// <summary>雅加达消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Jakarta = new(ServiceCenterName.Jakarta, true);

		/// <summary>曼谷消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Bangkok = new(ServiceCenterName.Bangkok, true);

		/// <summary>东京消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Tokyo = new(ServiceCenterName.Tokyo, true);

		/// <summary>首尔消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Seoul = new(ServiceCenterName.Seoul, true);

		/// <summary>硅谷消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter SiliconValley = new(ServiceCenterName.SiliconValley, true);

		/// <summary>弗吉尼亚消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Virginia = new(ServiceCenterName.Virginia, true);

		/// <summary>法兰克福消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Frankfurt = new(ServiceCenterName.Frankfurt, true);

		/// <summary>伦敦消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter London = new(ServiceCenterName.London, true);

		/// <summary>迪拜消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Dubai = new(ServiceCenterName.Dubai, true);

		/// <summary>墨西哥消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter Mexico = new(ServiceCenterName.Mexico, true);

		/// <summary>杭州金融云消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter HangzhouFinance = new(ServiceCenterName.HangzhouFinance, true);

		/// <summary>上海金融云消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter ShanghaiFinance = new(ServiceCenterName.ShanghaiFinance, true);

		/// <summary>深圳金融云消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter ShenzhenFinance = new(ServiceCenterName.ShenzhenFinance, true);

		/// <summary>北京政务云消息队列服务中心的内部访问地址</summary>
		public static readonly ServiceCenter BeijingGovernment = new(ServiceCenterName.BeijingGovernment, true);
	}
	#endregion
}

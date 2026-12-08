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

namespace Zongsoft.Externals.Aliyun.Pushing;

public class PushingServiceCenter : ServiceCenterBase
{
	#region 单例字段
	public static readonly PushingServiceCenter Beijing = new PushingServiceCenter(ServiceCenterName.Beijing);
	public static readonly PushingServiceCenter Qingdao = new PushingServiceCenter(ServiceCenterName.Qingdao);
	public static readonly PushingServiceCenter Hangzhou = new PushingServiceCenter(ServiceCenterName.Hangzhou);
	public static readonly PushingServiceCenter Shenzhen = new PushingServiceCenter(ServiceCenterName.Shenzhen);
	public static readonly PushingServiceCenter Hongkong = new PushingServiceCenter(ServiceCenterName.Hongkong);
	public static readonly PushingServiceCenter Zhangjiakou = new PushingServiceCenter(ServiceCenterName.Zhangjiakou);
	public static readonly PushingServiceCenter Hohhot = new PushingServiceCenter(ServiceCenterName.Hohhot);
	public static readonly PushingServiceCenter Shanghai = new PushingServiceCenter(ServiceCenterName.Shanghai);
	public static readonly PushingServiceCenter Chengdu = new PushingServiceCenter(ServiceCenterName.Chengdu);
	public static readonly PushingServiceCenter Singapore = new PushingServiceCenter(ServiceCenterName.Singapore);
	public static readonly PushingServiceCenter KualaLumpur = new PushingServiceCenter(ServiceCenterName.KualaLumpur);
	public static readonly PushingServiceCenter Jakarta = new PushingServiceCenter(ServiceCenterName.Jakarta);
	public static readonly PushingServiceCenter Tokyo = new PushingServiceCenter(ServiceCenterName.Tokyo);
	public static readonly PushingServiceCenter SiliconValley = new PushingServiceCenter(ServiceCenterName.SiliconValley);
	public static readonly PushingServiceCenter Virginia = new PushingServiceCenter(ServiceCenterName.Virginia);
	public static readonly PushingServiceCenter Frankfurt = new PushingServiceCenter(ServiceCenterName.Frankfurt);
	public static readonly PushingServiceCenter London = new PushingServiceCenter(ServiceCenterName.London);
	public static readonly PushingServiceCenter Dubai = new PushingServiceCenter(ServiceCenterName.Dubai);
	public static readonly PushingServiceCenter HangzhouFinance = new PushingServiceCenter(ServiceCenterName.HangzhouFinance);
	public static readonly PushingServiceCenter ShanghaiFinance = new PushingServiceCenter(ServiceCenterName.ShanghaiFinance);
	public static readonly PushingServiceCenter ShenzhenFinance = new PushingServiceCenter(ServiceCenterName.ShenzhenFinance);
	public static readonly PushingServiceCenter BeijingFinance = new PushingServiceCenter(ServiceCenterName.BeijingFinance);
	#endregion

	#region 构造函数
	private PushingServiceCenter(ServiceCenterName name) : base(name, false)
	{
		this.Path = "cloudpush.aliyuncs.com";
	}
	#endregion

	#region 静态方法
	public static PushingServiceCenter GetInstance(ServiceCenterName name)
	{
		switch(name)
		{
			case ServiceCenterName.Beijing:
				return Beijing;
			case ServiceCenterName.Qingdao:
				return Qingdao;
			case ServiceCenterName.Hangzhou:
				return Hangzhou;
			case ServiceCenterName.Shenzhen:
				return Shenzhen;
			case ServiceCenterName.Zhangjiakou:
				return Zhangjiakou;
			case ServiceCenterName.Hohhot:
				return Hohhot;
			case ServiceCenterName.Shanghai:
				return Shanghai;
			case ServiceCenterName.Chengdu:
				return Chengdu;
			case ServiceCenterName.Singapore:
				return Singapore;
			case ServiceCenterName.KualaLumpur:
				return KualaLumpur;
			case ServiceCenterName.Jakarta:
				return Jakarta;
			case ServiceCenterName.Tokyo:
				return Tokyo;
			case ServiceCenterName.SiliconValley:
				return SiliconValley;
			case ServiceCenterName.Virginia:
				return Virginia;
			case ServiceCenterName.Frankfurt:
				return Frankfurt;
			case ServiceCenterName.London:
				return London;
			case ServiceCenterName.Dubai:
				return Dubai;
			case ServiceCenterName.HangzhouFinance:
				return HangzhouFinance;
			case ServiceCenterName.ShanghaiFinance:
				return ShanghaiFinance;
			case ServiceCenterName.ShenzhenFinance:
				return ShenzhenFinance;
			case ServiceCenterName.BeijingFinance:
				return BeijingFinance;
			case ServiceCenterName.Hongkong:
				return Hongkong;
		}

		return null;
	}
	#endregion
}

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

namespace Zongsoft.Externals.Aliyun;

/// <summary>表示服务中心的基类。</summary>
public class ServiceCenterBase
{
	#region 成员字段
	private ServiceCenterName _name;
	private string _alias;
	private string _path;
	#endregion

	#region 构造函数
	protected ServiceCenterBase(ServiceCenterName name, bool isIntranet)
	{
		_name = name;

		switch(name)
		{
			case ServiceCenterName.Beijing: //北京服务中心
				_alias = "cn-beijing";
				_path = isIntranet ? "beijing-internal.aliyuncs.com" : "beijing.aliyuncs.com";
				break;
			case ServiceCenterName.Qingdao: //青岛服务中心
				_alias = "cn-qingdao";
				_path = isIntranet ? "qingdao-internal.aliyuncs.com" : "qingdao.aliyuncs.com";
				break;
			case ServiceCenterName.Hangzhou: //杭州服务中心
				_alias = "cn-hangzhou";
				_path = isIntranet ? "hangzhou-internal.aliyuncs.com" : "hangzhou.aliyuncs.com";
				break;
			case ServiceCenterName.Shenzhen: //深圳服务中心
				_alias = "cn-shenzhen";
				_path = isIntranet ? "shenzhen-internal.aliyuncs.com" : "shenzhen.aliyuncs.com";
				break;
			case ServiceCenterName.Wuhan:
				_alias = "cn-wuhan-lr";
				_path = isIntranet ? "wuhan-lr-internal.aliyuncs.com" : "wuhan-lr.aliyuncs.com";
				break;
			case ServiceCenterName.Zhangjiakou:
				_alias = "cn-zhangjiakou";
				_path = isIntranet ? "zhangjiakou-internal.aliyuncs.com" : "zhangjiakou.aliyuncs.com";
				break;
			case ServiceCenterName.Hohhot:
				_alias = "cn-huhehaote";
				_path = isIntranet ? "huhehaote-internal.aliyuncs.com" : "huhehaote.aliyuncs.com";
				break;
			case ServiceCenterName.Ulanqab:
				_alias = "cn-wulanchabu";
				_path = isIntranet ? "wulanchabu-internal.aliyuncs.com" : "wulanchabu.aliyuncs.com";
				break;
			case ServiceCenterName.Shanghai:
				_alias = "cn-shanghai";
				_path = isIntranet ? "shanghai-internal.aliyuncs.com" : "shanghai.aliyuncs.com";
				break;
			case ServiceCenterName.Heyuan:
				_alias = "cn-heyuan";
				_path = isIntranet ? "heyuan-internal.aliyuncs.com" : "heyuan.aliyuncs.com";
				break;
			case ServiceCenterName.Guangzhou:
				_alias = "cn-guangzhou";
				_path = isIntranet ? "guangzhou-internal.aliyuncs.com" : "guangzhou.aliyuncs.com";
				break;
			case ServiceCenterName.Chengdu:
				_alias = "cn-chengdu";
				_path = isIntranet ? "chengdu-internal.aliyuncs.com" : "chengdu.aliyuncs.com";
				break;
			case ServiceCenterName.Zhongwei:
				_alias = "cn-zhongwei";
				_path = isIntranet ? "zhongwei-internal.aliyuncs.com" : "zhongwei.aliyuncs.com";
				break;
			case ServiceCenterName.Singapore:
				_alias = "ap-southeast-1";
				_path = isIntranet ? "ap-southeast-1-internal.aliyuncs.com" : "ap-southeast-1.aliyuncs.com";
				break;
			case ServiceCenterName.KualaLumpur:
				_alias = "ap-southeast-3";
				_path = isIntranet ? "ap-southeast-3-internal.aliyuncs.com" : "ap-southeast-3.aliyuncs.com";
				break;
			case ServiceCenterName.Jakarta:
				_alias = "ap-southeast-5";
				_path = isIntranet ? "ap-southeast-5-internal.aliyuncs.com" : "ap-southeast-5.aliyuncs.com";
				break;
			case ServiceCenterName.Manila:
				_alias = "ap-southeast-6";
				_path = isIntranet ? "ap-southeast-6-internal.aliyuncs.com" : "ap-southeast-6.aliyuncs.com";
				break;
			case ServiceCenterName.Bangkok:
				_alias = "ap-southeast-7";
				_path = isIntranet ? "ap-southeast-7-internal.aliyuncs.com" : "ap-southeast-7.aliyuncs.com";
				break;
			case ServiceCenterName.Johor:
				_alias = "ap-southeast-8";
				_path = isIntranet ? "ap-southeast-8-internal.aliyuncs.com" : "ap-southeast-8.aliyuncs.com";
				break;
			case ServiceCenterName.Tokyo:
				_alias = "ap-northeast-1";
				_path = isIntranet ? "ap-northeast-1-internal.aliyuncs.com" : "ap-northeast-1.aliyuncs.com";
				break;
			case ServiceCenterName.Seoul:
				_alias = "ap-northeast-2";
				_path = isIntranet ? "ap-northeast-2-internal.aliyuncs.com" : "ap-northeast-2.aliyuncs.com";
				break;
			case ServiceCenterName.SiliconValley:
				_alias = "us-west-1";
				_path = isIntranet ? "us-west-1-internal.aliyuncs.com" : "us-west-1.aliyuncs.com";
				break;
			case ServiceCenterName.Virginia:
				_alias = "us-east-1";
				_path = isIntranet ? "us-east-1-internal.aliyuncs.com" : "us-east-1.aliyuncs.com";
				break;
			case ServiceCenterName.Frankfurt:
				_alias = "eu-central-1";
				_path = isIntranet ? "eu-central-1-internal.aliyuncs.com" : "eu-central-1.aliyuncs.com";
				break;
			case ServiceCenterName.London:
				_alias = "eu-west-1";
				_path = isIntranet ? "eu-west-1-internal.aliyuncs.com" : "eu-west-1.aliyuncs.com";
				break;
			case ServiceCenterName.Paris:
				_alias = "eu-west-2";
				_path = isIntranet ? "eu-west-2-internal.aliyuncs.com" : "eu-west-2.aliyuncs.com";
				break;
			case ServiceCenterName.Dubai:
				_alias = "me-east-1";
				_path = isIntranet ? "me-east-1-internal.aliyuncs.com" : "me-east-1.aliyuncs.com";
				break;
			case ServiceCenterName.Riyadh:
				_alias = "me-central-1";
				_path = isIntranet ? "me-central-1-internal.aliyuncs.com" : "me-central-1.aliyuncs.com";
				break;
			case ServiceCenterName.Mexico:
				_alias = "na-south-1";
				_path = isIntranet ? "na-south-1-internal.aliyuncs.com" : "na-south-1.aliyuncs.com";
				break;
			case ServiceCenterName.SaoPaulo:
				_alias = "sa-east-1";
				_path = isIntranet ? "sa-east-1-internal.aliyuncs.com" : "sa-east-1.aliyuncs.com";
				break;
			case ServiceCenterName.HangzhouFinance:
				_alias = "cn-hangzhou-finance";
				_path = isIntranet ? "hangzhou-finance-internal.aliyuncs.com" : "hangzhou-finance.aliyuncs.com";
				break;
			case ServiceCenterName.ShanghaiFinance:
				_alias = "cn-shanghai-finance-1";
				_path = isIntranet ? "shanghai-finance-1-internal.aliyuncs.com" : "shanghai-finance-1.aliyuncs.com";
				break;
			case ServiceCenterName.ShenzhenFinance:
				_alias = "cn-shenzhen-finance-1";
				_path = isIntranet ? "shenzhen-finance-1-internal.aliyuncs.com" : "shenzhen-finance-1.aliyuncs.com";
				break;
			case ServiceCenterName.BeijingFinance:
				_alias = "cn-beijing-finance-1";
				_path = isIntranet ? "beijing-finance-1-internal.aliyuncs.com" : "beijing-finance-1.aliyuncs.com";
				break;
			case ServiceCenterName.BeijingGovernment:
				_alias = "cn-north-2-gov-1";
				_path = isIntranet ? "north-2-gov-1-internal.aliyuncs.com" : "north-2-gov-1.aliyuncs.com";
				break;
			case ServiceCenterName.Hongkong: //香港服务中心
				_alias = "cn-hongkong";
				_path = isIntranet ? "hongkong-internal.aliyuncs.com" : "hongkong.aliyuncs.com";
				break;
		}
	}
	#endregion

	#region 公共属性
	/// <summary>获取服务中心的名称。</summary>
	public ServiceCenterName Name
	{
		get => _name;
	}

	/// <summary>获取或设置服务中心的别名。</summary>
	public string Alias
	{
		get => _alias;
		protected set => _alias = value;
	}

	/// <summary>获取或设置服务中心的访问路径。</summary>
	public virtual string Path
	{
		get => _path;
		protected set
		{
			if(string.IsNullOrWhiteSpace(value))
				throw new ArgumentNullException();

			_path = value.Trim();
		}
	}
	#endregion
}

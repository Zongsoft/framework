using Zongsoft.Externals.Aliyun.Storages;

namespace Zongsoft.Externals.Aliyun.Tests;

public class StorageServiceCenterTest
{
	[Theory]
	[InlineData(true, "oss-cn-wuhan-lr-internal.aliyuncs.com")]
	[InlineData(false, "oss-cn-wuhan-lr.aliyuncs.com")]
	public void Wuhan(bool isInternal, string endpoint)
	{
		var center = StorageServiceCenter.GetInstance(ServiceCenterName.Wuhan, isInternal);
		Assert.Equal(endpoint, center.Path);
		Assert.Equal("https://hulux." + endpoint + "/example", center.GetRequestUrl("/hulux/example", true));
	}

	[Theory]
	[InlineData(ServiceCenterName.Zhangjiakou, "cn-zhangjiakou")]
	[InlineData(ServiceCenterName.Hohhot, "cn-huhehaote")]
	[InlineData(ServiceCenterName.Ulanqab, "cn-wulanchabu")]
	[InlineData(ServiceCenterName.Shanghai, "cn-shanghai")]
	[InlineData(ServiceCenterName.Heyuan, "cn-heyuan")]
	[InlineData(ServiceCenterName.Guangzhou, "cn-guangzhou")]
	[InlineData(ServiceCenterName.Chengdu, "cn-chengdu")]
	[InlineData(ServiceCenterName.Zhongwei, "cn-zhongwei")]
	[InlineData(ServiceCenterName.Singapore, "ap-southeast-1")]
	[InlineData(ServiceCenterName.KualaLumpur, "ap-southeast-3")]
	[InlineData(ServiceCenterName.Jakarta, "ap-southeast-5")]
	[InlineData(ServiceCenterName.Manila, "ap-southeast-6")]
	[InlineData(ServiceCenterName.Bangkok, "ap-southeast-7")]
	[InlineData(ServiceCenterName.Johor, "ap-southeast-8")]
	[InlineData(ServiceCenterName.Tokyo, "ap-northeast-1")]
	[InlineData(ServiceCenterName.Seoul, "ap-northeast-2")]
	[InlineData(ServiceCenterName.SiliconValley, "us-west-1")]
	[InlineData(ServiceCenterName.Virginia, "us-east-1")]
	[InlineData(ServiceCenterName.Frankfurt, "eu-central-1")]
	[InlineData(ServiceCenterName.London, "eu-west-1")]
	[InlineData(ServiceCenterName.Paris, "eu-west-2")]
	[InlineData(ServiceCenterName.Dubai, "me-east-1")]
	[InlineData(ServiceCenterName.Mexico, "na-south-1")]
	[InlineData(ServiceCenterName.SaoPaulo, "sa-east-1")]
	[InlineData(ServiceCenterName.BeijingGovernment, "cn-north-2-gov-1")]
	public void Regions(ServiceCenterName name, string region)
	{
		Assert.Equal(region, StorageServiceCenter.GetInstance(name, false).Alias);
		Assert.Equal($"oss-{region}.aliyuncs.com", StorageServiceCenter.GetInstance(name, false).Path);
		Assert.Equal($"oss-{region}-internal.aliyuncs.com", StorageServiceCenter.GetInstance(name, true).Path);
	}

	[Theory]
	[InlineData(ServiceCenterName.HangzhouFinance, "oss-cn-hzfinance.aliyuncs.com", "oss-cn-hzjbp-a-internal.aliyuncs.com")]
	[InlineData(ServiceCenterName.ShanghaiFinance, "oss-cn-shanghai-finance-1-pub.aliyuncs.com", "oss-cn-shanghai-finance-1-internal.aliyuncs.com")]
	[InlineData(ServiceCenterName.ShenzhenFinance, "oss-cn-szfinance.aliyuncs.com", "oss-cn-shenzhen-finance-1-internal.aliyuncs.com")]
	[InlineData(ServiceCenterName.BeijingFinance, "oss-cn-beijing-finance-1-pub.aliyuncs.com", "oss-cn-beijing-finance-1-internal.aliyuncs.com")]
	public void FinanceRegions(ServiceCenterName name, string external, string internalEndpoint)
	{
		Assert.Equal(external, StorageServiceCenter.GetInstance(name, false).Path);
		Assert.Equal(internalEndpoint, StorageServiceCenter.GetInstance(name, true).Path);
	}

	[Theory]
	[InlineData(ServiceCenterName.Shanghai, "cn-shanghai")]
	[InlineData(ServiceCenterName.Riyadh, "me-central-1")]
	[InlineData(ServiceCenterName.Singapore, "ap-southeast-1")]
	[InlineData(ServiceCenterName.Virginia, "us-east-1")]
	[InlineData(ServiceCenterName.BeijingGovernment, "cn-north-2-gov-1")]
	public void MessageEndpoints(ServiceCenterName name, string region)
	{
		Assert.Equal($"mns.{region}.aliyuncs.com", Messaging.ServiceCenter.GetInstance(name).Path);
		Assert.Equal($"mns.{region}-internal.aliyuncs.com", Messaging.ServiceCenter.GetInstance(name, true).Path);
	}

	[Fact]
	public void ProductSpecificRegions()
	{
		Assert.Equal("na-south-1.aliyuncs.com", Messaging.ServiceCenter.GetInstance(ServiceCenterName.Mexico).Path);
		Assert.Equal("mns.na-south-1-internal.aliyuncs.com", Messaging.ServiceCenter.GetInstance(ServiceCenterName.Mexico, true).Path);
		Assert.Equal("mns.cn-shanghai-finance-internal.aliyuncs.com", Messaging.ServiceCenter.GetInstance(ServiceCenterName.ShanghaiFinance, true).Path);
		Assert.Throws<System.NotSupportedException>(() => Messaging.ServiceCenter.GetInstance(ServiceCenterName.ShanghaiFinance));
		Assert.Throws<System.NotSupportedException>(() => Messaging.ServiceCenter.GetInstance(ServiceCenterName.Wuhan));
		Assert.Throws<System.NotSupportedException>(() => StorageServiceCenter.GetInstance(ServiceCenterName.Riyadh));
		Assert.Equal("cn-shanghai", Pushing.PushingServiceCenter.GetInstance(ServiceCenterName.Shanghai).Alias);
		Assert.Null(Pushing.PushingServiceCenter.GetInstance(ServiceCenterName.Wuhan));
	}
}

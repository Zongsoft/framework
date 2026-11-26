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
using System.Collections.Frozen;
using System.Collections.Generic;

namespace Zongsoft.Quantities;

public sealed partial class Currency
{
	/// <summary>阿富汗尼(Afghani)币种。</summary>
	public static class Afghani
	{
		/// <summary>阿富汗尼（AFN）。</summary>
		public static readonly Currency AF = new("AFN", "؋");
	}

	/// <summary>阿里亚里(Ariary)币种。</summary>
	public static class Ariary
	{
		/// <summary>马达加斯加阿里亚里（MGA）。</summary>
		public static readonly Currency MG = new("MGA", "Ar");
	}

	/// <summary>泰铢(Baht)币种。</summary>
	public static class Baht
	{
		/// <summary>泰铢（THB）。</summary>
		public static readonly Currency TH = new("THB", "฿");
	}

	/// <summary>巴波亚(Balboa)币种。</summary>
	public static class Balboa
	{
		/// <summary>巴拿马巴波亚（PAB）。</summary>
		public static readonly Currency PA = new("PAB", "B/.");
	}

	/// <summary>比尔(Birr)币种。</summary>
	public static class Birr
	{
		/// <summary>埃塞俄比亚比尔（ETB）。</summary>
		public static readonly Currency ET = new("ETB", Properties.Resources.Currency_ETB_Symbol);
	}

	/// <summary>玻利瓦尔(Bolivar)币种。</summary>
	public static class Bolivar
	{
		/// <summary>委内瑞拉玻利瓦尔（VES）。</summary>
		public static readonly Currency VE = new("VES", "Bs.S");

		/// <summary>委内瑞拉玻利瓦尔（2021 年重定值）（VED）。</summary>
		public static readonly Currency VE2021 = new("VED");
	}

	/// <summary>玻利维亚诺(Boliviano)币种。</summary>
	public static class Boliviano
	{
		/// <summary>玻利维亚诺（BOB）。</summary>
		public static readonly Currency BO = new("BOB", "Bs");
	}

	/// <summary>塞地(Cedi)币种。</summary>
	public static class Cedi
	{
		/// <summary>加纳塞地（GHS）。</summary>
		public static readonly Currency GH = new("GHS", "₵");
	}

	/// <summary>科朗(Colon)币种。</summary>
	public static class Colon
	{
		/// <summary>哥斯达黎加科朗（CRC）。</summary>
		public static readonly Currency CR = new("CRC", "₡");

		/// <summary>萨尔瓦多科朗（SVC）。</summary>
		public static readonly Currency SV = new("SVC", "₡");
	}

	/// <summary>科多巴(Cordoba)币种。</summary>
	public static class Cordoba
	{
		/// <summary>尼加拉瓜科多巴（NIO）。</summary>
		public static readonly Currency NI = new("NIO", "C$");
	}

	/// <summary>达拉西(Dalasi)币种。</summary>
	public static class Dalasi
	{
		/// <summary>冈比亚达拉西（GMD）。</summary>
		public static readonly Currency GM = new("GMD", "D");
	}

	/// <summary>第纳尔(Denar)币种。</summary>
	public static class Denar
	{
		/// <summary>马其顿第纳尔（MKD）。</summary>
		public static readonly Currency MK = new("MKD", Properties.Resources.Currency_MKD_Symbol);
	}

	/// <summary>第纳尔(Dinar)币种。</summary>
	public static class Dinar
	{
		/// <summary>巴林第纳尔（BHD）。</summary>
		public static readonly Currency BH = new("BHD", Properties.Resources.Currency_BHD_Symbol);

		/// <summary>阿尔及利亚第纳尔（DZD）。</summary>
		public static readonly Currency DZ = new("DZD", Properties.Resources.Currency_DZD_Symbol);

		/// <summary>伊拉克第纳尔（IQD）。</summary>
		public static readonly Currency IQ = new("IQD", Properties.Resources.Currency_IQD_Symbol);

		/// <summary>约旦第纳尔（JOD）。</summary>
		public static readonly Currency JO = new("JOD", Properties.Resources.Currency_JOD_Symbol);

		/// <summary>科威特第纳尔（KWD）。</summary>
		public static readonly Currency KW = new("KWD", Properties.Resources.Currency_KWD_Symbol);

		/// <summary>利比亚第纳尔（LYD）。</summary>
		public static readonly Currency LY = new("LYD", Properties.Resources.Currency_LYD_Symbol);

		/// <summary>塞尔维亚第纳尔（RSD）。</summary>
		public static readonly Currency RS = new("RSD");

		/// <summary>突尼斯第纳尔（TND）。</summary>
		public static readonly Currency TN = new("TND", Properties.Resources.Currency_TND_Symbol);
	}

	/// <summary>迪拉姆(Dirham)币种。</summary>
	public static class Dirham
	{
		/// <summary>阿联酋迪拉姆（AED）。</summary>
		public static readonly Currency AE = new("AED", "⃃");

		/// <summary>摩洛哥迪拉姆（MAD）。</summary>
		public static readonly Currency MA = new("MAD", Properties.Resources.Currency_MAD_Symbol);
	}

	/// <summary>多布拉(Dobra)币种。</summary>
	public static class Dobra
	{
		/// <summary>圣多美和普林西比多布拉（STN）。</summary>
		public static readonly Currency ST = new("STN", "Db");
	}

	/// <summary>元(Dollar)币种。</summary>
	public static class Dollar
	{
		/// <summary>澳大利亚元（AUD）。</summary>
		public static readonly Currency AU = new("AUD", "$");

		/// <summary>巴巴多斯元（BBD）。</summary>
		public static readonly Currency BB = new("BBD", "$");

		/// <summary>百慕大元（BMD）。</summary>
		public static readonly Currency BM = new("BMD", "$");

		/// <summary>文莱元（BND）。</summary>
		public static readonly Currency BN = new("BND", "$");

		/// <summary>巴哈马元（BSD）。</summary>
		public static readonly Currency BS = new("BSD", "$");

		/// <summary>伯利兹元（BZD）。</summary>
		public static readonly Currency BZ = new("BZD", "$");

		/// <summary>加元（CAD）。</summary>
		public static readonly Currency CA = new("CAD", "$");

		/// <summary>东加勒比元（XCD）。</summary>
		public static readonly Currency EastCaribbean = new("XCD", "$");

		/// <summary>斐济元（FJD）。</summary>
		public static readonly Currency FJ = new("FJD", "$");

		/// <summary>圭亚那元（GYD）。</summary>
		public static readonly Currency GY = new("GYD", "$");

		/// <summary>港元（HKD）。</summary>
		public static readonly Currency HK = new("HKD", "$");

		/// <summary>牙买加元（JMD）。</summary>
		public static readonly Currency JM = new("JMD", "$");

		/// <summary>开曼元（KYD）。</summary>
		public static readonly Currency KY = new("KYD", "$");

		/// <summary>利比里亚元（LRD）。</summary>
		public static readonly Currency LR = new("LRD", "$");

		/// <summary>纳米比亚元（NAD）。</summary>
		public static readonly Currency NA = new("NAD", "$");

		/// <summary>新西兰元（NZD）。</summary>
		public static readonly Currency NZ = new("NZD", "$");

		/// <summary>所罗门群岛元（SBD）。</summary>
		public static readonly Currency SB = new("SBD", "$");

		/// <summary>新加坡元（SGD）。</summary>
		public static readonly Currency SG = new("SGD", "$");

		/// <summary>苏里南元（SRD）。</summary>
		public static readonly Currency SR = new("SRD", "$");

		/// <summary>特立尼达和多巴哥元（TTD）。</summary>
		public static readonly Currency TT = new("TTD", "$");

		/// <summary>新台币（TWD）。</summary>
		public static readonly Currency TW = new("TWD", "$");

		/// <summary>美元（USD）。</summary>
		public static readonly Currency US = new("USD", "$");
	}

	/// <summary>越南盾(Dong)币种。</summary>
	public static class Dong
	{
		/// <summary>越南盾（VND）。</summary>
		public static readonly Currency VN = new("VND", "₫");
	}

	/// <summary>德拉姆(Dram)币种。</summary>
	public static class Dram
	{
		/// <summary>亚美尼亚德拉姆（AMD）。</summary>
		public static readonly Currency AM = new("AMD", "֏");
	}

	/// <summary>埃斯库多(Escudo)币种。</summary>
	public static class Escudo
	{
		/// <summary>佛得角埃斯库多（CVE）。</summary>
		public static readonly Currency CV = new("CVE");
	}

	/// <summary>欧元（EUR）。</summary>
	public static readonly Currency Euro = new("EUR", "€");

	/// <summary>弗罗林(Florin)币种。</summary>
	public static class Florin
	{
		/// <summary>阿鲁巴弗罗林（AWG）。</summary>
		public static readonly Currency AW = new("AWG", "Afl.");
	}

	/// <summary>福林(Forint)币种。</summary>
	public static class Forint
	{
		/// <summary>匈牙利福林（HUF）。</summary>
		public static readonly Currency HU = new("HUF", "Ft");
	}

	/// <summary>法郎(Franc)币种。</summary>
	public static class Franc
	{
		/// <summary>布隆迪法郎（BIF）。</summary>
		public static readonly Currency BI = new("BIF", "FBu");

		/// <summary>刚果法郎（CDF）。</summary>
		public static readonly Currency CD = new("CDF", "FC");

		/// <summary>中非法郎（XAF）。</summary>
		public static readonly Currency CentralAfrica = new("XAF", "FCFA");

		/// <summary>瑞士法郎（CHF）。</summary>
		public static readonly Currency CH = new("CHF", "Fr.");

		/// <summary>吉布提法郎（DJF）。</summary>
		public static readonly Currency DJ = new("DJF", "Fdj");

		/// <summary>几内亚法郎（GNF）。</summary>
		public static readonly Currency GN = new("GNF", "FG");

		/// <summary>科摩罗法郎（KMF）。</summary>
		public static readonly Currency KM = new("KMF", "CF");

		/// <summary>太平洋法郎（XPF）。</summary>
		public static readonly Currency Pacific = new("XPF", "FCFP");

		/// <summary>卢旺达法郎（RWF）。</summary>
		public static readonly Currency RW = new("RWF", "RF");

		/// <summary>西非法郎（XOF）。</summary>
		public static readonly Currency WestAfrica = new("XOF", "F CFA");
	}

	/// <summary>古德(Gourde)币种。</summary>
	public static class Gourde
	{
		/// <summary>海地古德（HTG）。</summary>
		public static readonly Currency HT = new("HTG");
	}

	/// <summary>瓜拉尼(Guarani)币种。</summary>
	public static class Guarani
	{
		/// <summary>巴拉圭瓜拉尼（PYG）。</summary>
		public static readonly Currency PY = new("PYG", "₲");
	}

	/// <summary>盾(Guilder)币种。</summary>
	public static class Guilder
	{
		/// <summary>加勒比盾（XCG）。</summary>
		public static readonly Currency Caribbean = new("XCG", "Cg.");
	}

	/// <summary>格里夫纳(Hryvnia)币种。</summary>
	public static class Hryvnia
	{
		/// <summary>乌克兰格里夫纳（UAH）。</summary>
		public static readonly Currency UA = new("UAH", "₴");
	}

	/// <summary>基那(Kina)币种。</summary>
	public static class Kina
	{
		/// <summary>巴布亚新几内亚基那（PGK）。</summary>
		public static readonly Currency PG = new("PGK");
	}

	/// <summary>基普(Kip)币种。</summary>
	public static class Kip
	{
		/// <summary>老挝基普（LAK）。</summary>
		public static readonly Currency LA = new("LAK", "₭");
	}

	/// <summary>克朗(Koruna)币种。</summary>
	public static class Koruna
	{
		/// <summary>捷克克朗（CZK）。</summary>
		public static readonly Currency CZ = new("CZK", Properties.Resources.Currency_CZK_Symbol);
	}

	/// <summary>克朗(Krona)币种。</summary>
	public static class Krona
	{
		/// <summary>冰岛克朗（ISK）。</summary>
		public static readonly Currency IS = new("ISK", "kr");

		/// <summary>瑞典克朗（SEK）。</summary>
		public static readonly Currency SE = new("SEK", "kr");
	}

	/// <summary>克朗(Krone)币种。</summary>
	public static class Krone
	{
		/// <summary>丹麦克朗（DKK）。</summary>
		public static readonly Currency DK = new("DKK", "kr");

		/// <summary>挪威克朗（NOK）。</summary>
		public static readonly Currency NO = new("NOK", "kr");
	}

	/// <summary>克瓦查(Kwacha)币种。</summary>
	public static class Kwacha
	{
		/// <summary>马拉维克瓦查（MWK）。</summary>
		public static readonly Currency MW = new("MWK", "MK");

		/// <summary>赞比亚克瓦查（ZMW）。</summary>
		public static readonly Currency ZM = new("ZMW", "K");
	}

	/// <summary>宽扎(Kwanza)币种。</summary>
	public static class Kwanza
	{
		/// <summary>安哥拉宽扎（AOA）。</summary>
		public static readonly Currency AO = new("AOA", "Kz");
	}

	/// <summary>缅元(Kyat)币种。</summary>
	public static class Kyat
	{
		/// <summary>缅甸元（MMK）。</summary>
		public static readonly Currency MM = new("MMK", "K");
	}

	/// <summary>拉里(Lari)币种。</summary>
	public static class Lari
	{
		/// <summary>格鲁吉亚拉里（GEL）。</summary>
		public static readonly Currency GE = new("GEL", "₾");
	}

	/// <summary>列克(Lek)币种。</summary>
	public static class Lek
	{
		/// <summary>阿尔巴尼亚列克（ALL）。</summary>
		public static readonly Currency AL = new("ALL", Properties.Resources.Currency_ALL_Symbol);
	}

	/// <summary>伦皮拉(Lempira)币种。</summary>
	public static class Lempira
	{
		/// <summary>洪都拉斯伦皮拉（HNL）。</summary>
		public static readonly Currency HN = new("HNL", "L");
	}

	/// <summary>利昂(Leone)币种。</summary>
	public static class Leone
	{
		/// <summary>塞拉利昂新利昂（SLE）。</summary>
		public static readonly Currency SL = new("SLE", "Le");
	}

	/// <summary>列伊(Leu)币种。</summary>
	public static class Leu
	{
		/// <summary>摩尔多瓦列伊（MDL）。</summary>
		public static readonly Currency MD = new("MDL", "L");

		/// <summary>罗马尼亚列伊（RON）。</summary>
		public static readonly Currency RO = new("RON", "lei");
	}

	/// <summary>里兰吉尼(Lilangeni)币种。</summary>
	public static class Lilangeni
	{
		/// <summary>斯威士兰里兰吉尼（SZL）。</summary>
		public static readonly Currency SZ = new("SZL", "E");
	}

	/// <summary>里拉(Lira)币种。</summary>
	public static class Lira
	{
		/// <summary>土耳其里拉（TRY）。</summary>
		public static readonly Currency TR = new("TRY", "₺");
	}

	/// <summary>洛蒂(Loti)币种。</summary>
	public static class Loti
	{
		/// <summary>莱索托洛蒂（LSL）。</summary>
		public static readonly Currency LS = new("LSL", "M");
	}

	/// <summary>马纳特(Manat)币种。</summary>
	public static class Manat
	{
		/// <summary>阿塞拜疆马纳特（AZN）。</summary>
		public static readonly Currency AZ = new("AZN", "₼");

		/// <summary>土库曼斯坦马纳特（TMT）。</summary>
		public static readonly Currency TM = new("TMT");
	}

	/// <summary>马克(Mark)币种。</summary>
	public static class Mark
	{
		/// <summary>波斯尼亚-黑塞哥维那可兑换马克（BAM）。</summary>
		public static readonly Currency BA = new("BAM", "KM");
	}

	/// <summary>美提卡(Metical)币种。</summary>
	public static class Metical
	{
		/// <summary>莫桑比克美提卡（MZN）。</summary>
		public static readonly Currency MZ = new("MZN", "MTn");
	}

	/// <summary>奈拉(Naira)币种。</summary>
	public static class Naira
	{
		/// <summary>尼日利亚奈拉（NGN）。</summary>
		public static readonly Currency NG = new("NGN", "₦");
	}

	/// <summary>纳克法(Nakfa)币种。</summary>
	public static class Nakfa
	{
		/// <summary>厄立特里亚纳克法（ERN）。</summary>
		public static readonly Currency ER = new("ERN", "Nfk");
	}

	/// <summary>努尔特鲁姆(Ngultrum)币种。</summary>
	public static class Ngultrum
	{
		/// <summary>不丹努尔特鲁姆（BTN）。</summary>
		public static readonly Currency BT = new("BTN", "Nu.");
	}

	/// <summary>乌吉亚(Ouguiya)币种。</summary>
	public static class Ouguiya
	{
		/// <summary>毛里塔尼亚乌吉亚（MRU）。</summary>
		public static readonly Currency MR = new("MRU", Properties.Resources.Currency_MRU_Symbol);
	}

	/// <summary>潘加(Paanga)币种。</summary>
	public static class Paanga
	{
		/// <summary>汤加潘加（TOP）。</summary>
		public static readonly Currency TO = new("TOP", "T$");
	}

	/// <summary>澳门币(Pataca)币种。</summary>
	public static class Pataca
	{
		/// <summary>澳门币（MOP）。</summary>
		public static readonly Currency MO = new("MOP", "MOP$");
	}

	/// <summary>比索(Peso)币种。</summary>
	public static class Peso
	{
		/// <summary>阿根廷比索（ARS）。</summary>
		public static readonly Currency AR = new("ARS", "$");

		/// <summary>智利比索（CLP）。</summary>
		public static readonly Currency CL = new("CLP", "$");

		/// <summary>哥伦比亚比索（COP）。</summary>
		public static readonly Currency CO = new("COP", "$");

		/// <summary>古巴比索（CUP）。</summary>
		public static readonly Currency CU = new("CUP", "$");

		/// <summary>多米尼加比索（DOP）。</summary>
		public static readonly Currency DO = new("DOP", "$");

		/// <summary>墨西哥比索（MXN）。</summary>
		public static readonly Currency MX = new("MXN", "$");

		/// <summary>菲律宾比索（PHP）。</summary>
		public static readonly Currency PH = new("PHP", "₱");

		/// <summary>乌拉圭比索（UYU）。</summary>
		public static readonly Currency UY = new("UYU", "$");
	}

	/// <summary>镑(Pound)币种。</summary>
	public static class Pound
	{
		/// <summary>埃及镑（EGP）。</summary>
		public static readonly Currency EG = new("EGP", "E£");

		/// <summary>福克兰群岛镑（FKP）。</summary>
		public static readonly Currency FK = new("FKP", "£");

		/// <summary>英镑（GBP）。</summary>
		public static readonly Currency GB = new("GBP", "£");

		/// <summary>直布罗陀镑（GIP）。</summary>
		public static readonly Currency GI = new("GIP", "£");

		/// <summary>黎巴嫩镑（LBP）。</summary>
		public static readonly Currency LB = new("LBP", "L£");

		/// <summary>苏丹镑（SDG）。</summary>
		public static readonly Currency SD = new("SDG", Properties.Resources.Currency_SDG_Symbol);

		/// <summary>圣赫勒拿群岛磅（SHP）。</summary>
		public static readonly Currency SH = new("SHP", "£");

		/// <summary>南苏丹镑（SSP）。</summary>
		public static readonly Currency SS = new("SSP", "£");

		/// <summary>叙利亚镑（SYP）。</summary>
		public static readonly Currency SY = new("SYP", "£");
	}

	/// <summary>普拉(Pula)币种。</summary>
	public static class Pula
	{
		/// <summary>博茨瓦纳普拉（BWP）。</summary>
		public static readonly Currency BW = new("BWP", "P");
	}

	/// <summary>格查尔(Quetzal)币种。</summary>
	public static class Quetzal
	{
		/// <summary>危地马拉格查尔（GTQ）。</summary>
		public static readonly Currency GT = new("GTQ", "Q");
	}

	/// <summary>兰特(Rand)币种。</summary>
	public static class Rand
	{
		/// <summary>南非兰特（ZAR）。</summary>
		public static readonly Currency ZA = new("ZAR", "R");
	}

	/// <summary>雷亚尔(Real)币种。</summary>
	public static class Real
	{
		/// <summary>巴西雷亚尔（BRL）。</summary>
		public static readonly Currency BR = new("BRL", "R$");
	}

	/// <summary>里亚尔(Rial)币种。</summary>
	public static class Rial
	{
		/// <summary>伊朗里亚尔（IRR）。</summary>
		public static readonly Currency IR = new("IRR", "﷼");

		/// <summary>阿曼里亚尔（OMR）。</summary>
		public static readonly Currency OM = new("OMR", Properties.Resources.Currency_OMR_Symbol);

		/// <summary>卡塔尔里亚尔（QAR）。</summary>
		public static readonly Currency QA = new("QAR", Properties.Resources.Currency_QAR_Symbol);

		/// <summary>沙特里亚尔（SAR）。</summary>
		public static readonly Currency SA = new("SAR", "⃁");

		/// <summary>也门里亚尔（YER）。</summary>
		public static readonly Currency YE = new("YER", Properties.Resources.Currency_YER_Symbol);
	}

	/// <summary>瑞尔(Riel)币种。</summary>
	public static class Riel
	{
		/// <summary>柬埔寨瑞尔（KHR）。</summary>
		public static readonly Currency KH = new("KHR", "៛");
	}

	/// <summary>林吉特(Ringgit)币种。</summary>
	public static class Ringgit
	{
		/// <summary>马来西亚林吉特（MYR）。</summary>
		public static readonly Currency MY = new("MYR", "RM");
	}

	/// <summary>卢布(Ruble)币种。</summary>
	public static class Ruble
	{
		/// <summary>白俄罗斯卢布（BYN）。</summary>
		public static readonly Currency BY = new("BYN", "Br");

		/// <summary>俄罗斯卢布（RUB）。</summary>
		public static readonly Currency RU = new("RUB", "₽");
	}

	/// <summary>卢菲亚(Rufiyaa)币种。</summary>
	public static class Rufiyaa
	{
		/// <summary>马尔代夫卢菲亚（MVR）。</summary>
		public static readonly Currency MV = new("MVR");
	}

	/// <summary>卢比(Rupee)币种。</summary>
	public static class Rupee
	{
		/// <summary>印度卢比（INR）。</summary>
		public static readonly Currency IN = new("INR", "₹");

		/// <summary>斯里兰卡卢比（LKR）。</summary>
		public static readonly Currency LK = new("LKR", "Rs");

		/// <summary>毛里求斯卢比（MUR）。</summary>
		public static readonly Currency MU = new("MUR", "Rs");

		/// <summary>尼泊尔卢比（NPR）。</summary>
		public static readonly Currency NP = new("NPR", "Rs");

		/// <summary>巴基斯坦卢比（PKR）。</summary>
		public static readonly Currency PK = new("PKR", "Rs");

		/// <summary>塞舌尔卢比（SCR）。</summary>
		public static readonly Currency SC = new("SCR", "SR");
	}

	/// <summary>印尼卢比(Rupiah)币种。</summary>
	public static class Rupiah
	{
		/// <summary>印度尼西亚卢比（IDR）。</summary>
		public static readonly Currency ID = new("IDR", "Rp");
	}

	/// <summary>谢克尔(Shekel)币种。</summary>
	public static class Shekel
	{
		/// <summary>以色列新谢克尔（ILS）。</summary>
		public static readonly Currency IL = new("ILS", "₪");
	}

	/// <summary>先令(Shilling)币种。</summary>
	public static class Shilling
	{
		/// <summary>肯尼亚先令（KES）。</summary>
		public static readonly Currency KE = new("KES", "Ksh");

		/// <summary>索马里先令（SOS）。</summary>
		public static readonly Currency SO = new("SOS", "S");

		/// <summary>坦桑尼亚先令（TZS）。</summary>
		public static readonly Currency TZ = new("TZS", "TSh");

		/// <summary>乌干达先令（UGX）。</summary>
		public static readonly Currency UG = new("UGX", "USh");
	}

	/// <summary>索尔(Sol)币种。</summary>
	public static class Sol
	{
		/// <summary>秘鲁索尔（PEN）。</summary>
		public static readonly Currency PE = new("PEN", "S/");
	}

	/// <summary>索姆(Som)币种。</summary>
	public static class Som
	{
		/// <summary>吉尔吉斯斯坦索姆（KGS）。</summary>
		public static readonly Currency KG = new("KGS", "⃀");
	}

	/// <summary>索莫尼(Somoni)币种。</summary>
	public static class Somoni
	{
		/// <summary>塔吉克斯坦索莫尼（TJS）。</summary>
		public static readonly Currency TJ = new("TJS", Properties.Resources.Currency_TJS_Symbol);
	}

	/// <summary>苏姆(Sum)币种。</summary>
	public static class Sum
	{
		/// <summary>乌兹别克斯坦苏姆（UZS）。</summary>
		public static readonly Currency UZ = new("UZS", Properties.Resources.Currency_UZS_Symbol);
	}

	/// <summary>塔卡(Taka)币种。</summary>
	public static class Taka
	{
		/// <summary>孟加拉塔卡（BDT）。</summary>
		public static readonly Currency BD = new("BDT", "৳");
	}

	/// <summary>塔拉(Tala)币种。</summary>
	public static class Tala
	{
		/// <summary>萨摩亚塔拉（WST）。</summary>
		public static readonly Currency WS = new("WST");
	}

	/// <summary>坚戈(Tenge)币种。</summary>
	public static class Tenge
	{
		/// <summary>哈萨克斯坦坚戈（KZT）。</summary>
		public static readonly Currency KZ = new("KZT", "₸");
	}

	/// <summary>图格里克(Tugrik)币种。</summary>
	public static class Tugrik
	{
		/// <summary>蒙古图格里克（MNT）。</summary>
		public static readonly Currency MN = new("MNT", "₮");
	}

	/// <summary>瓦图(Vatu)币种。</summary>
	public static class Vatu
	{
		/// <summary>瓦努阿图瓦图（VUV）。</summary>
		public static readonly Currency VU = new("VUV");
	}

	/// <summary>圆(Won)币种。</summary>
	public static class Won
	{
		/// <summary>朝鲜元（KPW）。</summary>
		public static readonly Currency KP = new("KPW", "₩");

		/// <summary>韩元（KRW）。</summary>
		public static readonly Currency KR = new("KRW", "₩");
	}

	/// <summary>日元(Yen)币种。</summary>
	public static class Yen
	{
		/// <summary>日元（JPY）。</summary>
		public static readonly Currency JP = new("JPY", "¥");
	}

	/// <summary>元(Yuan)币种。</summary>
	public static class Yuan
	{
		/// <summary>人民币（CNY）。</summary>
		public static readonly Currency CN = new("CNY", "¥");
	}

	/// <summary>津巴布韦金元（ZWG）。</summary>
	public static readonly Currency ZimbabweGold = new("ZWG");

	/// <summary>兹罗提(Zloty)币种。</summary>
	public static class Zloty
	{
		/// <summary>波兰兹罗提（PLN）。</summary>
		public static readonly Currency PL = new("PLN", Properties.Resources.Currency_PLN_Symbol);
	}

	/// <summary>按代码索引全部内置币种。</summary>
	private static class Catalog
	{
		internal static readonly IReadOnlyList<Currency> All = Array.AsReadOnly<Currency>(
		[
			Dirham.AE, Afghani.AF, Lek.AL, Dram.AM, Kwanza.AO, Peso.AR, Dollar.AU, Florin.AW, Manat.AZ, Mark.BA,
			Dollar.BB, Taka.BD, Dinar.BH, Franc.BI, Dollar.BM, Dollar.BN, Boliviano.BO, Real.BR, Dollar.BS,
			Ngultrum.BT, Pula.BW, Ruble.BY, Dollar.BZ, Dollar.CA, Franc.CD, Franc.CH, Peso.CL, Yuan.CN, Peso.CO,
			Colon.CR, Peso.CU, Escudo.CV, Koruna.CZ, Franc.DJ, Krone.DK, Peso.DO, Dinar.DZ, Pound.EG, Nakfa.ER,
			Birr.ET, Euro, Dollar.FJ, Pound.FK, Pound.GB, Lari.GE, Cedi.GH, Pound.GI, Dalasi.GM, Franc.GN,
			Quetzal.GT, Dollar.GY, Dollar.HK, Lempira.HN, Gourde.HT, Forint.HU, Rupiah.ID, Shekel.IL, Rupee.IN,
			Dinar.IQ, Rial.IR, Krona.IS, Dollar.JM, Dinar.JO, Yen.JP, Shilling.KE, Som.KG, Riel.KH, Franc.KM,
			Won.KP, Won.KR, Dinar.KW, Dollar.KY, Tenge.KZ, Kip.LA, Pound.LB, Rupee.LK, Dollar.LR, Loti.LS,
			Dinar.LY, Dirham.MA, Leu.MD, Ariary.MG, Denar.MK, Kyat.MM, Tugrik.MN, Pataca.MO, Ouguiya.MR,
			Rupee.MU, Rufiyaa.MV, Kwacha.MW, Peso.MX, Ringgit.MY, Metical.MZ, Dollar.NA, Naira.NG, Cordoba.NI,
			Krone.NO, Rupee.NP, Dollar.NZ, Rial.OM, Balboa.PA, Sol.PE, Kina.PG, Peso.PH, Rupee.PK, Zloty.PL,
			Guarani.PY, Rial.QA, Leu.RO, Dinar.RS, Ruble.RU, Franc.RW, Rial.SA, Dollar.SB, Rupee.SC, Pound.SD,
			Krona.SE, Dollar.SG, Pound.SH, Leone.SL, Shilling.SO, Dollar.SR, Pound.SS, Dobra.ST, Colon.SV,
			Pound.SY, Lilangeni.SZ, Baht.TH, Somoni.TJ, Manat.TM, Dinar.TN, Paanga.TO, Lira.TR, Dollar.TT,
			Dollar.TW, Shilling.TZ, Hryvnia.UA, Shilling.UG, Dollar.US, Peso.UY, Sum.UZ, Bolivar.VE2021,
			Bolivar.VE, Dong.VN, Vatu.VU, Tala.WS, Franc.CentralAfrica, Dollar.EastCaribbean, Guilder.Caribbean,
			Franc.WestAfrica, Franc.Pacific, Rial.YE, Rand.ZA, Kwacha.ZM, ZimbabweGold,
		]);

		internal static readonly FrozenDictionary<string, Currency> ByCode =
			All.ToFrozenDictionary(currency => currency.Code, StringComparer.OrdinalIgnoreCase);
	}
}

using System;
using System.Data;
using System.Globalization;

using Zongsoft.Data.Common;

namespace Zongsoft.Data.ClickHouse.Benchmarks;

internal static class GetterStrategies
{
	public static readonly IDataRecordGetter PerCall = new PerCallGetter();
	public static readonly IDataRecordGetter CachedMode = ClickHouseDriver.Instance.Getter;
	public static readonly IDataRecordGetter CachedDelegate = new CachedDelegateGetter();

	private enum FieldReaderMode
	{
		Default,
		Numeric,
		Enum,
		Array,
	}

	private static FieldReaderMode GetFieldReaderMode(Type type, out Type target)
	{
		target = Nullable.GetUnderlyingType(type) ?? type;

		if(target.IsEnum)
			return FieldReaderMode.Enum;

		if(target.IsArray)
			return FieldReaderMode.Array;

		if(target == typeof(char))
			return FieldReaderMode.Default;

		if(target == typeof(bool) || Zongsoft.Common.TypeExtension.IsNumeric(target))
			return FieldReaderMode.Numeric;

		return FieldReaderMode.Default;
	}

	private sealed class PerCallGetter : IDataRecordGetter
	{
		public T GetValue<T>(IDataRecord record, int ordinal) => GetFieldReaderMode(typeof(T), out var target) switch
		{
			FieldReaderMode.Default => record.GetValue<T>(ordinal),

			//COUNT 返回 UInt64，SUM 等聚合也会扩展数值类型。
			FieldReaderMode.Numeric => record.GetValue(ordinal) switch
			{
				T value => value,
				null or DBNull => default(T) is null ? default : throw new InvalidCastException(),
				var value => (T)Convert.ChangeType(value, target, CultureInfo.InvariantCulture),
			},

			FieldReaderMode.Enum => record.GetValue(ordinal) switch
			{
				T value => value,
				null or DBNull when default(T) is null => default,
				_ => throw new InvalidCastException(),
			},

			FieldReaderMode.Array => record.GetValue(ordinal) switch
			{
				T array => array,
				null or DBNull => default,
				_ => throw new InvalidCastException(),
			},
			_ => throw new InvalidOperationException(),
		};
	}

	private sealed class CachedDelegateGetter : IDataRecordGetter
	{
		public T GetValue<T>(IDataRecord record, int ordinal) => FieldReader<T>.Read(record, ordinal);

		private static class FieldReader<T>
		{
			public static readonly Func<IDataRecord, int, T> Read;
			private static readonly Type _targetType;

			static FieldReader()
			{
				Read = GetFieldReaderMode(typeof(T), out _targetType) switch
				{
					FieldReaderMode.Numeric => ReadNumeric,
					FieldReaderMode.Enum => ReadEnum,
					FieldReaderMode.Array => ReadArray,
					_ => DataRecordExtension.GetValue<T>,
				};
			}

			//COUNT 返回 UInt64，SUM 等聚合也会扩展数值类型。
			private static T ReadNumeric(IDataRecord record, int ordinal) => record.GetValue(ordinal) switch
			{
				T value => value,
				null or DBNull => default(T) is null ? default : throw new InvalidCastException(),
				var value => (T)Convert.ChangeType(value, _targetType, CultureInfo.InvariantCulture),
			};

			private static T ReadEnum(IDataRecord record, int ordinal) => record.GetValue(ordinal) switch
			{
				T value => value,
				null or DBNull when default(T) is null => default,
				_ => throw new InvalidCastException(),
			};

			private static T ReadArray(IDataRecord record, int ordinal) => record.GetValue(ordinal) switch
			{
				T array => array,
				null or DBNull => default,
				_ => throw new InvalidCastException(),
			};
		}
	}
}

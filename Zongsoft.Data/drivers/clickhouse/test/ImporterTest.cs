using System;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;

namespace Zongsoft.Data.ClickHouse.Tests;

public class ImporterTest
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task IndependentImportBorrowsBeforeReadingInputAsync(bool direct)
	{
		await using var accessor = new DataAccessor($"Import{Guid.NewGuid():N}");
		((DataProvider)accessor.Provider).Multiplexer = new Multiplexer();
		await Zongsoft.Data.Tests.ImportFailure.VerifyIndependentLeaseAsync(accessor, direct);
	}

	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	public async Task ImportPreservesOperationAndDisposalFailuresAsync(bool failRead, bool direct)
	{
		await using var accessor = new DataAccessor($"Import{Guid.NewGuid():N}");
		((DataProvider)accessor.Provider).Multiplexer = new Multiplexer();
		await Zongsoft.Data.Tests.ImportFailure.VerifyAsync(accessor, DataType.Int32, failRead, direct);
	}

	// 在产生首批输入前发生故障，禁止访问外部数据库。
	private sealed class Multiplexer : IDataMultiplexer, IDataSource
	{
		public IDataSourceProvider Provider => throw new NotSupportedException();
		public IDataSourceSelector Selector => throw new NotSupportedException();
		public IDataSource GetSource(IDataAccessContextBase context) => this;
		public string Name { get; } = $"Import{Guid.NewGuid():N}";
		public string ConnectionString => throw new NotSupportedException();
		public DataAccessMode Mode { get; set; } = DataAccessMode.All;
		public IDataDriver Driver => ClickHouseDriver.Instance;
		public FeatureCollection Features { get; } = new(ClickHouseDriver.Instance.Features);
		public IDictionary<string, object> Properties { get; } = new Dictionary<string, object>();
		public ValueTask<DataTable> GetSchemaAsync(string name, bool refresh, CancellationToken cancellation = default) => throw new NotSupportedException();
		public bool Equals(IDataSource other) => ReferenceEquals(this, other);
	}
}

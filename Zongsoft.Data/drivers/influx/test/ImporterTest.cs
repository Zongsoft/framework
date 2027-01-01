using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Zongsoft.Data.Influx.Tests;

[Collection("Database")]
public class ImporterTest(DatabaseFixture database)
{
	private readonly DatabaseFixture _database = database;

	[Fact]
	public async Task TestImport()
	{
		const int COUNT = 100;

		if(!Global.IsTestingEnabled)
			return;

		IDataAccessor accessor = _database.Accessor;

		Assert.NotNull(accessor);
		Assert.NotNull(_database.Accessor.Mapping.Entities);
		Assert.NotEmpty(_database.Accessor.Mapping.Entities);
		Assert.True(_database.Accessor.Mapping.Entities.Contains("MachineHistory"));

		var count = await accessor.ImportAsync(Generate(COUNT));
		Assert.Equal(COUNT, count);
	}

	[Fact]
	public async Task TestImportAsync()
	{
		const int COUNT = 100;

		if(!Global.IsTestingEnabled)
			return;

		IDataAccessor accessor = _database.Accessor;

		Assert.NotNull(accessor);
		Assert.NotNull(_database.Accessor.Mapping.Entities);
		Assert.NotEmpty(_database.Accessor.Mapping.Entities);
		Assert.True(_database.Accessor.Mapping.Entities.Contains("MachineHistory"));

		var count = await accessor.ImportAsync(Generate(COUNT));
		Assert.Equal(COUNT, count);
	}

	#region 私有方法
	private static IEnumerable<Models.MachineHistory> Generate(int count = 100)
	{
		for(int i = 0; i < count; i++)
		{
			var failureCode = i > 0 && i % 50 == 0 ? Random.Shared.Next(1, 10) : 0;
			var failureMessage = failureCode > 0 ? $"Message #{Math.Abs(Random.Shared.Next()):X}" : null;

			yield return new Models.MachineHistory()
			{
				MachineId = (uint)(i + 1),
				MetricId = (ulong)Random.Shared.NextInt64(),
				Value = Random.Shared.NextDouble(),
				FailureCode = failureCode,
				FailureMessage = failureMessage,
			};
		}
	}
	#endregion
}

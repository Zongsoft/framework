using System;
using System.Data;
using System.Threading;
using System.Reflection;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.MsSql.Tests;

[Collection(nameof(ImporterAsyncCollection))]
public class ImporterTest
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(5);

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task IndependentImportBorrowsBeforeReadingInputAsync(bool direct)
	{
		await using var accessor = new DataAccessor($"Import{Guid.NewGuid():N}");
		var multiplexer = new Multiplexer();
		((DataProvider)accessor.Provider).Multiplexer = multiplexer;
		multiplexer.GetSource(null).Features.Set<ITransactionFeature>(new TransactionFeature(suppressed: true));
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

	[Fact]
	public async Task PrepareTemporalRowsBeforeOpeningConnectionAsync()
	{
		var entity = new DataEntity(null, $"Importer{Guid.NewGuid():N}");
		entity.Properties.Simplex(nameof(TemporalRow.Day), DataType.Date, true);
		entity.Properties.Simplex(nameof(TemporalRow.Clock), DataType.Time, true);

		var failure = new InvalidOperationException();
		var cancellation = TestContext.Current.CancellationToken;
		Mapping.Default.Entities.Add(entity);

		try
		{
			await using var accessor = new DataAccessor(entity.Name);
			((DataProvider)accessor.Provider).Multiplexer = new Multiplexer();

			using var context = new DataImportContext(accessor, entity.Name, GetRows(), null);
			await using var session = context.Session;
			var importer = new MsSqlImporter();

			var error = await Assert.ThrowsAsync<InvalidOperationException>(() => importer.ImportAsync(context, cancellation).AsTask());

			Assert.Same(failure, error);
			Assert.Null(session.Connection);
		}
		finally
		{
			Mapping.Default.Entities.Remove(entity.QualifiedName);
		}

		IEnumerable<TemporalRow> GetRows()
		{
			yield return new TemporalRow
			{
				Day = new DateOnly(2024, 2, 29),
				Clock = new TimeOnly(23, 59, 59).Add(TimeSpan.FromTicks(1234567)),
			};
			yield return new TemporalRow();

			//源在首批数据准备完成前失败，导入器不应申请数据库连接。
			throw failure;
		}
	}

	private sealed class TemporalRow
	{
		public DateOnly? Day { get; set; }
		public TimeOnly? Clock { get; set; }
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task GetBatchesAsync_AwaitsValidationAndPreservesStructUpdates(bool asynchronousSource)
	{
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var entity = new DataEntity(null, $"Importer{Guid.NewGuid():N}");
		var first = entity.Properties.Simplex(nameof(Row.Value), DataType.Int32, false);
		var second = entity.Properties.Simplex(nameof(Row.Following), DataType.Int32, false);
		var rows = new[] { new Row { Value = 7 } };
		object input = asynchronousSource ? Zongsoft.Collections.Enumerable.EnumerateAsync<Row>(rows) : rows;
		var previous = DataEnvironment.Validators;
		var validations = 0;
		using var cancellation = new CancellationTokenSource();
		var accessor = new DataAccessor(entity.Name);
		Mapping.Default.Entities.Add(entity);

		try
		{
			((DataProvider)accessor.Provider).Multiplexer = new Multiplexer();
			DataEnvironment.Validators = new ValidatorProvider(new Validator(async (context, property, token) =>
			{
				Assert.Same(input, context.Data);
				Assert.Equal(cancellation.Token, token);
				validations++;

				if(ReferenceEquals(first, property))
				{
					entered.TrySetResult();
					await release.Task.WaitAsync(token);
					return new DataValidatorResult { HasValue = true, Value = 41 };
				}

				Assert.Same(second, property);
				Assert.True(release.Task.IsCompletedSuccessfully);
				return default;
			}));

			using var context = new DataImportContext(accessor, entity.Name, input, null);
			await using var session = context.Session;
			var members = new DataImporterBase.MemberCollection
			{
				new(context, first, typeof(Row).GetField(nameof(Row.Value))),
				new(context, second, typeof(Row).GetProperty(nameof(Row.Following))),
			};
			var method = typeof(MsSqlImporter).GetMethod("GetBatchesAsync", BindingFlags.Static | BindingFlags.NonPublic);
			Assert.NotNull(method);

			await using var batches = ((IAsyncEnumerable<DataTable>)method.Invoke(null, [context, members, cancellation.Token])).GetAsyncEnumerator();
			var operation = batches.MoveNextAsync().AsTask();

			try
			{
				await entered.Task.WaitAsync(_timeout);
				Assert.False(operation.IsCompleted);
				Assert.Equal(1, validations);
				release.TrySetResult();

				Assert.True(await operation.WaitAsync(_timeout));
				var table = batches.Current;
				Assert.Equal(2, validations);
				Assert.Equal(2, table.Columns.Count);
				Assert.Equal(typeof(int), table.Columns[nameof(Row.Value)].DataType);
				Assert.Equal(typeof(int), table.Columns[nameof(Row.Following)].DataType);
				Assert.Equal(1, table.Rows.Count);
				Assert.Equal(41, table.Rows[0][nameof(Row.Value)]);
				Assert.Equal(42, table.Rows[0][nameof(Row.Following)]);
				Assert.Equal(7, rows[0].Value);
				Assert.Null(session.Connection);
				Assert.False(await batches.MoveNextAsync());
			}
			finally
			{
				release.TrySetResult();
				await Record.ExceptionAsync(() => operation.WaitAsync(_timeout));
			}
		}
		finally
		{
			DataEnvironment.Validators = previous;

			try
			{
				await ((IAsyncDisposable)accessor).DisposeAsync();
			}
			finally
			{
				Mapping.Default.Entities.Remove(entity.QualifiedName);
			}
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task GetBatchesAsync_BoundsPreparationAndReleasesInput(bool asynchronousSource)
	{
		var entity = new DataEntity(null, $"Importer{Guid.NewGuid():N}");
		var property = entity.Properties.Simplex(nameof(Row.Value), DataType.Int32, false);
		var enumerated = 0;
		var disposed = false;
		var accessor = new DataAccessor(entity.Name);
		Mapping.Default.Entities.Add(entity);

		try
		{
			((DataProvider)accessor.Provider).Multiplexer = new Multiplexer();
			object input = asynchronousSource ? Zongsoft.Collections.Enumerable.EnumerateAsync<Row>(Source()) : Source();
			using var context = new DataImportContext(accessor, entity.Name, input, null);
			await using var session = context.Session;
			var members = new DataImporterBase.MemberCollection
			{
				new(context, property, typeof(Row).GetField(nameof(Row.Value))),
			};
			var method = typeof(MsSqlImporter).GetMethod("GetBatchesAsync", BindingFlags.Static | BindingFlags.NonPublic);
			Assert.NotNull(method);

			await using(var batches = ((IAsyncEnumerable<DataTable>)method.Invoke(null, [context, members, CancellationToken.None])).GetAsyncEnumerator())
			{
				Assert.True(await batches.MoveNextAsync());
				var table = batches.Current;
				Assert.Equal(1024, table.Rows.Count);
				Assert.Equal(1024, enumerated);
				Assert.Equal(0, table.Rows[0][0]);
				Assert.Equal(1023, table.Rows[1023][0]);
				Assert.True(await batches.MoveNextAsync());
				Assert.Same(table, batches.Current);
				Assert.Equal(1024, table.Rows.Count);
				Assert.Equal(2048, enumerated);
				Assert.Equal(1024, table.Rows[0][0]);
				Assert.Null(session.Connection);
			}

			Assert.True(disposed);
			Assert.Equal(2048, enumerated);
		}
		finally
		{
			try
			{
				await ((IAsyncDisposable)accessor).DisposeAsync();
			}
			finally
			{
				Mapping.Default.Entities.Remove(entity.QualifiedName);
			}
		}

		IEnumerable<Row> Source()
		{
			try
			{
				while(enumerated < 3000)
					yield return new Row { Value = enumerated++ };
			}
			finally { disposed = true; }
		}
	}

	private struct Row
	{
		public int Value;
		public int Following { get => this.Value + 1; set { } }
	}

	private sealed class ValidatorProvider(IDataValidator validator) : IDataValidatorProvider
	{
		public IDataValidator GetValidator(IDataAccessContextBase context) => validator;
	}

	private sealed class Validator(Func<DataImportContextBase, IDataEntityProperty, CancellationToken, ValueTask<DataValidatorResult>> callback) : IDataValidator
	{
		public ValueTask<DataValidatorResult> OnImportAsync(DataImportContextBase context, IDataEntityProperty property, CancellationToken cancellation = default) => callback(context, property, cancellation);
		public ValueTask<ICondition> ValidateAsync(IDataAccessContextBase context, ICondition criteria, CancellationToken cancellation = default) => throw new NotSupportedException();
		public ValueTask<DataValidatorResult> OnInsertAsync(IDataMutateContextBase context, IDataEntityProperty property, CancellationToken cancellation = default) => throw new NotSupportedException();
		public ValueTask<DataValidatorResult> OnUpdateAsync(IDataMutateContextBase context, IDataEntityProperty property, CancellationToken cancellation = default) => throw new NotSupportedException();
	}

	private sealed class Multiplexer : IDataMultiplexer
	{
		private readonly IDataSource _source = new Source();
		public IDataSourceProvider Provider => throw new NotSupportedException();
		public IDataSourceSelector Selector => throw new NotSupportedException();
		public IDataSource GetSource(IDataAccessContextBase context) => _source;
	}

	private sealed class Source : IDataSource
	{
		public string Name { get; } = $"Importer{Guid.NewGuid():N}";
		public string ConnectionString => throw new NotSupportedException();
		public DataAccessMode Mode { get; set; } = DataAccessMode.All;
		public IDataDriver Driver => MsSqlDriver.Instance;
		public FeatureCollection Features { get; } = new();
		public IDictionary<string, object> Properties { get; } = new Dictionary<string, object>();
		public ValueTask<DataTable> GetSchemaAsync(string name, bool refresh, CancellationToken cancellation = default) => throw new NotSupportedException();
		public bool Equals(IDataSource other) => ReferenceEquals(this, other);
	}
}

[CollectionDefinition(nameof(ImporterAsyncCollection), DisableParallelization = true)]
public sealed class ImporterAsyncCollection { }

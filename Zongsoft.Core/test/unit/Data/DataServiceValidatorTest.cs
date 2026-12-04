using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.ComponentModel.DataAnnotations;

using Microsoft.Extensions.DependencyInjection;

namespace Zongsoft.Data.Tests;

public class DataServiceValidatorTest
{
	[Theory]
	[InlineData(DataAccessMethod.Insert)]
	[InlineData(DataAccessMethod.Upsert)]
	public async Task CreationRequiresMissingMembers(DataAccessMethod kind)
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<Record>(provider);
		var data = DataDictionary.GetDictionary<Record>(new Dictionary<string, object> { [nameof(Record.Quantity)] = 3 });
		var method = kind == DataAccessMethod.Insert ? DataServiceMethod.Insert() : DataServiceMethod.Upsert();

		var error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(method, data).AsTask());
		Assert.Equal(nameof(Record.Name), error.Name);
		Assert.False(data.Contains(nameof(Record.Name)));
	}

	[Fact]
	public async Task UpdateDistinguishesMissingNullAndInvalidValues()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<Record>(provider);
		var values = new Dictionary<string, object> { [nameof(Record.Quantity)] = 3 };
		var data = DataDictionary.GetDictionary<Record>(values);

		await service.ValidateAsync(DataServiceMethod.Update(), data);
		Assert.Single(values);

		values[nameof(Record.Name)] = null;
		var error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Update(), data).AsTask());
		Assert.Equal(nameof(Record.Name), error.Name);
		Assert.Null(error.Value);

		values.Remove(nameof(Record.Name));
		values[nameof(Record.Quantity)] = null;
		error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Update(), data).AsTask());
		Assert.Equal(nameof(Record.Quantity), error.Name);

		values[nameof(Record.Quantity)] = 0;
		error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Update(), data).AsTask());
		Assert.Equal(nameof(Record.Quantity), error.Name);
		Assert.Equal(0, error.Value);

		values[nameof(Record.Quantity)] = "invalid";
		error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Update(), data).AsTask());
		Assert.Equal(nameof(Record.Quantity), error.Name);
	}

	[Fact]
	public async Task SchemaLimitsValidationAndModelProjection()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<Record>(provider);
		var data = DataDictionary.GetDictionary<Record>(new Dictionary<string, object>
		{
			[nameof(Record.Name)] = "Valid",
			[nameof(Record.Quantity)] = "not a number",
		});

		await service.ValidateAsync(DataServiceMethod.Insert(), data, new TestSchema(nameof(Record.Name)));
		Assert.Equal("not a number", data.GetValue(nameof(Record.Quantity)));
	}

	[Fact]
	public async Task AnonymousAndConvertibleDictionaryInputsUseDeclaredModel()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<Record>(provider);
		await service.ValidateAsync(DataServiceMethod.Insert(), DataDictionary.GetDictionary<Record>(new { Name = "Valid", Quantity = 3 }));
		var data = DataDictionary.GetDictionary<Record>(new Dictionary<string, object> { [nameof(Record.Name)] = "Valid", [nameof(Record.Quantity)] = "3" });
		await service.ValidateAsync(DataServiceMethod.Insert(), data);
		Assert.Equal("3", data.GetValue(nameof(Record.Quantity)));

		var error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Insert(), DataDictionary.GetDictionary<Record>(new { Name = " ", Quantity = 3 })).AsTask());
		Assert.Equal(nameof(Record.Name), error.Name);
	}

	[Fact]
	public async Task GeneratedModelsHonorInheritedAnnotationsAndChangeTracking()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<AbstractRecord>(provider);
		var record = Model.Build<AbstractRecord>();
		record.Quantity = 3;
		var data = DataDictionary.GetDictionary<AbstractRecord>(record);
		await service.ValidateAsync(DataServiceMethod.Update(), data);
		var error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Insert(), data).AsTask());
		Assert.Equal(nameof(AbstractRecord.Name), error.Name);
		record.Name = "Valid";
		await service.ValidateAsync(DataServiceMethod.Insert(), data);

		var contract = Model.Build<IDerivedRecord>();
		contract.Quantity = 3;
		var contractService = new TestService<IDerivedRecord>(provider);
		error = await Assert.ThrowsAsync<DataArgumentException>(() => contractService.ValidateAsync(DataServiceMethod.Insert(), DataDictionary.GetDictionary<IDerivedRecord>(contract)).AsTask());
		Assert.Equal(nameof(IBaseRecord.Name), error.Name);
		contract.Name = "Valid";
		await contractService.ValidateAsync(DataServiceMethod.Insert(), DataDictionary.GetDictionary<IDerivedRecord>(contract));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PublicFieldsUseAnnotations(bool dictionary)
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<FieldRecord>(provider);
		var data = DataDictionary.GetDictionary<FieldRecord>(dictionary ? new Dictionary<string, object>() : new FieldRecord());
		var error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Insert(), data).AsTask());
		Assert.Equal(nameof(FieldRecord.Name), error.Name);
		data.SetValue(nameof(FieldRecord.Name), "Valid");
		await service.ValidateAsync(DataServiceMethod.Insert(), data);
	}

	[Fact]
	public async Task DescriptorExcludedMembersDoNotValidateOrPopulate()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<SelectedRecord>(provider);
		await service.ValidateAsync(DataServiceMethod.Insert(), DataDictionary.GetDictionary<SelectedRecord>(new SelectedRecord { Name = "Valid", Quantity = 3 }));

		var data = DataDictionary.GetDictionary<SelectedRecord>(new { Name = "Valid", Quantity = 3, Ignored = "not a number" });
		await service.ValidateAsync(DataServiceMethod.Insert(), data);
		Assert.Equal("not a number", data.GetValue(nameof(SelectedRecord.Ignored)));
	}

	[Fact]
	public async Task SerializationIgnoredMembersStillValidate()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<SensitiveRecord>(provider);
		var data = DataDictionary.GetDictionary<SensitiveRecord>(new SensitiveRecord());
		var error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Insert(), data).AsTask());
		Assert.Equal(nameof(SensitiveRecord.Secret), error.Name);
		data.SetValue(nameof(SensitiveRecord.Secret), "Test value");
		await service.ValidateAsync(DataServiceMethod.Insert(), data);
	}

	[Fact]
	public async Task ModelRulesCanReportIgnoredMembers()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<IgnoredValidationRecord>(provider);
		var record = new IgnoredValidationRecord { Ignored = "Test value" };
		var error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Insert(), DataDictionary.GetDictionary<IgnoredValidationRecord>(record)).AsTask());
		Assert.Equal(nameof(IgnoredValidationRecord.Ignored), error.Name);
		Assert.Equal(record.Ignored, error.Value);
		Assert.Equal(1, record.Calls);
	}

	[Fact]
	public async Task SchemaIgnoredMembersDoNotValidateOrPopulate()
	{
		var marker = new Marker();
		using var provider = new ServiceCollection().AddSingleton(marker).BuildServiceProvider();
		var service = new TestService<ContextRecord>(provider);
		var data = DataDictionary.GetDictionary<ContextRecord>(new { Name = "Valid", Quantity = "not a number" });
		var schema = new TestSchema(nameof(Record.Name), nameof(Record.Quantity)).Ignore(nameof(Record.Quantity));
		await service.ValidateAsync(DataServiceMethod.Insert(), data, schema);
		Assert.Equal("not a number", data.GetValue(nameof(Record.Quantity)));
		Assert.False(marker.Context.Members.Contains(nameof(Record.Quantity)));
		Assert.True(marker.Context.Members.Contains(nameof(Record.Name)));
		Assert.Equal(1, marker.Calls);
	}

	[Fact]
	public async Task ClosedGenericModelsUseDeclaredAnnotations()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<GenericRecord<string>>(provider);
		var data = DataDictionary.GetDictionary<GenericRecord<string>>(new Dictionary<string, object>());
		var error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Insert(), data).AsTask());
		Assert.Equal(nameof(GenericRecord<>.Value), error.Name);
		data.SetValue(nameof(GenericRecord<>.Value), "Valid");
		await service.ValidateAsync(DataServiceMethod.Insert(), data);
	}

	[Fact]
	public async Task PreparationPrecedesAnnotationsAndReceivesCancellation()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		using var cancellation = new CancellationTokenSource();
		var validator = new TestValidator<Record>();
		var service = new TestService<Record>(provider, validator);
		var data = DataDictionary.GetDictionary<Record>(new Dictionary<string, object> { [nameof(Record.Quantity)] = 3 });
		var calls = 0;
		validator.Prepare = async (dictionary, token) =>
		{
			Assert.Equal(cancellation.Token, token);
			await Task.Yield();
			dictionary.SetValue(nameof(Record.Name), "Prepared");
			calls++;
		};

		await service.ValidateAsync(DataServiceMethod.Insert(), data, cancellation: cancellation.Token);
		Assert.Equal(1, calls);
		Assert.Equal("Prepared", data.GetValue(nameof(Record.Name)));

		cancellation.Cancel();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ValidateAsync(DataServiceMethod.Insert(), data, cancellation: cancellation.Token).AsTask());
		Assert.Equal(1, calls);
	}

	[Fact]
	public async Task StagesShortCircuitAndModelValidationRunsOnce()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<ValidatedRecord>(provider);
		var record = new ValidatedRecord { Quantity = 3, AcceptType = false };
		var data = DataDictionary.GetDictionary<ValidatedRecord>(record);

		await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Insert(), data).AsTask());
		Assert.Equal(0, record.TypeCalls);
		Assert.Equal(0, record.ModelCalls);

		record.Name = "Valid";
		var error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Insert(), data).AsTask());
		Assert.Equal(nameof(ValidatedRecord.AcceptType), error.Name);
		Assert.Equal(1, record.TypeCalls);
		Assert.Equal(0, record.ModelCalls);

		record.AcceptType = true;
		await service.ValidateAsync(DataServiceMethod.Insert(), data);
		Assert.Equal(2, record.TypeCalls);
		Assert.Equal(1, record.ModelCalls);
	}

	[Fact]
	public async Task ModelContextPreservesOriginalDataAndDataService()
	{
		var marker = new Marker();
		using var provider = new ServiceCollection().AddSingleton(marker).BuildServiceProvider();
		var service = new TestService<ContextRecord>(provider);
		var data = DataDictionary.GetDictionary<ContextRecord>(new Dictionary<string, object> { [nameof(Record.Quantity)] = 3 });
		var schema = new TestSchema(nameof(Record.Quantity));
		var options = new DataUpdateOptions();
		await service.ValidateAsync(DataServiceMethod.Update(), data, schema, options);

		Assert.Same(service, marker.Context.DataService);
		Assert.Equal(typeof(ContextRecord), marker.Context.ModelType);
		Assert.Same(data, marker.Context.Data);
		Assert.Equal(nameof(Record.Quantity), Assert.Single(marker.Context.Members));
		Assert.True(marker.Context.Members.Contains(nameof(Record.Quantity)));
		Assert.False(marker.Context.Members.Contains(nameof(Record.Name)));
		Assert.Equal(1, marker.Calls);
		Assert.Null(ModelValidatorContext.GetContext(new ValidationContext(new object())));
	}

	[Fact]
	public async Task BusinessAndModelExceptionsPropagate()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var failure = new InvalidOperationException("Business failure");
		var validator = new TestValidator<Record> { Prepare = (_, _) => throw failure };
		var service = new TestService<Record>(provider, validator);
		var data = DataDictionary.GetDictionary<Record>(new Record { Name = "Valid", Quantity = 3 });
		Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => service.ValidateAsync(DataServiceMethod.Insert(), data).AsTask()));

		var broken = new TestService<BrokenRecord>(provider);
		await Assert.ThrowsAsync<InvalidOperationException>(() => broken.ValidateAsync(DataServiceMethod.Insert(), DataDictionary.GetDictionary<BrokenRecord>(new BrokenRecord())).AsTask());
	}

	[Fact]
	public async Task ConditionValidationRetainsBusinessFilter()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var criteria = Condition.Equal("Id", 7);
		var expected = criteria & Condition.Equal("OwnerId", 11);
		var validator = new TestValidator<Record> { Criteria = expected };
		var service = new TestService<Record>(provider, validator);
		Assert.Same(expected, await validator.ValidateAsync(service, DataServiceMethod.Update(), criteria, new DataUpdateOptions()));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task BatchValidationStopsBeforeConsumingInvalidItem(bool upsert)
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<Record>(provider);
		Record[] records = [new() { Name = "Valid", Quantity = 3 }, new() { Quantity = 4 }, new() { Name = "Unreached", Quantity = 5 }];
		var error = await Assert.ThrowsAsync<DataArgumentException>(() => service.WriteManyAsync(records, upsert).AsTask());
		Assert.Equal(nameof(Record.Name), error.Name);
		Assert.Equal(1, service.Consumed);
	}

	[Fact]
	public async Task RuntimeModelInterfaceIsNotSkippedForUnannotatedContract()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<object>(provider);
		await Assert.ThrowsAsync<InvalidOperationException>(() => service.ValidateAsync(DataServiceMethod.Insert(), DataDictionary.GetDictionary<object>(new BrokenRecord())).AsTask());
	}

	[Fact]
	public async Task ModelFailureKeepsMemberAndValue()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<CrossFieldRecord>(provider);
		var data = DataDictionary.GetDictionary<CrossFieldRecord>(new { Minimum = 5, Maximum = 2 });
		var error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Insert(), data).AsTask());
		Assert.Equal(nameof(CrossFieldRecord.Maximum), error.Name);
		Assert.Equal(2, error.Value);
		await service.ValidateAsync(DataServiceMethod.Update(), DataDictionary.GetDictionary<CrossFieldRecord>(new { Maximum = 2 }));
	}

	[Fact]
	public async Task ConcurrentCallsHaveIndependentContexts()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var validator = new TestValidator<CrossFieldRecord> { Prepare = async (_, _) => await Task.Yield() };
		var service = new TestService<CrossFieldRecord>(provider, validator);
		var operations = new Task[20];

		for(var i = 0; i < operations.Length; i++)
		{
			var record = new CrossFieldRecord { Minimum = i, Maximum = i + 1 };
			operations[i] = service.ValidateAsync(DataServiceMethod.Insert(), DataDictionary.GetDictionary<CrossFieldRecord>(record)).AsTask();
		}

		await Task.WhenAll(operations);
	}

#if NET11_0_OR_GREATER
	[Fact]
	public async Task AsynchronousAttributesAndModelsAreAwaitedOnce()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var service = new TestService<AsyncRecord>(provider);
		var record = new AsyncRecord { Name = "Valid" };
		var data = DataDictionary.GetDictionary<AsyncRecord>(record);
		await service.ValidateAsync(DataServiceMethod.Insert(), data);
		Assert.Equal(1, record.AttributeCalls);
		Assert.Equal(1, record.ModelCalls);

		record.Name = "Invalid";
		var error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Update(), data).AsTask());
		Assert.Equal(nameof(AsyncRecord.Name), error.Name);
		Assert.Equal(2, record.AttributeCalls);
		Assert.Equal(1, record.ModelCalls);
	}

	[Fact]
	public async Task AsynchronousValidationPropagatesCancellation()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		using var cancellation = new CancellationTokenSource();
		var service = new TestService<AsyncRecord>(provider);
		var record = new AsyncRecord { Name = "Valid", Cancellation = cancellation };
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ValidateAsync(DataServiceMethod.Insert(), DataDictionary.GetDictionary<AsyncRecord>(record), cancellation: cancellation.Token).AsTask());
		Assert.Equal(1, record.AttributeCalls);
		Assert.Equal(0, record.ModelCalls);
	}
#endif

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task IndependentModelValidationDoesNotPrepareServiceData(bool asynchronous)
	{
		var engine = new RecordingModelValidator();
		IModelValidator validator = new TestValidator<Record>(engine)
		{
			Prepare = (_, _) => throw new InvalidOperationException("Service preparation must not run."),
		};
		var context = new ModelValidatorContext(typeof(Record), new { Quantity = 3 }) { Members = { nameof(Record.Name), nameof(Record.Quantity) } };
		var results = new List<ValidationResult>();
		var valid = asynchronous ? await validator.TryValidateAsync(context, results, TestContext.Current.CancellationToken) : validator.TryValidate(context, results);
		Assert.False(valid);
		Assert.Equal(nameof(Record.Name), Assert.Single(Assert.Single(results).MemberNames));
		Assert.Equal(asynchronous ? 0 : 1, engine.SynchronousCalls);
		Assert.Equal(asynchronous ? 1 : 0, engine.AsynchronousCalls);
		Assert.Same(context, engine.Context);
		Assert.False(context.Data.Contains(nameof(Record.Name)));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ShortAsynchronousOverloadsPreserveValidationAndCancellation(bool serviceValidator)
	{
		var engine = new RecordingModelValidator();
		var validator = new TestValidator<Record>(engine)
		{
			Prepare = (_, _) => throw new InvalidOperationException("Service preparation must not run."),
		};
		var context = new ModelValidatorContext(typeof(Record), new { Quantity = 3 }) { Members = { nameof(Record.Name) } };
		using var cancellation = new CancellationTokenSource();
		Assert.False(await Validate(cancellation.Token));
		Assert.Equal(0, engine.SynchronousCalls);
		Assert.Equal(1, engine.AsynchronousCalls);
		Assert.Same(context, engine.Context);
		Assert.Equal(cancellation.Token, engine.Cancellation);

		Assert.False(await (serviceValidator ? validator.TryValidateAsync(context) : ((IModelValidator)engine).TryValidateAsync(context)));
		Assert.Equal(default, engine.Cancellation);

		cancellation.Cancel();
		var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Validate(cancellation.Token).AsTask());
		Assert.Equal(cancellation.Token, error.CancellationToken);

		ValueTask<bool> Validate(CancellationToken token) => serviceValidator ? validator.TryValidateAsync(context, token) : ((IModelValidator)engine).TryValidateAsync(context, token);
	}

	[Fact]
	public async Task InjectedValidatorReceivesPreparedDataAndSchema()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		using var cancellation = new CancellationTokenSource();
		var engine = new RecordingModelValidator { Reject = true };
		var schema = new TestSchema(nameof(Record.Quantity));
		var validator = new TestValidator<Record>(engine)
		{
			Prepare = async (data, token) =>
			{
				await Task.Yield();
				data.SetValue(nameof(Record.Name), "Prepared");
				schema.Include(nameof(Record.Name));
			},
		};
		var service = new TestService<Record>(provider, validator);
		var data = DataDictionary.GetDictionary<Record>(new Dictionary<string, object> { [nameof(Record.Quantity)] = 3 });
		var error = await Assert.ThrowsAsync<DataArgumentException>(() => service.ValidateAsync(DataServiceMethod.Update(), data, schema, cancellation: cancellation.Token).AsTask());
		Assert.Equal(nameof(Record.Quantity), error.Name);
		Assert.Equal(3, error.Value);
		Assert.Equal(0, engine.SynchronousCalls);
		Assert.Equal(1, engine.AsynchronousCalls);
		Assert.Equal(cancellation.Token, engine.Cancellation);
		Assert.Same(service, engine.Context.DataService);
		Assert.Same(data, engine.Context.Data);
		Assert.Equal([nameof(Record.Name), nameof(Record.Quantity)], engine.Context.Members.OrderBy(name => name));
		Assert.True(engine.Context.Members.Contains(nameof(Record.Name)));
		Assert.Equal("Prepared", engine.Context.Data.GetValue(nameof(Record.Name)));
	}

	[Fact]
	public async Task CancellationAfterPreparationPreventsModelValidation()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		using var cancellation = new CancellationTokenSource();
		var engine = new RecordingModelValidator();
		var validator = new TestValidator<Record>(engine)
		{
			Prepare = (_, _) => { cancellation.Cancel(); return ValueTask.CompletedTask; },
		};
		var service = new TestService<Record>(provider, validator);
		var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ValidateAsync(DataServiceMethod.Insert(), DataDictionary.GetDictionary<Record>(new Record()), cancellation: cancellation.Token).AsTask());
		Assert.Equal(cancellation.Token, error.CancellationToken);
		Assert.Equal(0, engine.AsynchronousCalls);
	}

	[Fact]
	public async Task DeletionDoesNotValidateModelRules()
	{
		using var provider = new ServiceCollection().BuildServiceProvider();
		var engine = new RecordingModelValidator();
		var prepared = false;
		var validator = new TestValidator<Record>(engine)
		{
			Prepare = (_, _) => { prepared = true; return ValueTask.CompletedTask; },
		};
		var service = new TestService<Record>(provider, validator);
		await service.ValidateAsync(DataServiceMethod.Delete(), DataDictionary.GetDictionary<Record>(new Record()));
		Assert.True(prepared);
		Assert.Equal(0, engine.AsynchronousCalls);
	}

	private sealed class RecordingModelValidator : IModelValidator
	{
		public int SynchronousCalls { get; private set; }
		public int AsynchronousCalls { get; private set; }
		public ModelValidatorContext Context { get; private set; }
		public CancellationToken Cancellation { get; private set; }
		public bool Reject { get; init; }
		public bool TryValidate(ModelValidatorContext context, ICollection<ValidationResult> results = null)
		{
			this.SynchronousCalls++;
			this.Context = context;
			return ModelValidator.Default.TryValidate(context, results);
		}
		public async ValueTask<bool> TryValidateAsync(ModelValidatorContext context, ICollection<ValidationResult> results, CancellationToken cancellation = default)
		{
			await Task.Yield();
			this.AsynchronousCalls++;
			this.Context = context;
			this.Cancellation = cancellation;

			if(!this.Reject)
				return await ModelValidator.Default.TryValidateAsync(context, results, cancellation);

			results?.Add(new ValidationResult("Rejected", [nameof(Record.Quantity)]));
			return false;
		}
	}

	private sealed class TestService<T>(IServiceProvider provider, TestValidator<T> validator = null) : DataServiceBase<T>("Validation", provider, validator ?? new TestValidator<T>())
	{
		public int Consumed { get; private set; }
		public ValueTask ValidateAsync(DataServiceMethod method, IDataDictionary<T> data, ISchema schema = null, IDataMutateOptions options = null, CancellationToken cancellation = default) =>
			this.OnValidateAsync(method, schema, data, options, cancellation);
		public ValueTask<int> WriteManyAsync(T[] records, bool upsert) => upsert ?
			this.UpsertManyAsync(records, new TestSchema(nameof(Record.Name), nameof(Record.Quantity)), TestContext.Current.CancellationToken) :
			this.InsertManyAsync(records, new TestSchema(nameof(Record.Name), nameof(Record.Quantity)), TestContext.Current.CancellationToken);
		protected override ValueTask AuthorizeAsync(DataServiceMethod method, IDataOptions options, CancellationToken cancellation) => ValueTask.CompletedTask;
		protected override ValueTask<int> OnInsertManyAsync(IAsyncEnumerable<IDataDictionary<T>> items, ISchema schema, DataInsertOptions options, CancellationToken cancellation) => this.ConsumeAsync(items, cancellation);
		protected override ValueTask<int> OnUpsertManyAsync(IAsyncEnumerable<IDataDictionary<T>> items, ISchema schema, DataUpsertOptions options, CancellationToken cancellation) => this.ConsumeAsync(items, cancellation);
		private async ValueTask<int> ConsumeAsync(IAsyncEnumerable<IDataDictionary<T>> items, CancellationToken cancellation)
		{
			await foreach(var item in items.WithCancellation(cancellation))
				this.Consumed++;

			return this.Consumed;
		}
	}

	private sealed class TestValidator<T>(IModelValidator validator = null) : DataServiceValidatorBase(validator), IDataServiceValidator<T>
	{
		public Func<IDataDictionary, CancellationToken, ValueTask> Prepare { get; set; }
		public ICondition Criteria { get; init; }
		public ValueTask<ICondition> ValidateAsync(IDataService<T> service, DataServiceMethod method, ICondition criteria, IDataOptions options, CancellationToken cancellation = default) => base.ValidateAsync(service, method, criteria, options, cancellation);
		public ValueTask ValidateAsync(IDataService<T> service, DataServiceMethod method, ISchema schema, IDataDictionary<T> data, IDataMutateOptions options, CancellationToken cancellation = default) => base.ValidateAsync(service, method, schema, data, options, cancellation);
		protected override ValueTask<ICondition> OnValidateAsync(IDataService service, DataServiceMethod method, ICondition criteria, IDataOptions options, CancellationToken cancellation) => ValueTask.FromResult(this.Criteria ?? criteria);
		protected override ValueTask OnValidateAsync(IDataService service, DataServiceMethod method, ISchema schema, IDataDictionary data, IDataMutateOptions options, CancellationToken cancellation) => this.Prepare?.Invoke(data, cancellation) ?? ValueTask.CompletedTask;
	}

	private sealed class TestSchema : ISchema
	{
		private readonly Dictionary<string, SchemaMemberBase> _members = new(StringComparer.OrdinalIgnoreCase);
		public TestSchema(params string[] names)
		{
			foreach(var name in names)
				this.Include(name);
		}
		public string Name => "Validation";
		public string Text => string.Join(',', _members.Keys);
		public Type ModelType => typeof(Record);
		public bool IsEmpty => _members.Count == 0;
		public bool IsReadOnly { get; set; }
		public void Clear() => _members.Clear();
		public bool Contains(string path) => _members.ContainsKey(path);
		public SchemaMemberBase Find(string path) => _members.TryGetValue(path, out var member) ? member : null;
		public ISchema Include(string path) { _members.TryAdd(path, new TestMember(path)); return this; }
		public ISchema Exclude(string path) { _members.Remove(path); return this; }
		public bool Exclude(string path, out SchemaMemberBase member) => _members.Remove(path, out member);
		public TestSchema Ignore(string path) { _members[path] = new TestMember(path, true); return this; }
	}

	private sealed class TestMember(string name, bool ignored = false) : SchemaMemberBase(name)
	{
		public override bool Ignored => ignored;
		public override bool HasChildren => false;
		protected override SchemaMemberBase GetParent() => null;
		protected override void SetParent(SchemaMemberBase parent) { }
		protected override bool TryGetChild(string name, out SchemaMemberBase child) { child = null; return false; }
		protected override void AddChild(SchemaMemberBase child) { }
		protected override void RemoveChild(string name) { }
		protected override void ClearChildren() { }
	}

	public class FieldRecord
	{
		[Required]
		public string Name;
	}

	public class SelectedRecord : Record
	{
		[ModelProperty(Ignored = true)]
		[System.ComponentModel.DataAnnotations.Range(1, 10)]
		public int Ignored { get; set; }
		[Required]
		public string Computed => throw new InvalidOperationException("Computed member must not be read.");
	}

	public class SensitiveRecord
	{
		[System.Text.Json.Serialization.JsonIgnore]
		[Serialization.SerializationMember(Ignored = true)]
		[Required]
		public string Secret { get; set; }
	}

	public class IgnoredValidationRecord : IValidatableObject
	{
		[ModelProperty(Ignored = true)]
		public string Ignored { get; set; }
		public int Calls { get; private set; }
		public IEnumerable<ValidationResult> Validate(ValidationContext context)
		{
			this.Calls++;
			return [new ValidationResult("Model failure", [nameof(this.Ignored)])];
		}
	}

	[Model("GenericRecord")]
	public class GenericRecord<T>
	{
		[Required]
		public T Value { get; set; }
	}

	public class Record
	{
		[Required]
		public string Name { get; set; }
		[System.ComponentModel.DataAnnotations.Range(1, 10)]
		public int Quantity { get; set; }
	}

	public abstract class AbstractBase
	{
		[Required]
		public abstract string Name { get; set; }
	}

	public abstract class AbstractRecord : AbstractBase
	{
		[System.ComponentModel.DataAnnotations.Range(1, 10)]
		public abstract int Quantity { get; set; }
	}

	public interface IBaseRecord
	{
		[Required]
		string Name { get; set; }
	}

	public interface IDerivedRecord : IBaseRecord
	{
		[System.ComponentModel.DataAnnotations.Range(1, 10)]
		int Quantity { get; set; }
	}

	[RecordValidation]
	public class ValidatedRecord : Record, IValidatableObject
	{
		public bool AcceptType { get; set; }
		public int TypeCalls { get; set; }
		public int ModelCalls { get; set; }
		public IEnumerable<ValidationResult> Validate(ValidationContext context)
		{
			this.ModelCalls++;
			return [];
		}
	}

	private sealed class RecordValidationAttribute : ValidationAttribute
	{
		protected override ValidationResult IsValid(object value, ValidationContext context)
		{
			var record = (ValidatedRecord)value;
			record.TypeCalls++;
			return record.AcceptType ? ValidationResult.Success : new ValidationResult("Type failure", [nameof(ValidatedRecord.AcceptType)]);
		}
	}

	private sealed class Marker
	{
		public ModelValidatorContext Context { get; set; }
		public int Calls { get; set; }
	}

	public class ContextRecord : Record, IValidatableObject
	{
		public IEnumerable<ValidationResult> Validate(ValidationContext context)
		{
			var marker = (Marker)context.GetService(typeof(Marker));
			marker.Context = ModelValidatorContext.GetContext(context);
			marker.Calls++;
			return [];
		}
	}

	public class BrokenRecord : IValidatableObject
	{
		public IEnumerable<ValidationResult> Validate(ValidationContext context) => throw new InvalidOperationException("Model failure");
	}

	public class CrossFieldRecord : IValidatableObject
	{
		public int Minimum { get; set; }
		public int Maximum { get; set; }
		public IEnumerable<ValidationResult> Validate(ValidationContext context)
		{
			var writing = ModelValidatorContext.GetContext(context);
			if(writing.Data.Data is CrossFieldRecord)
				Assert.Same(this, writing.Data.Data);

			Assert.Equal(this.Maximum, writing.Data.GetValue(nameof(this.Maximum)));

			if(!writing.Members.Contains(nameof(this.Minimum)) || !writing.Members.Contains(nameof(this.Maximum)))
				yield break;

			if(this.Minimum > this.Maximum)
				yield return new ValidationResult("Invalid bounds", [nameof(this.Maximum)]);
		}
	}

#if NET11_0_OR_GREATER
	public class AsyncRecord : IAsyncValidatableObject
	{
		[AsyncName]
		public string Name { get; set; }
		public int AttributeCalls { get; set; }
		public int ModelCalls { get; set; }
		public CancellationTokenSource Cancellation { get; set; }
		public IEnumerable<ValidationResult> Validate(ValidationContext context) => throw new InvalidOperationException("Synchronous validation must not run.");
		public async IAsyncEnumerable<ValidationResult> ValidateAsync(ValidationContext context, [EnumeratorCancellation] CancellationToken cancellationToken = default)
		{
			await Task.Yield();
			cancellationToken.ThrowIfCancellationRequested();
			this.ModelCalls++;
			yield break;
		}
	}

	private sealed class AsyncNameAttribute : AsyncValidationAttribute
	{
		protected override ValidationResult IsValid(object value, ValidationContext context) => throw new InvalidOperationException("Synchronous attribute must not run.");
		protected override async Task<ValidationResult> IsValidAsync(object value, ValidationContext context, CancellationToken cancellationToken)
		{
			await Task.Yield();
			var record = (AsyncRecord)context.ObjectInstance;
			record.AttributeCalls++;
			record.Cancellation?.Cancel();
			cancellationToken.ThrowIfCancellationRequested();
			return Equals(value, "Valid") ? ValidationResult.Success : new ValidationResult("Attribute failure");
		}
	}
#endif
}

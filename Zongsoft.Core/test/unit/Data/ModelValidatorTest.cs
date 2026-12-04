using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Runtime.CompilerServices;

using Microsoft.Extensions.DependencyInjection;

namespace Zongsoft.Data.Tests;

public class ModelValidatorTest
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task EmptyMembersSkipMemberRulesAndConversion(bool asynchronous)
	{
		var values = new Dictionary<string, object> { ["Name"] = " ", ["Quantity"] = "invalid" };
		var context = new ModelValidatorContext(typeof(DataServiceValidatorTest.Record), values);
		var results = new List<ValidationResult>();
		var valid = asynchronous ? await ModelValidator.Default.TryValidateAsync(context, results, TestContext.Current.CancellationToken) : ModelValidator.Default.TryValidate(context, results);
		Assert.True(valid);
		Assert.Empty(results);
		Assert.Empty(context.Members);
		Assert.Equal("invalid", values["Quantity"]);
		Assert.Null(context.DataService);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task EmptyMembersStillRunTypeAndModelRules(bool asynchronous)
	{
		var record = new DataServiceValidatorTest.ValidatedRecord();
		var context = new ModelValidatorContext(typeof(DataServiceValidatorTest.ValidatedRecord), record);
		var results = new List<ValidationResult>();
		Assert.False(await Check());
		Assert.Equal(nameof(record.AcceptType), Assert.Single(Assert.Single(results).MemberNames));
		Assert.Equal(1, record.TypeCalls);
		Assert.Equal(0, record.ModelCalls);

		results.Clear();
		record.AcceptType = true;
		Assert.True(await Check());
		Assert.Empty(results);
		Assert.Equal(2, record.TypeCalls);
		Assert.Equal(1, record.ModelCalls);

		ValueTask<bool> Check() => asynchronous ? ModelValidator.Default.TryValidateAsync(context, results, TestContext.Current.CancellationToken) : ValueTask.FromResult(ModelValidator.Default.TryValidate(context, results));
	}

	[Fact]
	public void MembersIgnoreCaseAndDoNotOverrideDescriptorExclusions()
	{
		var values = new Dictionary<string, object> { ["Quantity"] = "invalid", ["Ignored"] = "invalid" };
		var context = new ModelValidatorContext(typeof(DataServiceValidatorTest.SelectedRecord), values);
		context.Members.UnionWith(["Ignored", "Unknown"]);
		Assert.True(ModelValidator.Default.TryValidate(context));
		Assert.True(context.Members.Add("quantity"));
		Assert.False(context.Members.Add("QUANTITY"));
		var results = new List<ValidationResult>();
		Assert.False(ModelValidator.Default.TryValidate(context, results));
		Assert.Equal("Quantity", Assert.Single(Assert.Single(results).MemberNames));
		Assert.Equal("invalid", values["Ignored"]);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DataServiceConstructorSuppliesServiceAndStates(bool asynchronous)
	{
		var dependency = new object();
		var marker = new object();
		using var services = new ServiceCollection().AddSingleton(dependency).BuildServiceProvider();
		var service = new ContextService(services);
		var model = new ContextModel();
		var context = new ModelValidatorContext(typeof(ContextModel), model, service)
		{
			Members = { nameof(ContextModel.Value) },
			States = { ["Marker"] = marker },
		};
		var valid = asynchronous ? await ModelValidator.Default.TryValidateAsync(context, TestContext.Current.CancellationToken) : ModelValidator.Default.TryValidate(context);
		Assert.True(valid);
		Assert.Same(context, model.Context);
		Assert.Same(service, model.Context.DataService);
		Assert.Same(service, model.MemberDataService);
		Assert.Same(dependency, model.Service);
		Assert.Same(dependency, model.MemberService);
		Assert.Same(marker, model.Marker);
	}

	[Fact]
	public void ClearingDataServiceDoesNotRetainItsServiceProvider()
	{
		using var services = new ServiceCollection().AddSingleton(new object()).BuildServiceProvider();
		var model = new ContextModel();
		var context = new ModelValidatorContext(typeof(ContextModel), model, new ContextService(services))
		{
			DataService = null,
			Members = { nameof(ContextModel.Value) },
		};
		Assert.True(ModelValidator.Default.TryValidate(context));
		Assert.Null(model.Context.DataService);
		Assert.Null(model.MemberDataService);
		Assert.Null(model.Service);
		Assert.Null(model.MemberService);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DataServiceProviderTakesPrecedenceForMemberAndModelRules(bool useDataService)
	{
		var independent = new object();
		var scoped = new object();
		using var independentProvider = new ServiceCollection().AddSingleton(independent).BuildServiceProvider();
		using var scopedProvider = new ServiceCollection().AddSingleton(scoped).BuildServiceProvider();
		var service = useDataService ? new ContextService(scopedProvider) : null;
		var model = new ContextModel();
		var context = new ModelValidatorContext(typeof(ContextModel), model, independentProvider)
		{
			DataService = service,
			Members = { nameof(ContextModel.Value) },
		};
		Assert.True(await ModelValidator.Default.TryValidateAsync(context, TestContext.Current.CancellationToken));
		Assert.Same(service, model.Context.DataService);
		Assert.Same(service, model.MemberDataService);
		Assert.Same(useDataService ? scoped : independent, model.Service);
		Assert.Same(model.Service, model.MemberService);

		var other = new ContextModel();
		var otherContext = new ModelValidatorContext(typeof(ContextModel), other, independentProvider) { Members = { nameof(ContextModel.Value) } };
		Assert.True(ModelValidator.Default.TryValidate(otherContext));
		Assert.Same(independent, other.Service);
		Assert.Same(independent, other.MemberService);
		Assert.Null(other.Context.DataService);
		Assert.Null(other.MemberDataService);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DictionaryProjectionOnlyPopulatesSelectedMembers(bool empty)
	{
		var values = new Dictionary<string, object> { [nameof(ProjectionModel.Name)] = "Provided", [nameof(ProjectionModel.Quantity)] = "invalid" };
		var context = new ModelValidatorContext(typeof(ProjectionModel), values);

		if(!empty)
			context.Members.Add(nameof(ProjectionModel.Name));

		Assert.True(await ModelValidator.Default.TryValidateAsync(context, TestContext.Current.CancellationToken));
		var model = Assert.IsType<ProjectionModel>(context.States["Model"]);
		Assert.Equal(empty ? null : "Provided", model.Name);
		Assert.Equal(0, model.Quantity);
		Assert.Equal(2, values.Count);
		Assert.Equal("Provided", values[nameof(ProjectionModel.Name)]);
		Assert.Equal("invalid", values[nameof(ProjectionModel.Quantity)]);
		Assert.Same(values, context.Data.Data);
	}

	public class ProjectionModel : IValidatableObject
	{
		[Required]
		public string Name { get; set; }
		public int Quantity { get; set; }
		public IEnumerable<ValidationResult> Validate(ValidationContext context)
		{
			ModelValidatorContext.GetContext(context).States["Model"] = this;
			return [];
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task IndependentValidationCollectsMemberFailures(bool asynchronous)
	{
		var context = new ModelValidatorContext(typeof(DataServiceValidatorTest.Record), new { Name = " ", Quantity = 0 }) { Members = { "Name", "Quantity" } };
		var results = new List<ValidationResult>();
		IModelValidator validator = ModelValidator.Default;
		var valid = asynchronous ? await validator.TryValidateAsync(context, results, TestContext.Current.CancellationToken) : validator.TryValidate(context, results);
		Assert.False(valid);
		Assert.Equal(["Name", "Quantity"], results.SelectMany(result => result.MemberNames).OrderBy(name => name));
		Assert.Equal(" ", context.Data.GetValue("Name"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExplicitMembersDistinguishMissingAndNullValues(bool asynchronous)
	{
		var values = new Dictionary<string, object> { ["Quantity"] = "3" };
		var context = new ModelValidatorContext(typeof(DataServiceValidatorTest.Record), values) { Members = { "Quantity" } };
		Assert.True(await Check());
		Assert.Single(values);
		Assert.Equal("3", values["Quantity"]);

		context.Members.Add("Name");
		Assert.False(await Check());
		context.Members.Remove("Name");
		Assert.True(await Check());
		values["Quantity"] = null;
		Assert.False(await Check());

		ValueTask<bool> Check() => asynchronous ? ModelValidator.Default.TryValidateAsync(context, TestContext.Current.CancellationToken) : ValueTask.FromResult(ModelValidator.Default.TryValidate(context));
	}

	[Fact]
	public async Task StandardExceptionsPreserveMembersAndOriginalValues()
	{
		var context = new ModelValidatorContext(typeof(DataServiceValidatorTest.Record), new { Name = "Valid", Quantity = "invalid" }) { Members = { "Name", "Quantity" } };
		var synchronous = Assert.Throws<ValidationException>(() => ModelValidator.Default.Validate(context));
		var asynchronous = await Assert.ThrowsAsync<ValidationException>(() => ModelValidator.Default.ValidateAsync(context, TestContext.Current.CancellationToken).AsTask());
		Assert.Equal("Quantity", Assert.Single(synchronous.ValidationResult.MemberNames));
		Assert.Equal("Quantity", Assert.Single(asynchronous.ValidationResult.MemberNames));
		Assert.Equal("invalid", synchronous.Value);
		Assert.Equal("invalid", asynchronous.Value);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task UnnamedAttributeFailuresRetainTheirMemberName(bool asynchronous)
	{
		var context = new ModelValidatorContext(typeof(MemberModel), new MemberModel()) { Members = { nameof(MemberModel.Name) } };
		var results = new List<ValidationResult>();
		var valid = asynchronous ? await ModelValidator.Default.TryValidateAsync(context, results, TestContext.Current.CancellationToken) : ModelValidator.Default.TryValidate(context, results);
		Assert.False(valid);
		Assert.Equal(nameof(MemberModel.Name), Assert.Single(Assert.Single(results).MemberNames));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RuntimeRulesReceiveIndependentContextAndServices(bool useDataServiceOverload)
	{
		var marker = new object();
		using var services = new ServiceCollection().AddSingleton(marker).BuildServiceProvider();
		var record = new ContextModel();
		var context = new ModelValidatorContext(typeof(object), record, services);
		context.States["Marker"] = marker;
		Assert.True(await ModelValidator.Default.TryValidateAsync(context, TestContext.Current.CancellationToken));
		Assert.Same(context, record.Context);
		Assert.Same(marker, record.Marker);
		Assert.Same(marker, record.Service);
		Assert.Null(ModelValidatorContext.GetContext(new ValidationContext(record)));

		var other = new ContextModel();
		var otherContext = useDataServiceOverload ? new ModelValidatorContext(typeof(ContextModel), other, dataService: null) : new ModelValidatorContext(typeof(ContextModel), other, serviceProvider: null);
		Assert.True(ModelValidator.Default.TryValidate(otherContext));
		Assert.NotSame(record.Context, other.Context);
		Assert.Null(other.Context.DataService);
		Assert.Null(other.Marker);
		Assert.Null(other.Service);
	}

	public class ContextModel : IValidatableObject
	{
		[ServicesValidation]
		public string Value { get; set; }
		public object MemberService { get; set; }
		public IDataService MemberDataService { get; set; }
		public ModelValidatorContext Context { get; private set; }
		public object Marker { get; private set; }
		public object Service { get; private set; }
		public IEnumerable<ValidationResult> Validate(ValidationContext context)
		{
			this.Context = ModelValidatorContext.GetContext(context);
			this.Marker = context.Items.TryGetValue("Marker", out var marker) ? marker : null;
			this.Service = context.GetService(typeof(object));
			return [];
		}
	}

	private sealed class ContextService(IServiceProvider services) : DataServiceBase<ContextModel>("Context", services);

	private sealed class ServicesValidationAttribute : ValidationAttribute
	{
		protected override ValidationResult IsValid(object value, ValidationContext context)
		{
			var model = (ContextModel)context.ObjectInstance;
			model.MemberService = context.GetService(typeof(object));
			model.MemberDataService = ModelValidatorContext.GetContext(context).DataService;
			return ValidationResult.Success;
		}
	}

	public class MemberModel
	{
		[MemberValidation]
		public string Name { get; set; }
	}

	private sealed class MemberValidationAttribute : ValidationAttribute
	{
		protected override ValidationResult IsValid(object value, ValidationContext context) => new("Member failure");
	}

#if NET11_0_OR_GREATER
	[Fact]
	public async Task UnannotatedModelUsesTheRequestedValidationInterface()
	{
		var model = new AsyncModel();
		var context = new ModelValidatorContext(typeof(AsyncModel), model);
		Assert.True(ModelValidator.Default.TryValidate(context));
		Assert.Equal(1, model.SynchronousCalls);
		Assert.Equal(0, model.AsynchronousCalls);
		Assert.True(await ModelValidator.Default.TryValidateAsync(context, TestContext.Current.CancellationToken));
		Assert.Equal(1, model.SynchronousCalls);
		Assert.Equal(1, model.AsynchronousCalls);

		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ModelValidator.Default.TryValidateAsync(context, cancellation.Token).AsTask());
		Assert.Equal(1, model.AsynchronousCalls);
	}

	public class AsyncModel : IAsyncValidatableObject
	{
		public int SynchronousCalls { get; private set; }
		public int AsynchronousCalls { get; private set; }
		public IEnumerable<ValidationResult> Validate(ValidationContext context)
		{
			this.SynchronousCalls++;
			return [];
		}
		public async IAsyncEnumerable<ValidationResult> ValidateAsync(ValidationContext context, [EnumeratorCancellation] CancellationToken cancellationToken = default)
		{
			await Task.Yield();
			cancellationToken.ThrowIfCancellationRequested();
			this.AsynchronousCalls++;
			yield break;
		}
	}
#endif
}

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;

using Zongsoft.Data;

namespace Zongsoft.Web.Tests;

public class ServiceControllerValidationTest
{
	[Theory]
	[InlineData("PATCH", "/validation/1", "{\"quantity\":2}", false, 204, 1)]
	[InlineData("PATCH", "/validation/1", "{\"quantity\":0}", false, 400, 0)]
	[InlineData("PATCH", "/validation/1", "{\"quantity\":\"invalid\"}", false, 400, 0)]
	[InlineData("PATCH", "/validation/1", "", false, 400, 0)]
	[InlineData("POST", "/validation", "{\"name\":\"Valid\",\"quantity\":2}", false, 201, 1)]
	[InlineData("PUT", "/validation", "{\"name\":\"Valid\",\"quantity\":2}", false, 200, 1)]
	[InlineData("POST", "/validation", "{\"quantity\":2}", false, 400, 0)]
	[InlineData("PUT", "/validation", "{\"quantity\":2}", false, 400, 0)]
	[InlineData("PATCH", "/Validation/1/BatchValidation", "[{\"quantity\":2}]", false, 204, 1)]
	[InlineData("PATCH", "/Validation/1/BatchValidation", "[{\"quantity\":0}]", false, 400, 0)]
	[InlineData("POST", "/Validation/1/BatchValidation", "[{\"quantity\":2}]", false, 400, 0)]
	[InlineData("PUT", "/Validation/1/BatchValidation", "[{\"quantity\":2}]", false, 400, 0)]
	[InlineData("POST", "/Validation/1/BatchValidation", "[{\"name\":\"Valid\",\"quantity\":2}]", false, 201, 1)]
	[InlineData("PUT", "/Validation/1/BatchValidation", "[{\"name\":\"Valid\",\"quantity\":2}]", false, 200, 1)]
	[InlineData("PATCH", "/validation/1", "{\"quantity\":2}", true, 400, 0)]
	[InlineData("PATCH", "/validation/1", "{\"name\":\"Valid\",\"quantity\":2}", true, 204, 1)]
	[InlineData("PATCH", "/validation/1/async", "{\"name\":\"Valid\",\"quantity\":2}", false, 204, 1)]
	[InlineData("PATCH", "/validation/1/async", "{\"quantity\":0}", false, 400, 0)]
	[InlineData("PATCH", "/validation/1/async", "{\"quantity\":2}", true, 400, 0)]
	[InlineData("PATCH", "/validation/1/async", "{\"quantity\":2}", false, 204, 1)]
	[InlineData("PATCH", "/validation/1/async", "{\"quantity\":\"invalid\"}", false, 400, 0)]
	[InlineData("PATCH", "/validation/1/async", "", false, 400, 0)]
	[InlineData("PATCH", "/validation/1/async", "{\"name\":\"Valid\",\"quantity\":2}", true, 204, 1)]
	[InlineData("PATCH", "/plain-validation/1/standard", "{\"quantity\":2}", false, 400, 0)]
	[InlineData("PATCH", "/plain-validation/1/standard", "{\"name\":\"Valid\",\"quantity\":2}", false, 204, 1)]
	[InlineData("PATCH", "/plain-validation/1", "{\"quantity\":2}", false, 204, 1)]
	[InlineData("PATCH", "/plain-validation/1", "{\"quantity\":0}", false, 400, 0)]
	[InlineData("PATCH", "/plain-validation/1", "{\"quantity\":\"invalid\"}", false, 400, 0)]
	[InlineData("PATCH", "/plain-validation/1", "{\"quantity\":", false, 400, 0)]
	[InlineData("PATCH", "/plain-validation/1", "", false, 400, 0)]
	[InlineData("PATCH", "/plain-validation/1", "{\"quantity\":2}", true, 400, 0)]
	[InlineData("PATCH", "/plain-validation/1", "{\"name\":\"Valid\",\"quantity\":2}", true, 204, 1)]
	[InlineData("PATCH", "/plain-validation/1/async", "{\"quantity\":2}", false, 204, 1)]
	[InlineData("PATCH", "/plain-validation/1/async", "{\"quantity\":0}", false, 400, 0)]
	[InlineData("PATCH", "/plain-validation/1/async", "{\"quantity\":\"invalid\"}", false, 400, 0)]
	[InlineData("PATCH", "/plain-validation/1/async", "{\"quantity\":", false, 400, 0)]
	[InlineData("PATCH", "/plain-validation/1/async", "", false, 400, 0)]
	[InlineData("PATCH", "/plain-validation/1/async", "{\"quantity\":2}", true, 400, 0)]
	[InlineData("PATCH", "/plain-validation/1/async", "{\"name\":\"Valid\",\"quantity\":2}", true, 204, 1)]
	public async Task HttpWritesRespectTheServiceValidationScope(string method, string path, string json, bool legacy, int status, int writes)
	{
		await using var app = CreateApplication(legacy);
		await app.StartAsync(TestContext.Current.CancellationToken);
		using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
		using var request = new HttpRequestMessage(new HttpMethod(method), path)
		{
			Content = new StringContent(json, Encoding.UTF8, "application/json"),
		};
		using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
		Assert.True(status == (int)response.StatusCode, $"Expected {status}, received {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
		Assert.Equal(writes, app.Services.GetRequiredService<ValidationService>().Writes);
	}

	[Theory]
	[InlineData("/validation/1")]
	[InlineData("/validation/1/async")]
	[InlineData("/plain-validation/1")]
	[InlineData("/plain-validation/1/async")]
	public async Task LegacyValidationPreservesTheConfiguredInvalidResponse(string path)
	{
		await using var app = CreateApplication(true, 409);
		await app.StartAsync(TestContext.Current.CancellationToken);
		using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
		using var content = new StringContent("{\"quantity\":2}", Encoding.UTF8, "application/json");
		using var response = await client.PatchAsync(path, content, TestContext.Current.CancellationToken);
		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.Equal(0, app.Services.GetRequiredService<ValidationService>().Writes);
	}

	[Theory]
	[InlineData(false, "/validation/1")]
	[InlineData(false, "/validation/1/async")]
	[InlineData(false, "/plain-validation/1")]
	[InlineData(false, "/plain-validation/1/async")]
	[InlineData(true, "/validation/1")]
	[InlineData(true, "/validation/1/async")]
	[InlineData(true, "/plain-validation/1")]
	[InlineData(true, "/plain-validation/1/async")]
	public async Task BindingErrorsRemainRejectedWhenAutomaticResponsesAreDisabled(bool legacy, string path)
	{
		await using var app = CreateApplication(legacy, suppressModelStateInvalidFilter: true);
		await app.StartAsync(TestContext.Current.CancellationToken);
		using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
		using var content = new StringContent("{\"quantity\":\"invalid\"}", Encoding.UTF8, "application/json");
		using var response = await client.PatchAsync(path, content, TestContext.Current.CancellationToken);
		Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
		Assert.Equal(0, app.Services.GetRequiredService<ValidationService>().Writes);
	}

	[Theory]
	[InlineData("/validation/1")]
	[InlineData("/validation/1/async")]
	[InlineData("/plain-validation/1")]
	[InlineData("/plain-validation/1/async")]
	public async Task LegacyModelValidationRemainsEffectiveWithoutAutomaticResponses(string path)
	{
		await using var app = CreateApplication(true, suppressModelStateInvalidFilter: true);
		await app.StartAsync(TestContext.Current.CancellationToken);
		using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
		using var content = new StringContent("{\"quantity\":2}", Encoding.UTF8, "application/json");
		using var response = await client.PatchAsync(path, content, TestContext.Current.CancellationToken);
		Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
		Assert.Equal(0, app.Services.GetRequiredService<ValidationService>().Writes);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AwaitableCheckHonorsCancellation(bool ordinaryController)
	{
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();
		var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ordinaryController ?
			new PlainValidationController(null).UpdateAwaitableAsync("1", null, cancellation.Token).AsTask() :
			new ValidationController().UpdateValidatedAsync("1", null, cancellation.Token).AsTask());
		Assert.Equal(cancellation.Token, error.CancellationToken);
	}

	private static WebApplication CreateApplication(bool legacy, int invalidStatus = 400, bool suppressModelStateInvalidFilter = false)
	{
		var builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();
		builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
		builder.Services.AddSingleton(services => new ValidationService(services, legacy));
		builder.Services.AddControllers(options =>
		{
			options.InputFormatters.RemoveType<SystemTextJsonInputFormatter>();
			options.InputFormatters.Add(new Formatters.JsonInputFormatter());
			options.Filters.Add(new Filters.ExceptionFilter());
		}).AddApplicationPart(typeof(ValidationController).Assembly).ConfigureApiBehaviorOptions(options =>
		{
			options.SuppressModelStateInvalidFilter = suppressModelStateInvalidFilter;
			options.InvalidModelStateResponseFactory = context => new ObjectResult(context.ModelState.Keys) { StatusCode = invalidStatus };
		});
		var app = builder.Build();
		app.MapControllers();
		return app;
	}
}

public abstract class ValidationRecord
{
	[Required]
	public abstract string Name { get; set; }
	[System.ComponentModel.DataAnnotations.Range(1, 10)]
	public abstract int Quantity { get; set; }
}

public class ValidationService : DataServiceBase<ValidationRecord>
{
	public ValidationService(IServiceProvider services, bool legacy) : base("ValidationRecord", services, DataServiceMutability.All)
	{
		this.Validator = legacy ? new LegacyValidator() : new RecordValidator();
	}

	public int Writes { get; private set; }

	public async ValueTask<int> WriteAsync(ValidationRecord model, DataServiceMethod method, CancellationToken cancellation)
	{
		await this.OnValidateAsync(method, null, DataDictionary.GetDictionary<ValidationRecord>(model), method.IsUpdate ? new DataUpdateOptions() : new DataInsertOptions(), cancellation);
		return ++this.Writes;
	}

	private sealed class RecordValidator : IDataServiceValidator<ValidationRecord>, Data.IModelValidator
	{
		public bool TryValidate(ModelValidatorContext context, ICollection<ValidationResult> results = null) => Data.ModelValidator.Default.TryValidate(context, results);
		public ValueTask<bool> TryValidateAsync(ModelValidatorContext context, ICollection<ValidationResult> results, CancellationToken cancellation = default) => Data.ModelValidator.Default.TryValidateAsync(context, results, cancellation);
		public ValueTask<ICondition> ValidateAsync(IDataService<ValidationRecord> service, DataServiceMethod method, ICondition criteria, IDataOptions options, CancellationToken cancellation = default) => this.ValidateAsync((IDataService)service, method, criteria, options, cancellation);
		public ValueTask ValidateAsync(IDataService<ValidationRecord> service, DataServiceMethod method, ISchema schema, IDataDictionary<ValidationRecord> data, IDataMutateOptions options, CancellationToken cancellation = default) => this.ValidateAsync((IDataService)service, method, schema, data, options, cancellation);
		public ValueTask<ICondition> ValidateAsync(IDataService service, DataServiceMethod method, ICondition criteria, IDataOptions options, CancellationToken cancellation = default) => ValueTask.FromResult(criteria);
		public async ValueTask ValidateAsync(IDataService service, DataServiceMethod method, ISchema schema, IDataDictionary data, IDataMutateOptions options, CancellationToken cancellation = default)
		{
			cancellation.ThrowIfCancellationRequested();
			var context = new ModelValidatorContext(typeof(ValidationRecord), data, service);

			foreach(var property in Data.Model.GetDescriptor<ValidationRecord>().Properties)
			{
				if((schema == null || schema.Find(property.Name) is { Ignored: false }) && (!method.IsUpdate || data.Contains(property.Name)))
					context.Members.Add(property.Name);
			}

			var results = new List<ValidationResult>();

			if(!await this.TryValidateAsync(context, results, cancellation))
			{
				var error = results[0];
				var member = error.MemberNames.FirstOrDefault() ?? string.Empty;
				data.TryGetValue(member, out object value);
				throw new DataArgumentException(member, value, error.ErrorMessage);
			}
		}
	}

	private sealed class LegacyValidator : IDataServiceValidator<ValidationRecord>
	{
		public ValueTask<ICondition> ValidateAsync(IDataService<ValidationRecord> service, DataServiceMethod method, ICondition criteria, IDataOptions options, CancellationToken cancellation = default) => ValueTask.FromResult(criteria);
		public ValueTask ValidateAsync(IDataService<ValidationRecord> service, DataServiceMethod method, ISchema schema, IDataDictionary<ValidationRecord> data, IDataMutateOptions options, CancellationToken cancellation = default) => ValueTask.CompletedTask;
		public ValueTask<ICondition> ValidateAsync(IDataService service, DataServiceMethod method, ICondition criteria, IDataOptions options, CancellationToken cancellation = default) => ValueTask.FromResult(criteria);
		public ValueTask ValidateAsync(IDataService service, DataServiceMethod method, ISchema schema, IDataDictionary data, IDataMutateOptions options, CancellationToken cancellation = default) => ValueTask.CompletedTask;
	}

}

[Area("Validation")]
[Route("validation")]
public class ValidationController : ServiceController<ValidationRecord, ValidationService>
{
	[HttpPatch("{key}/async")]
	public async ValueTask<IActionResult> UpdateValidatedAsync(string key, [FromBody, ModelBinder(typeof(Binders.DeferredValidationBinder))] ValidationRecord model, CancellationToken cancellation)
	{
		var (valid, result) = await this.TryValidateModelAsync(model, cancellation);
		if(!valid)
			return result;

		await this.OnUpdateAsync(key, model, null, cancellation);
		return this.NoContent();
	}

	protected override bool CanUpsert => true;
	protected override ValueTask<int> OnCreateAsync(ValidationRecord model, IEnumerable<KeyValuePair<string, object>> parameters, CancellationToken cancellation = default) => this.DataService.WriteAsync(model, DataServiceMethod.Insert(), cancellation);
	protected override ValueTask<int> OnUpsertAsync(ValidationRecord model, IEnumerable<KeyValuePair<string, object>> parameters, CancellationToken cancellation = default) => this.DataService.WriteAsync(model, DataServiceMethod.Upsert(), cancellation);
	protected override ValueTask<int> OnUpdateAsync(string key, ValidationRecord model, IEnumerable<KeyValuePair<string, object>> parameters, CancellationToken cancellation = default) => this.DataService.WriteAsync(model, DataServiceMethod.Update(), cancellation);
}

[Route("plain-validation")]
public class PlainValidationController(ValidationService service) : ControllerBase
{
	[HttpPatch("{key}")]
	public async ValueTask<IActionResult> UpdateAsync(string key, [FromBody, ModelBinder(typeof(Binders.DeferredValidationBinder))] ValidationRecord model, CancellationToken cancellation)
	{
		if(!this.TryValidateModel(model, service, out var result))
			return result;

		await service.WriteAsync(model, DataServiceMethod.Update(), cancellation);
		return this.NoContent();
	}

	[HttpPatch("{key}/async")]
	public async ValueTask<IActionResult> UpdateAwaitableAsync(string key, [FromBody, ModelBinder(typeof(Binders.DeferredValidationBinder))] ValidationRecord model, CancellationToken cancellation)
	{
		var (valid, result) = await this.TryValidateModelAsync(model, service, cancellation);
		if(!valid)
			return result;

		await service.WriteAsync(model, DataServiceMethod.Update(), cancellation);
		return this.NoContent();
	}

	[HttpPatch("{key}/standard")]
	public async ValueTask<IActionResult> UpdateStandardAsync(string key, [FromBody] ValidationRecord model, CancellationToken cancellation)
	{
		if(!this.TryValidateModel(model, service, out var result))
			return result;

		await service.WriteAsync(model, DataServiceMethod.Update(), cancellation);
		return this.NoContent();
	}
}

[Area("Validation")]
public class BatchValidationController : SubserviceController<ValidationRecord, ValidationService>
{
	protected override bool CanUpsert => true;
	protected override ValueTask<int> OnCreateAsync(string key, IEnumerable<ValidationRecord> data, IEnumerable<KeyValuePair<string, object>> parameters, CancellationToken cancellation = default) => this.WriteAsync(data, DataServiceMethod.InsertMany(), cancellation);
	protected override ValueTask<int> OnUpsertAsync(string key, IEnumerable<ValidationRecord> data, IEnumerable<KeyValuePair<string, object>> parameters, CancellationToken cancellation = default) => this.WriteAsync(data, DataServiceMethod.UpsertMany(), cancellation);
	protected override ValueTask<int> OnUpdateAsync(string key, IEnumerable<ValidationRecord> data, IEnumerable<KeyValuePair<string, object>> parameters, CancellationToken cancellation = default) => this.WriteAsync(data, DataServiceMethod.Update(), cancellation);

	private async ValueTask<int> WriteAsync(IEnumerable<ValidationRecord> data, DataServiceMethod method, CancellationToken cancellation)
	{
		var count = 0;
		foreach(var item in data)
			count += await this.DataService.WriteAsync(item, method, cancellation);
		return count;
	}
}

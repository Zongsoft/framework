# Zongsoft.Web Web Library

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Web)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Web)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## Overview

[**Z**ongsoft.**W**eb](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Web) is the _**W**eb_ library in the [_**Z**ongsoft_](https://github.com/Zongsoft/framework) open-source framework. It provides functionality for [_ASP.NET_](https://learn.microsoft.com/aspnet) application development.

It is the framework's ASP.NET Core integration layer: service-oriented controllers, model binding and JSON formatting, credential authentication, controller metadata, file endpoints, SignalR discovery, and multi-site configuration. Add [Zongsoft.Plugins.Web](../Zongsoft.Plugins.Web/README.md) when the application is assembled from plugin manifests.

## Concepts

- A **service controller** projects an `IDataService<TModel>` as HTTP operations while retaining filtering, sorting, paging, validation, and authorization semantics.
- A **controller descriptor** gives tooling a stable view of modules, services, routes, operations, and parameters derived from MVC's application model.
- A **binder** converts compact HTTP values such as ranges, mixtures, booleans, paging, and sorting into framework abstractions.
- A **site** describes a logical web site and its hosts; it is configuration metadata, not another ASP.NET server.

See the [ASP.NET Core MVC overview](https://learn.microsoft.com/aspnet/core/mvc/overview) for the underlying request model.

## Installation

```shell
dotnet add package Zongsoft.Web
```

`Zongsoft.Web` 8.3.0 requires `Zongsoft.Core` 8.8.0 or later. Bulk deletion calls the transaction completion API. Update the Web and Core assemblies loaded by the host together. Plugin-based web hosts also require `Zongsoft.Plugins.Web` 8.2.0 or later.

## Real Controller: Discussions Forums

[ForumController](../../discussions/api/Controllers/ForumController.cs) exposes the forum domain service over HTTP. This excerpt contains its declaration and moderator-query action, not invented models or the complete source file:

```csharp
[ControllerName("Forums")]
public class ForumController : ServiceController<Forum, ForumService>
{
	[ActionName("Moderators")]
	[HttpGet("{id}/[action]")]
	public IAsyncEnumerable<UserProfile> GetModerators(ushort id, CancellationToken cancellation = default)
	{
		return this.DataService.GetModeratorsAsync(id, this.Request.Headers.GetDataSchema(), cancellation);
	}
}
```

Models come from [Discussions Models](../../discussions/src/Models/) and the service from [ForumService](../../discussions/src/Services/ForumService.cs). The base provides standard operations according to service capabilities; the derived controller adds forum-specific actions. `GetDataSchema()` passes the request schema to the service.

Deploy the complete domain and Web plugins and configure data, security and site dependencies before calling these actions; do not construct drivers in controllers. See the [real Plugins.Web use case](../Zongsoft.Plugins.Web/README.md) for composition and request templates.

💡 Final routes combine module ownership, `ControllerName`, the base `[area]/[controller]` route and action templates. Use source, existing [.http requests](../../discussions/docs/http/forum.http) and host descriptors instead of inventing a product API.

## HTTP Conventions

Standard service write actions support explicit model-validation ownership (Zongsoft.Core 8.8.0 or later). When the service validator implements both `IDataServiceValidator` and `Zongsoft.Data.IModelValidator`, the service validates model rules after preparing the write; otherwise MVC validates the model. Partial writes can use `ModelValidatorContext.Members` to explicitly select the members to validate. JSON syntax, conversion, and required-body binding errors remain effective. Derived controllers can use `TryValidateModel(model, out result)` or await `TryValidateModelAsync(model, cancellation)`, which returns `(IsValid, Result)`. The awaitable helper completes synchronously by default; asynchronous model rules execute during the service write. A successful helper result permits the service call and does not mean deferred rules have already run. These helpers do not suppress validation before an action; standard service write actions already configure their body parameters for deferred validation.

An ordinary `ControllerBase` controller can call the `WebUtility` extensions `this.TryValidateModel(model, service, out result)` or `this.TryValidateModelAsync(model, service, cancellation)`, passing the `IDataService` that performs the write. A null service or a validator that does not implement `Zongsoft.Data.IModelValidator` uses MVC validation. Invalid input uses `ApiBehaviorOptions.InvalidModelStateResponseFactory`, or returns 422 when the automatic model-state filter is suppressed.

To defer automatic object validation for a new action, annotate its body parameter with `[FromBody, ModelBinder(typeof(DeferredValidationBinder))]`. Import `Zongsoft.Web` and `Zongsoft.Web.Binders` for the extensions and public binder; no additional binder provider registration is needed. In this example, `Product` is an application model and `_service` is an injected `IDataService<Product>`:

```csharp
[HttpPatch("{key}")]
public async ValueTask<IActionResult> UpdateAsync(string key, [FromBody, ModelBinder(typeof(DeferredValidationBinder))] Product model, CancellationToken cancellation)
{
	var (valid, result) = await this.TryValidateModelAsync(model, _service, cancellation);
	if(!valid)
		return result;

	return await _service.UpdateAsync(key, model, cancellation) > 0 ? this.NoContent() : this.NotFound();
}
```

Additional actions on a derived `ServiceController` also require the parameter annotation. They can then use the inherited shorter helpers `TryValidateModel(model, out result)` or `TryValidateModelAsync(model, cancellation)`. Parameters without this binder retain MVC automatic validation. JSON syntax, conversion, and required-body errors remain effective.

`DeferredValidationBinder` supports request bodies only. After opting in, call a service write that performs model validation, or explicitly validate the model; a successful helper result does not mean model rules have run. `Zongsoft.Web.Filters.ExceptionFilter` maps service `DataArgumentException` failures to HTTP error responses. Applications that configure MVC themselves should register this filter or provide equivalent exception handling.

`WebUtility.Paginate` writes paging metadata to response headers. The JSON formatters use the framework serializer. Binders understand `Paging`, `Sorting`, `Range<T>`, `Mixture<T>`, booleans, and time spans; invalid input is reported through MVC model state.

`Range<T>` and `Mixture<T>` binders support value types including enums, numbers, `DateTime`, `DateTimeOffset` and `DateOnly`. Ranges use default ordering. Temporal expressions such as `month(2026,11)` can supply date-time criteria. JSON request bodies use the same Core range and mixture parsing rules.

Register the credential scheme through ASP.NET authentication:

```csharp
builder.Services
	.AddAuthentication()
	.AddCredentials();
```

`AuthorizationAttribute` and `AuthorizationConvention` connect operations to framework authorization metadata. Credential issuance and privilege services live in [Zongsoft.Security](../Zongsoft.Security/README.md).

🚨 Authentication identifies a caller; it does not authorize every endpoint. Configure policies explicitly, and never log raw credentials or place them in query strings.

## Files, SignalR, and Extension Points

`WebFileAccessor` and the built-in file/directory controllers expose framework file systems over HTTP; constrain roots, permissions, sizes, and media types before enabling them. SignalR discovery identifies Hub implementations for plugin-aware hosts. Host and site collections provide matching metadata through `IWebEnvironment`.

Extension points include the generic service controllers, MVC conventions, binders, formatters, filters, credential options, web host/site abstractions, and `ControllerServiceDescriptor` metadata.

## Related Resources

- [Web endpoint snapshots and request scopes](docs/endpoints.md)
- [Plugin-aware web hosting](../Zongsoft.Plugins.Web/README.md)
- [OpenAPI integration](openapi/README.md)
- [gRPC integration](grpc/README.md)
- [Implementation guidance](SKILL.md)

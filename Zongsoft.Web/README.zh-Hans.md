# Zongsoft.Web Web基础库

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Web)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Web)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## 概述

[**Z**ongsoft.**W**eb](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Web) 是 [_**Z**ongsoft_](https://github.com/Zongsoft/framework) 开源框架中的 _**W**eb_ 类库，提供了有关 [_ASP.NET_](https://learn.microsoft.com/zh-cn/aspnet) 应用开发的各项功能。

它是框架的 ASP.NET Core 集成层，提供面向服务的控制器、模型绑定与 JSON 格式化、凭据身份验证、控制器元数据、文件端点、SignalR 发现和多站点配置。应用通过插件清单装配时，应增加 [Zongsoft.Plugins.Web](../Zongsoft.Plugins.Web/README.zh-Hans.md)。

## 基础概念

- **服务控制器**把 `IDataService<TModel>` 投射为 HTTP 操作，同时保留筛选、排序、分页、验证和授权语义。
- **控制器描述符**从 MVC 应用模型得到模块、服务、路由、操作及参数的稳定工具视图。
- **绑定器**把范围、混合值、布尔值、分页和排序等紧凑 HTTP 值转换为框架抽象。
- **站点**描述逻辑网站及其主机，是配置元数据，而不是另一台 ASP.NET 服务器。

底层请求模型可参阅 [ASP.NET Core MVC 概述](https://learn.microsoft.com/zh-cn/aspnet/core/mvc/overview)。

## 安装

```shell
dotnet add package Zongsoft.Web
```

`Zongsoft.Web` 8.3.0 需要 `Zongsoft.Core` 8.8.0 或更高版本。批量删除会调用事务终结接口。请同步更新宿主加载的 Web 和 Core，插件式 Web 宿主还须使用 `Zongsoft.Plugins.Web` 8.2.0 或更高版本。

## 真实控制器：Discussions 论坛

[ForumController](../../discussions/api/Controllers/ForumController.cs) 将论坛领域服务暴露为 HTTP；下面是其类声明及版主查询动作的摘录，不是新建模型或完整源文件：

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

模型来自 [Discussions Models](../../discussions/src/Models/)，服务来自 [ForumService](../../discussions/src/Services/ForumService.cs)。基类按服务能力提供常规操作，派生控制器只增加论坛专有动作。请求中的数据模式通过 `GetDataSchema()` 传入服务。

部署完整业务与 Web 插件，并配置数据、安全和站点依赖后，才能调用这些动作；不在控制器中构造驱动。具体装配和请求模板见 [Plugins.Web 真实用例](../Zongsoft.Plugins.Web/README.zh-Hans.md)。

💡 最终路由由模块归属、`ControllerName`、基类 `[area]/[controller]` 和动作模板共同决定。以源码、现有 [.http 请求](../../discussions/docs/http/forum.http)及宿主描述符为依据，不凭空命名产品 API。

## HTTP 约定

标准服务写入口支持明确声明模型验证归属（需要 Zongsoft.Core 8.8.0 或更高版本）。服务验证器同时实现 `IDataServiceValidator` 和 `Zongsoft.Data.IModelValidator` 时，由服务在准备写入数据后执行模型规则；否则使用 MVC 模型验证。部分写入可通过 `ModelValidatorContext.Members` 明确指定需要验证的成员。JSON 语法、类型转换和必需请求体的绑定错误仍然有效。派生控制器可调用 `TryValidateModel(model, out result)`，或等待返回 `(IsValid, Result)` 的 `TryValidateModelAsync(model, cancellation)`。可等待版本默认同步完成检查，异步模型规则在服务写入阶段执行；检查通过表示允许进入服务调用，不表示延后的规则已执行。这些辅助方法不会关闭 Action 之前的自动验证；标准服务写入口已为请求体参数配置延后验证。

普通 `ControllerBase` 控制器可通过 `WebUtility` 扩展方法调用 `this.TryValidateModel(model, service, out result)` 或 `this.TryValidateModelAsync(model, service, cancellation)`，显式传入实际执行写入的 `IDataService`。服务为空或其验证器未实现 `Zongsoft.Data.IModelValidator` 时回退到 MVC 验证。验证失败沿用 `ApiBehaviorOptions.InvalidModelStateResponseFactory`；关闭自动模型状态筛选器时返回 422。

要延后新 Action 的自动对象验证，请为请求体参数添加 `[FromBody, ModelBinder(typeof(DeferredValidationBinder))]`。导入 `Zongsoft.Web` 和 `Zongsoft.Web.Binders` 命名空间即可使用扩展方法和公开绑定器，无需额外注册绑定器提供程序。以下示例中，`Product` 是应用模型，`_service` 是已注入的 `IDataService<Product>`：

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

从 `ServiceController` 继承后新增的 Action 也需显式添加相同参数注解，随后可调用继承的短签名 `TryValidateModel(model, out result)` 或 `TryValidateModelAsync(model, cancellation)`。未配置此绑定器的参数继续使用 MVC 自动验证；JSON 语法、类型转换和必需请求体的错误始终保留。

`DeferredValidationBinder` 仅用于请求体。启用后必须在后续调用具有模型验证能力的服务写入，或显式执行模型验证；辅助方法通过不代表模型规则已执行。服务验证抛出的 `DataArgumentException` 由 `Zongsoft.Web.Filters.ExceptionFilter` 映射为 HTTP 错误响应，自行装配 MVC 的应用应注册该筛选器或提供等效异常处理。

`WebUtility.Paginate` 把分页元数据写入响应头。JSON 格式化器使用框架序列化器。绑定器支持 `Paging`、`Sorting`、`Range<T>`、`Mixture<T>`、布尔值和时间跨度；无效输入通过 MVC 模型状态报告。

`Range<T>` 和 `Mixture<T>` 的绑定器支持枚举、数值、`DateTime`、`DateTimeOffset`、`DateOnly` 等值类型，范围按默认比较器排序。`month(2026,11)` 时间表达式可用于日期时间条件。JSON 请求体使用相同的 Core 范围与混合值解析规则。

通过 ASP.NET 身份验证注册凭据方案：

```csharp
builder.Services
	.AddAuthentication()
	.AddCredentials();
```

`AuthorizationAttribute` 与 `AuthorizationConvention` 将操作关联到框架授权元数据。凭据签发和权限服务位于 [Zongsoft.Security](../Zongsoft.Security/README.zh-Hans.md)。

🚨 身份验证只确认调用者身份，并不会授权所有端点。请显式配置策略，切勿记录原始凭据或把凭据放入查询字符串。

## 文件、SignalR 与扩展点

`WebFileAccessor` 及内置文件/目录控制器通过 HTTP 暴露框架文件系统；启用前请限制根目录、权限、大小和媒体类型。SignalR 发现用于识别插件宿主中的 Hub 实现；主机和站点集合通过 `IWebEnvironment` 提供匹配元数据。

扩展点包括泛型服务控制器、MVC 约定、绑定器、格式化器、筛选器、凭据选项、Web 主机/站点抽象，以及 `ControllerServiceDescriptor` 元数据。

## 延伸阅读

- [Web 端点快照与请求范围](docs/endpoints.zh-Hans.md)
- [插件化 Web 宿主](../Zongsoft.Plugins.Web/README.zh-Hans.md)
- [OpenAPI 集成](openapi/README.zh-Hans.md)
- [gRPC 集成](grpc/README.zh-Hans.md)
- [实现协作指南](SKILL.md)

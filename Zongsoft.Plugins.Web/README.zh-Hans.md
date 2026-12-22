# Zongsoft.Plugins.Web Web插件库

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Plugins.Web)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Plugins.Web)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## 概述

[**Z**ongsoft.**P**lugins.**W**eb](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Plugins.Web) 将 [Zongsoft 插件运行时](../Zongsoft.Plugins/README.zh-Hans.md)接入 [ASP.NET Core](https://learn.microsoft.com/zh-cn/aspnet/core/)。它负责创建 Web 宿主、初始化插件树、发现插件提供的控制器与 SignalR Hub，并建立能够感知当前请求的应用上下文。

当 Web 应用由 Zongsoft 插件装配时使用本包；若只需要 MVC、绑定、格式化、身份验证或文件访问辅助能力，请直接使用 [Zongsoft.Web](../Zongsoft.Web/README.zh-Hans.md)。

## 宿主如何组成

```mermaid
flowchart LR
	A[Application.WebAsync] --> B[WebApplicationBuilder]
	B --> C[加载宿主及插件配置]
	C --> D[构建服务提供器]
	D --> E[初始化 WebApplicationContext]
	E --> F[加载插件 Web 部件]
	F --> G[映射控制器与 SignalR Hub]
```

本包有意固定上述顺序：映射 MVC 端点前必须先得到插件组件；`HttpContext`、当前主体和会话等请求值则只能在有效请求期间解析。

## 安装

```shell
dotnet add package Zongsoft.Plugins.Web
```

`Zongsoft.Plugins.Web` 8.3.0 的最低依赖版本为 `Zongsoft.Core` 8.9.0、`Zongsoft.Web` 8.4.0 和 `Zongsoft.Plugins` 8.2.0。宿主显式引用这些包时也要满足相同的下限。使用数据引擎时，同步升级到 `Zongsoft.Data` 8.4.0 或更高版本及配套驱动。重新编译调用事务终结接口的插件，避免批量删除时找不到 `CommitAsync`。

可部署应用通常还要在应用目录中放置插件清单与选项文件。

## 快速开始

```csharp
using Zongsoft.Web;

var application = await Application.WebAsync(args, builder =>
{
	builder.Services.AddHttpContextAccessor();
});

await application.RunAsync();
```

`Application.WebAsync` 与 daemon、terminal 一样，先加载应用名对应的 `.option`，入口程序集名不同时再追加加载其同名 `.option`，最后加载 `web.option`；文件缺失可以省略，后加载的配置覆盖前面同名键。随后构建插件感知的服务提供器、初始化 `WebApplicationContext`、安装框架中间件管线，并映射控制器与已发现的 SignalR Hub。带名称的重载指定应用名，仍会加载入口程序集名对应的配置。

> 💡 应用专属的服务注册可放在构建器回调中；可复用组件及其关系宜写入插件清单，使其他宿主也能以相同方式装配。

## 控制器与 Hub 发现

`ApplicationConvention` 将插件组件接入 MVC 应用模型。已加载插件程序集中的控制器由框架服务容器激活；SignalR Hub 类型作为应用特性收集，并在宿主启动期间映射。

内置 `PluginController` 为框架工具提供插件信息。该端点属于运行元数据，应按部署环境的授权策略加以保护。

## 真实用例：Discussions Web 插件

### 1. 从现有控制器理解消费边界

[ForumController](../../discussions/api/Controllers/ForumController.cs) 位于真实的 [Web 类库](../../discussions/api/Zongsoft.Discussions.Web.csproj)，继承框架服务控制器。下面保留该类的一个实际动作，其余动作省略：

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

`Forum`、`UserProfile` 和 `ForumService` 都来自 Discussions，而不是本文新造的类型。控制器通过基类的 `DataService` 消费领域服务，传递请求数据模式，不构造数据引擎、数据库驱动或缓存实现。服务实现见 [ForumService.cs](../../discussions/src/Services/ForumService.cs)。

### 2. 使用真实清单与部署产物

[Zongsoft.Discussions.Web.plugin](../../discussions/api/Zongsoft.Discussions.Web.plugin) 的 manifest 摘录：

```xml
<manifest>
	<dependencies>
		<dependency name="Zongsoft.Discussions" />
	</dependencies>
	<assemblies>
		<assembly name="Zongsoft.Discussions.Web" />
	</assemblies>
</manifest>
```

部署使用[领域清单](../../discussions/src/Zongsoft.Discussions.deploy)和 [Web 清单](../../discussions/api/Zongsoft.Discussions.Web.deploy)，保留业务 `.option`、`.mapping`、身份扩展和模板。包组合片段如下，宿主自身及 Data、Security、数据库驱动、文件存储仍需按完整方案部署：

```ini
[plugins zongsoft discussions]
nuget:Zongsoft.Discussions@1.1.0

[plugins zongsoft discussions web]
nuget:Zongsoft.Discussions.Web@1.1.0
```

Web 清单依赖领域插件，领域项目只面向其公共依赖；数据提供者由配置与插件体系定位。详细模块装配见[插件框架](../Zongsoft.Plugins/README.zh-Hans.md)。

### 3. 核对真实请求与前置条件

[forum.http](../../discussions/docs/http/forum.http) 提供已维护的论坛请求模板；其中的列表路由为 `/Discussions/Forums`。版主动作在基类路由上增加 `{id}/Moderators`，实际完整路由以宿主控制器描述符为准。

运行前准备兼容宿主、专用数据库与初始化结构、`Discussions` 连接、测试站点、相应身份及需要的存储。使用当前测试数据中的论坛标识，不假设固定编号存在。本节是源码引用用例，不是无需数据库的探针，也不保证未初始化环境返回成功。

🚨 不能为“跑通示例”移除身份转换、数据验证器或业务权限。只读请求也可能暴露论坛数据，应使用隔离身份和站点，避免将仓库中的地址或凭据直接用于实际请求。

### 常见误区

- DLL 已复制但控制器未发现：核对 manifest 的程序集条目和依赖、Web 类库实际引用的 ASP.NET Core 组件。
- 控制器已发现但 URL 返回 404：核对 `ControllerName`、模块归属、基类路由与动作模板；只看类名不足以确定 URL。
- 首次调用找不到服务或数据：检查服务扫描、模块、连接、映射及数据库，不要把这些实现硬编码到宿主入口。
- 取消订阅、关闭工作器和数据资源按宿主生命周期处理；停止测试宿主后仅清理本次测试资源。

## 请求上下文

`WebApplicationContext` 在 `PluginApplicationContext` 基础上增加了 Web 状态：

- 当前 `HttpContext` 与已验证主体；
- 框架会话抽象；
- 已配置的网站和主机映射；
- 已加载插件贡献的 Web 部件初始化。

🚨 不要在单例插件组件中保存请求作用域对象。`HttpContext`、主体、会话和作用域服务只在当前请求内有效，不同请求也可能并发执行。

## 监听配置与请求范围

`WebApplicationBuilder.BuildAsync()` 负责加载插件配置、完成服务注册和构建宿主。`Application.WebAsync()` 在构建前按顺序加载宿主具名配置和 `web.option`，并在构建后装配应用管线。在现有服务扫描阶段，Plugins.Web 的私有注册器 `WebEndpointExtension.Registration` 发现 Web 宿主的 `Kestrel:Endpoints` 下存在端点项，就自动接入端点转换、请求范围及配置监视，无需修改 hosting 程序：

```csharp
var app = await Zongsoft.Web.Application.WebAsync(args);
await app.RunAsync();
```

注册器复用 `IServiceRegistration` 契约。非 Web 宿主、没有端点项或已经注册 `WebEndpointCollection` 时不自动接入。没有声明时，原生 `urls`/`http_ports`/`https_ports`、`app.Urls` 及代码 `Listen(...)` 沿用 ASP.NET Core 行为。是否接入按服务扫描时的配置判断；启动后才增加端点声明需要重启。zongsoft.tools.binding 处理指令面向部署工具声明暴露意图，运行时注册消费端点配置。

自动注册调用 `AddWebEndpoints(configuration).AddWebEndpointMonitoring()`。这两个方法只登记工厂与回调，不临时构建服务提供程序或捕获快照。实际快照由最终容器首次消费时创建，后续服务扫描注册的协议规则可以参与。跨插件冲突或无效声明在首次解析端点/服务器选项或启动时失败，不能依赖 `BuildAsync()` 立即抛出。

```xml
<!-- web.option 或插件入口配置 -->
<options>
	<option path="Kestrel">
		<endpoints>
			<endpoint endpoint.name="api" url="http://127.0.0.1:8069/api" protocols="http1" />
		</endpoints>
	</option>
</options>
```

扩展调用独立的 `KestrelUtility.Convert`，从同一次输入生成逻辑端点及独立配置。原配置保留完整 URL，Kestrel 接收去掉 `/api` 的配置，逻辑范围仍为 `/api`。证书、SNI 和其他服务器选项按 [Web 端点契约](../Zongsoft.Web/docs/endpoints.zh-Hans.md)处理。投影和请求范围使用启动快照，配置由服务容器释放。

跨插件同一服务器配置键异值时报错，报告配置键及两个入口路径，不输出配置值；入口路径不追踪单个导入片段。同插件的显式导入覆盖有效，相同键同值允许共存。自动或显式接入都会启用该扩展的冲突检查，不改变通用插件配置规则。

Kestrel 投影使用 `PostConfigure` 并关闭该投影的热重载；原始带路径配置不能提前手动 `Load()`。自定义 `ConfigureKestrel` 回调先于后置投影；若另有 `PostConfigure<KestrelServerOptions>`，按正常注册顺序执行，需在接入端点扩展之前登记，避免之后替换投影。扩展不包装监听工厂、不禁止原生地址来源，额外监听及重复绑定由 Kestrel 处理；启用范围约束后，未匹配声明的请求被拒绝。空端点集合可以构造，范围管线会拒绝全部请求。HTTP/3 实际启动仍受平台及 TLS 条件约束。

扩展通过 `AddWebEndpointPipeline()` 登记私有 `IStartupFilter`，在应用初始化器加入的中间件、自动路由和静态文件之前执行范围校验，无需再次调用 `UseWebEndpoints()`。自定义启动过滤器的顺序仍由宿主管理。身份验证和授权保留原职责；控制器和 Hub 不自动添加基路径。仅需配置转换时直接使用 KestrelUtility；不依赖插件的范围管线可单独使用 Web 的端点注册及启动过滤器扩展。

`AddWebEndpointMonitoring()` 随自动接入一同启用；显式接入时仍可独立选择，须在端点扩展之后登记，重复调用无副作用。它在宿主启动时订阅配置通知，停止或释放时解除订阅。网络配置或跨插件冲突变化仅产生一次 `WebEndpointsChanged` 警告，不刷新监听及路由；业务配置变化不提示。未启用监视仍保持快照，但不产生重启提示。初始化失败时释放已构建的宿主。

需要自选配置节或独立控制监视时，可以在构建器回调中、服务扫描之前显式注册。自动注册器会保留这一选择，不再增加快照或监视器。配置节默认是 `Kestrel`：

```csharp
using Zongsoft.Web.Hosting;

var app = await Zongsoft.Web.Application.WebAsync(args, builder =>
{
	builder.Services.AddWebEndpoints(builder.Configuration, "Server");
	// 显式接入时可自行选择是否启用监视。
	builder.Services.AddWebEndpointMonitoring();
});
```

## 启动流程与扩展点

生成的管线会启用 CORS、本地化、方法覆盖、路由、身份验证、授权、响应压缩、静态文件、控制器和 SignalR。`IApplicationInitializer<IApplicationBuilder>` 实现在标准中间件加入前执行，是复用启动行为的扩展入口。

如果中间件顺序涉及安全，请在增加初始化器前检查 [Application.cs](src/Application.cs)：身份验证与授权依赖路由，端点映射发生在标准中间件链之后。

## 延伸阅读

- [插件运行时与清单模型](../Zongsoft.Plugins/README.zh-Hans.md)
- [Web 类库](../Zongsoft.Web/README.zh-Hans.md)
- [ASP.NET Core 中间件](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/middleware/)
- [实现协作指南](../Zongsoft.Plugins/SKILL.md)

using System;
using System.Text;
using System.Threading;
using System.Reflection;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.ObjectModel;

using Microsoft.Extensions.DependencyInjection;

using Zongsoft.Services;
using Zongsoft.Collections;

namespace Zongsoft.Components.Tests;

[CollectionDefinition(nameof(EventsTest), DisableParallelization = true)]
[Collection(nameof(EventsTest))]
public class EventsTest(EventsFixture fixture) : IClassFixture<EventsFixture>
{
	[Fact]
	public void TestGetEvents()
	{
		Assert.Same(fixture.Application, ApplicationContext.Current);
		var descriptors = Events.GetEvents();

		Assert.NotNull(descriptors);
		Assert.NotEmpty(descriptors);
	}

	[Fact]
	public void TestGetEvent()
	{
		var descriptor = Events.GetEvent(null);
		Assert.Null(descriptor); //查找失败

		descriptor = Events.GetEvent("Created");
		Assert.Null(descriptor); //查找失败

		descriptor = Events.GetEvent("ModuleB:Target1.Created");
		Assert.NotNull(descriptor);
		Assert.Same(ModuleB.EventRegistry.Target1Event.Created, descriptor);
		Assert.Equal("Target1.Created", descriptor.Name);
		Assert.Equal("ModuleB:Target1.Created", descriptor.QualifiedName);
		Assert.Equal(Properties.Resources.Target1_Created, descriptor.Title);
		Assert.Equal(Properties.Resources.Target1_Created_Description, descriptor.Description);

		descriptor = Events.GetEvent("ModuleB:Target1.StatusChanged");
		Assert.NotNull(descriptor);
		Assert.Same(ModuleB.EventRegistry.Target1Event.StatusChanged, descriptor);
		Assert.Equal("Target1.StatusChanged", descriptor.Name);
		Assert.Equal("ModuleB:Target1.StatusChanged", descriptor.QualifiedName);
		Assert.Equal(Properties.Resources.Target1_StatusChanged, descriptor.Title);
		Assert.Equal(Properties.Resources.Target1_StatusChanged_Description, descriptor.Description);
	}

	[Fact]
	public async Task TestRaiseEvent()
	{
		var createdHandler = new CreatedHandler();
		var descriptor = Events.GetEvent("ModuleB:Target1.Created");
		Assert.NotNull(descriptor);
		Assert.Equal("Target1.Created", descriptor.Name);
		Assert.Equal("ModuleB:Target1.Created", descriptor.QualifiedName);
		descriptor.Handlers.Add(createdHandler);
		Assert.Contains(createdHandler, descriptor.Handlers);
		await Assert.ThrowsAsync<NotImplementedException>(OnCreate);
		descriptor.Handlers.Remove(createdHandler);
		Assert.DoesNotContain(createdHandler, descriptor.Handlers);

		var changedHandler = new StatusChangedHandler();
		descriptor = Events.GetEvent("ModuleB:Target1.StatusChanged");
		Assert.NotNull(descriptor);
		Assert.Equal("Target1.StatusChanged", descriptor.Name);
		Assert.Equal("ModuleB:Target1.StatusChanged", descriptor.QualifiedName);
		descriptor.Handlers.Add(changedHandler);
		Assert.Contains(changedHandler, descriptor.Handlers);
		await Assert.ThrowsAsync<NotImplementedException>(OnStatusChanged);
		descriptor.Handlers.Remove(changedHandler);
		Assert.DoesNotContain(changedHandler, descriptor.Handlers);

		static async Task OnCreate() => await ModuleB.Current.Events.Target1.OnCreatedAsync(new("MyMessage"), Parameters.Parameter("MyInteger", 100));
		static async Task OnStatusChanged() => await ModuleB.Current.Events.Target1.OnStatusChangedAsync(new(1, "MyStatusChanged"), Parameters.Parameter("MyInteger", 200));
	}

	[Fact]
	public void TestMarshalEvent()
	{
		const string EVENT_NAME = "Acquirer.Acquired";

		var meter = new Meter("Meter#1", new Metric("Metric.Key", "Metric.Code", 250.5));
		var context = new EventContext<Meter>(ModuleB.Current.Events, EVENT_NAME, meter);
		var data = Events.Marshaler.Marshal(context);
		var json = Encoding.UTF8.GetString(data);

		(var argumentType, var argument, var parameters) = Events.Marshaler.Unmarshal($"{ModuleB.Current.Name}:{EVENT_NAME}", data);
		Assert.NotNull(argument);
		Assert.IsType<Meter>(argument);
		Assert.Equal("Meter#1", ((Meter)argument).Key);
		Assert.NotEmpty(((Meter)argument).Metrics);
		Assert.Equal("Metric.Key", ((Meter)argument).Metrics[0].Key);
		Assert.Equal("Metric.Code", ((Meter)argument).Metrics[0].Code);
		Assert.Equal(250.5, ((Meter)argument).Metrics[0].Value);
	}

	[Fact]
	public void TestUnmarshalEvent()
	{
		var json = $$"""
		{
			"Signature": "{{Zongsoft.Common.TypeAlias.GetAlias(typeof(CreatedArgument))}}",
			"Argument": {
				"Message": "MyMessage"
			},
			"Parameters":
			{
				"MyString": "StringValue",
				"MyInt32": {
					"$type": "int",
					"$value": 100
				}
			}
		}
		""";

		var data = System.Text.Encoding.UTF8.GetBytes(json);

		(var argumentType, var argument, var parameters) = Events.Marshaler.Unmarshal("ModuleB:Target1.Created", data);

		Assert.NotNull(argument);
		Assert.IsType<CreatedArgument>(argument);
		Assert.Equal("MyMessage", ((CreatedArgument)argument).Message);

		Assert.NotNull(parameters);
		Assert.NotEmpty(parameters);

		Assert.True(parameters.TryGetValue("MyInt32", out var value));
		Assert.True(value is int);
		Assert.Equal(100, (int)value);

		Assert.True(parameters.TryGetValue("mystring", out value));
		Assert.True(value is string);
		Assert.Equal("StringValue", (string)value);
	}

	[Theory]
	[InlineData(null, "Events")]
	[InlineData("", "Events")]
	[InlineData("Orders.Created", "Events/Orders.Created")]
	[InlineData("ModuleB:Target1.Created", "Events/ModuleB:Target1.Created")]
	[InlineData("Domain/Changed", "Events/Domain/Changed")]
	public void TestGetTopic(string name, string expected) => Assert.Equal(expected, Events.GetTopic(name));

	[Fact]
	public void TestGetHandlerRequiresReceiver() => Assert.Throws<ArgumentNullException>("receiver", () => Events.GetHandler(null));

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("Events")]
	[InlineData("Events/")]
	[InlineData("events/ModuleB:Target1.Created")]
	[InlineData("EventsX/ModuleB:Target1.Created")]
	[InlineData("tenant:Events/ModuleB:Target1.Created")]
	public async Task TestMessageHandlerIgnoresInvalidTopics(string topic)
	{
		var receiver = new EventReceiver();
		var handler = Events.GetHandler(receiver);

		await handler.HandleAsync(new Messaging.Message(topic, "invalid-json"u8.ToArray()));

		Assert.Equal(0, receiver.Count);
	}

	[Theory]
	[InlineData("Events/Orders.Created", "Orders.Created")]
	[InlineData("Events/Domain/Changed", "Domain/Changed")]
	public async Task TestMessageHandlerPreservesLogicalEventName(string topic, string expected)
	{
		var receiver = new EventReceiver();
		var handler = Events.GetHandler(receiver);

		await handler.HandleAsync(new Messaging.Message(topic, "{}"u8.ToArray()));

		Assert.Equal(1, receiver.Count);
		Assert.Equal(expected, receiver.Name);
	}

	[Fact]
	public async Task TestMessageHandlerIgnoresEmptyMessages()
	{
		var receiver = new EventReceiver();
		var handler = Events.GetHandler(receiver);

		await handler.HandleAsync(Messaging.Message.Empty);
		await handler.HandleAsync(new Messaging.Message("Events/ModuleB:Target1.Created", []));

		Assert.Equal(0, receiver.Count);
	}

	[Fact]
	public async Task TestMessageHandlerRestoresEventAndDoesNotAcknowledge()
	{
		using var cancellation = new CancellationTokenSource();
		var receiver = new EventReceiver();
		var other = new EventReceiver();
		var handler = Events.GetHandler(receiver);
		var otherHandler = Events.GetHandler(other);
		var argument = new CreatedArgument("created");
		var context = new EventContext<CreatedArgument>(ModuleB.Current.Events, "Target1.Created", argument, new Parameters { ["Correlation"] = "event-123" });
		var acknowledged = 0;
		var message = new Messaging.Message(Events.GetTopic(context.QualifiedName), Events.Marshaler.Marshal(context), () => acknowledged++);

		await handler.HandleAsync(message, new Parameters { ["Transport"] = "queue" }, cancellation.Token);

		Assert.Equal(1, receiver.Count);
		Assert.Equal(context.QualifiedName, receiver.Name);
		Assert.Equal("created", Assert.IsType<CreatedArgument>(receiver.Argument).Message);
		Assert.NotSame(argument, receiver.Argument);
		Assert.Equal("event-123", receiver.Parameters["Correlation"]);
		Assert.False(receiver.Parameters.Contains("Transport"));
		Assert.Equal(cancellation.Token, receiver.Cancellation);
		Assert.Equal(0, acknowledged);

		Assert.NotSame(handler, otherHandler);
		Assert.Equal(0, other.Count);
		await otherHandler.HandleAsync(message);

		Assert.Equal(1, other.Count);
		Assert.Equal(1, receiver.Count);
	}

	[Fact]
	public async Task TestMessageHandlerPropagatesReceiveCompletionAndFailure()
	{
		var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var receiver = new EventReceiver { Completion = _ => new(completion.Task) };
		var handler = Events.GetHandler(receiver);
		var pending = handler.HandleAsync(new Messaging.Message("Events/Orders.Created", "{}"u8.ToArray())).AsTask();

		Assert.False(pending.IsCompleted);
		var failure = new InvalidOperationException("Receive failed");
		completion.SetException(failure);

		Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => pending));
	}

	[Fact]
	public async Task TestMessageHandlerPropagatesReceiveCancellation()
	{
		using var cancellation = new CancellationTokenSource();
		var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var receiver = new EventReceiver { Completion = token => new(completion.Task.WaitAsync(token)) };
		var handler = Events.GetHandler(receiver);
		var pending = handler.HandleAsync(new Messaging.Message("Events/Orders.Created", "{}"u8.ToArray()), cancellation.Token).AsTask();

		cancellation.Cancel();

		var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
		Assert.Equal(cancellation.Token, exception.CancellationToken);
		Assert.False(completion.Task.IsCompleted);
	}

	[Fact]
	public async Task TestMessageHandlerPropagatesMalformedEventPayload()
	{
		var receiver = new EventReceiver();
		var handler = Events.GetHandler(receiver);
		var message = new Messaging.Message("Events/ModuleB:Target1.Created", "invalid-json"u8.ToArray());

		await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(() => handler.HandleAsync(message).AsTask());

		Assert.Equal(0, receiver.Count);
	}

	private sealed class EventReceiver : IEventReceiver
	{
		public int Count { get; private set; }
		public string Name { get; private set; }
		public object Argument { get; private set; }
		public Parameters Parameters { get; private set; }
		public CancellationToken Cancellation { get; private set; }
		public Func<CancellationToken, ValueTask> Completion { get; init; }

		public ValueTask ReceiveAsync(string name, Type argumentType, object argument, Parameters parameters, CancellationToken cancellation = default)
		{
			this.Count++;
			this.Name = name;
			this.Argument = argument;
			this.Parameters = parameters;
			this.Cancellation = cancellation;
			return this.Completion?.Invoke(cancellation) ?? ValueTask.CompletedTask;
		}
	}

	private class CreatedHandler : HandlerBase<CreatedArgument>
	{
		protected override ValueTask OnHandleAsync(CreatedArgument argument, Parameters parameters, CancellationToken cancellation) => throw new NotImplementedException();
	}

	private class StatusChangedHandler : HandlerBase<StatusChangedArgument>
	{
		protected override ValueTask OnHandleAsync(StatusChangedArgument argument, Parameters parameters, CancellationToken cancellation) => throw new NotImplementedException();
	}
}

public sealed class EventsFixture : IAsyncLifetime
{
	private readonly IApplicationContext _previous = ApplicationContext.Current;

	public App Application { get; } = new(new ServiceProviderFactory());

	public ValueTask InitializeAsync()
	{
		this.Application.Modules.Add(ModuleA.Current);
		this.Application.Modules.Add(ModuleB.Current);
		return ValueTask.CompletedTask;
	}

	public async ValueTask DisposeAsync()
	{
		try
		{
			await using var services = (IAsyncDisposable)this.Application.Services;
			await this.Application.DisposeAsync();
		}
		finally
		{
			typeof(ApplicationContext).GetField("_current", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, _previous);
		}
	}
}

public class App : ApplicationContext
{
	public App(ServiceProviderFactory factory) : base(factory.CreateServiceProvider(new ServiceCollection())) { }
}

public class ModuleA : ApplicationModule
{
	public static readonly ModuleA Current = new();

	private ModuleA() : base(nameof(ModuleA)) { }
}

public class ModuleB : ApplicationModule<ModuleB.EventRegistry>
{
	public static readonly ModuleB Current = new();

	private ModuleB() : base(nameof(ModuleB)) { }

	public sealed class EventRegistry : EventRegistryBase
	{
		public EventRegistry() : base(nameof(ModuleB))
		{
			this.Event(Target1Event.Created);
			this.Event(Target1Event.StatusChanged);
			this.Event(Target2Event.Created);
			this.Event(Target2Event.StatusChanged);
			this.Event(AcquirerEvent.Acquired);

			this.Target1 = new Target1Event(this);
			this.Target2 = new Target2Event(this);
			this.Acquirer = new AcquirerEvent(this);
		}

		public Target1Event Target1 { get; }
		public Target2Event Target2 { get; }
		public AcquirerEvent Acquirer { get; }

		public sealed class Target1Event
		{
			#region 静态字段
			internal static readonly EventDescriptor Created = new($"Target1.{nameof(Created)}", [typeof(CreatedArgument)]);
			internal static readonly EventDescriptor StatusChanged = new($"Target1.{nameof(StatusChanged)}", [typeof(StatusChangedArgument)]);
			#endregion

			#region 成员字段
			private readonly EventRegistry _registry;
			#endregion

			#region 构造函数
			internal Target1Event(EventRegistry registry) => _registry = registry;
			#endregion

			#region 公共方法
			public ValueTask<bool> OnCreatedAsync(CreatedArgument argument, Parameters parameters = null) => _registry.RaiseAsync(Created.Name, argument, parameters);
			public ValueTask<bool> OnStatusChangedAsync(StatusChangedArgument argument, Parameters parameters = null) => _registry.RaiseAsync(StatusChanged.Name, argument, parameters);
			#endregion
		}

		public sealed class Target2Event
		{
			#region 静态字段
			internal static readonly EventDescriptor Created = new($"Target2.{nameof(Created)}", [typeof(CreatedArgument)]);
			internal static readonly EventDescriptor StatusChanged = new($"Target2.{nameof(StatusChanged)}", [typeof(StatusChangedArgument)]);
			#endregion

			#region 成员字段
			private readonly EventRegistry _registry;
			#endregion

			#region 构造函数
			internal Target2Event(EventRegistry registry) => _registry = registry;
			#endregion

			#region 公共方法
			public ValueTask<bool> OnCreatedAsync(CreatedArgument argument, Parameters parameters = null) => _registry.RaiseAsync(Created.Name, argument, parameters);
			public ValueTask<bool> OnStatusChangedAsync(StatusChangedArgument argument, Parameters parameters = null) => _registry.RaiseAsync(StatusChanged.Name, argument, parameters);
			#endregion
		}

		public sealed class AcquirerEvent
		{
			#region 静态字段
			internal static readonly EventDescriptor Acquired = new($"Acquirer.{nameof(Acquired)}", [typeof(Meter)]);
			#endregion

			#region 成员字段
			private readonly EventRegistry _registry;
			#endregion

			#region 构造函数
			internal AcquirerEvent(EventRegistry registry) => _registry = registry;
			#endregion

			#region 公共方法
			public ValueTask<bool> OnAcquiredAsync(CreatedArgument argument, Parameters parameters = null) => _registry.RaiseAsync(Acquired.Name, argument, parameters);
			#endregion
		}
	}
}

public class CreatedArgument
{
	public CreatedArgument() { }
	public CreatedArgument(string message) => this.Message = message;

	public string Message { get; set; }
}

public class StatusChangedArgument
{
	public StatusChangedArgument() { }
	public StatusChangedArgument(int status, string description = null)
	{
		this.Status = status;
		this.Timestamp = DateTime.Now;
		this.Description = description;
	}

	public int Status { get; set; }
	public DateTime Timestamp { get; set; }
	public string Description { get; set; }
}

public partial struct Meter : IEquatable<Meter>
{
	#region 构造函数
	public Meter(string key, params Metric[] metrics)
	{
		this.Key = key;
		this.Metrics = new MetricCollection(metrics);
	}
	public Meter(string key, IEnumerable<Metric> metrics)
	{
		this.Key = key;
		this.Metrics = new MetricCollection(metrics);
	}
	#endregion

	#region 公共字段
	public string Key;
	public MetricCollection Metrics;
	#endregion

	#region 公共属性
	[System.Text.Json.Serialization.JsonIgnore]
	[Zongsoft.Serialization.SerializationMember(Ignored = true)]
	public bool IsEmpty => this.Metrics == null || this.Metrics.Count == 0;
	#endregion

	#region 重写方法
	public bool Equals(Meter other) => string.Equals(this.Key, other.Key);
	public override bool Equals(object obj) => obj is Meter other && this.Equals(other);
	public override int GetHashCode() => string.IsNullOrEmpty(this.Key) ? 0 : this.Key.ToUpperInvariant().GetHashCode();
	public override string ToString() => $"{this.Key}({this.Metrics.Count})";
	#endregion

	#region 重写符号
	public static bool operator ==(Meter left, Meter right) => left.Equals(right);
	public static bool operator !=(Meter left, Meter right) => !(left == right);
	#endregion
}

public struct Metric(string key, string code, object value) : IEquatable<Metric>
{
	#region 公共字段
	public string Key = key;
	public string Code = code;
	[System.Text.Json.Serialization.JsonConverter(typeof(Zongsoft.Serialization.Json.Converters.ObjectConverter))]
	public object Value = value;
	#endregion

	#region 公共属性
	[System.Text.Json.Serialization.JsonIgnore]
	[Zongsoft.Serialization.SerializationMember(Ignored = true)]
	public bool HasValue => this.Value != null;
	#endregion

	#region 重写方法
	public bool Equals(Metric other) => string.Equals(this.Key, other.Key);
	public override bool Equals(object obj) => obj is Metric other && this.Equals(other);
	public override int GetHashCode() => HashCode.Combine(this.Key.ToUpperInvariant());
	public override string ToString() => $"{this.Key}={this.Value}";
	#endregion

	#region 重写符号
	public static bool operator ==(Metric left, Metric right) => left.Equals(right);
	public static bool operator !=(Metric left, Metric right) => !(left == right);
	#endregion
}

public class MetricCollection : KeyedCollection<string, Metric>
{
	#region 构造函数
	public MetricCollection() { }
	public MetricCollection(IEnumerable<Metric> metrics) : base(StringComparer.OrdinalIgnoreCase)
	{
		if(metrics != null)
		{
			foreach(var metric in metrics)
				this.Items.Add(metric);
		}
	}
	#endregion

	#region 公共方法
	public Metric Add(string key, string code, object value)
	{
		var metric = new Metric(key, code, value);
		this.Items.Add(metric);
		return metric;
	}

	public bool TryAdd(string key, string code, object value, out Metric result)
	{
		if(this.Contains(key))
		{
			result = default;
			return false;
		}

		result = new Metric(key, code, value);
		this.Items.Add(result);
		return true;
	}
	#endregion

	#region 重写方法
	protected override string GetKeyForItem(Metric metric) => metric.Key;
	#endregion
}

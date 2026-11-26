using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Zongsoft.Services;

namespace Zongsoft.Quantities.Tests;

[Collection("UnitCatalog")]
public class UnitCatalogTest : IDisposable
{
	private readonly IApplicationContext _previous = ApplicationContext.Current;
	private readonly List<IUnitProvider> _providers = [];
	private readonly List<IUnitConverter> _converters = [];

	[Fact]
	public async Task BuiltinConvertersAreSharedAndAlwaysEnumerated()
	{
		var catalog = Unit.Converters;
		var builtins = catalog.OfType<UnitConverterBase>().ToDictionary(converter => converter.Kind);
		Assert.Equal(Enum.GetValues<UnitKind>().Where(kind => kind != UnitKind.None).Order(), builtins.Keys.Order());
		Assert.Equal(builtins.Count, catalog.Count);

		foreach(var unit in Unit.All)
		{
			Assert.Equal(1m, unit.Convert(1m, unit));
			Assert.Same(builtins[unit.Kind], ((IUnit)unit).Converter);
			Assert.Same(unit.Converter, typeof(UnitConverterCollection).GetField(unit.Kind.ToString()).GetValue(catalog));
		}

		catalog.Add(catalog.Area);
		Assert.False(catalog.Remove(catalog.Area));
		Assert.Single(catalog, converter => ReferenceEquals(converter, catalog.Area));
		Assert.Equal(100m, catalog.Length.Convert(1m, Unit.Length.Meter, Unit.Length.Centimeter));
		Assert.Null(catalog.Area.Convert(1m, Unit.Length.Meter, Unit.Length.Centimeter));
		var grams = await catalog.Weight.ConvertAsync(new Quantity(1, Unit.Weight.Kilogram), Unit.Weight.Gram, TestContext.Current.CancellationToken);
		Assert.Equal(1000, Assert.IsType<int>(grams.Value.Value));
	}

	[Fact]
	public void ConvertsByRegisteredCodeUsingTheBuiltinBaseUnit()
	{
		var converter = new CrateConverter();
		var crate = new Definition("crate");
		Assert.Equal(5000m, converter.Convert(2m, crate, Unit.Weight.Gram));
		Assert.Equal(2m, converter.Convert(5000m, Unit.Weight.Gram, crate));
	}

	[Fact]
	public async Task DiscoversDeclaredConvertersOnEitherUnitBeforeExtensions()
	{
		var token = TestContext.Current.CancellationToken;
		IUnitProvider[] providers = [new Provider(new PackUnit("PACK-A")), new Provider(new PackUnit("PACK-B"))];
		IUnitConverter[] fallback = [new FixedResult(new Quantity(99m, Unit.Weight.Gram))];
		var forward = await Unit.ConvertAsync(2m, "PACK-A", "kg", providers, fallback, token);
		var reverse = await Unit.ConvertAsync(24m, "kg", "PACK-A", providers, fallback, token);
		var pair = await Unit.ConvertAsync(2m, "PACK-A", "PACK-B", providers, fallback, token);
		Assert.Equal(24m, forward.Value.Value);
		Assert.Equal(2m, reverse.Value.Value);
		Assert.Equal(2m, pair.Value.Value);

		var custom = new FixedResult(new Quantity(3m, Unit.Weight.Kilogram));
		providers = [new Provider(new PackUnit("PACK-A", custom))];
		Assert.Equal(3m, (await Unit.ConvertAsync(1m, "PACK-A", "kg", providers, fallback, token)).Value.Value);
	}

	[Fact]
	public async Task ConvertsUnregisteredUnitInstancesInBothDirections()
	{
		var token = TestContext.Current.CancellationToken;
		var box = new PackUnit("BOX", new PackConverter(25m));
		var boxes = Quantity.Create(2, box);
		var kilograms = await Unit.ConvertAsync(boxes, Unit.Weight.Kilogram, token);
		Assert.Equal(50, Assert.IsType<int>(kilograms.Value.Value));
		Assert.Same(Unit.Weight.Kilogram, kilograms.Value.Unit);

		var restored = await Unit.ConvertAsync(kilograms.Value, box, token);
		Assert.Equal(boxes, restored.Value);
		Assert.Same(box, restored.Value.Unit);
		await Assert.ThrowsAsync<KeyNotFoundException>(() => Unit.ConvertAsync(boxes, "kg", token).AsTask());

		var sameCode = new Definition("box");
		var identity = await Unit.ConvertAsync(boxes, sameCode, token);
		Assert.Equal(boxes, identity.Value);
		Assert.Same(sameCode, identity.Value.Unit);
		Assert.Null(await Unit.ConvertAsync(boxes, Unit.Length.Meter, token));
	}

	[Fact]
	public async Task UsesRegisteredConvertersForUnregisteredUnitInstances()
	{
		this.Register(new Packs());
		var packs = new Quantity(2m, new Definition("PACK-12"));
		var result = await Unit.ConvertAsync(packs, Unit.Weight.Gram, TestContext.Current.CancellationToken);
		Assert.Equal(new Quantity(24m, Unit.Weight.Gram), result);
	}

	[Fact]
	public async Task ResolvesThreeSourcesAndDeclinesUndefinedConversions()
	{
		var token = TestContext.Current.CancellationToken;
		var point = new Definition("POINT");
		var pack = new Dozen();
		this.Register(new Provider(point));
		this.Register(new Provider(pack));
		Assert.Same(point, await Unit.FindAsync(" point ", token));
		Assert.Same(pack, await Unit.FindAsync("pack-12", token));
		Assert.Null(await Unit.FindAsync("missing", token));
		Assert.Same(Unit.Weight.Gram, await Unit.FindAsync("g", token));
		Assert.Equal(5000m, (await Unit.ConvertAsync(5m, "t", "kg", token)).Value.Value);
		Assert.Equal(0m, (await Unit.ConvertAsync(32m, "degF", "degC", token)).Value.Value);
		Assert.Equal(10m, (await Unit.ConvertAsync(36m, "kmh", "mps", token)).Value.Value);
		Assert.Null(await Unit.ConvertAsync(0m, "POINT", "g", token));
		Assert.Equal(24m, (await Unit.ConvertAsync(2m, "PACK-12", "g", token)).Value.Value);
		await Assert.ThrowsAsync<KeyNotFoundException>(() => Unit.ConvertAsync(0m, "unknown", "g", token).AsTask());
	}

	[Fact]
	public async Task ConvertsIntegralAndFloatingValuesWithoutTruncation()
	{
		var token = TestContext.Current.CancellationToken;
		var integral = await Unit.ConvertAsync(new Quantity(1, Unit.Weight.Kilogram), "g", token);
		Assert.Equal(1000, Assert.IsType<int>(integral.Value.Value));

		var fractional = await Unit.ConvertAsync(1u, "g", "kg", token);
		Assert.Equal(0.001m, Assert.IsType<decimal>(fractional.Value.Value));

		var mass = await Unit.ConvertAsync(ulong.MaxValue, "kg", "g", token);
		Assert.Equal((decimal)ulong.MaxValue * 1000, Assert.IsType<decimal>(mass.Value.Value));

		var floating = await Unit.ConvertAsync(1e-100, "kg", "g", token);
		Assert.InRange(Assert.IsType<double>(floating.Value.Value), 0.999999999999999e-97, 1.000000000000001e-97);

		var single = await Unit.ConvertAsync(1.5f, "kg", "g", token);
		Assert.Equal(1500f, Assert.IsType<float>(single.Value.Value));

		var widened = await Unit.ConvertAsync(float.MaxValue, "kg", "g", token);
		Assert.Equal((double)float.MaxValue * 1000, Assert.IsType<double>(widened.Value.Value));

		var tiny = await Unit.ConvertAsync(float.Epsilon, "g", "kg", token);
		Assert.True(Assert.IsType<double>(tiny.Value.Value) > 0);
	}

	[Fact]
	public async Task ConvertsEightBitValuesWithoutOverflowOrTruncation()
	{
		var token = TestContext.Current.CancellationToken;
		var signed = await Unit.ConvertAsync(Quantity.Create((sbyte)-1, Unit.Length.Centimeter), "mm", token);
		Assert.Equal((sbyte)-10, Assert.IsType<sbyte>(signed.Value.Value));

		var unsigned = await Unit.ConvertAsync((byte)2, "cm", "mm", token);
		Assert.Equal((byte)20, Assert.IsType<byte>(unsigned.Value.Value));

		var widened = await Unit.ConvertAsync((byte)26, "cm", "mm", token);
		Assert.Equal(260m, Assert.IsType<decimal>(widened.Value.Value));

		var fractional = await Unit.ConvertAsync((sbyte)-1, "mm", "cm", token);
		Assert.Equal(-0.1m, Assert.IsType<decimal>(fractional.Value.Value));
	}

	[Fact]
	public async Task RejectsConversionResultsInTheWrongUnit()
	{
		var token = TestContext.Current.CancellationToken;
		IUnitProvider[] providers = [new Provider(new Definition("PACK-12"))];
		await Assert.ThrowsAsync<InvalidOperationException>(() =>
			Unit.ConvertAsync(1m, "PACK-12", "kg", providers, [new FixedResult(new Quantity(12m, Unit.Weight.Gram))], token).AsTask());
		await Assert.ThrowsAsync<InvalidOperationException>(() =>
			Unit.ConvertAsync(1m, "PACK-12", "kg", providers, [new FixedResult(default)], token).AsTask());

		var result = await Unit.ConvertAsync(1m, "PACK-12", "kg", providers, [new FixedResult(new Quantity(12m, new Definition("kg")))], token);
		Assert.Equal(new Quantity(12m, Unit.Weight.Kilogram), result);
		Assert.Same(Unit.Weight.Kilogram, result.Value.Unit);
	}

	[Fact]
	public async Task ReportsConflictsRegardlessOfSourceOrder()
	{
		var token = TestContext.Current.CancellationToken;
		var custom = new Provider(new Definition("g"));
		this.Register(custom);
		var duplicate = await Assert.ThrowsAsync<InvalidOperationException>(() => Unit.GetAsync(token).AsTask());
		Assert.Contains(nameof(Unit), duplicate.Message);
		Assert.Contains(nameof(Provider), duplicate.Message);
		Unit.Providers.Remove(custom);
		this.Register(new Provider(new Definition("PACK-12")));
		this.Register(new Packs());
		this.Register(new Packs());
		await Assert.ThrowsAsync<InvalidOperationException>(() => Unit.ConvertAsync(1m, "PACK-12", "g", token).AsTask());
	}

	[Fact]
	public async Task ResolvesAttributedConverterFromTheCurrentHost()
	{
		var services = new ServiceCollection();
		services.Register(typeof(Unit).Assembly, new ConfigurationBuilder().Build());
		services.AddSingleton(new PackConverter(3m));
		services.AddSingleton<IUnitProvider>(new Provider(new PackUnit("HOST-PACK")));
		var host = new ServiceProviderFactory().CreateServiceProvider(services);
		await using var disposal = (IAsyncDisposable)host;
		await using var application = new TestApplicationContext(host);
		application.Initialize();

		var result = await Unit.ConvertAsync(2m, "HOST-PACK", "kg", TestContext.Current.CancellationToken);
		Assert.Equal(6m, result.Value.Value);
	}

	[Fact]
	public async Task DeclinedConverterRunsOnceAndConflictingDeclarationsAreReported()
	{
		var token = TestContext.Current.CancellationToken;
		var declined = new DecliningConverter();
		var source = new PackUnit("SOURCE", declined);
		var target = new PackUnit("TARGET", declined);
		var result = await Unit.ConvertAsync(1m, source.Code, target.Code, [new Provider(source), new Provider(target)],
			[declined, new FixedResult(new Quantity(2m, target))], token);
		Assert.Equal(2m, result.Value.Value);
		Assert.Equal(1, declined.Calls);

		IUnitConverter first = new FixedResult(new Quantity(2m, target));
		IUnitConverter second = new FixedResult(new Quantity(3m, target));
		IUnitProvider[] providers = [new Provider(new PackUnit(source.Code, first)), new Provider(new PackUnit(target.Code, second))];
		await Assert.ThrowsAsync<InvalidOperationException>(() => Unit.ConvertAsync(1m, source.Code, target.Code, providers, [], token).AsTask());
	}

	[Fact]
	public async Task MergesHostServicesAndExplicitRegistrationsByReference()
	{
		var token = TestContext.Current.CancellationToken;
		var point = new Definition("POINT");
		var provider = new Provider(point);
		var services = new ServiceCollection();
		services.Register(typeof(Unit).Assembly, new ConfigurationBuilder().Build());
		services.AddSingleton<IUnitProvider>(provider);
		var host = new ServiceProviderFactory().CreateServiceProvider(services);

		await using(var disposal = (IAsyncDisposable)host)
		await using(var application = new TestApplicationContext(host))
		{
			application.Initialize();
			Unit.Providers.Add(provider);
			Unit.Providers.Add(provider);
			Assert.Single(Unit.Providers);
			Assert.Same(point, await Unit.FindAsync("point", token));
			var filtered = await Unit.GetAsync(item => !ReferenceEquals(provider, item), token);
			Assert.False(filtered.ContainsKey("POINT"));
			Assert.Same(Unit.Weight.Gram, filtered["g"]);
		}

		Assert.Null(await Unit.FindAsync("point", token));
	}

	[Fact]
	public async Task RegistrationDuringEnumerationTakesEffectOnTheNextQuery()
	{
		var token = TestContext.Current.CancellationToken;
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		this.Register(new PausedProvider(entered, resume.Task));
		var pending = Unit.GetAsync(token).AsTask();

		try
		{
			await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
			this.Register(new Provider(new Definition("ADDED-LATER")));
		}
		finally
		{
			resume.TrySetResult();
		}

		Assert.False((await pending).ContainsKey("ADDED-LATER"));
		Assert.True((await Unit.GetAsync(token)).ContainsKey("ADDED-LATER"));
	}

	private sealed class PausedProvider(TaskCompletionSource entered, Task resume) : IUnitProvider
	{
		public async IAsyncEnumerable<IUnit> GetAsync([EnumeratorCancellation] CancellationToken cancellation)
		{
			entered.TrySetResult();
			await resume.WaitAsync(cancellation);
			yield return new Definition("PAUSED");
		}
	}

	private sealed class TestApplicationContext(IServiceProvider services) : ApplicationContext(services);

	private void Register(IUnitProvider provider)
	{
		Unit.Providers.Add(provider);
		_providers.Add(provider);
	}

	private void Register(IUnitConverter converter)
	{
		Unit.Converters.Add(converter);
		_converters.Add(converter);
	}

	public void Dispose()
	{
		foreach(var provider in _providers)
			Unit.Providers.Remove(provider);

		foreach(var converter in _converters)
			Unit.Converters.Remove(converter);

		if(ApplicationContext.Current is TestApplicationContext)
			typeof(ApplicationContext).GetField("_current", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, _previous);
	}

	[UnitConverter(typeof(PackConverter))]
	private class PackUnit(string code, IUnitConverter converter = null) : IUnit
	{
		public string Code => code;
		public string Name => code;
		public string Symbol => code;
		public IUnitConverter Converter => converter;
	}

	[UnitConverter<Packs>]
	private sealed class Dozen() : PackUnit("PACK-12");

	private sealed class CrateConverter() : UnitConverterBase(UnitKind.Weight, ("CRATE", new(2.5m)));

	private sealed class PackConverter(decimal weight) : UnitConverterBase(UnitKind.Weight)
	{
		public PackConverter() : this(12m) { }

		protected override bool TryGetParameters(IUnit unit, out Parameters parameters)
		{
			if(unit is not PackUnit)
				return base.TryGetParameters(unit, out parameters);

			parameters = new(weight);
			return true;
		}
	}

	private sealed class Definition(string code) : IUnit
	{
		public string Code => code;
		public string Name => code;
		public string Symbol => code;
	}

	private sealed class Provider(IUnit unit) : IUnitProvider
	{
		IAsyncEnumerable<IUnit> IUnitProvider.GetAsync(CancellationToken cancellation) =>
			Zongsoft.Collections.Enumerable.EnumerateAsync<IUnit>(new[] { unit }, cancellation);
	}

	private sealed class DecliningConverter : IUnitConverter
	{
		public int Calls { get; private set; }

		public ValueTask<Quantity?> ConvertAsync(Quantity quantity, IUnit target, CancellationToken cancellation)
		{
			this.Calls++;
			return ValueTask.FromResult<Quantity?>(null);
		}
	}

	private sealed class FixedResult(Quantity result) : IUnitConverter
	{
		public ValueTask<Quantity?> ConvertAsync(Quantity quantity, IUnit target, CancellationToken cancellation) => ValueTask.FromResult<Quantity?>(result);
	}

	private sealed class Packs : IUnitConverter
	{
		ValueTask<Quantity?> IUnitConverter.ConvertAsync(Quantity quantity, IUnit target, CancellationToken cancellation) =>
			ValueTask.FromResult<Quantity?>(quantity.Unit.Code == "PACK-12" && target.Code == "g" ? new Quantity((decimal)quantity.Value * 12m, target) : null);
	}
}

[CollectionDefinition("UnitCatalog", DisableParallelization = true)]
public sealed class UnitCatalogCollection;

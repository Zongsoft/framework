using System;
using System.Data;
using System.Collections;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

[Collection(nameof(DataConnectorCollection))]
public sealed class ExecutionParameterTest : IAsyncDisposable
{
	private readonly DataAccessor _access = new(nameof(ExecutionParameterTest));
	private readonly DataCommand _command = new(null, $"Parameters{Guid.NewGuid():N}");
	private readonly DataConnectorTest.DataDriverMocker _driver = new();

	public ExecutionParameterTest()
	{
		_command.Parameters.Add("Value", DataType.Int32);
		((DataProvider)_access.Provider).Multiplexer = new Multiplexer(new DataConnectorTest.DataSourceMocker(_driver));
		Mapping.Default.Commands.Add(_command);
	}

	public async ValueTask DisposeAsync()
	{
		try
		{
			await _access.DisposeAsync();
		}
		finally
		{
			Mapping.Default.Commands.Remove(_command.QualifiedName);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Binding_PreservesEnumerationAndDisposalFailures(bool strict)
	{
		var read = new AggregateException(new ApplicationException());
		var cleanup = new ApplicationException();
		var parameters = new Parameters(null, read, cleanup);

		var failure = await Assert.ThrowsAsync<AggregateException>(() => this.BindAsync(parameters, strict));

		Assert.Equal(new Exception[] { read, cleanup }, failure.InnerExceptions);
		Assert.Equal(1, parameters.Disposals);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Binding_PropagatesRepeatedFailureOnce(bool strict)
	{
		var error = new ApplicationException();
		var parameters = new Parameters(null, error, error);

		Assert.Same(error, await Assert.ThrowsAsync<ApplicationException>(() => this.BindAsync(parameters, strict)));
		Assert.Equal(1, parameters.Disposals);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Binding_PropagatesSingleFailureUnchanged(bool disposing)
	{
		var error = new ApplicationException();
		var parameters = new Parameters(new("Value", 1), disposing ? null : error, disposing ? error : null);

		Assert.Same(error, await Assert.ThrowsAsync<ApplicationException>(() => this.BindAsync(parameters)));
		Assert.Equal(1, parameters.Disposals);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Execution_DisposesSingleUseInputsOnceWhenOptionsChangeBeforeBinding(bool strict)
	{
		var parameters = new Parameters(new("Value", 17), null, null);
		using var context = new DataExecuteContext(_access, _command.Name, true, typeof(int), parameters);
		await using var session = context.Session;
		context.Options.Strict = strict;
		var cancellation = TestContext.Current.CancellationToken;
		await using var iterator = new ExecutionStatementBuilder().BuildAsync(context, cancellation).GetAsyncEnumerator(cancellation);

		Assert.True(await iterator.MoveNextAsync());
		var statement = Assert.IsType<ExecutionStatement>(iterator.Current);
		Assert.Equal(17, Assert.Single(statement.Parameters).Value);
		await new DataExecuteExecutor().ExecuteAsync(context, statement, cancellation);
		Assert.Equal(1, parameters.Disposals);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task StrictBinding_ReusesArraysAndPreservesOutputIdentity(bool array)
	{
		var output = Parameter.Output("Value");
		_command.Parameters.Clear();
		_command.Parameters.Add(output.Name, DataType.Int32, output.Direction);
		IEnumerable<Parameter> parameters = array ? new[] { output } : new Parameters(output, null, null);
		using var context = new DataExecuteContext(_access, _command.Name, true, typeof(int), parameters, new DataExecuteOptions { Strict = true });
		await using var session = context.Session;
		await using var iterator = new ExecutionStatementBuilder().BuildAsync(context).GetAsyncEnumerator();

		Assert.True(await iterator.MoveNextAsync());
		Assert.Same(output, Assert.Single(context.Parameters));

		if(parameters is Parameters sequence)
			Assert.Equal(1, sequence.Disposals);
		else
			Assert.Same(parameters, context.Parameters);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task BindingPreservesAnsiDeclaration(bool strict)
	{
		_command.Parameters.Clear();
		_command.Parameters.Add("Value", DataType.AnsiString, 12);
		using var context = new DataExecuteContext(_access, _command.Name, true, typeof(string), new[] { new Parameter("Value", "ABC") }, new DataExecuteOptions { Strict = strict });
		await using var session = context.Session;
		var cancellation = TestContext.Current.CancellationToken;
		await using var iterator = new ExecutionStatementBuilder().BuildAsync(context, cancellation).GetAsyncEnumerator(cancellation);
		Assert.True(await iterator.MoveNextAsync());
		var expression = Assert.Single(iterator.Current.Parameters);

		Assert.Equal(DataType.AnsiString, expression.Type);
		Assert.Equal("ABC", expression.Value);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task BindAndCloneSnapshotParameterFacets(bool strict)
	{
		_command.Parameters.Clear();
		var direction = new[] { ParameterDirection.Input, ParameterDirection.InputOutput, ParameterDirection.Output, ParameterDirection.ReturnValue };
		var parameters = new List<Parameter>();

		foreach(var item in direction)
		{
			var declaration = _command.Parameters.Add(item.ToString(), DataType.Decimal, 18, item);
			declaration.Alias = $"p{parameters.Count}";
			declaration.Precision = 0;
			declaration.Scale = 0;
			declaration.Nullable = false;
			parameters.Add(new Parameter(declaration.Name, 1m, item));
		}

		using var context = new DataExecuteContext(_access, _command.Name, true, typeof(int), parameters, new DataExecuteOptions { Strict = strict });
		await using var session = context.Session;
		var cancellation = TestContext.Current.CancellationToken;
		await using var iterator = new ExecutionStatementBuilder().BuildAsync(context, cancellation).GetAsyncEnumerator(cancellation);
		Assert.True(await iterator.MoveNextAsync());
		var expressions = iterator.Current.Parameters;

		Assert.Equal(direction.Length, expressions.Count);

		for(int i = 0; i < expressions.Count; i++)
		{
			var declaration = (DataCommandParameter)_command.Parameters[i];
			declaration.Length = 4;
			declaration.Precision = 3;
			declaration.Scale = 1;
			declaration.Nullable = true;

			var expression = expressions[$"p{i}"];

			Assert.Equal(direction[i], expression.Direction);

			if(expression.Direction is ParameterDirection.Output or ParameterDirection.ReturnValue)
				Assert.False(expression.IsChanged);

			var clone = expression.Clone("copy");

			Assert.Equal(expression.IsChanged, clone.IsChanged);
			Assert.Equal(18, clone.Length);
			Assert.Equal((byte)0, clone.Precision);
			Assert.Equal((byte)0, clone.Scale);
			Assert.False(clone.Nullable);
		}

		var plain = Expression.Parameter("plain", DataType.String).Clone();

		Assert.Null(plain.Precision);
		Assert.Null(plain.Scale);
		Assert.Null(plain.Nullable);
	}

	[Fact]
	public async Task StrictBinding_DistinguishesMissingAndNullDefaults()
	{
		var declaration = (DataCommandParameter)_command.Parameters["Value"];
		await Assert.ThrowsAsync<ArgumentException>(() => this.BindAsync([], true));
		declaration.Value = DBNull.Value;
		await this.BindAsync([], true);
		declaration.Nullable = false;
		await Assert.ThrowsAsync<ArgumentNullException>(() => this.BindAsync([], true));
		await Assert.ThrowsAsync<ArgumentNullException>(() => this.BindAsync([new Parameter("Value", null)], true));
		await this.BindAsync([new Parameter("Value", 4)], true);
	}

	[Fact]
	public async Task StrictBinding_ValidatesArrayElementsInOrder()
	{
		var parameters = new Parameter[] { new("Value", 1), new("value", 2), new("Unknown", 3) };
		var error = await Assert.ThrowsAsync<ArgumentException>(() => this.BindAsync(parameters, true));

		Assert.Equal("value", error.ParamName);
	}

	[Fact]
	public async Task StrictBinding_PreservesValidationAndDisposalFailures()
	{
		var cleanup = new ApplicationException();
		var parameters = new Parameters(new("Unknown", 1), null, cleanup);
		using var context = new DataExecuteContext(_access, _command.Name, true, typeof(int), parameters);
		await using var session = context.Session;

		context.Options.Strict = true; // 在创建上下文后启用校验，以便保留原始枚举器。
		await using var iterator = new ExecutionStatementBuilder().BuildAsync(context).GetAsyncEnumerator();
		var failure = await Assert.ThrowsAsync<AggregateException>(() => iterator.MoveNextAsync().AsTask());

		Assert.Collection(failure.InnerExceptions,
			error => Assert.Equal("Unknown", Assert.IsType<ArgumentException>(error).ParamName),
			error => Assert.Same(cleanup, error));
		Assert.Equal(1, parameters.Disposals);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Outputs_PreserveParameterAndDisposalFailures(bool lookup)
	{
		var read = new ApplicationException();
		var cleanup = new ApplicationException();
		var parameters = new Parameters(Parameter.Output("Value"), lookup ? null : read, cleanup);
		using var context = new DataExecuteContext(_access, _command.Name, true, typeof(int), parameters);
		await using var session = context.Session;

		var failure = await Assert.ThrowsAsync<AggregateException>(() =>
			new DataExecuteExecutor().ExecuteAsync(context, new ExecutionStatement(_command), TestContext.Current.CancellationToken).AsTask());

		Assert.Collection(failure.InnerExceptions, error =>
		{
			if(lookup)
				Assert.IsType<InvalidOperationException>(error);
			else
				Assert.Same(read, error);
		}, error => Assert.Same(cleanup, error));
		Assert.Equal(1, parameters.Disposals);
		Assert.Equal(1, Assert.Single(_driver.Commands).DisposeCount);
	}

	private async Task BindAsync(IEnumerable<Parameter> parameters, bool strict = false)
	{
		using var context = new DataExecuteContext(_access, _command.Name, true, typeof(int), parameters, new DataExecuteOptions { Strict = strict });
		await using var session = context.Session;
		await using var iterator = new ExecutionStatementBuilder().BuildAsync(context).GetAsyncEnumerator();
		await iterator.MoveNextAsync();
	}

	private sealed class Parameters(Parameter value, Exception read, Exception cleanup) : IEnumerable<Parameter>, IEnumerator<Parameter>
	{
		private bool _started;
		public int Disposals { get; private set; }
		public Parameter Current => value;
		object IEnumerator.Current => this.Current;
		public IEnumerator<Parameter> GetEnumerator() => this;
		IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
		public void Reset() => throw new NotSupportedException();

		public bool MoveNext()
		{
			if(read != null)
				throw read;

			if(_started)
				return false;

			_started = true;
			return true;
		}

		public void Dispose()
		{
			this.Disposals++;
			if(cleanup != null)
				throw cleanup;
		}
	}

	private sealed class Multiplexer(IDataSource source) : IDataMultiplexer
	{
		public IDataSourceProvider Provider => throw new NotSupportedException();
		public IDataSourceSelector Selector => throw new NotSupportedException();
		public IDataSource GetSource(IDataAccessContextBase context) => source;
	}
}

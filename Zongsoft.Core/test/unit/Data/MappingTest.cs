using System;
using System.Data;
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Tests;

[CollectionDefinition(Name)]
public sealed class MappingCollection
{
	public const string Name = nameof(MappingCollection);
}

[Collection(MappingCollection.Name)]
public class MappingTest
{
	[Fact]
	public void ScriptSeparatesMutability()
	{
		const string SQL = "SELECT 1";
		var commands = new DataCommandCollection();
		var read = commands.Script("SQLite", SQL);
		var insert = commands.Script("SQLite", DataCommandMutability.Insert, SQL);
		var upsert = commands.Script("SQLite", DataCommandMutability.Upsert, SQL);
		var write = commands.Script("SQLite", true, SQL);

		Assert.Equal(4, commands.Count);
		Assert.Equal(DataCommandMutability.None, read.Mutability);
		Assert.Equal(DataCommandMutability.Insert, insert.Mutability);
		Assert.Equal(DataCommandMutability.Upsert, upsert.Mutability);
		Assert.Same(read, commands.Script("sqlite", false, SQL));
		Assert.Same(insert, commands[insert.QualifiedName]);
		Assert.Same(upsert, commands.Script("sqlite", DataCommandMutability.Insert | DataCommandMutability.Update, SQL));
		Assert.Same(write, commands.Script("sqlite", DataCommandMutability.Delete | DataCommandMutability.Upsert, SQL));
	}

	[Fact]
	public void ScriptKeepsDriverAndScriptBoundaries()
	{
		var commands = new DataCommandCollection();
		Assert.NotSame(commands.Script("A:B", "SELECT 1"), commands.Script("A", "B:SELECT 1"));
	}

	[Fact]
	public void ScriptRejectsChangedMutability()
	{
		const string SQL = "SELECT 1";
		var commands = new DataCommandCollection();
		var command = commands.Script("SQLite", SQL);
		command.Mutability = DataCommandMutability.Update;

		Assert.Throws<InvalidOperationException>(() => commands.Script("sqlite", false, SQL));
		Assert.Same(command, Assert.Single(commands));
		Assert.Equal(DataCommandMutability.Update, command.Mutability);
	}

	[Fact]
	public void ScriptRejectsMutabilityChangedDuringParameterEnumeration()
	{
		const string SQL = "SELECT @value";
		var commands = new DataCommandCollection();
		var command = commands.Script("SQLite", SQL, new DataCommandParameter("@value", DataType.Int32));

		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, Parameters()));
		Assert.Equal(DataCommandMutability.Update, command.Mutability);

		IEnumerable<DataCommandParameter> Parameters()
		{
			yield return new DataCommandParameter("@value", DataType.Int32);
			command.Mutability = DataCommandMutability.Update;
		}
	}

	[Fact]
	public void ScriptRejectsChangedCommandType()
	{
		const string SQL = "SELECT 1";
		var commands = new DataCommandCollection();
		var command = commands.Script("SQLite", SQL);
		command.Type = DataCommandType.Procedure;
		command.Alias = "SomeProcedure";

		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL));
		Assert.Same(command, Assert.Single(commands));
		Assert.Equal(DataCommandType.Procedure, command.Type);
	}

	[Fact]
	public void ScriptRejectsReplacedScript()
	{
		const string SQL = "SELECT 'A'";
		var commands = new DataCommandCollection();
		var command = commands.Script("SQLite", SQL);
		command.Script("sqlite", "SELECT 'a'");

		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL));
		Assert.Same(command, Assert.Single(commands));
		Assert.Equal("SELECT 'a'", command.Scriptor.GetScript("SQLite"));
	}

	[Fact]
	public void ScriptChecksParameterDeclarations()
	{
		const string SQL = "SELECT @value";
		var commands = new DataCommandCollection();
		var command = commands.Script("SQLite", SQL, Parameter());

		Assert.Same(command, commands.Script("sqlite", SQL, Parameter(name: "VALUE")));
		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, Parameter(name: "other")));
		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, Parameter(type: DataType.AnsiString)));
		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, Parameter(direction: ParameterDirection.InputOutput)));
		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, Parameter(length: 32)));
		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, Parameter(alias: "@other")));
		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, Parameter(value: "other")));
		Assert.Same(command, commands.Script("SQLite", SQL, Parameter()));
		Assert.Same(command, Assert.Single(commands));

		static DataCommandParameter Parameter(string name = "value", DataType type = null, ParameterDirection direction = ParameterDirection.Input,
			int length = 16, string alias = "@value", string value = "default") =>
			new(name, type ?? DataType.String, length, value, direction) { Alias = alias };
	}

	[Fact]
	public void ScriptChecksPlaceholderSpelling()
	{
		const string SQL = "SELECT @Value";
		var commands = new DataCommandCollection();
		var command = commands.Script("SQLite", SQL, new DataCommandParameter("@Value", DataType.Int32));

		Assert.Throws<InvalidOperationException>(() => commands.Script("sqlite", SQL, new DataCommandParameter("@value", DataType.Int32)));
		Assert.Same(command, commands.Script("sqlite", SQL, new DataCommandParameter("@Value", DataType.Int32)));
		Assert.Same(command.Parameters[0], command.Parameters["@value"]);
	}

	[Fact]
	public void ScriptChecksDateTimeKindsAndOffsets()
	{
		const string SQL = "SELECT @date, @timestamp";
		var commands = new DataCommandCollection();
		var utc = new DateTime(2026, 1, 20, 12, 34, 56, DateTimeKind.Utc);
		var timestamp = new DateTimeOffset(utc);
		var command = commands.Script("SQLite", SQL, Parameters(utc, timestamp));

		Assert.Same(command, commands.Script("SQLite", SQL, Parameters(utc, timestamp)));
		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, Parameters(utc.AddTicks(1), timestamp)));
		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, Parameters(DateTime.SpecifyKind(utc, DateTimeKind.Local), timestamp)));
		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, Parameters(utc, timestamp.ToOffset(TimeSpan.FromHours(8)))));
		Assert.Same(command, Assert.Single(commands));

		static DataCommandParameter[] Parameters(DateTime date, DateTimeOffset timestamp) =>
		[
			new("@date", DataType.DateTime, date),
			new("@timestamp", DataType.DateTimeOffset, timestamp),
		];
	}

	[Fact]
	public void ScriptChecksNumericRepresentations()
	{
		Check(DataType.Single, 0F, float.NegativeZero);
		Check(DataType.Double, 0D, double.NegativeZero);
		Check(DataType.Single, BitConverter.Int32BitsToSingle(0x7FC00001), BitConverter.Int32BitsToSingle(0x7FC00002));
		Check(DataType.Double, BitConverter.Int64BitsToDouble(0x7FF8000000000001), BitConverter.Int64BitsToDouble(0x7FF8000000000002));
		Check(DataType.Decimal, 12.3M, 12.3000M);
		Check(DataType.Decimal, 0M, new decimal(0, 0, 0, true, 0));
		Check(DataType.Decimal, 12.3M, 12.4M);

		static void Check<T>(DataType type, T value, T other) where T : struct
		{
			const string SQL = "SELECT @value";
			var commands = new DataCommandCollection();
			var command = commands.Script("SQLite", SQL, new DataCommandParameter("@value", type, value));

			Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, new DataCommandParameter("@value", type, other)));
			Assert.Same(command, commands.Script("SQLite", SQL, new DataCommandParameter("@value", type, value)));
			Assert.Same(command, Assert.Single(commands));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ScriptRejectsNullParameterDeclarations(bool cached)
	{
		const string SQL = "SELECT @value";
		var commands = new DataCommandCollection();
		var command = cached ? commands.Script("SQLite", SQL, new DataCommandParameter("@value", DataType.Int32)) : null;

		Assert.Throws<ArgumentException>("parameters", () => commands.Script("SQLite", SQL, new DataCommandParameter[] { null }));

		var cleanup = new InvalidOperationException();
		var declarations = new FailingDeclarations(null, cleanup, hasCurrent: true);
		var error = Assert.Throws<AggregateException>(() => commands.Script("SQLite", SQL, declarations));
		Assert.Collection(error.InnerExceptions,
			first => Assert.Equal("parameters", Assert.IsType<ArgumentException>(first).ParamName),
			second => Assert.Same(cleanup, second));
		Assert.Equal(1, declarations.Disposals);

		if(cached)
			Assert.Same(command, Assert.Single(commands));
		else
			Assert.Empty(commands);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ScriptPreservesParameterEnumerationFailures(bool cached)
	{
		const string SQL = "SELECT @value";
		var commands = new DataCommandCollection();
		var command = cached ? commands.Script("SQLite", SQL, new DataCommandParameter("@value", DataType.Int32)) : null;
		var read = new AggregateException(new ApplicationException());
		var cleanup = new InvalidOperationException();

		foreach(var current in new[] { false, true })
		{
			var declarations = new FailingDeclarations(read, cleanup, current);
			var error = Assert.Throws<AggregateException>(() => commands.Script("SQLite", SQL, declarations));
			Assert.Collection(error.InnerExceptions, first => Assert.Same(read, first), second => Assert.Same(cleanup, second));
			Assert.Equal(1, declarations.Disposals);
		}

		var readOnly = new FailingDeclarations(read, null);
		var cleanupOnly = new FailingDeclarations(null, cleanup);
		Assert.Same(read, Assert.Throws<AggregateException>(() => commands.Script("SQLite", SQL, readOnly)));
		Assert.Same(cleanup, Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, cleanupOnly)));
		Assert.Equal(1, readOnly.Disposals);
		Assert.Equal(1, cleanupOnly.Disposals);

		if(cached)
			Assert.Same(command, Assert.Single(commands));
		else
			Assert.Empty(commands);
	}

	[Fact]
	public void ScriptSupportsChainedParametersAndChecksTheirOrder()
	{
		const string SQL = "SELECT @a, @b";
		var commands = new DataCommandCollection();
		var command = commands.Script("SQLite", SQL).Parameter("@a", DataType.Int32);
		var first = new DataCommandParameter("@a", DataType.Int32);
		var second = new DataCommandParameter("@b", DataType.Int32);

		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, first, second));
		Assert.Same(command, commands.Script("SQLite", SQL).Parameter("@b", DataType.Int32));
		Assert.Same(command, commands.Script("SQLite", SQL));
		Assert.Same(command, commands.Script("SQLite", SQL, first, second));
		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, first));
		Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, second, first));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ScriptChecksCompetingRegistrationWithoutReplayingParameters(bool conflict)
	{
		const string SQL = "SELECT @value";
		var commands = new DataCommandCollection();
		IDataCommand registered = null;
		var iterations = 0;

		if(conflict)
			Assert.Throws<InvalidOperationException>(() => commands.Script("SQLite", SQL, Parameters()));
		else
		{
			var command = commands.Script("SQLite", SQL, Parameters());
			Assert.Same(registered, command);
		}

		Assert.Equal(1, iterations);
		Assert.Same(registered, Assert.Single(commands));

		IEnumerable<DataCommandParameter> Parameters()
		{
			iterations++;
			registered = commands.Script("SQLite", SQL, new DataCommandParameter("@value", DataType.String));
			yield return new DataCommandParameter("@value", conflict ? DataType.Int32 : DataType.String);
		}
	}

	[Fact]
	public void Script()
	{
		const int COUNT = 10000;

		//清空命令和实体映射集合，确保测试不受其他测试的残留影响
		Mapping.Default.Commands.Clear();
		Mapping.Default.Entities.Clear();

		Assert.Empty(Mapping.Default.Commands);
		Assert.Empty(Mapping.Default.Entities);

		var command = Mapping.Default.Commands.Script("MySql", "SELECT * FROM Table");
		Assert.NotNull(command);
		Assert.NotNull(command.Name);
		Assert.NotEmpty(command.Name);
		Assert.NotNull(command.Scriptor);
		Assert.Single(Mapping.Default.Commands);

		var other = Mapping.Default.Commands.Script("MySql", "SELECT * FROM Table");
		Assert.NotNull(other);
		Assert.Equal(command, other);
		Assert.Same(command, other);
		Assert.Single(Mapping.Default.Commands);

		Assert.True(Mapping.Default.Commands.Remove(command.QualifiedName));
		Assert.Empty(Mapping.Default.Commands);

		//清空命令映射集合
		Mapping.Default.Commands.Clear();
		Assert.Empty(Mapping.Default.Commands);
		Parallel.For(0, COUNT, index =>
		{
			command = Mapping.Default.Commands.Script("MySql", $"SELECT * FROM Table{index}");
			Assert.NotNull(command);
		});
		Assert.Equal(COUNT, Mapping.Default.Commands.Count);

		//清空命令映射集合
		Mapping.Default.Commands.Clear();
		Assert.Empty(Mapping.Default.Commands);
		Parallel.For(0, COUNT, index =>
		{
			var script = $"SELECT * FROM Table{index}";
			var command = Mapping.Default.Commands.Script("MySql", script);

			Assert.NotNull(command);
			Assert.NotNull(command.QualifiedName);
			Assert.NotEmpty(command.QualifiedName);
			Assert.True(Mapping.Default.Commands.Remove(command.QualifiedName));
		});

		Assert.Empty(Mapping.Default.Commands);
	}

	private sealed class FailingDeclarations(Exception read, Exception cleanup, bool hasCurrent = false) : IEnumerable<DataCommandParameter>, IEnumerator<DataCommandParameter>
	{
		private int _index;

		public int Disposals { get; private set; }
		public DataCommandParameter Current => read == null ? null : throw read;
		object IEnumerator.Current => this.Current;
		public IEnumerator<DataCommandParameter> GetEnumerator() => this;
		IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
		public bool MoveNext() => hasCurrent ? _index++ == 0 : read == null ? false : throw read;
		public void Reset() => throw new NotSupportedException();

		public void Dispose()
		{
			this.Disposals++;
			if(cleanup != null)
				throw cleanup;
		}
	}
}

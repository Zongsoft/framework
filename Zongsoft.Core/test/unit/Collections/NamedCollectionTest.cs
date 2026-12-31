using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;

namespace Zongsoft.Collections.Tests;

public class NamedCollectionTest
{
	[Fact]
	public void ReadOnlySnapshotRetainsOrderAndElementReferences()
	{
		var first = new Entry("Zulu");
		var second = new Entry("Alpha");
		var source = new List<Entry> { first, second };
		var enumerations = 0;
		var selections = 0;
		var items = new ReadOnlyNamedCollection<Entry>(GetItems(), item =>
		{
			selections++;
			return item.Name;
		});

		source.Clear();
		first.Title = "Updated";
		Assert.Equal(2, items.Count);
		Assert.Same(first, items[0]);
		Assert.Same(second, items[^1]);
		Assert.Equal("Updated", items["zulu"].Title);
		Assert.True(items.Contains("ALPHA"));
		Assert.Equal(1, items.IndexOf("alpha"));
		Assert.True(items.TryGetValue("Alpha", out var item, out var index));
		Assert.Same(second, item);
		Assert.Equal(1, index);
		Assert.True(items.TryGetValue("Zulu", out var found));
		Assert.Same(first, found);
		Assert.Equal(new[] { first, second }, items);
		Assert.Equal(new[] { first, second }, ((IEnumerable)items).Cast<Entry>());
		Assert.False(items is IList<Entry>);
		Assert.Equal(1, enumerations);
		Assert.Equal(2, selections);

		IEnumerable<Entry> GetItems()
		{
			enumerations++;
			foreach(var item in source)
				yield return item;
		}
	}

	[Fact]
	public void EmptyAndMissingNames()
	{
		var items = new ReadOnlyNamedCollection<int>([], static number => number.ToString());
		Assert.Empty(items);
		Assert.False(items.Contains("missing"));
		Assert.Equal(-1, items.IndexOf("missing"));
		Assert.False(items.TryGetValue("missing", out var value, out var index));
		Assert.Equal(0, value);
		Assert.Equal(-1, index);
		Assert.Throws<KeyNotFoundException>(() => items["missing"]);
		Assert.Throws<ArgumentOutOfRangeException>(() => items[0]);
	}

	[Fact]
	public void SelectorsAndComparers()
	{
		string[] names = ["Item", "item"];
		Assert.Throws<ArgumentException>(() => new NamedCollection<string>(names, static name => name));
		Assert.Throws<ArgumentException>(() => new ReadOnlyNamedCollection<string>(names, static name => name));
		var items = new NamedCollection<string>(names, static name => name, StringComparer.Ordinal);
		var snapshot = new ReadOnlyNamedCollection<string>(items, static name => name, StringComparer.Ordinal);

		Assert.Equal(0, items.IndexOf("Item"));
		Assert.Equal(1, snapshot.IndexOf("item"));
		Assert.False(items.TryGetValue("ITEM", out _));
		Assert.False(snapshot.TryGetValue("ITEM", out _));
		Assert.True(items.Remove("item"));
		Assert.False(items.Contains("item"));
		Assert.Equal("item", snapshot["item"]);
	}

	[Fact]
	public void InvalidNamesAndItems()
	{
		Assert.Throws<ArgumentNullException>("items", () => new ReadOnlyNamedCollection<string>(null, static item => item));
		Assert.Throws<ArgumentNullException>("nameSelector", () => new NamedCollection<string>(null));
		Assert.Throws<ArgumentNullException>("item", () => new ReadOnlyNamedCollection<Entry>([null], static item => item.Name));
		Assert.Throws<ArgumentNullException>("name", () => new ReadOnlyNamedCollection<Entry>([new(null)], static item => item.Name));

		var items = new NamedCollection<Entry>(static item => item.Name);
		Assert.Throws<ArgumentNullException>("item", () => items.Add(null));
		Assert.Throws<ArgumentException>("name", () => items.TryAdd(new(" ")));
		Assert.Throws<ArgumentException>("name", () => items.Insert(0, new("")));
		Assert.Empty(items);
	}

	[Fact]
	public void InsertReplaceAndRemoveMaintainIndexes()
	{
		var first = new Entry("A");
		var second = new Entry("B");
		var third = new Entry("C");
		var items = new NamedCollection<Entry>(static item => item.Name) { first };
		Assert.True(items.TryAdd(third));
		items.Insert(1, second);
		Assert.Equal(new[] { first, second, third }, items);
		Assert.False(items.TryAdd(new("b")));
		Assert.Throws<ArgumentException>(() => items.Add(new("a")));
		Assert.Throws<ArgumentException>(() => items.Insert(0, new("C")));
		Assert.Throws<ArgumentException>(() => items[1] = new("c"));
		Assert.Throws<ArgumentException>("name", () => items[1] = new(" "));
		Assert.Same(second, items["B"]);
		Assert.Same(third, items[2]);

		var replacement = new Entry("D");
		items[1] = replacement;
		Assert.False(items.Contains("B"));
		Assert.Same(replacement, items["d"]);
		Assert.Equal(1, items.IndexOf("D"));
		items[1] = new("d");
		Assert.Equal("d", items["D"].Name);
		Assert.True(items.Remove("a", out var removed));
		Assert.Same(first, removed);
		Assert.False(items.Remove("missing"));
		Assert.True(items.TryGetValue("C", out var item, out var index));
		Assert.Same(third, item);
		Assert.Equal(1, index);
		items.RemoveAt(0);
		Assert.Same(third, Assert.Single(items));
		Assert.Equal(0, items.IndexOf("c"));
		items.Clear();
		Assert.Empty(items);
		Assert.False(items.Contains("c"));
	}

	[Fact]
	public void ListOperationsUseValuesEvenForStringElements()
	{
		var items = new NamedCollection<string>(["a", "b"], static item => "#" + item);
		IList<string> list = items;
		Assert.False(list.IsReadOnly);
		Assert.True(items.Contains("#A"));
		Assert.False(list.Contains("#A"));
		Assert.True(list.Contains("a"));
		Assert.Equal(1, list.IndexOf("b"));
		Assert.Equal(new[] { "a", "b" }, ((IEnumerable)items).Cast<string>());
		var array = new string[3];
		list.CopyTo(array, 1);
		Assert.Equal(new[] { null, "a", "b" }, array);
		Assert.False(list.Remove("#a"));
		Assert.True(list.Remove("a"));
		Assert.Equal(0, items.IndexOf("#b"));
		Assert.True(items.Remove("#B"));
		Assert.Empty(items);
	}

	private sealed class Entry(string name)
	{
		public string Name { get; } = name;
		public string Title { get; set; }
	}
}

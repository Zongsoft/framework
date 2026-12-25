namespace Zongsoft.Common.Tests;

public class HierarchyVector32Test
{
	[Theory]
	[InlineData(0x00000000u, 0x00000000u, true)]
	[InlineData(0x00000000u, 0xFFFFFFFFu, true)]
	[InlineData(0x01000000u, 0x00000000u, false)]
	[InlineData(0x01000000u, 0x01000000u, true)]
	[InlineData(0x01020000u, 0x01020000u, true)]
	[InlineData(0x01020300u, 0x01020300u, true)]
	[InlineData(0x01020304u, 0x01020304u, true)]
	[InlineData(0x01000000u, 0x01020000u, true)]
	[InlineData(0x01000000u, 0x01020304u, true)]
	[InlineData(0x01020000u, 0x01020300u, true)]
	[InlineData(0x01020000u, 0x01020304u, true)]
	[InlineData(0x01020300u, 0x01020304u, true)]
	[InlineData(0x01000000u, 0x02000000u, false)]
	[InlineData(0x01020000u, 0x01030000u, false)]
	[InlineData(0x01020300u, 0x01020400u, false)]
	[InlineData(0x01020304u, 0x01020305u, false)]
	[InlineData(0x01020000u, 0x01000000u, false)]
	[InlineData(0x01020304u, 0x01020000u, false)]
	[InlineData(0x01020000u, 0x0101FFFFu, false)]
	[InlineData(0x01020000u, 0x0102FFFFu, true)]
	[InlineData(0xFF000000u, 0xFFFFFFFFu, true)]
	[InlineData(0xFFFFFF00u, 0xFFFFFFFFu, true)]
	[InlineData(0xFFFFFFFFu, 0xFFFFFFFEu, false)]
	public void ContainsMatchesHierarchy(uint owner, uint child, bool expected)
	{
		Assert.Equal(expected, HierarchyVector32.Contains(owner, child));
	}

	[Theory]
	[InlineData(0x00000000u, 0x01000000u, true)]
	[InlineData(0x00000000u, 0x01020000u, false)]
	[InlineData(0x01000000u, 0x01020000u, true)]
	[InlineData(0x01020000u, 0x01020300u, true)]
	[InlineData(0x01020300u, 0x01020304u, true)]
	[InlineData(0x01000000u, 0x01020300u, false)]
	[InlineData(0x01020000u, 0x01030000u, false)]
	[InlineData(0x01020000u, 0x01020000u, false)]
	[InlineData(0x01020000u, 0x01000000u, false)]
	[InlineData(0x01000000u, 0x01000200u, false)]
	public void IsChildRequiresOneValidLevel(uint parent, uint child, bool expected)
	{
		Assert.Equal(expected, HierarchyVector32.IsChild(parent, child));
	}

	[Fact]
	public void RangeAndContainsAgreeAtSecondLevelBoundaries()
	{
		var vector = new HierarchyVector32(0x01020000u);
		var range = Zongsoft.Data.Range.Create(vector);

		Assert.Equal(0x01020000u, range.Minimum);
		Assert.Equal(0x0102FFFFu, range.Maximum);
		Assert.False(HierarchyVector32.Contains(vector.Value, range.Minimum.Value - 1));
		Assert.True(HierarchyVector32.Contains(vector.Value, range.Minimum.Value));
		Assert.True(HierarchyVector32.Contains(vector.Value, range.Maximum.Value));
		Assert.False(HierarchyVector32.Contains(vector.Value, range.Maximum.Value + 1));
	}
}

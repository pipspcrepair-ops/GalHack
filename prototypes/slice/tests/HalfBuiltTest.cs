namespace Slice.Tests;

/// <summary>
/// A blueprint half built is put down and gone on with (T7.39; Planning, 29 Dec): short of blocks and then of materials, whatever is done to its craft
/// between; from the disk, with its library file gone; by another sleeper from their own bag, and by two at once; one of two alike; after a death; and
/// ended on purpose or with its core; and what looking for a block to put on costs, on a big one. Two tools on one craft stand in for two players: none of it is run over a network.
/// <c>--part=short,saved,others,alike,dead,slope,ghost,search,look</c> runs some of it.
/// </summary>
public partial class HalfBuiltTest : BlueprintCargoTest
{
    protected override string Default => "short,saved,others,alike,dead,slope,ghost,search,look";
}

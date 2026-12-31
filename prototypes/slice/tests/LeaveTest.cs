namespace Slice.Tests;

/// <summary>
/// What leaves a structure that held it, and meets it again: <see cref="CarrierTest"/>'s own carrier and craft, on a fresh random world (<c>CarrierTest.Leaves.cs</c>).
/// - Out of the bay's mouth with a sleeper at the controls, by the keys, slow and fast, and against the carrier's side; one after the other, and one in again; off its roof, and against its side.
/// - Out of the mouth with the carrier under way: ahead, astern, sideways, climbing and sinking. Nothing knocks it.
/// - A craft let down on a lump that broke off its own back.
///
/// Run: tools\test.ps1 -Scene res://tests/LeaveTest.tscn (-Extra '--leaves=sleeper,both,roof,way,piece' for some of it; -Window saves pictures.)
/// </summary>
public partial class LeaveTest : CarrierTest
{
    protected override string Parts => "leaves";
}

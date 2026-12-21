namespace GalHack;

/// <summary>
/// Items that carry their age (F36, food spoiling): for each item id, how much of its shelf life its units have spent, 0 fresh to 1
/// spoiled, the mean over the stack. Anything holding counts by id that can say this (a bill, a store, a block's own hold) hands the
/// ages on wherever its items go, so a stack keeps its age through every move; one that can't gives its items as fresh.
/// </summary>
public interface IAged
{
    /// <summary>The share of its shelf life an item's units have spent: 0 for fresh, and for anything that never spoils.</summary>
    double SpentOf(string id);
}

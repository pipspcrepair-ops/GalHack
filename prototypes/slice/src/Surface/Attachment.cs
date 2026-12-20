using System;
using System.Collections.Generic;

namespace Slice.Surface;

/// <summary>
/// A thing's registrations with the one world it is in (ARCHITECTURE.md 5): its <c>Attach(world)</c> makes each one with the
/// step that undoes it, and <see cref="Detach"/> undoes exactly those, last first. Joining a world, moving between worlds and
/// leaving one go through this handle alone, so no list of steps is kept by hand and none is missed on the way out.
/// </summary>
public sealed class Attachment
{
    List<Action> _undo = new();

    /// <summary>One registration made, and the step that undoes it.</summary>
    public void OnDetach(Action undo) => (_undo ?? throw new InvalidOperationException("a registration made on a handle already detached")).Add(undo);

    /// <summary>Its registrations still stand (not detached yet).</summary>
    public bool Joined => _undo != null;

    /// <summary>Undoes every registration, last first. Detaching twice is a fault.</summary>
    public void Detach()
    {
        List<Action> undo = _undo ?? throw new InvalidOperationException("a handle detached twice");
        _undo = null;
        for (int i = undo.Count - 1; i >= 0; i--) undo[i]();
    }
}

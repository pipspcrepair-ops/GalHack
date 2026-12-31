using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Deco;
using GalHack.Deco.Engine;
using GalHack.Items;
using GalHack.Structures;
using Godot;
using GalHack.Physics.Engine;
using PhysicsSandbox.Bridges;
using Slice.Places;
using Int3 = GalHack.Structures.Int3;

namespace Slice.Vessels;

/// <summary>
/// One deco piece set on a structure: which piece, the grid cells it takes (it goes on the grid, on a
/// floor, a wall or a ceiling, and never overlaps a block or another piece), and its node.
/// </summary>
public sealed class DecoPlaced
{
    public string Piece;
    public Int3 Anchor;
    public int Yaw;
    public List<Int3> Cells = new();
    public DecoNode Node;
    /// <summary>Hit points worn off it by the Sleeper tool's blasts (someone else's structure).</summary>
    public float Worn;
    /// <summary>The paint on each of its six sides, in its own frame, indexed by <see cref="Dir"/>; null where it is bare.</summary>
    public readonly Paint?[] Coats = new Paint?[6];
    /// <summary>What its structure keeps of it (a blueprint, a world folded away); null for a wreck's dressing, which its hull's plan makes again.</summary>
    public DecoRecord Record;
    /// <summary>A wreck's dressing as its plan (or its record) set it; null for a piece set by hand.</summary>
    public HullVessel.Dressing Dressing;
    /// <summary>The cells of the blocks it was set against: it stands while more than half of them do (<see cref="Vessel.Stands"/>).</summary>
    public List<Int3> Footing = new();
    /// <summary>The cells its place follows from (<see cref="Vessel.PlaceOf"/>): the block it hangs on, or those it may stand back against.</summary>
    public List<Int3> Behind = new();
}

/// <summary>A piece of a wreck's dressing as the ledger keeps it (<see cref="HullVessel.Dressing"/>, its cells and place as plain numbers).</summary>
public sealed record KeptDressing(GalHack.Deco.DecoLook Look, int[] Anchor, int[] Cells, float[] At, float Yaw, Paint?[] Coats)
{
    public static KeptDressing Of(HullVessel.Dressing d, Paint?[] coats) => new(d.Look, new[] { d.Anchor.X, d.Anchor.Y, d.Anchor.Z },
        d.Cells.SelectMany(c => new[] { c.X, c.Y, c.Z }).ToArray(), new[] { d.At.X, d.At.Y, d.At.Z }, d.Yaw, coats != null && coats.Any(c => c != null) ? coats : null);

    public HullVessel.Dressing Piece() => new(Look, new Int3(Anchor[0], Anchor[1], Anchor[2]),
        Cells.Chunk(3).Select(c => new Int3(c[0], c[1], c[2])).ToList(), new(At[0], At[1], At[2]), Yaw, Coats);
}

public sealed partial class Vessel
{
    /// <summary>The deco pieces on this structure.</summary>
    public readonly List<DecoPlaced> Decos = new();
    readonly Dictionary<Int3, DecoPlaced> _decoCells = new();
    Node3D _decoRoot;

    /// <summary>The piece taking a cell, if any.</summary>
    public bool DecoAt(Int3 cell, out DecoPlaced placed) => _decoCells.TryGetValue(cell, out placed);

    /// <summary>
    /// Where a piece would go: the cells it takes, its place in the structure's frame, or why it can't
    /// go there. The aimed block is <paramref name="target"/> and <paramref name="place"/> the empty cell
    /// against its face. A floor piece that belongs at a wall stands back against the one behind it.
    /// </summary>
    public (List<Int3> Cells, Transform3D Local, int Yaw, string Why) PlanDeco(DecoPiece piece, Int3 target, Int3 place, int turns)
    {
        var (cells, _, local, yaw, why) = PlaceOf(piece, target, place, turns);
        if (why == null && cells.Any(c => Structure.Has(c) || DecoAt(c, out _))) why = "OCCUPIED";
        return (cells, local, yaw, why);
    }

    /// <summary>
    /// The one rule for where a piece stands: it follows from what is set down of it (<see cref="DecoRecord"/>) and the blocks as they are now,
    /// so it's the same place when it's set, when its structure comes back, and once what is behind it has changed
    /// (<see cref="SettleDecos"/>). With the cells whose blocks and coverings decide it.
    /// </summary>
    (List<Int3> Cells, List<Int3> Behind, Transform3D Local, int Yaw, string Why) PlaceOf(DecoPiece piece, Int3 target, Int3 place, int turns)
    {
        Structure s = Structure;
        float cell = s.Grid.CellSize;
        Int3 n = place - target;
        bool wall = n.Y == 0;
        bool floor = n.Y > 0, ceiling = n.Y < 0;
        var none = new List<Int3>();
        var behind = new List<Int3>();
        if (piece.Mount == DecoMount.Ceiling && !ceiling) return (none, none, default, 0, $"{piece.Name} · CEILING ONLY");
        if (piece.Mount == DecoMount.Wall && !wall) return (none, none, default, 0, $"{piece.Name} · WALL ONLY");
        if (piece.Mount is DecoMount.Floor or DecoMount.Top && !floor) return (none, none, default, 0, $"{piece.Name} · FLOOR ONLY");

        // Footprint in whole 1 m cells (the piece's size is in half-metres, rounded up).
        var (W, H, D) = piece.Cells;
        var cells = new List<Int3>();
        Vector3 centre;
        float yawDeg;
        int yawOut = turns;
        if (!floor) behind.Add(target);
        if (wall)
        {
            // Front faces away from the wall; the width runs along the wall, the depth stands out of it.
            Int3 t = new(-n.Z, 0, n.X);
            for (int w = 0; w < W; w++)
                for (int h = 0; h < H; h++)
                    for (int d = 0; d < D; d++)
                        cells.Add(place + t * w + new Int3(0, h, 0) + n * d);
            Vector3 anchorCentre = StructureBridge.CellCenter(s, place).ToGodot();
            Vector3 nv = new(n.X, 0, n.Z), tv = new(t.X, 0, t.Z);
            Vector3 wallPoint = anchorCentre - nv * (cell * 0.5f) + tv * ((W - 1) * 0.5f * cell);
            float y0 = anchorCentre.Y - cell * 0.5f + Math.Clamp(piece.MountY, 0f, Math.Max(0f, H * cell - piece.Height));
            centre = wallPoint + nv * (piece.Depth * 0.5f + s.LiningOut(target, Dirs.Closest(nv.ToNumerics())));
            centre.Y = y0;
            yawDeg = Mathf.RadToDeg(MathF.Atan2(-nv.X, -nv.Z));
            yawOut = -1;
        }
        else
        {
            int fx = turns % 2 == 0 ? W : D, fz = turns % 2 == 0 ? D : W;
            int y0cell = ceiling ? place.Y - (H - 1) : place.Y;
            for (int x = 0; x < fx; x++)
                for (int z = 0; z < fz; z++)
                    for (int h = 0; h < H; h++)
                        cells.Add(new Int3(place.X + x, y0cell + h, place.Z + z));
            Vector3 a = StructureBridge.CellCenter(s, place).ToGodot();
            float y = ceiling ? a.Y + cell * 0.5f - s.LiningOut(target, Dir.NegY) - piece.Height : a.Y - cell * 0.5f;
            centre = new Vector3(a.X + (fx - 1) * 0.5f * cell, y, a.Z + (fz - 1) * 0.5f * cell);
            yawDeg = turns * 90f;
            // A piece thinner than its cells that belongs at a wall, with a wall right behind all of it, stands against that wall: in the middle
            // of its cells its back would hang off it.
            var back = new Int3((turns & 3) switch { 1 => 1, 3 => -1, _ => 0 }, 0, (turns & 3) switch { 0 => 1, 2 => -1, _ => 0 });
            Dir facing = Dirs.Closest(new System.Numerics.Vector3(-back.X, 0, -back.Z));
            float spare = (D * cell - piece.Depth) * 0.5f;
            if (floor && spare > 0.001f && Decor.Shared.Poi.Arrangements.BacksOnWall(piece))
            {
                behind.AddRange(cells.Where(c => c.Y == y0cell && !cells.Contains(c + back)).Select(c => c + back));
                // (only a face that is whole is a wall: a door's front never is, shut or open)
                if (behind.All(c => s.TryGetBlock(c, out _, out Block w) && s.Occludes(w, facing)))
                    centre += new Vector3(back.X, 0, back.Z) * (spare - behind.Max(c => s.LiningOut(c, facing)));
            }
        }
        return (cells, behind, new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(yawDeg)), centre), yawOut, null);
    }

    /// <summary>Its pieces by the changed chunks, each stood again where its record and the blocks put it now: a wall gone from behind a rack, one built there, a covering put on or off.</summary>
    void SettleDecos(List<Int3> dirty)
    {
        if (Decos.Count == 0) return;
        foreach (Int3 chunk in dirty)
            if (_heldIn.TryGetValue(chunk, out List<DecoPlaced> there))
                foreach (DecoPlaced d in there) Settle(d);
    }

    void Settle(DecoPlaced d)
    {
        if (d.Record is not { } r || d.Behind.Count == 0 || !Decor.Shared.Catalogue.TryGet(d.Piece, out DecoPiece piece)) return;
        var plan = PlaceOf(piece, r.At - r.On.Vec(), r.At, r.Turns);
        if (plan.Why == null && !d.Node.Transform.IsEqualApprox(plan.Local)) d.Node.Transform = plan.Local;
    }

    /// <summary>The pieces its structure came with (a blueprint's, a kept world's) still to be stood up.</summary>
    readonly Queue<DecoRecord> _toStand = new();

    /// <summary>Gives it a piece as a record says, stood up over the next ticks (<see cref="StandNextDeco"/>); the record's paint is this structure's own palette's.</summary>
    public void StandLater(DecoRecord r)
    {
        Structure.Decos.Add(r);
        _toStand.Enqueue(r);
    }

    /// <summary>Pieces still to be stood up.</summary>
    public int PendingDecos => _toStand.Count + (_dressOnTick ? _toDress.Count : 0);

    /// <summary>A piece a record says fits where it goes, as its blocks and pieces are now.</summary>
    public bool Takes(DecoRecord r) => Decor.Shared.Catalogue.TryGet(r.Piece, out DecoPiece piece) && PlanDeco(piece, r.At - r.On.Vec(), r.At, r.Turns).Why == null;

    /// <summary>
    /// Stands up the next piece its structure came with, where its record says (its world's tick's, one a tick: a big piece's first model takes
    /// milliseconds). One the game no longer has, or that no longer fits there, is said and dropped.
    /// </summary>
    public void StandNextDeco()
    {
        if (Parting) return; // (some may stand on what is on its way off it, and go with that first)
        if (!_toStand.TryDequeue(out DecoRecord r))
        {
            if (!_dressOnTick) return;
            for (int i = 0; i < DressATick && DressNext(); i++) { }
            return;
        }
        if (!Structure.Decos.Contains(r)) return;
        string why = "no such piece";
        if (Decor.Shared.Catalogue.TryGet(r.Piece, out DecoPiece piece))
        {
            var plan = PlanDeco(piece, r.At - r.On.Vec(), r.At, r.Turns);
            why = plan.Why;
            if (why == null) { AddDeco(r.Piece, r.At, r.Turns, plan.Cells, plan.Local, record: r); return; }
        }
        GD.PrintErr($"{Name}: its deco {r.Piece} at {r.At} didn't come back: {why}");
        Structure.Decos.Remove(r);
    }

    /// <summary>Sets a piece on the grid: drawn on the hull at <paramref name="local"/> (structure frame), the cells it takes marked. Set by hand it is as made; a wreck's is worn as its world's library has it.</summary>
    public DecoPlaced AddDeco(string piece, Int3 anchor, int yaw, IEnumerable<Int3> cells, Transform3D local, (DecoLook Look, Decor Library)? worn = null, Dir on = Dir.PosY, DecoRecord record = null)
    {
        if (worn == null && record == null) _dressingTouched++;
        Decor decor = worn?.Library ?? Decor.Shared;
        if (!decor.Catalogue.TryGet(piece, out DecoPiece def)) return null;
        DecoLook look = worn?.Look ?? new DecoLook(piece, DecoState.Intact, DecoFall.None, true, DecoCover.Vines, def.Palette);
        // Scenery: no collision (the hull's colliders are the structure's blocks), but real lights where it still has power.
        DecoNode node = DecoNode.Create(decor.Meshes, look, local, collide: false, lights: look.Powered);
        DecoRoot().AddChild(node);
        var placed = new DecoPlaced { Piece = piece, Anchor = anchor, Yaw = yaw, Cells = cells.ToList(), Node = node };
        if (worn == null)
        {
            if (record == null) Structure.Decos.Add(record = new DecoRecord { Piece = piece, At = anchor, On = on, Turns = on.Axis() == 1 ? yaw : 0 });
            placed.Record = record;
            placed.Behind = PlaceOf(def, record.At - record.On.Vec(), record.At, record.Turns).Behind;
            foreach (Dir d in Dirs.All) if (record.Paint[d] is ushort slot and not 0) placed.Coats[(int)d] = Structure.Palette[slot];
            DecoPaint.Show(placed);
        }
        Dir stands = record?.On ?? def.Mount switch { DecoMount.Ceiling => Dir.NegY, DecoMount.Wall => Dirs.Closest((-local.Basis.Z).ToNumerics()), _ => Dir.PosY };
        placed.Footing = placed.Cells.Select(c => c - stands.Vec()).Where(Structure.Has).ToList();
        // (A wreck's dressing over a gap in its floor: whatever it is against.)
        if (placed.Footing.Count == 0) placed.Footing = placed.Cells.SelectMany(c => Dirs.All.Select(d => c + d.Vec())).Where(Structure.Has).Distinct().ToList();
        if (Decos.Count == 0) Structure.Changes.Since(ref _looked); // (what went before it had any is nothing to them)
        Decos.Add(placed);
        EnterHeld(placed);
        foreach (Int3 c in placed.Cells) _decoCells[c] = placed;
        foreach (Node child in node.GetChildren())
            if (child is Light3D light) light.Visible = _lightsOn;
        return placed;
    }

    /// <summary>
    /// Sets a wreck's dressing on its grid (HullVessel): each piece as its room's plan left it, worn as the wreck is, a
    /// step at a time inside a slice of the frame (yielding between), so hundreds of pieces never stall a frame. Those still to
    /// come are its own meanwhile (<see cref="KeepDressing"/>).
    /// </summary>
    public IEnumerable<int> DressSteps(IEnumerable<HullVessel.Dressing> pieces, Decor decor, double budgetMs = 1.5)
    {
        DressLater(pieces, decor);
        _dressOnTick = false;
        return Steps();

        IEnumerable<int> Steps()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (DressNext())
            {
                if (clock.Elapsed.TotalMilliseconds < budgetMs) continue;
                yield return 0;
                clock.Restart();
            }
        }
    }

    /// <summary>A wreck's dressing still to be set on its grid, and the library its pieces are drawn from.</summary>
    readonly Queue<HullVessel.Dressing> _toDress = new();
    Decor _dressFrom;
    /// <summary>Its world's tick sets it down, a few pieces a tick (<see cref="StandNextDeco"/>), nothing else stepping it (<see cref="DressSteps"/>).</summary>
    bool _dressOnTick;
    /// <summary>How many of a kept wreck's pieces go back a tick (a hulk has over a thousand): a count, never a clock's, so every player's game has the same ones down.</summary>
    const int DressATick = 8;
    /// <summary>Moves on with every piece taken off it, painted or set on it by hand (<see cref="AsPlanned"/>).</summary>
    int _dressingTouched;

    /// <summary>Gives it a wreck's dressing, set down over the next ticks.</summary>
    internal void DressLater(IEnumerable<HullVessel.Dressing> pieces, Decor decor)
    {
        foreach (HullVessel.Dressing d in pieces ?? Enumerable.Empty<HullVessel.Dressing>()) _toDress.Enqueue(d);
        (_dressFrom, _dressOnTick) = (decor, true);
    }

    /// <summary>Sets the next piece of its dressing on its grid; false with none left.</summary>
    bool DressNext()
    {
        if (!_toDress.TryDequeue(out HullVessel.Dressing d)) return false;
        DecoPlaced placed = AddDeco(d.Look.Piece, d.Anchor, -1, d.Cells, new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(d.Yaw)), new Vector3(d.At.X, d.At.Y, d.At.Z)), (d.Look, _dressFrom));
        if (placed == null) return true;
        placed.Dressing = d;
        if (d.Coats == null) return true;
        d.Coats.CopyTo(placed.Coats, 0);
        DecoPaint.Show(placed);
        return true;
    }

    /// <summary>A wreck's dressing as it stands now, for its record: each piece still on it with its paint, and those not set down yet. Null for a structure with none.</summary>
    internal KeptDressing[] KeepDressing()
    {
        var kept = Decos.Where(d => d.Dressing != null).Select(d => KeptDressing.Of(d.Dressing, d.Coats.ToArray()))
            .Concat(_toDress.Select(d => KeptDressing.Of(d, d.Coats))).ToArray();
        return kept.Length > 0 ? kept : null;
    }

    /// <summary>Is enough left of what a piece was set against to hold it? A section on its way off it (<see cref="Parting"/>) holds what stands on it, and takes it along.</summary>
    bool Stands(DecoPlaced d) => d.Footing.Count == 0 || HeldBy(d, Structure) * 2 > d.Footing.Count || _parting.Any(p => HeldBy(d, p.Piece) * 2 >= d.Footing.Count);

    /// <summary>How many of the blocks a piece was set against stand in a structure.</summary>
    static int HeldBy(DecoPlaced d, Structure s)
    {
        int held = 0;
        foreach (Int3 c in d.Footing) if (s.Has(c)) held++;
        return held;
    }

    /// <summary>Where its changes were last looked through for blocks gone from under its pieces (<see cref="DropDecos"/>).</summary>
    long? _looked;

    /// <summary>The pieces by the chunks of the blocks they are set against and stand back against, and the chunks a look finds blocks gone from.</summary>
    readonly Dictionary<Int3, List<DecoPlaced>> _heldIn = new();
    readonly HashSet<Int3> _goneFrom = new();

    /// <summary>Enters a piece under the chunks it is held in, or (<paramref name="held"/> false) takes it out of them.</summary>
    void EnterHeld(DecoPlaced d, bool held = true)
    {
        foreach (Int3 chunk in d.Footing.Concat(d.Behind).Select(Structure.ChunkOf).Distinct())
        {
            if (!_heldIn.TryGetValue(chunk, out List<DecoPlaced> there)) { if (!held) continue; _heldIn[chunk] = there = new(); }
            if (held) there.Add(d);
            else if (there.Remove(d) && there.Count == 0) _heldIn.Remove(chunk);
        }
    }

    /// <summary>
    /// The pieces whose blocks are gone come down (every change to its blocks: <see cref="ApplyEdits"/>). How many did. Only those held in the
    /// chunks blocks have gone from since the last look are looked at: none for paint or a door, few of a big wreck's for a shot.
    /// </summary>
    public int DropDecos()
    {
        if (Decos.Count == 0) return 0;
        if (Structure.Changes.Since(ref _looked) is not { } changes) return Fell(Decos); // (more has changed than is kept: every piece)
        _goneFrom.Clear();
        foreach (CellChange c in changes) if (!c.Was.IsEmpty && c.Now.IsEmpty) _goneFrom.Add(Structure.ChunkOf(c.Cell));
        int gone = 0;
        foreach (Int3 chunk in _goneFrom) if (_heldIn.TryGetValue(chunk, out List<DecoPlaced> there)) gone += Fell(there);
        return gone;

        int Fell(List<DecoPlaced> pieces)
        {
            int fell = 0;
            for (int i = pieces.Count - 1; i >= 0; i--) if (!Stands(pieces[i]) && RemoveDeco(pieces[i])) fell++;
            return fell;
        }
    }

    /// <summary>
    /// The pieces standing on a section just cut off go with it, each where it stood, its paint and all, and those not stood up yet
    /// (<see cref="StandLater"/>) stand up there. The section's cells are still this structure's own.
    /// </summary>
    void MoveDecos(Vessel to)
    {
        Structure piece = to.Structure;
        DecoRecord Its(DecoRecord r)
        {
            Structure.Decos.Remove(r);
            r = r.Copy();
            foreach (Dir side in Dirs.All) if (r.Paint[side] is ushort slot and not 0) r.Paint[side] = piece.Palette.Intern(Structure.Palette[slot], Structure.Palette.NameOf(slot));
            return r;
        }
        foreach (DecoPlaced d in Decos.Where(d => !Stands(d) && HeldBy(d, piece) * 2 >= d.Footing.Count).ToList())
        {
            Decos.Remove(d);
            _dressingTouched++;
            to._dressingTouched++;
            EnterHeld(d, false);
            foreach (Int3 c in d.Cells) { _decoCells.Remove(c); to._decoCells[c] = d; }
            d.Footing.RemoveAll(c => !piece.Has(c)); // (what of it stayed behind holds it no more)
            if (d.Record != null) piece.Decos.Add(d.Record = Its(d.Record));
            to.Decos.Add(d);
            to.EnterHeld(d);
            _decoRoot.RemoveChild(d.Node);
            to.DecoRoot().AddChild(d.Node);
            to.Settle(d); // (the wall behind it may have stayed)
        }
        foreach (DecoRecord r in _toStand.Where(r => piece.Has(r.At - r.On.Vec()) && Structure.Decos.Contains(r)).ToList()) to.StandLater(Its(r));
        to.SetDecoLights(to._lightsOn);
    }

    Node3D DecoRoot()
    {
        if (_decoRoot != null) return _decoRoot;
        _decoRoot = new Node3D { Name = "Deco" };
        Drawn.AddChild(_decoRoot);
        return _decoRoot;
    }

    /// <summary>Takes a piece off the grid.</summary>
    public bool RemoveDeco(DecoPlaced placed)
    {
        if (!Decos.Remove(placed)) return false;
        _dressingTouched++;
        EnterHeld(placed, false);
        if (placed.Record != null) Structure.Decos.Remove(placed.Record);
        foreach (Int3 c in placed.Cells) _decoCells.Remove(c);
        placed.Node?.QueueFree();
        return true;
    }

    /// <summary>Paints one side of a piece (in the piece's own frame), or bares it. False if it is so already.</summary>
    public bool PaintDeco(DecoPlaced placed, Dir side, Paint? coat)
    {
        if (placed.Coats[(int)side] == coat) return false;
        placed.Coats[(int)side] = coat;
        _dressingTouched++;
        if (placed.Record != null) placed.Record.Paint[side] = coat is Paint p ? Structure.Palette.Intern(p) : (ushort)0;
        DecoPaint.Show(placed);
        return true;
    }

    /// <summary>The lights deco pieces give follow the structure's lights switch (the CORE tab).</summary>
    void SetDecoLights(bool on)
    {
        foreach (DecoPlaced d in Decos)
            if (d.Node != null)
                foreach (Node child in d.Node.GetChildren())
                    if (child is Light3D light) light.Visible = on;
    }
}

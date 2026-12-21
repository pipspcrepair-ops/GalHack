using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using Weather.Model;
using Wildlife;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Vessels;

/// <summary>
/// Where a structure's damage lands on its blocks. A crash reaches it through the world's one
/// damage path (<see cref="PhysicsWorld.Hurt(Body, float, N.Vector3, N.Vector3)"/>, this body's
/// sink), with the amount from the one formula; shots, bites and blasts reach it through
/// <see cref="Shot"/> and <see cref="Blast"/>, and what they deal goes back through the same path,
/// so hull points count every kind of harm.
///
/// Hits are queued as they happen and applied once a tick of its world (<see cref="Flush"/>), however many
/// hits there were: on the same tick on any machine, drawn or not (T1.11). Hits that only wear blocks away just redraw the chunks they
/// touched; colliders, mass and the rest are only rebuilt when a block is actually gone.
/// </summary>
public sealed class VesselDamage : ILocatedDamageSink
{
    /// <summary>How much lightning does to a block, per point it does to a person (a plated iron cube has 158 hit points).</summary>
    const float LightningToBlocks = 1.9f;

    readonly record struct Pending(float Raw, float Hp, N.Vector3 Point, N.Vector3 Into, Int3 Cell, DamageType Type, float Radius, HitKind Kind, BlastCover Cover = null);

    enum HitKind { Crash, Shot, Wear, Blast }

    readonly Vessel _v;
    readonly List<Pending> _queue = new();
    bool _broke; // a device broke since the last flush
    int _totalVersion = -1;
    float _totalHp;

    /// <summary>Tests: flushes that did anything, hits taken and blocks lost since the start.</summary>
    public int Flushes { get; private set; }
    public int HitsTaken { get; private set; }
    public int BlocksLost { get; private set; }

    /// <summary>Hits from shots and blasts (everything but crashes) since the start: what a vessel that runs from harm runs from.</summary>
    public int ShotsTaken { get; private set; }

    /// <summary>The last flush's cost, ms, and how many chunks it left to redraw.</summary>
    public double LastFlushMs { get; private set; }

    public int Queued => _queue.Count;

    public VesselDamage(Vessel vessel) => _v = vessel;

    Structure S => _v.Structure;
    float Cell => S.Grid.CellSize;

    // ---- Hits coming in -----------------------------------------------------------------------

    /// <summary>A hit with no idea where it landed: it counts on the hull, and no block shows it.</summary>
    public float Take(Body body, float raw) => raw;

    /// <summary>A crash, from the world's damage path: it lands where it struck.</summary>
    public float TakeAt(Body body, float raw, N.Vector3 point, N.Vector3 into)
    {
        _queue.Add(new Pending(raw, 0f, body.ToLocal(point) / Cell, MathX.Unrotate(body.Rotation, into), default, default, 0f, HitKind.Crash));
        return raw;
    }

    /// <summary>
    /// What of a hit at a world point one of its shield bubbles takes (rippling where it is struck); returns what is left for what is
    /// inside. A hit that takes it to nothing breaks its generator (<see cref="StructurePower.Absorb"/>): shown at the next flush.
    /// </summary>
    public float Absorb(ShieldBubble bubble, float amount, N.Vector3 point)
    {
        int version = S.Version;
        Ovaloid stood = Shields.At(_v, bubble);
        float left = (float)_v.Power.Absorb(bubble, amount);
        if (bubble.Fried) _v.Zone.Shields.Burst(stood); // (what a blast this tick does outside it still stops at it)
        _broke |= S.Version != version;
        if (left < amount) Shields.ShellOf(_v, bubble).Struck(_v.Body.ToLocal(point));
        return left;
    }

    /// <summary>One of its shield bubbles met another's edge: it is gone, and its generator broken.</summary>
    public void Fry(ShieldBubble bubble)
    {
        _v.Power.Fry(bubble);
        _broke = true;
    }

    /// <summary>
    /// A bolt or a bite that has come to one block (what crosses a shield bubble is that bubble's first: <see cref="Shields.Along"/>): armour
    /// and resistance apply (unless <paramref name="wear"/>: the points come off whole). World point, and the face's normal.
    /// </summary>
    public void Shot(Int3 cell, N.Vector3 point, N.Vector3 normal, float amount, DamageType type, bool wear = false)
    {
        if (amount <= 0f) return;
        _queue.Add(new Pending(0f, amount, _v.Body.ToLocal(point) / Cell, -MathX.Unrotate(_v.Body.Rotation, normal), cell, type, 0f, wear ? HitKind.Wear : HitKind.Shot));
    }

    /// <summary>An explosion at a world point, radius in metres, as its world's shield bubbles leave it (<see cref="Shields.Blast"/>): it falls off with distance, as <see cref="Damage.Blast"/> does.</summary>
    public void Blast(N.Vector3 point, float radius, float amount, BlastCover cover, DamageType type = DamageType.Explosive)
    {
        if (amount <= 0f) return;
        _queue.Add(new Pending(0f, amount, _v.Body.ToLocal(point) / Cell, default, default, type, radius / Cell, HitKind.Blast, cover.None ? null : cover));
    }

    /// <summary>Lightning that strikes close enough to a structure hits its blocks, and its force fields, as a small blast.</summary>
    public void OnWeather(WeatherEvent e)
    {
        if (e.Kind != WeatherEventKind.LightningStrike || e.DamageRadius <= 0f) return;
        N.Vector3 at = new(e.Position.X, e.Position.Y, e.Position.Z);
        float amount = e.Damage * LightningToBlocks;
        BlastCover cover = _v.Zone.Shields.Lightning(at, e.DamageRadius, amount);
        ForceFields.Blast(_v, at, e.DamageRadius, amount, cover);
        if (_v.DistanceFromHull(_v.Body.ToLocal(at), e.DamageRadius) >= e.DamageRadius) return;
        Blast(at, e.DamageRadius, amount, cover, DamageType.Energy);
    }

    /// <summary>
    /// A creature's lunge that meets a structure on the way to its target lands on the block in
    /// the way, not on whoever is behind it. Returns true if it did.
    /// </summary>
    public static bool Struck(SurfaceZone zone, Creature c, Vector3 target)
    {
        Vector3 from = zone.Wildlife.WorldOf(c) + Vector3.Up * 0.8f, to = target - from;
        float reach = to.Length();
        if (reach < 0.1f || !zone.Look(from, to / reach, reach, Mask.Hulls, out LookHit hit) || !hit.OnBlock) return false;
        hit.Vessel.Hits.Shot(hit.Cell, hit.Point.ToNumerics(), hit.Normal.ToNumerics(), c.Stats.Damage, DamageType.Kinetic);
        return true;
    }

    // ---- Once a tick of its world (SurfaceZone.TickHolders) ------------------------------------

    /// <summary>The hit points a whole hull's integrity stands for: this share of the hull's points is this share of its blocks' health.</summary>
    float HpPerRaw()
    {
        if (_totalVersion != S.Version)
        {
            _totalVersion = S.Version;
            _totalHp = (float)StructureStats.Compute(S).MaxHp;
        }
        return _v.Body.Integrity > 0f ? _totalHp / _v.Body.Integrity : 0f;
    }

    /// <summary>Applies everything queued since its world's last tick, in one go.</summary>
    public void Flush()
    {
        if (_queue.Count == 0 && !_broke) return;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int version = S.Version;
        float perRaw = HpPerRaw();
        var report = new DamageReport();
        float harm = 0f;
        foreach (Pending p in _queue)
        {
            HitsTaken++;
            if (p.Kind != HitKind.Crash) ShotsTaken++;
            float before = report.Dealt;
            switch (p.Kind)
            {
                case HitKind.Crash:
                    Damage.Crash(S, p.Point, p.Into, p.Raw * perRaw, report);
                    break;
                case HitKind.Shot or HitKind.Wear:
                    Damage.Hit(S, p.Cell, p.Type, p.Hp, report, p.Point, -p.Into, p.Kind == HitKind.Wear);
                    harm += report.Dealt - before;
                    break;
                default:
                    Damage.BlastInto(S, p.Point, p.Radius, p.Type, p.Hp, report, p.Cover == null ? null : c => p.Cover.Share(_v.Body.ToParent(StructureBridge.CellCenter(S, c))));
                    harm += report.Dealt - before;
                    break;
            }
        }
        _queue.Clear();
        Flushes++;

        // Crashes came through the world's path already; the rest count on the hull the same way.
        if (harm > 0f && perRaw > 0f) _v.Zone.Physics.Hurt(_v.Body, harm / perRaw);

        bool broke = _broke || S.Version != version; // (a device broken by its shield going down, or by these)
        _broke = false;
        if (report.Destroyed.Count > 0) Lost(report);
        else if (broke) _v.ApplyEdits();
        else
        {
            // Nothing changed shape: redraw the worn chunks, and leave colliders, mass and sleepers alone.
            _v.View.Queue(S.DirtyChunks);
            S.DirtyChunks.Clear();
        }
        LastFlushMs = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }

    /// <summary>Blocks are gone: what they held up breaks away, what they stored is set down, and the core going ends the vessel.</summary>
    void Lost(DamageReport report)
    {
        BlocksLost += report.Destroyed.Count;
        // Remembered where they stood, for a repair to restore (a core comes back only by hand).
        foreach (var (p, b) in report.Destroyed)
        {
            if (!S.TypeOf(b).IsCore) Fallen[p] = b with { Flags = b.Flags & ~BlockFlags.Broken }; // (restored, it is a new block)
            Worked.Remove(p);
        }
        if (_v.IsBase)
            foreach (var (p, _) in report.Destroyed) _v.Zone.Edits?.ReleaseStructure(new TerrainDigging.Terrain.VolumeKey(_v.Body.Id, p.X, p.Y, p.Z));

        Vector3 at = _v.ToWorld(StructureBridge.CellCenter(S, report.Destroyed[0].pos));
        if (S.Count > 0)
            foreach (Structure piece in Connectivity.SplitOff(S)) _v.Sever(piece);

        _v.Storage.CapacitySu = BuildingBridge.StorageCapacity(S);
        Bill overflow = _v.Storage.TakeOverflow();
        S.CargoSu = _v.Storage.UsedSu;
        if (!overflow.IsEmpty) _v.Zone.Loot.Spill(overflow, at, S.Claim, null); // its cargo keeps its claim: a stranger's is never ours

        _v.ApplyEdits();
        if (S.Count == 0) _v.Zone.Remove(_v);
        else if (S.Core == null && _v.Body.Kind == BodyKind.Vessel) _v.Zone.Physics.MakeWreck(_v.Body); // no core, no power
    }

    // ---- Repair -------------------------------------------------------------------------------

    /// <summary>Blocks destroyed by harm (not taken down), by the anchor cell they stood on: a repair can restore them.</summary>
    public readonly Dictionary<Int3, Block> Fallen = new();

    /// <summary>How much of its full hit points has been worked through on each block being taken apart (off no core), by its anchor cell: it stays when the work stops.</summary>
    public readonly Dictionary<Int3, float> Worked = new();

    /// <summary>
    /// Gives a damaged block back a share of its health, paid for from the structure's shared
    /// storage: what that much of its repair takes (<see cref="BuildingBridge.Mends"/>). The look steps back as it heals.
    /// </summary>
    public RepairStatus Repair(Int3 cell, float share = 1f)
    {
        if (!Building.IsDamaged(S, cell)) return RepairStatus.NotDamaged;
        if (!_v.Zone.Settings.Rules.Creative)
        {
            Bill bill = RepairBill(cell, share);
            if (!_v.Storage.TryTake(bill)) return RepairStatus.NotEnoughMaterials;
            S.CargoSu = _v.Storage.UsedSu;
        }
        int version = S.Version;
        Building.Repair(S, cell, share);
        Mended(version);
        return RepairStatus.Repaired;
    }

    /// <summary>A block's hit points set (the Sleeper tool's repair, a little at a time, paid for as it goes): its look follows.</summary>
    /// <param name="lot">For a destroyed device set back up (<see cref="Slice.Construction.BuildTool.Restore"/>): the draw it comes back broken with.</param>
    public void Heal(Int3 cell, float hp, byte? lot = null)
    {
        int version = S.Version;
        if (lot != null && S.TryGet(cell, out Block b) && S.TypeOf(b).Breaks && hp <= S.MaxHp(b) * Structure.BrokenAt) S.Break(cell, hp, lot);
        else S.SetHp(cell, hp);
        S.CargoSu = _v.Storage.UsedSu;
        Mended(version);
    }

    /// <summary>A block's hit points went up: its look follows, and a broken device that came to full (a change of <see cref="Structure.Version"/>) works again.</summary>
    void Mended(int version)
    {
        if (S.Version != version) _v.ApplyEdits();
        else
        {
            _v.View.Queue(S.DirtyChunks);
            S.DirtyChunks.Clear();
        }
    }

    /// <summary>What repairing this share of a block would cost.</summary>
    public Bill RepairBill(Int3 cell, float share = 1f) =>
        S.TryGetBlock(cell, out cell, out Block b) && BuildingBridge.Priced(_v.Zone.Data.Items, S, b) ? BuildingBridge.Mends(_v.Zone.Data.Items, S, cell, share) : new Bill();
}

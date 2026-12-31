using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// What has left a structure meets it from then on as anything else does: a craft that flew out of its carrier's bay or off its roof is stopped by the
/// carrier's side, and one let down on a piece that broke off it stands on that. And the leaving itself touches nothing: one craft after the other out of the mouth,
/// slow and fast, the carrier parked and under way, and one of them in again.
/// </summary>
public partial class CarrierTest
{
    /// <summary>What was seen of a craft on its way: how often it knocked against anything, the harm of it, and the most its velocity changed in a tick, m/s.</summary>
    sealed class Way
    {
        public Vessel V;
        public int Knocks;
        public float Harm, Jerk;
        public N.Vector3 Last;
        public bool Seen;
        public string With;
        public string Said => $"{Knocks} knocks{(With == null ? "" : $", the last with {With}")}, {Harm:F1} harm, {Jerk:F2} m/s in a tick at most";
    }

    readonly List<Way> _ways = new();

    Way On(Vessel v)
    {
        var w = new Way { V = v };
        _ways.Add(w);
        return w;
    }

    /// <summary>A while of play, those on their way watched.</summary>
    IEnumerable<int> Along(float seconds, Action each = null, Func<bool> until = null)
    {
        for (int i = 0; i < Ticks(seconds) && until?.Invoke() != true; i++)
        {
            int hits = _hits.Count;
            foreach (int x in Watch(1f / Engine.PhysicsTicksPerSecond, each)) yield return x;
            foreach (Way w in _ways)
            {
                foreach (ImpactInfo h in _hits.Skip(hits).Where(h => h.Body == w.V.Body || h.Other == w.V.Body)) (w.Knocks, w.Harm, w.With) = (w.Knocks + 1, w.Harm + h.Damage, (h.Body == w.V.Body ? h.Other : h.Body)?.Label ?? h.Surface.ToString());
                N.Vector3 goes = w.V.Body.WorldVelocity;
                if (w.Seen) w.Jerk = MathF.Max(w.Jerk, N.Vector3.Distance(goes, w.Last));
                (w.Last, w.Seen) = (goes, true);
            }
        }
    }

    /// <summary>Flown by whoever sits in it: a sleeper by the keys, held and let go as the speed asks; nobody, by its stick.</summary>
    void Go(Vessel v, N.Vector3 to, float speed)
    {
        if (Play.Game.Survivor.Seated != v)
        {
            Steer(v, to, speed);
            return;
        }
        Body of = _carrier.Body, b = v.Body;
        N.Vector3 want = MathX.LimitLength((to - Middle(v)) * 2f, speed);
        N.Vector3 now = b.Frame == of ? b.InParentVelocity : Riding.DirectionToLocal(of, b.WorldVelocity - of.WorldPointVelocity(b.WorldCenterOfMass));
        N.Vector3 wants = MathX.Unrotate(b.WorldRotation, Riding.DirectionToWorld(of, want)), goes = MathX.Unrotate(b.WorldRotation, Riding.DirectionToWorld(of, now));
        // (Under way it has the carrier's speed to keep as well: its own help lets go of nothing it asks for.)
        N.Vector3 own = b.Frame == of ? default : MathX.Unrotate(b.WorldRotation, of.WorldPointVelocity(b.WorldCenterOfMass));
        Press(Key.D, Key.A, wants.X, goes.X, own.X);
        Press(Key.Space, Key.Ctrl, wants.Y, goes.Y, own.Y);
        Press(Key.S, Key.W, wants.Z, goes.Z, own.Z);

        void Press(Key more, Key less, float asks, float has, float carried)
        {
            float all = asks + carried, off = asks - has;
            Play.Game.Controls.Hold(more, off > 0.05f && all > 0.02f);
            Play.Game.Controls.Hold(less, off < -0.05f && all < -0.02f);
        }
    }

    IEnumerable<int> GoTo(Vessel v, N.Vector3 to, float speed, float seconds, Action each = null)
    {
        foreach (int x in Along(seconds, () => { Go(v, to, speed); each?.Invoke(); }, () => N.Vector3.Distance(Middle(v), to) < 0.4f)) yield return x;
        if (Play.Game.Survivor.Seated == v) Play.Game.Controls.ReleaseAll();
    }

    /// <summary>How many of its blocks stand in another's: the middle of each is solid in both, by the shapes the engine has of them (a cell may hold a slope, or a thing thinner than it).</summary>
    static int Within(Vessel v, Vessel other)
    {
        int n = 0;
        foreach (var (pos, _) in v.Structure.Blocks())
        {
            N.Vector3 own = StructureBridge.CellCenter(v.Structure, pos), there = other.Body.FromWorld(v.ToWorld(own).ToNumerics());
            if (other.Structure.Has(StructureBridge.CellAt(other.Structure, there)) && Solid(other, there) && Solid(v, own)) n++;
        }
        return n;
    }

    /// <summary>Whether a hull is solid at a place in its own axes, wherever the engine has it.</summary>
    static bool Solid(Vessel v, N.Vector3 at)
    {
        Rid hull = v.Binding.Collider.GetRid();
        var ask = new PhysicsPointQueryParameters3D { Position = PhysicsServer3D.BodyGetState(hull, PhysicsServer3D.BodyState.Transform).AsTransform3D() * at.ToGodot(), CollisionMask = uint.MaxValue };
        return PhysicsServer3D.SpaceGetDirectState(PhysicsServer3D.BodyGetSpace(hull)).IntersectPoint(ask).Any(h => h["rid"].AsRid() == hull);
    }

    IEnumerable<int> Leaves()
    {
        GD.Print("-- what has left it --");
        _stands.Clear();
        _draws.Clear();
        Structure Scout() => TestRows.Scout(Play.Game, Units.StandardGravity);
        Vessel a = Vessel.Spawn(Zone, Scout(), (_site + new Vector3(-60f, 120f, 0f)).ToNumerics(), 0f, landed: true), b = Vessel.Spawn(Zone, Scout(), (_site + new Vector3(60f, 120f, 0f)).ToNumerics(), 0f, landed: true);
        foreach (int x in Watch(0.1f)) yield return x;
        var (min, max) = a.Structure.Bounds();
        int wide = max.X - min.X + 1, high = max.Y - min.Y + 1, along = max.Z - min.Z + 1;
        _lane = wide + 2;
        _room = new Room((int)_lane + 1, high + 8, along + 6);
        _carrier = Set(Bay("Carrier", _room, through: false, legs: true, 2f * a.Body.Mass / 1000f, gyros: 2), _site + Vector3.Up * 6f, landed: true);
        PutIn(a, _carrier, 0.5f * _lane);
        PutIn(b, _carrier, -0.5f * _lane);
        foreach (int x in Watch(2f)) yield return x;
        bool sat = Play.Game.Survivor.Sit(a);
        if (!sat || !_carrier.Controller.Frozen || a.Body.Frame != _carrier.Body || b.Body.Frame != _carrier.Body)
        {
            Fail($"set-up: two craft landed in the bay of a landed carrier, a sleeper at the controls of one (seated {sat}, the carrier landed {_carrier.Controller.Frozen}, they in {a.Body.Frame?.Label ?? "nothing"} and {b.Body.Frame?.Label ?? "nothing"})");
            yield break;
        }
        float fly = 0.5f + Feet(a) + 2.5f + a.Body.CenterOfMass.Y, front = -_room.Long - along - 8f, side = _room.Wide + wide + 8f, level = _room.High * 0.5f, roof = _room.High + 1.5f + Feet(a) + a.Body.CenterOfMass.Y;
        float flown = MathF.Max(-front, side + 15f) + along; // (as far as any part of them goes)
        GD.Print($"  (set-up: {Playthrough.Clearing(Zone, _site, flown)} more trees and boulders felled within {flown:F0} m of the carrier)");
        N.Vector3 In(Vessel v) => new((v == a ? 0.5f : -0.5f) * _lane, fly, 0f);
        N.Vector3 Before(Vessel v) => In(v) with { Z = front };
        string[] only = (Arg("leaves") ?? "sleeper,both,roof,way,piece").Split(',');

        // Out of the mouth and against its side, slow and fast, with a sleeper at the controls.
        if (only.Contains("sleeper"))
            foreach (float speed in new[] { 4f, 15f })
            {
                foreach (int x in Ready(a)) yield return x;
                _crossed.Clear();
                Way w = On(a);
                foreach (int x in GoTo(a, Before(a), speed, 25f)) yield return x;
                Out(w, $"with a sleeper at the controls, at up to {speed:F0} m/s, the carrier parked");
                foreach (int x in Side(a, speed, "flown out of its bay, a sleeper at the controls,")) yield return x;
            }

        if (only.Contains("both")) foreach (int x in Both()) yield return x;
        if (only.Contains("roof")) foreach (int x in Roof()) yield return x;

        // Out of the mouth under way: along, across and up, slow and fast. (Down before up: from high ground, 374 m on barren 6037474946022413310, it climbed on out of the world.)
        if (only.Contains("way"))
        {
            PutIn(a, _carrier, 0.5f * _lane);
            PutIn(b, _carrier, -0.5f * _lane);
            foreach (int x in Watch(1f)) yield return x;
            _carrier.Controller.Place(_carrier.Body, _carrier.Body.WorldPosition + N.Vector3.UnitY * MathF.Min(450f, Zone.Physics.Zone.Ceiling - _carrier.Body.WorldPosition.Y - 60f), MathX.Heading(_carrier.Body.WorldRotation));
            _carrier.Binding.Teleport();
            GD.Print($"  (set-up: the carrier put {_carrier.Body.WorldPosition.Y - _site.Y:F0} m up, with what is in it: {a.Body.Frame?.Label ?? "NOT ITS"}, {b.Body.Frame?.Label ?? "NOT ITS"})");
            foreach (var (how, way, speed) in new[] { ("ahead", new N.Vector3(0f, 0f, -60f), 4f), ("ahead", new N.Vector3(0f, 0f, -60f), 15f), ("astern", new N.Vector3(0f, 0f, 60f), 4f), ("sideways", new N.Vector3(60f, 0f, 0f), 4f), ("down", new N.Vector3(0f, -20f, 0f), 4f), ("up", new N.Vector3(0f, 20f, 0f), 4f) })
            {
                void Keep() => _carrier.Body.InParentVelocity = Riding.DirectionToWorld(_carrier.Body, way); // (set-up: it goes so, whatever its jets give)
                Keep();
                Riding.Move(a.Body, _carrier.Body); // (set-up: hanging in its place in the bay, still past the carrier)
                (a.Body.InParentPosition, a.Body.InParentRotation, a.Body.InParentVelocity) = (In(a) - a.Body.CenterOfMass, N.Quaternion.Identity, default);
                a.Binding.Teleport();
                foreach (int x in Along(1.5f, () => { Keep(); Go(a, In(a), 3f); })) yield return x;
                _crossed.Clear();
                Way w = On(a);
                foreach (int x in Along(25f, () => { Keep(); Go(a, Before(a), speed); }, () => N.Vector3.Distance(Middle(a), Before(a)) < 0.6f)) yield return x;
                Out(w, $"at up to {speed:F0} m/s, the carrier going {how} at {way.Length():F0}");
            }
        }

        Play.Game.Controls.ReleaseAll();
        Play.Game.Survivor.StandUp();
        Play.Game.Survivor.PlaceOutside((_site + new Vector3(34f, 0.5f, 0f)).ToNumerics());
        foreach (Vessel v in new[] { a, b, _carrier }) Zone.Remove(v);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        if (only.Contains("piece")) foreach (int x in OnItsPiece(Scout())) yield return x;

        // One after the other, the second close behind, and that one in again beside nobody.
        IEnumerable<int> Both()
        {
            foreach (int x in Ready(a)) yield return x;
            foreach (int x in Ready(b)) yield return x;
            _crossed.Clear();
            Way first = On(a), second = On(b);
            N.Vector3 off = Before(a) with { Y = fly + 30f };
            foreach (int x in Along(2f, () => { Go(a, Before(a), 5f); Go(b, In(b), 3f); })) yield return x;
            foreach (int x in Along(25f, () => { Go(a, Middle(a).Z < front + 1f || Middle(a).Y > fly + 1f ? off : Before(a), 5f); Go(b, Before(b), 5f); }, () => N.Vector3.Distance(Middle(b), Before(b)) < 0.4f)) yield return x;
            Play.Game.Controls.ReleaseAll();
            Out(first, "with another close behind it");
            Out(second, "close behind another");
            _crossed.Clear();
            Way again = On(b);
            foreach (int x in GoTo(b, In(b), 4f, 25f)) yield return x;
            foreach (int x in Lands(b)) yield return x;
            _ways.Remove(again);
            Check(Gone(b).Count == 1 && b.Body.Frame == _carrier.Body && b.Body.DockedTo == _carrier.Body && again.Harm == 0f,
                $"one of them flies in again and lands there, the carrier's, in once ({Said(Gone(b))}; on {b.Body.DockedTo?.Label ?? "nothing"}; {again.Said})");
        }

        // Down on the roof, off it again, and against the side.
        IEnumerable<int> Roof()
        {
            PutIn(a, _carrier, In(a).X); // (out of its way)
            foreach (int x in Ready(b)) yield return x;
            foreach (int x in GoTo(b, Before(b), 6f, 25f)) yield return x;
            float bare = Bare(wide, along);
            foreach (int x in GoTo(b, new N.Vector3(0f, roof + 6f, front), 8f, 20f)) yield return x;
            foreach (int x in GoTo(b, new N.Vector3(0f, roof + 6f, bare), 8f, 20f)) yield return x;
            foreach (int x in Lands(b)) yield return x;
            bool on = b.Body.DockedTo == _carrier.Body && b.Body.Frame == _carrier.Body;
            float stood = Middle(b).Y;
            _crossed.Clear();
            Way w = On(b);
            foreach (int x in GoTo(b, new N.Vector3(0f, roof + 6f, bare), 4f, 10f)) yield return x;
            foreach (int x in GoTo(b, new N.Vector3(0f, roof + 6f, front), 8f, 20f)) yield return x;
            _ways.Remove(w);
            Check(on && Gone(b).Count == 1 && Gone(b)[0] == null && w.Knocks == 0, $"a craft lands on the carrier's roof, is the carrier's there, and lifts off it: out once, and touches nothing (landed on it {on}, {stood - roof:F2} m over where it stands; {Said(Gone(b))}; {w.Said})");
            foreach (int x in Side(b, 4f, "that stood on its roof and left it")) yield return x;
        }

        void Out(Way w, string how)
        {
            _ways.Remove(w);
            List<Body> went = Gone(w.V);
            Check(went.Count == 1 && went[0] == null && w.Knocks == 0 && w.Harm == 0f, $"a craft flies out of the mouth of the bay {how}: out once, and it touches nothing on its way ({Said(went)}; {w.Said})");
        }

        // Each case from its own start: landed in its place in the bay, then up off the floor.
        IEnumerable<int> Ready(Vessel v)
        {
            PutIn(v, _carrier, In(v).X);
            foreach (int x in Watch(1f)) yield return x;
            foreach (int x in GoTo(v, In(v), 3f, 10f)) yield return x;
        }

        IEnumerable<int> Lands(Vessel v)
        {
            foreach (int x in Along(15f, () => v.Flight.Input = PilotInput.Hands(Vector3.Down * 0.05f), () => v.Controller.Gear.Attached || v.Body.OnFloor)) yield return x;
            foreach (int x in Along(3f, () => v.Flight.Input = PilotInput.LetGo)) yield return x;
            v.Flight.Input = PilotInput.Station;
            foreach (int x in Along(1f)) yield return x;
        }

        // Round to the carrier's side, and pressed against it for some seconds.
        IEnumerable<int> Side(Vessel v, float speed, string who)
        {
            foreach (int x in GoTo(v, new N.Vector3(side, level, front), 8f, 20f)) yield return x;
            foreach (int x in GoTo(v, new N.Vector3(side + speed, level, 0f), 8f, 20f)) yield return x;
            foreach (int x in Along(6f, () => Go(v, new N.Vector3(side + speed, level, 0f), 2f))) yield return x; // (longer than a body nobody needs waits)
            _hits.Clear();
            int most = 0, pressed = 0;
            bool Theirs(ImpactInfo h) => h.Body == v.Body && h.Other == _carrier.Body || h.Other == v.Body && h.Body == _carrier.Body;
            // (On till it has pressed against it for three seconds: how soon it is there goes by the world's pull and air.)
            foreach (int x in Along(6f + 40f / speed, () =>
            {
                Go(v, new N.Vector3(-40f, level, 0f), speed);
                most = Math.Max(most, Within(v, _carrier));
                if (pressed > 0 || _hits.Any(Theirs)) pressed++;
            }, () => pressed > 180)) yield return x;
            var met = _hits.Where(Theirs).ToList();
            Check(most == 0 && met.Count > 0 && v.Body.Frame == null, $"a craft {who} is stopped by the carrier's side at {speed:F0} m/s ({(met.Count > 0 ? $"met at {met[0].Speed:F1} m/s" : "IT MET NOTHING")}; {most} of its {v.Structure.Count} blocks in the carrier's at most, held by {v.Body.Frame?.Label ?? "nobody"})");
            if (FailShots != null) Shot($"side-{speed:F0}");
            Play.Game.Controls.ReleaseAll();
            foreach (int x in GoTo(v, new N.Vector3(side, level, 0f), 6f, 10f)) yield return x;
            foreach (int x in GoTo(v, new N.Vector3(side, level, front), 8f, 20f)) yield return x;
        }

        // The middle of a stretch of its roof with nothing on it, as long and wide as the craft and a cell round it.
        float Bare(int across, int length)
        {
            int top = _room.High + 1;
            for (int z = -_room.Long + length / 2 + 1; z <= _room.Long - length / 2 - 1; z++)
            {
                bool clear = true;
                for (int x = -across / 2 - 1; x <= across / 2 + 1 && clear; x++)
                    for (int k = -length / 2 - 1; k <= length / 2 + 1 && clear; k++)
                        for (int y = top + 1; y <= top + 4 && clear; y++) clear = !_carrier.Structure.Has(new Int3(x, y, z + k));
                if (clear) return z;
            }
            throw new InvalidOperationException("SET-UP MISS: no bare stretch of the carrier's roof");
        }
    }

    /// <summary>A lump breaks off a craft's back in the air, lies on it, hers, goes over its side and comes down on the ground, the world's; she is let down on it: it bears her as anything that lies there does.</summary>
    IEnumerable<int> OnItsPiece(Structure plan)
    {
        GD.Print("-- on a piece that broke off it --");
        Int3 neck = Lump(plan, 0f);
        Vessel v = Vessel.Spawn(Zone, plan, (_site + Vector3.Up * 14f).ToNumerics(), 0f, landed: false);
        foreach (int x in Watch(0.2f)) yield return x;
        N.Vector3 stay = v.Body.WorldCenterOfMass;
        foreach (int x in Along(2f, () => Toward(v, stay, 3f))) yield return x;
        _crossed.Clear();
        RemoveResult r = Building.Remove(v.Structure, neck, null);
        List<Vessel> off = r.Status == RemoveStatus.Removed ? r.Wrecks.Select(w => v.Sever(w)).ToList() : new();
        v.ApplyEdits();
        if (off.Count != 1)
        {
            Fail($"set-up: a lump cut off a craft's back is one piece ({off.Count})");
            yield break;
        }
        Vessel piece = off[0];
        foreach (int x in Along(2f, () => Toward(v, stay, 3f))) yield return x;
        bool hers = piece.Body.Frame == v.Body;
        ((RigidBody3D)piece.Node).LinearVelocity = new Vector3(7f, 2f, 0f); // (set-up: knocked over its side)
        foreach (int x in Along(20f, () => Toward(v, stay, 3f), () => piece.Body.Frame == null && piece.Body.Asleep)) yield return x;
        GD.Print($"  (a lump of {piece.Structure.Count} blocks, {piece.Body.Mass / 1000f:F1} t, off the back of a craft of {v.Body.Mass / 1000f:F0} t: hers {hers}, then it went to {Said(Gone(piece))}, and lies {(piece.Body.Frame == null ? "in the world" : $"in {piece.Body.Frame.Label}")}{(piece.Body.Asleep ? " asleep" : "")})");
        if (!hers || piece.Body.Frame != null)
        {
            Fail($"set-up: the lump lay on the craft, hers, and then on the ground, the world's (hers {hers}, now {piece.Body.Frame?.Label ?? "the world's"})");
            yield break;
        }
        int most = 0;
        void Deep() => most = Math.Max(most, Math.Max(Within(v, piece), Within(piece, v)));
        N.Vector3 Over(float up) => piece.Body.WorldCenterOfMass + new N.Vector3(0f, up, 0f);
        foreach (int x in Along(15f, () => { Toward(v, Over(12f), 4f); Deep(); }, () => N.Vector3.Distance(v.Body.WorldCenterOfMass, Over(12f)) < 0.3f)) yield return x;
        foreach (int x in Along(12f, () => { Toward(v, Over(0f), 1.5f); Deep(); })) yield return x;
        Vector3 lies = piece.Body.WorldCenterOfMass.ToGodot();
        foreach (int x in Look(lies + new Vector3(16f, 5f, 16f), lies + Vector3.Up * 2f, lies + new Vector3(8f, 6f, 8f), "on-its-piece")) yield return x;
        N.Vector3 past = v.Body.WorldCenterOfMass - piece.Body.WorldCenterOfMass;
        Check(most == 0 && past.Y > 1.5f, $"a craft let down on a piece that broke off it comes to stand on that, never in it ({most} blocks of the one in the other's at most; its middle {past.Y:F1} m over the piece's and {MathF.Sqrt(past.X * past.X + past.Z * past.Z):F1} beside)");
        Zone.Remove(v);
        Zone.Remove(piece);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }

    /// <summary>
    /// Set-up: a lump of 27 plates over a craft's back on a mast of plates, whose foot it gives: where the build rules take one, nearest so far along from its middle, no taller than it takes for nothing
    /// else of the craft to touch the lump.
    /// </summary>
    Int3 Lump(Structure plan, float along)
    {
        N.Vector3 mid = StructureBridge.Mass(plan).CenterOfMass + new N.Vector3(0f, 0f, along);
        BlockType plate = Cat.Type("iron-plated");
        var feet = plan.Blocks().Select(p => p.pos + new Int3(0, 1, 0)).Where(p => !plan.Has(p)).Distinct().OrderBy(p => MathF.Abs(p.X - mid.X) + MathF.Abs(p.Z - mid.Z)).ThenByDescending(p => p.Y).ToList();
        for (int tall = 1; tall <= 6; tall++)
        {
            bool Clear(Int3 foot)
            {
                for (int y = 0; y < tall; y++) if (plan.Has(foot + new Int3(0, y, 0))) return false;
                for (int x = -2; x <= 2; x++) for (int y = tall - 1; y <= tall + 3; y++) for (int z = -2; z <= 2; z++) if (plan.Has(foot + new Int3(x, y, z))) return false;
                return true;
            }
            foreach (Int3 foot in feet.Where(Clear))
            {
                if (Building.Place(plan, foot, Building.Make(plan, plate), Claim.None) != PlaceError.None) continue;
                for (int y = 1; y < tall; y++) plan.Set(foot + new Int3(0, y, 0), Building.Make(plan, plate));
                for (int y = tall; y < tall + 3; y++) for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) plan.Set(foot + new Int3(x, y, z), Building.Make(plan, plate));
                plan.DirtyChunks.Clear();
                return foot;
            }
        }
        throw new InvalidOperationException("SET-UP MISS: no room for a lump on the craft's back");
    }

    /// <summary>Flown by its stick to a place in the world, its middle there.</summary>
    void Toward(Vessel v, N.Vector3 to, float speed)
    {
        N.Vector3 want = MathX.Unrotate(v.Body.WorldRotation, MathX.LimitLength((to - v.Body.WorldCenterOfMass) * 2f, speed));
        v.Flight.Input = PilotInput.Hands((want / MathF.Max(v.Stats.TopAt(new FlightConditions(Gravity, true)), 1f)).ToGodot());
    }
}

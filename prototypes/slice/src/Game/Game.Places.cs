using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using PoiGenerator.Gen;
using Slice.Places;
using Slice.Surface;
using Slice.Ui;
using Slice.Vessels;
using Layers = GalHack.Physics.Layers;
using Survivor = Slice.Player.Survivor;

namespace Slice.Game;

/// <summary>
/// Each world's places as part of the game (their stack is the world's own: <see cref="SurfaceZone.Places"/>): E opens their doors
/// and their caches, the Sleeper tool salvages them and breaks their hidden walls, ladders and lift shafts carry you, and their
/// towns' guns, falls and blasts reach the game.
/// </summary>
public partial class Game
{
    /// <summary>The view's: the door blocks of the world the local sleeper is in.</summary>
    public BlockDoors Doors => Local.Body.Zone.Doors;

    /// <summary>The view's: the force fields of the world the local sleeper is in.</summary>
    public ForceFields Fields => Local.Body.Zone.Fields;

    /// <summary>
    /// The game's hooks on a world, joined as the world comes into play (<see cref="Slice.Worlds.WorldManager.AddWorld"/>), the same
    /// for every world, so they reach every sleeper in whatever world they are in: its towns' guns and falls, its blasts, its
    /// creatures' deaths and every shot and blow its towns hear; its creatures' and weather's events on a sleeper, the Husks'
    /// holds and what is offered at gunpoint. The world holds them (nothing of it is kept here), so they go with it.
    /// </summary>
    internal void Join(SurfaceZone world)
    {
        world.Places.TownMet += t => OnTownMet(world, t);
        world.Places.Exploded += (at, radius, damage) => OnExploded(world, at, radius, damage);
        world.Wildlife.Died += (c, killer) => OnCreatureDied(world, c, killer);
        world.Wildlife.Loud += (at, radius, dir, by) =>
        {
            foreach (Town t in world.Places.Met) t.Gunfire(at, radius, dir, by); // every town in earshot hears it
        };
        WildlifePatch life = world.Wildlife;
        life.Attacked += OnBitten;
        life.Quaked += e => OnQuake(world, e);
        life.Seized += OnSeized;
        life.LetGo += OnLetGo;
        life.Telegraphed += e => OnTelegraphed(world, e);
        life.Offered += (c, to, at, fear) => OnOffered(world, c, at, fear);
        life.Turned += e => OnTurned(world, e);
        world.Weather.Happened += e => OnWeather(world, e);
    }

    /// <summary>The share of a hazard's damage the survivor takes: a suit stands it better than a wall.</summary>
    const float BlastOnSurvivor = 0.5f;

    /// <summary>
    /// A hazard went up in a world's place (a blasting crate, a fuel drum, gas): a flash, a bang and a cloud of grit, and every
    /// sleeper, creature and structure of that world within its reach takes it by how near they are, as a structure's blocks do
    /// (the place's own blocks already have). Its neighbours follow on their own.
    /// </summary>
    void OnExploded(SurfaceZone world, Vector3 at, float radius, float damage)
    {
        float Falloff(float d) => 1f - d / radius * 0.75f;
        var point = new System.Numerics.Vector3(at.X, at.Y, at.Z);
        BlastCover cover = world.Shields.Blast(point, radius, damage); // (a shield bubble it went off outside of covers what is inside)
        float Reaches(Vector3 p) => cover.Share(new System.Numerics.Vector3(p.X, p.Y, p.Z));
        foreach (Slice.Player.Sleeper s in Sleepers)
        {
            float near = (s.Body.WorldFeet + Vector3.Up * 0.9f).DistanceTo(at);
            if (s.Body.Zone == world && near < radius) s.Hurt(damage * BlastOnSurvivor * Falloff(near) * Reaches(s.Body.WorldFeet + Vector3.Up * 0.9f), SurvivalVitals.Model.DamageKind.Hit, at);
        }
        var caught = new List<Wildlife.Creature>();
        for (int i = 0; i < world.Wildlife.SimCount; i++) caught.AddRange(world.Wildlife.SimAt(i, out _).Creatures);
        foreach (Wildlife.Creature c in caught)
        {
            float d = world.Wildlife.WorldOf(c).DistanceTo(at);
            if (!c.Dead && d < radius) world.Wildlife.Damage(c, damage * Falloff(d) * Reaches(world.Wildlife.WorldOf(c)), source: null);
        }
        foreach (Vessel v in world.Vessels)
            if (v.DistanceFromHull(v.Body.FromWorld(point), radius) < radius) v.Hits.Blast(point, radius, damage, cover);
        var rng = new RandomNumberGenerator();
        for (int i = 0; i < 5; i++)
            world.Dust.Puff(at + new Vector3(rng.RandfRange(-1f, 1f), rng.RandfRange(-0.3f, 0.8f), rng.RandfRange(-1f, 1f)) * radius * 0.25f, new Color(0.32f, 0.28f, 0.24f, 0.85f), 1.2f + radius * 0.2f);
        world.Dust.Sparks(at, Vector3.Up, new Color(1f, 0.62f, 0.25f));
        world.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Boom, at, 0.75f, 6f);
        SoundCues.Cue(at, 1.5f);
        var flash = new OmniLight3D { Name = "Blast flash", LightColor = new Color(1f, 0.72f, 0.4f), LightEnergy = 10f, OmniRange = radius * 3f };
        world.AddChild(flash);
        flash.GlobalPosition = at;
        Tween fade = flash.CreateTween();
        fade.TweenProperty(flash, "light_energy", 0f, 0.45f);
        fade.TweenCallback(Callable.From(flash.QueueFree));
    }

    void OnTownMet(SurfaceZone world, Town t)
    {
        t.Aimed += from =>
        {
            Visor.Threat(from);
            Alerts.Attack("hostile", from);
            world.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Ping, from, 0.5f, -4f);
        };
        // Their own weapon, fired (or swung) from their own hands at you or at whatever they're fighting: the same shots and blows as the player's.
        t.ShotFired += (who, def, muzzle, dir, unsteady, meant) => world.Arms.FireFrom(def, muzzle, dir, unsteady, who, who.Now > 0.6f, who.Model, meant);
        // Where one falls, what they carried: their weapon and what's left of its ammo, and a little besides.
        t.Fell += who => PersonFell(world, t, who);
    }

    /// <summary>A townsperson falls: their body holds their weapon, its ammo and the goods of their trade (blown apart or burned away, their bag drops from them).</summary>
    void PersonFell(SurfaceZone world, Town t, Town.Person who)
    {
        if (who.Looks == null) return;
        GalHack.Items.Bill drops = t.Leaves(who);
        foreach (var kv in BodyDrops(world, who.Looks, Hash.Of(who.Looks.Seed, (long)t.People.IndexOf(who)))) drops.Add(kv.Key, kv.Value);
        Vector3 fell = who.Rig?.HitDir ?? Vector3.Zero;
        if (EndPerson(world, t, who, out Vector3 left)) DropBag(world, who.Looks, drops, left, fell, who);
        else Corpse(world, who.Looks, drops, t.World(who.Pos), who, () => who.Gone);
    }

    /// <summary>
    /// Out of reach of whatever walks the surface, at a spot in the zone: down in the ground (a cave, a hole, a basement) or under a
    /// place's roof; wind and tornadoes can't touch what stands there. The wildlife patch reads the planet's surface, not rooms.
    /// </summary>
    public bool Sheltered(Vector3 feet)
    {
        if (feet.Y < Zone.Grounds.Natural(feet.X, feet.Z) - 2.5f) return true;
        return Zone.Places.PlaceAt(feet) is Place p && p.Roofed(feet);
    }

    /// <summary>
    /// Out of a storm's reach: in shelter, inside a vessel, or under something solid (a base's roof, an
    /// overhang; aboard, the structure's own, through its cabin). Only from a physics step.
    /// </summary>
    public bool UnderCover(Survivor body)
    {
        if (Sheltered(body.WorldFeet) || body.Seated != null || body.Body.Roofed) return true;
        return body.Zone.Look(body.WorldEye(), Vector3.Up, 20f, Mask.Cover, out _, body.Aboard);
    }

    // ---- Climbing ---------------------------------------------------------------------------------

    /// <summary>What holds the survivor up this tick: a ladder they reach (climbed the way they look, Space lets go), a lift shaft (Space and Ctrl ride it, easing level with a stop when let go).</summary>
    void Climb(Controls c)
    {
        Survivor s = Local.Body;
        // A ladder someone built (a base's, a vessel's) is climbed like a place's, inside its cabin or out.
        if (BuiltLadderAt(s, out LadderHold built))
        {
            s.Legs.Climb = ClimbMode.Ladder;
            s.Legs.Ladder = built;
            foreach (Place p in s.Zone.Places.Standing) p.Ride(-1, 0f);
            return;
        }
        // A place's ladder or shaft, from the ground, a base, or a craft standing by it.
        PoiPlaces places = s.Zone.Places;
        (Place place, int lift, LadderHold ladder, ClimbMode mode) = (null, -1, default, ClimbMode.None);
        if (PhysicsWorld.AtRest(s.Body)) mode = places.ClimbAt(s.WorldFeet, s.Body.Shape.Height, out place, out lift, out ladder);
        if (s.Body.Frame is Body on) (ladder.Out, ladder.Centre) = (Riding.DirectionToLocal(on, ladder.Out), on.FromWorld(ladder.Centre));
        s.Legs.LadderOf = null;
        s.Legs.Climb = mode;
        s.Legs.Ladder = ladder;
        foreach (Place p in places.Standing) p.Ride(p == place && mode == ClimbMode.Shaft ? lift : -1, place == p ? p.FromWorld(s.WorldFeet).Y : 0f);
        if (mode != ClimbMode.Shaft || s.Legs.Vertical != 0f) return;
        float y = place.FromWorld(s.WorldFeet).Y, stop = place.NearestStop(lift, y);
        s.Legs.Vertical = Mathf.Clamp((stop + 0.05f - y) * 1.5f, -0.5f, 0.5f);
    }

    /// <summary>
    /// A ladder block of a built structure the survivor reaches in their column (<see cref="LadderHold.Reach"/>), as the climber
    /// holds it: it looks out from the face it is mounted on, in the survivor's own world (a cabin's when they are in one,
    /// the zone's when they aren't).
    /// </summary>
    bool BuiltLadderAt(Survivor s, out LadderHold ladder)
    {
        ladder = default;
        System.Numerics.Vector3 world = s.Body.WorldPosition;
        foreach (Vessel v in Zone.Vessels)
        {
            GalHack.Structures.Structure st = v.Structure;
            float cell = st.Grid.CellSize;
            bool riding = s.Body.Frame == v.Body;
            System.Numerics.Vector3 local = riding ? s.Body.InParentPosition : v.Body.FromWorld(world);
            GalHack.Structures.Int3 column = GalHack.Structures.Int3.Round(local / cell);
            GalHack.Structures.Int3 At(int y) => new(column.X, y, column.Z);
            if (!LadderHold.Reach(local.Y, s.Body.Shape.Height, y => (int)MathF.Floor(y / cell + 0.5f), y => st.TryGet(At(y), out GalHack.Structures.Block b) && st.TypeOf(b).IsLadder,
                    out int held, out bool below, out bool top))
                continue;
            GalHack.Structures.Int3 at = At(held);
            st.TryGet(at, out GalHack.Structures.Block block);
            // Mounted by its +z face: it looks out the other way.
            GalHack.Structures.Int3 mount = GalHack.Structures.Dirs.Vec(GalHack.Structures.Orientations.ToWorld(block.Rot, GalHack.Structures.Dir.PosZ));
            var o = new System.Numerics.Vector3(-mount.X, -mount.Y, -mount.Z);
            var mid = new System.Numerics.Vector3(at.X, at.Y, at.Z) * cell;
            var behind = new GalHack.Structures.Int3(at.X + mount.X, at.Y + mount.Y, at.Z + mount.Z);
            System.Numerics.Vector3 outward = System.Numerics.Vector3.Transform(o, v.Body.WorldRotation), centre = v.Body.WorldPoint(mid);
            Body on = s.Body.Frame;
            s.Legs.LadderOf = v.Body;
            ladder = new LadderHold
            {
                Out = riding ? o : on == null ? outward : Riding.DirectionToLocal(on, outward),
                Centre = riding ? mid : on == null ? centre : on.FromWorld(centre),
                Backed = st.TryGet(behind, out GalHack.Structures.Block wall) && !st.TypeOf(wall).IsLadder,
                Below = below,
                Top = top,
            };
            return true;
        }
        return false;
    }

    // ---- E ------------------------------------------------------------------------------------------

    /// <summary>E on a place: a door opens or shuts (a shaft door calls its car), a cache opens.</summary>
    void UsePlace(PoiPlaces.Hit h)
    {
        h.Place.Memory.Entered = true;
        if (CacheAt(h) is Slice.Items.Lootable loot)
        {
            Open(new OpenContainer { Title = loot.Name, Grid = loot.Grid, Loot = loot, Where = () => loot.WorldPosition });
            return;
        }
        var (ok, message) = h.Place.UseDoor(h.Door);
        if (!ok && message != "") Say(message, Tones.Caution); // only what stops you
    }

    /// <summary>The cache a hit is on, if it was one.</summary>
    static Slice.Items.Lootable CacheAt(PoiPlaces.Hit h) => h.Place.Memory.Caches.GetValueOrDefault(h.Cell);

    /// <summary>What E would do on a place's door or cache, for the prompt.</summary>
    string PlacePrompt(PoiPlaces.Hit h)
    {
        if (CacheAt(h) is Slice.Items.Lootable cache) return $"E  Open {cache.Name.ToLowerInvariant()}";
        Place.Door d = h.Door;
        if (d.Jammed) return "JAMMED";
        if (d.Lift >= 0) return "E  Lift door";
        return d.Target > 0.5f ? "E  Shut the door" : "E  Open the door";
    }
}

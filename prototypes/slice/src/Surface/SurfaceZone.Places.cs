using Slice.Places;

namespace Slice.Surface;

/// <summary>
/// Its places stack (T2.6): its places, their ruins' caches, its crashed hulls, its sky traffic, its caves and what lives under its
/// towns, made with the world like its weather and wildlife (ARCHITECTURE.md 8), on the start world, a moon, another star's world
/// and in space alike, each round its own interest points. In space they hold nothing: it has no ground.
/// </summary>
public partial class SurfaceZone
{
    public PoiPlaces Places { get => Has(_places, "places"); private set => _places = value; }
    public RuinLoot RuinLoot { get => Has(_ruinLoot, "ruin loot"); private set => _ruinLoot = value; }
    public Hulks Hulks { get => Has(_hulks, "hulks"); private set => _hulks = value; }
    /// <summary>Its crashed hulls, or null in space and before they are made (<see cref="Slice.Worlds.WorldManager.Holders"/> asks every world).</summary>
    internal Hulks CrashSites => _hulks;
    /// <summary>Its lone trader or scout in the sky.</summary>
    public SkyTraffic Traffic { get => Has(_traffic, "sky traffic"); private set => _traffic = value; }
    public Caves Caves { get => Has(_caves, "caves"); private set => _caves = value; }
    /// <summary>What lives in the sewers and drains under its towns.</summary>
    public Underworld Underworld { get => Has(_underworld, "underworld"); private set => _underworld = value; }
    PoiPlaces _places;
    RuinLoot _ruinLoot;
    Hulks _hulks;
    SkyTraffic _traffic;
    Caves _caves;
    Underworld _underworld;

    /// <summary>Whether its places stack has ground to work on now: a world with ground, set up (space never; a world still arriving not yet).</summary>
    public bool PlacesIn => HasGround && Arrived;

    /// <summary>The places stack made, as every world makes it, and hung on its own systems (once its wildlife is made).</summary>
    protected void MakePlaces()
    {
        PlaceRules rules = PlaceRules.Shared;
        Places = new PoiPlaces
        {
            Name = "Places", Zone = this, Points = () => Game.Worlds.PointsOn(this), Sleepers = Game.SleepersFaction,
            BuildRadius = rules.BuildRadius, DropRadius = rules.DropRadius, BudgetMs = rules.BudgetMs, AheadSeconds = rules.AheadSeconds,
        };
        AddChild(Places);
        AddChild(RuinLoot = new RuinLoot { Name = "Ruin loot", Zone = this });
        AddChild(Hulks = new Hulks { Name = "Hulks", Zone = this });
        AddChild(Traffic = new SkyTraffic { Name = "SkyTraffic", Zone = this });
        AddChild(Caves = new Caves { Name = "Caves", Zone = this });
        AddChild(Underworld = new Underworld { Name = "Underworld", Zone = this });
        Wildlife.SolidAt = Places.SolidAt;
        Placement.Places = Places.SolidAt;
        Wildlife.StandingAt = p => Places.TownHolding(p, Slice.Game.Game.BandReach)?.Standing ?? 0f;
        Places.WallBroken += (p, s) => Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Clank, p.WorldOf(s.WallCells[0], 1f), 0.5f, -2f);
    }

    /// <summary>
    /// Its places' deep fauna, from its own life's roster once it is set up (on a world with no air, nothing that breathes), seeing its
    /// sleepers and bases from the start: what fills a cave or cell first (the caves tick before the places stack, which looks again each
    /// tick) keeps their clearance.
    /// </summary>
    void PlacesLive()
    {
        Places.Fauna = new PlaceFauna.Deep(Wildlife.Life, Planet, Wildlife.Livable) { Paths = Paths, Made = Game.Worlds.MadeIn(this) };
        Places.Fauna.See(Game.Worlds.SleepersOn(this), Wildlife.Bases(c => c));
    }
}

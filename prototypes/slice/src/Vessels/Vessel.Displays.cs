using System;
using System.Linq;
using GalHack.Structures;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using SurvivalVitals.Model;
using N = System.Numerics;

namespace Slice.Vessels;

/// <summary>
/// What a structure's displays show (T7.40; owner, 27 Dec: "It would be cool if they showed real core structure information, like current speed, internal temp in the
/// room and outside temp"): each figure from the one place the game keeps it. A display names the figures it reads (<see cref="Display.Reads"/>), and only those
/// are worked out.
/// </summary>
public sealed partial class Vessel
{
    /// <summary>
    /// Writes each figure <paramref name="shows"/> reads in its place, for a display on the device anchored at <paramref name="cell"/>, its pane's middle at
    /// <paramref name="at"/> of the structure's metres.
    /// </summary>
    public void Read(Int3 cell, Godot.Vector3 at, Display shows, float[] into)
    {
        var place = new N.Vector3(at.X, at.Y, at.Z);
        Readouts own = Readouts;
        foreach (DisplayFigure f in shows.Reads)
            into[(int)f] = f switch
            {
                DisplayFigure.Speed => SpeedShare(),
                DisplayFigure.Drift => DriftTurn(),
                DisplayFigure.Height => Zone.HasGround ? Math.Clamp((AboveGround - Body.Shape.FeetBelowOrigin) / Display.Ladder, 0f, 1f) : Figures.None,
                DisplayFigure.Charge => own.Charge,
                DisplayFigure.Low => own.Low ? 1f : 0f,
                DisplayFigure.Shield => own.Shield,
                DisplayFigure.Made => OfSupply(Power.OutputMW),
                DisplayFigure.Used => OfSupply(Power.DrawMW),
                DisplayFigure.Fuel => FuelHour(),
                DisplayFigure.RoomWarm => Display.Warm(AirIn(cell, place).Celsius),
                DisplayFigure.RoomAir => AirIn(cell, place).Breath,
                DisplayFigure.OutWarm => Display.Warm(AirOut(place).Celsius),
                DisplayFigure.OutAir => AirOut(place).Breath,
                DisplayFigure.Field => FieldsUp(cell),
                DisplayFigure.Aboard => AirAboard(place),
                DisplayFigure.Hull => HullShare(),
                _ => Figures.None,
            };
    }

    /// <summary>How fast it goes over the world, as its pilot's own gauge has it, of its top speed; none for what doesn't fly.</summary>
    float SpeedShare() => Flight?.Stats is not { TopSpeed: > 0 } stats ? Figures.None : Math.Clamp(Body.WorldVelocity.Length() / stats.TopSpeed, 0f, 1f);

    /// <summary>The least it must move along its own floor for the way it moves to show, m/s.</summary>
    const float Drifts = 0.5f;

    /// <summary>The way it really moves seen from over it, a share of the whole turn clockwise from the way it points; none while it hardly moves, or only up or down.</summary>
    float DriftTurn()
    {
        if (Flight == null) return Figures.None;
        N.Vector3 v = N.Vector3.Transform(Body.WorldVelocity, N.Quaternion.Conjugate(Body.WorldRotation));
        if (v.X * v.X + v.Z * v.Z < Drifts * Drifts) return Figures.None;
        float turn = MathF.Atan2(v.X, -v.Z) / MathF.Tau;
        return turn < 0 ? turn + 1 : turn;
    }

    /// <summary>Power made or used, on the one scale: all it could make, its generators' and its panels' in full sun, is <see cref="Display.SupplyShare"/> of it.</summary>
    float OfSupply(double mw)
    {
        double all = Power.GeneratorMW + Power.SolarMW;
        return all > 0 ? (float)Math.Clamp(mw / all * Display.SupplyShare, 0, 1) : mw > 0 ? Display.SupplyShare : 0;
    }

    /// <summary>How long its generators' fuel lasts as it draws now, of an hour (the visor's own figure); none with no generator.</summary>
    float FuelHour() => Power.GeneratorMW <= 0 ? Figures.None : Power.FuelUnits <= 0 ? 0 : (float)Math.Clamp(Power.SecondsLeft / Display.Clock, 0, 1);

    /// <summary>How warm the world is at a point of its metres, °C, and how freely one breathes there, 0 to 1: the game's one source for both.</summary>
    (double Celsius, float Breath) AirOut(N.Vector3 at)
    {
        Godot.Vector3 p = ToWorld(at);
        Exposure e = Zone.Outside(new Pos(p.X, p.Y, p.Z), _airAt, out _);
        return (e.Temperature, Breath(e.Temperature, e.OxygenPercent, e.Toxic));
    }

    /// <summary>The same in the room a cell of it is in: a sealed one's own air, else the world's there.</summary>
    (double Celsius, float Breath) AirIn(Int3 cell, N.Vector3 at) =>
        AirOf(Rooms.At(cell)) is { } air ? (air.Temperature, Breath(air.Temperature, air.Oxygen, air.Toxic)) : AirOut(at);

    /// <summary>How freely air is breathed, 0 to 1, by the one rule for it: how little there is, whether it is toxic, how hot or cold.</summary>
    static float Breath(double celsius, double oxygen, bool toxic) =>
        (float)(1 - GameData.Shared.Breathing.Oxygen.Shortness(oxygen, toxic, GameData.Shared.Breathing.Temperature.HardToBreathe(celsius)));

    /// <summary>How freely one breathes aboard, 0 to 1, every one of its rooms by its size: a sealed one's own air, any other's the world's there; none where it has no room.</summary>
    float AirAboard(N.Vector3 at)
    {
        double all = 0, air = 0;
        float? open = null;
        foreach (Room room in Rooms.Rooms)
        {
            all += room.Cells.Count;
            air += room.Cells.Count * (AirOf(room) is { } own ? Breath(own.Temperature, own.Oxygen, own.Toxic) : open ??= AirOut(at).Breath);
        }
        return all > 0 ? (float)(air / all) : Figures.None;
    }

    /// <summary>The health its blocks have of what they had whole, those harm destroyed and nobody has set back up (<see cref="VesselDamage.Fallen"/>) counted; none till it is first read.</summary>
    float HullShare()
    {
        if (View.Diagram is not { Health: { MaxHp: > 0 } now }) return Figures.None;
        double gone = 0;
        foreach (var (cell, block) in Hits.Fallen) if (!Structure.Has(cell)) gone += Structure.MaxHp(block);
        return (float)(now.Hp / (now.MaxHp + gone));
    }

    /// <summary>
    /// 1 while the room a cell is in is held by force fields that all hold, else 0: with one down the bay is open to the outside, by the game's own rooms, and its air is the outside's.
    /// </summary>
    float FieldsUp(Int3 cell)
    {
        if (Rooms.At(cell) is not { } room) return 0;
        bool any = false;
        foreach (ForceField f in Structure.Fields)
        {
            Int3 out_ = f.Axis == 0 ? Int3.UnitX : f.Axis == 1 ? Int3.UnitY : Int3.UnitZ;
            if (!f.Cells().Any(c => Rooms.At(c + out_) == room || Rooms.At(c - out_) == room)) continue;
            if (!f.Holding) return 0;
            any = true;
        }
        return any ? 1 : 0;
    }
}

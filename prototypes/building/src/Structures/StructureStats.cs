using System;

namespace GalHack.Structures;

/// <summary>
/// Everything the build HUD shows, summed over a structure's blocks: mass, power, thrust and the
/// one shared storage. There is no CPU: what a structure can run is limited by its power alone.
/// These are the build's numbers (a generator fitted, its output against full load); whether it
/// has power now, with its charge and the fuel in its storage, is the live power's (shared/Items'
/// StructurePower).
/// </summary>
public sealed class StructureStats
{
    public const double G = 9.81;

    public int Blocks, Components;
    public double BlockMass, CargoMass, Mass; // tonnes

    public double PowerOut, PowerUse; // MW, generation and full-load use

    /// <summary>MW at full load: its thrusters by the way they push it, its hover plates, its gyros, its shields and its guns.</summary>
    public readonly double[] ThrustLoad = new double[6];
    public double PlateLoad, TurnLoad, ShieldLoad, GunLoad;
    double _lift, _plates; // kN, with or without power to fly

    /// <summary>What holding it up draws in a mode at this gravity (m/s²), with so many tonnes more parked on it, MW: its lift thrusters', or its hover plates', share in use.</summary>
    public double HoverMW(CoreMode mode, double gravity, double carried = 0)
    {
        var (load, lift) = mode switch { CoreMode.Flight => (ThrustLoad[(int)Dir.PosY], _lift), CoreMode.Hover => (PlateLoad, _plates), _ => (0.0, 0.0) };
        return lift > 0 ? load * Math.Min(1, (Mass + carried) * gravity / lift) : 0;
    }

    /// <summary>
    /// What it runs at once flown hard in a mode at this gravity, MW: holding itself up, its strongest push one way, turning, its shields
    /// and its guns. Its thrusters never all push: half of them push against the rest.
    /// </summary>
    public double AtOnceMW(CoreMode mode, double gravity, double carried = 0)
    {
        double hover = HoverMW(mode, gravity, carried), push = 0;
        if (mode != CoreMode.Base)
            for (int i = 0; i < 6; i++)
                if (mode == CoreMode.Flight || i / 2 != (int)Dir.PosY / 2)
                    push = Math.Max(push, ThrustLoad[i] - (mode == CoreMode.Flight && i == (int)Dir.PosY ? hover : 0));
        return hover + push + (mode != CoreMode.Base ? TurnLoad : 0) + ShieldLoad + GunLoad;
    }

    /// <summary>A craft's generators give this many times what holding it up draws.</summary>
    public const double Reserve = 1.5;

    /// <summary>
    /// Why its power falls short of what a craft is built to at this gravity, its home's (owner, 16 Dec), or null: generators for
    /// <see cref="Reserve"/> times its steady hover, and a bank that gives all it runs at once (<see cref="AtOnceMW"/>).
    /// </summary>
    public string PowerFault(CoreMode mode, double gravity)
    {
        double need = Reserve * HoverMW(mode, gravity), once = AtOnceMW(mode, gravity);
        if (PowerOut < need) return $"generators {PowerOut:F2} of {need:F2} MW";
        return BankMW < once ? $"capacitors {BankMW:F2} of {once:F2} MW" : null;
    }

    /// <summary>
    /// Its capacitor bank (only with a core): the MJ its core and capacitors hold, and the most it gives out at once, MW (each block's
    /// charge over the seconds it gives it out in). Every device draws from the bank, so this, not the generators, is what it can run at once.
    /// </summary>
    public double BankMJ, BankMW;

    /// <summary>MJ of its bank held by capacitor blocks: all of it but the core's own charge.</summary>
    public double CapacitorMJ;

    /// <summary>Something to power it: a generator or solar panel, or a bank to draw on.</summary>
    public bool Powered => PowerOut > 0 || BankMJ > 0;

    /// <summary>
    /// Power that can fly it: a generator or solar panel, or capacitors' charge. The core's own charge runs lights, never flight
    /// (owner, decisions.md "Capacitor tiers, meagre core"), so with its generator gone and no capacitor a craft has no lift.
    /// </summary>
    public bool PoweredForFlight => PowerOut > 0 || CapacitorMJ > 0;

    /// <summary>kN of thrust pushing the structure towards each direction.</summary>
    public readonly double[] Thrust = new double[6];
    public double ThrustToWeightForward, ThrustToWeightMax; // in g
    public bool Flies;

    public double StorageRaw, StorageCapacity, CargoSu; // storage units
    public int Containers, Thrusters, Generators, Lights;

    public bool HasCore, GravityActive;

    /// <summary>m³ of sealed interior its Life Support units keep aired together (their air figures summed).</summary>
    public double LifeSupportAir;

    /// <summary>The hit points all its blocks have whole.</summary>
    public double MaxHp;

    /// <summary>Every block's own figures summed, a chunk at a time (<see cref="Chunk.Counted"/>).</summary>
    sealed class Sums
    {
        public int Blocks, Components, Containers, Generators, Lights, Thrusters;
        public double Mass, MaxHp, Storage, Bank, BankMW, Capacitors, PowerOut, PowerUse, Air, PlateLoad, TurnLoad, ShieldLoad, GunLoad, Plates;
        public readonly double[] Thrust = new double[6], ThrustLoad = new double[6];
    }

    static Sums Sum(Chunk chunk, Structure s)
    {
        var st = new Sums();
        foreach (ushort i in chunk.Filled)
        {
            Block b = chunk.Cells[i];
            if (b.IsFiller) continue;
            BlockType t = s.TypeOf(b);
            BlockStats own = s.StatsOf(b);
            st.Blocks++;
            st.Mass += own.Mass;
            st.MaxHp += s.MaxHp(b);
            if (t.IsArmor) continue;

            st.Components++;
            if (b.Broken) continue; // it weighs, and does nothing
            if (t.IsContainer)
            {
                st.Containers++;
                st.Storage += t.Storage;
            }
            st.Bank += t.Charge;
            st.BankMW += t.GivesMW;
            if (!t.IsCore) st.Capacitors += t.Charge;
            if (t.Power > 0) { st.PowerOut += t.Power; st.Generators++; }
            else if (!(t.Switches && b.Off))
            {
                st.PowerUse += t.FullLoad;
                if (t.Function == "hover") st.PlateLoad += t.FullLoad;
                else if (t.Function == "gyro") st.TurnLoad += t.FullLoad;
                else if (t.Function == "shield") st.ShieldLoad += t.FullLoad;
                else if (t.Function is "weapon" or "turret") st.GunLoad += t.FullLoad;
            }
            if (t.Function == "hover") st.Plates += t.Lift;
            if (t.IsLight) st.Lights++;
            st.Air += t.Air;
            if (t.IsThruster)
            {
                st.Thrusters++;
                // A thruster's exhaust leaves through its back (+Z), pushing the structure forward (-Z).
                int push = (int)Orientations.ToWorld(b.Rot, Dir.NegZ);
                st.Thrust[push] += t.Thrust;
                st.ThrustLoad[push] += t.FullLoad;
            }
        }
        return st;
    }

    public static StructureStats Compute(Structure s)
    {
        var st = new StructureStats { HasCore = s.Core != null, CargoSu = s.CargoSu };
        var thrust = new double[6];

        foreach (Chunk chunk in s.Chunks.Values)
        {
            Sums c = chunk.Counted(s, Sum);
            st.Blocks += c.Blocks;
            st.Components += c.Components;
            st.BlockMass += c.Mass;
            st.MaxHp += c.MaxHp;
            st.Containers += c.Containers;
            st.StorageRaw += c.Storage;
            st.BankMJ += c.Bank;
            st.BankMW += c.BankMW;
            st.CapacitorMJ += c.Capacitors;
            st.PowerOut += c.PowerOut;
            st.Generators += c.Generators;
            st.PowerUse += c.PowerUse;
            st.Lights += c.Lights;
            st.LifeSupportAir += c.Air;
            st.Thrusters += c.Thrusters;
            st.PlateLoad += c.PlateLoad;
            st.TurnLoad += c.TurnLoad;
            st.ShieldLoad += c.ShieldLoad;
            st.GunLoad += c.GunLoad;
            st._plates += c.Plates;
            for (int d = 0; d < 6; d++)
            {
                thrust[d] += c.Thrust[d];
                st.ThrustLoad[d] += c.ThrustLoad[d];
            }
        }
        st._lift = thrust[(int)Dir.PosY];

        if (!st.HasCore) st.BankMJ = st.BankMW = st.CapacitorMJ = 0;
        st.CargoMass = s.CargoSu * s.Catalogue.CargoMassPerSu;
        st.Mass = st.BlockMass + st.CargoMass;
        st.StorageCapacity = Math.Min(st.StorageRaw, s.Grid.StorageCap);

        // Only Base Mode doesn't fly: its thrusters sit idle until the core is switched.
        st.Flies = st.HasCore && s.Mode != CoreMode.Base && st.PoweredForFlight;
        for (int i = 0; i < 6; i++) st.Thrust[i] = st.Flies ? thrust[i] : 0;
        double weight = st.Mass * G; // kN
        if (weight > 0)
        {
            st.ThrustToWeightForward = st.Thrust[(int)Dir.NegZ] / weight;
            foreach (double t in st.Thrust) st.ThrustToWeightMax = Math.Max(st.ThrustToWeightMax, t / weight);
        }

        // Core gravity needs power but draws none.
        st.GravityActive = st.HasCore && s.GravityOn && st.Powered;
        return st;
    }
}

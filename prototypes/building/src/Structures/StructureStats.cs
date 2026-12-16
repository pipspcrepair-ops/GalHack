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

    /// <summary>
    /// Its capacitor bank (only with a core): the MJ its core and capacitors hold, and the most it gives out at once, MW (its charge
    /// over the grid's bank seconds). Every device draws from the bank, so this, not the generators, is what it can run at once.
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
        public double Mass, MaxHp, Storage, Bank, Capacitors, PowerOut, PowerUse, Air;
        public readonly double[] Thrust = new double[6];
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
            if (t.IsContainer)
            {
                st.Containers++;
                st.Storage += t.Storage;
            }
            st.Bank += t.Charge;
            if (!t.IsCore) st.Capacitors += t.Charge;
            if (t.Power > 0) { st.PowerOut += t.Power; st.Generators++; }
            else if (!(t.Switches && b.Off)) st.PowerUse += -t.Power;
            if (t.IsLight) st.Lights++;
            st.Air += t.Air;
            if (t.IsThruster)
            {
                st.Thrusters++;
                // A thruster's exhaust leaves through its back (+Z), pushing the structure forward (-Z).
                st.Thrust[(int)Orientations.ToWorld(b.Rot, Dir.NegZ)] += t.Thrust;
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
            st.CapacitorMJ += c.Capacitors;
            st.PowerOut += c.PowerOut;
            st.Generators += c.Generators;
            st.PowerUse += c.PowerUse;
            st.Lights += c.Lights;
            st.LifeSupportAir += c.Air;
            st.Thrusters += c.Thrusters;
            for (int d = 0; d < 6; d++) thrust[d] += c.Thrust[d];
        }

        if (!st.HasCore) st.BankMJ = st.CapacitorMJ = 0;
        st.BankMW = st.BankMJ / s.Grid.BankSeconds;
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

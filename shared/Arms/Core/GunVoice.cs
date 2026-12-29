using System;

namespace GalHack.Arms;

/// <summary>Which of a gun's sounds.</summary>
public enum VoiceKind { Report, Mechanism, Reload, Impact, Stage, Hold }

/// <summary>
/// The fight's sounds that belong to no one weapon: a projectile into flesh, a blow landing, a
/// swing's whoosh, a round cracking past and a slower one whizzing by, and the player's own hit
/// and kill confirmed.
/// </summary>
public enum CombatSound { Flesh, Blow, Whoosh, Crack, Whiz, Confirm, Kill, Crackle, Thunder, Mend, Shatter }

/// <summary>The drills' running sounds, each a loop: the mining drill's motor turning free, the same biting, and the plasma drill's stream.</summary>
public enum ToolLoop { Drill, Bite, Plasma }

/// <summary>
/// Every gun's sounds, synthesised from its parts at load: no files. What a gun is sets how it
/// sounds: its calibre (a small round cracks high and short, a big one booms low and long), its
/// energy (a zap and a hum instead of powder), whether it is alive (wet, breathy, no metal), and
/// its parts (pellets add body, a blast a deep thump, fire a roar, a charge rising clicks, a shaft
/// that sticks is loosed from a string: a twang, and a thunk where it lands). Each
/// gun's noise comes from its own seed, so no two share a report. Mono samples at <see cref="Rate"/>.
/// </summary>
public static class GunVoice
{
    public const int Rate = 22050;

    /// <summary>The traits a gun's sounds are drawn from.</summary>
    public readonly record struct Traits(float Calibre, bool Energy, bool Organic, bool Explosive, bool Fire, bool Shock, int Pellets, bool Placed, bool String, uint Seed);

    public static Traits Of(WeaponDef d) => new(
        Math.Clamp(d.Look.Calibre, 0f, 1f), d.Class == DamageClass.Energy && (d.Tags & HarmTags.Fire) == 0, d.Look.Band == Band.Living,
        d.Blast != null || d.Class == DamageClass.Explosive, (d.Tags & HarmTags.Fire) != 0, (d.Tags & HarmTags.Shock) != 0,
        d.Pellets?.Count ?? 1, d.Placed != null, Strung(d), (uint)Hash.Of(d.Id));

    /// <summary>A bow or crossbow: a plain shaft that sticks where it lands (a living gun's worm sticks too, but bites).</summary>
    public static bool Strung(WeaponDef d) => d.Stick != null && d.Look.Band != Band.Living && d.Class == DamageClass.Kinetic && d.Tags == HarmTags.None;

    /// <summary>A gunshot: every report but a string's twang, a flame's roar, a living gun's cough and a mine's throw. Gunshots are loud and carry far.</summary>
    public static bool Gunshot(WeaponDef d) => d.Delivery is not (Delivery.Strike or Delivery.Placed) && !Strung(d) && (d.Tags & HarmTags.Fire) == 0 && d.Look.Band != Band.Living;

    public static float[] Make(WeaponDef d, VoiceKind kind)
    {
        Traits t = Of(d);
        var rng = new Noise(t.Seed ^ (uint)(kind + 1) * 2654435761u);
        return kind switch
        {
            VoiceKind.Report => Gunshot(d) ? Loud(Report(t, rng)) : Report(t, rng),
            VoiceKind.Mechanism => Mechanism(t, rng, d),
            VoiceKind.Reload => Reload(t, rng),
            VoiceKind.Impact => Impact(t, rng),
            VoiceKind.Stage => d.Lead > 0f ? Build(d.Lead, rng) : Stage(t, rng),
            _ => Hold(t, rng),
        };
    }

    /// <summary>A drill's running sound: its end runs into its start, so it loops without a seam.</summary>
    public static float[] Make(ToolLoop kind)
    {
        const float seconds = 1.6f, seam = 0.1f;
        var n = new Noise(0x5eed0000u + (uint)kind * 977u);
        // (Every tone goes round a whole number of times in the loop, so only the noise has a seam to cross.)
        static float Tone(float hz, float time) => MathF.Sin(MathF.Tau * MathF.Round(hz * seconds) / seconds * time);
        static float Edge(float hz, float time) => Frac(MathF.Round(hz * seconds) / seconds * time) * 2f - 1f;
        float[] s = Render(seconds + seam, (time, i) => kind switch
        {
            // A geared motor, whining a little.
            ToolLoop.Drill => Edge(95f, time) * 0.25f + Tone(190f, time) * 0.3f + Tone(760f, time) * 0.16f + n.Band(i, 1500f, 0.3f) * 0.12f,
            // Loaded, lower and rougher, with teeth going over rock.
            ToolLoop.Bite => (Edge(70f, time) * 0.3f + Tone(140f, time) * 0.25f + Tone(560f, time) * 0.1f) * (0.85f + 0.15f * Tone(11f, time))
                + n.Low(i, 0.22f) * (0.45f + 0.35f * MathF.Max(0f, Tone(23f, time))) + n.High(i, 0.5f) * 0.12f * MathF.Max(0f, Tone(47f, time)),
            // A torch's steady roar over a low hum.
            _ => n.Band(i, 620f, 0.5f) * 0.55f + n.High(i, 0.35f) * 0.22f + Tone(110f, time) * 0.28f + Tone(221f, time) * 0.14f * (0.8f + 0.2f * Tone(5f, time)),
        });
        int count = (int)(seconds * Rate), over = s.Length - count;
        for (int i = 0; i < over; i++)
        {
            float t = i / (float)over;
            s[i] = s[i] * t + s[count + i] * (1f - t);
        }
        return s[..count];
    }

    // ---- The shot itself ---------------------------------------------------------------------

    static float[] Report(Traits t, Noise n)
    {
        if (t.Fire) return Roar(n, 0.35f, 1f);
        if (t.String)
        {
            // A string let go: a plucked tone that rings down, the limbs' thump, the snap of release.
            int period = Math.Max(8, (int)(Rate / (120f + 300f * t.Calibre)));
            var line = new float[period];
            for (int k = 0; k < period; k++) line[k] = n.Next() * 2f - 1f;
            int at = 0;
            return Render(0.5f, (time, i) =>
            {
                float y = line[at];
                line[at] = 0.5f * (y + line[(at + 1) % period]) * 0.994f;
                at = (at + 1) % period;
                float limbs = MathF.Sin(MathF.Tau * 70f * time) * MathF.Exp(-time * 40f) * 0.7f;
                return y * 0.9f + limbs + MathF.Exp(-time * 400f) * (n.Next() * 2f - 1f) * 0.5f;
            });
        }
        if (t.Organic)
        {
            // A wet cough: low noise through a falling throat formant, a slap at the start.
            float len = 0.22f + 0.2f * t.Calibre;
            return Render(len, (time, i) =>
            {
                float env = MathF.Exp(-time * (14f - 6f * t.Calibre)) * MathF.Min(1f, time * 400f);
                float f = 520f - 300f * time / len;
                return env * (n.Band(i, f, 0.18f) * 1.4f + n.Low(i, 0.08f) * 0.6f) + MathF.Exp(-time * 80f) * n.Next() * 0.3f;
            });
        }
        if (t.Energy)
        {
            // A zap: a falling tone, a buzz of harmonics, a fizz; lightning adds a crackle.
            float len = 0.18f + 0.25f * t.Calibre;
            float f0 = 1400f - 900f * t.Calibre;
            float phase = 0f;
            return Render(len, (time, i) =>
            {
                float env = MathF.Exp(-time * (11f - 4f * t.Calibre)) * MathF.Min(1f, time * 600f);
                float f = f0 * MathF.Exp(-time * 9f) + 120f;
                phase += f / Rate;
                float tone = MathF.Sin(MathF.Tau * phase) * 0.5f + MathF.Sin(MathF.Tau * phase * 2.01f) * 0.2f + (Frac(phase) - 0.5f) * 0.3f;
                float crack = t.Shock ? (n.Next() > 0.92f - 0.2f * env ? n.Next() * 2f - 1f : 0f) * 0.9f : 0f;
                return env * (tone + n.High(i, 0.6f) * 0.25f + crack);
            });
        }
        {
            // Powder: a sharp crack, a body thump whose pitch falls with calibre, a rolling tail.
            float len = 0.3f + 0.9f * t.Calibre + (t.Explosive ? 0.4f : 0f);
            float body = (t.Explosive ? 70f : 150f) - 80f * t.Calibre;
            float cut = 0.55f - 0.42f * t.Calibre;
            float phase = 0f;
            float pellets = MathF.Min(1f, (t.Pellets - 1) / 8f);
            return Render(len, (time, i) =>
            {
                float crack = MathF.Exp(-time * 260f) * n.High(i, 0.9f) * (1.2f - t.Calibre * 0.5f);
                float thumpEnv = MathF.Exp(-time * (30f - 16f * t.Calibre)) * MathF.Min(1f, time * 1500f);
                phase += body * (1f + 0.8f * MathF.Exp(-time * 40f)) / Rate;
                float thump = MathF.Sin(MathF.Tau * phase) * thumpEnv * (0.7f + 0.4f * t.Calibre + 0.3f * pellets);
                float tail = n.Low(i, cut) * MathF.Exp(-time * (7f - 4f * t.Calibre)) * (0.55f + 0.3f * pellets);
                return crack + thump + tail;
            });
        }
    }

    // ---- The action between shots: a bolt, a pump, a hum, a squelch --------------------------------

    static float[] Mechanism(Traits t, Noise n, WeaponDef d)
    {
        if (t.Organic) return Render(0.25f, (time, i) => MathF.Exp(-time * 12f) * n.Band(i, 300f + 200f * MathF.Sin(time * 40f), 0.2f) * 0.8f);
        if (t.Energy || t.Fire)
            return Render(0.3f, (time, i) => MathF.Sin(MathF.Tau * (220f + 500f * time) * time) * 0.2f * MathF.Exp(-time * 6f) + n.High(i, 0.3f) * 0.05f * MathF.Exp(-time * 10f));
        if (d.Pump > 0f)
            // A pump: a slide back, a clack, a slide forward, a clack.
            return Render(0.42f, (time, i) => Click(time, 0f, 900f, n) * 0.6f + Slide(time, 0.02f, 0.14f, n, i) + Click(time, 0.16f, 1300f, n) + Slide(time, 0.2f, 0.12f, n, i) * 0.8f + Click(time, 0.33f, 1100f, n));
        // A bolt or a slide: two short metal clicks.
        return Render(0.2f, (time, i) => Click(time, 0.0f, 1800f - 600f * t.Calibre, n) + Click(time, 0.07f, 2400f - 800f * t.Calibre, n) * 0.7f);
    }

    static float[] Reload(Traits t, Noise n)
    {
        if (t.Organic)
            // A wet gulp as the meat goes in, a slurp, a settling throb.
            return Render(0.9f, (time, i) => MathF.Exp(-MathF.Abs(time - 0.15f) * 14f) * n.Band(i, 260f, 0.2f) * 0.9f
                + MathF.Exp(-MathF.Abs(time - 0.5f) * 8f) * n.Band(i, 180f + 120f * time, 0.12f) * 0.7f
                + MathF.Sin(MathF.Tau * 70f * time) * 0.25f * MathF.Exp(-MathF.Abs(time - 0.75f) * 12f));
        if (t.Energy || t.Fire)
            // A cell out with a clunk, in with a clack, then the charge-up whine.
            return Render(0.95f, (time, i) => Click(time, 0.05f, 700f, n) + Click(time, 0.4f, 1000f, n)
                + (time > 0.45f ? MathF.Sin(MathF.Tau * (300f + 900f * (time - 0.45f)) * (time - 0.45f)) * 0.22f * MathF.Exp(-(time - 0.45f) * 3f) : 0f));
        // A magazine out, a slide of metal, a magazine in, a bolt home.
        return Render(0.85f, (time, i) => Click(time, 0.04f, 900f, n) + Slide(time, 0.1f, 0.2f, n, i) * 0.7f + Click(time, 0.42f, 1100f, n) + Click(time, 0.66f, 1700f, n) * 0.9f);
    }

    static float[] Impact(Traits t, Noise n)
    {
        if (t.Explosive)
        {
            // A blast: a deep falling boom and a long rumble of debris.
            float phase = 0f;
            return Render(1.6f, (time, i) =>
            {
                phase += (55f * MathF.Exp(-time * 2f) + 25f) / Rate;
                return MathF.Sin(MathF.Tau * phase) * MathF.Exp(-time * 3f) * 0.9f + n.Low(i, 0.12f) * MathF.Exp(-time * 2.2f) * 1.1f + MathF.Exp(-time * 120f) * n.Next() * 0.6f;
            });
        }
        if (t.Organic) return Render(0.2f, (time, i) => MathF.Exp(-time * 25f) * n.Band(i, 380f, 0.25f));
        // A shaft going in: a woody thunk, low and short.
        if (t.String) return Render(0.22f, (time, i) => MathF.Sin(MathF.Tau * (190f - 200f * time) * time) * MathF.Exp(-time * 30f) + n.Band(i, 420f, 0.2f) * MathF.Exp(-time * 45f) * 0.6f + MathF.Exp(-time * 300f) * n.Next() * 0.4f);
        if (t.Energy) return Render(0.18f, (time, i) => MathF.Exp(-time * 30f) * (n.High(i, 0.7f) * 0.6f + MathF.Sin(MathF.Tau * 900f * time) * 0.3f));
        return Render(0.16f, (time, i) => MathF.Exp(-time * 40f) * (n.Next() * 2f - 1f) * 0.6f + MathF.Exp(-time * 30f) * MathF.Sin(MathF.Tau * (2600f - 1200f * t.Calibre) * time) * 0.25f);
    }

    /// <summary>One charge stage: a click and a tone a step higher each time (the player pitches it).</summary>
    static float[] Stage(Traits t, Noise n) => Render(0.16f, (time, i) => Click(time, 0f, 2000f, n) * 0.7f + MathF.Sin(MathF.Tau * 660f * time) * 0.3f * MathF.Exp(-time * 18f));

    /// <summary>A shot building before it leaves (a row's lead: the plasma's): a hum rising an octave and swelling over the build, a crackle under it.</summary>
    static float[] Build(float seconds, Noise n)
    {
        float phase = 0f;
        return Render(seconds, (time, i) =>
        {
            float k = time / seconds;
            phase += 140f * (1f + k) / Rate;
            float tone = MathF.Sin(MathF.Tau * phase) * 0.5f + MathF.Sin(MathF.Tau * phase * 2f) * 0.2f;
            return (tone + n.High(i, 0.15f) * 0.3f) * (0.2f + 0.8f * k) * MathF.Min(1f, (seconds - time) * 40f);
        });
    }

    /// <summary>The sound held while firing continues: a flame's roaring tear, a hive's buzz, a beam's hum. One second, made to loop.</summary>
    static float[] Hold(Traits t, Noise n)
    {
        if (t.Fire) return Roar(n, 1f, 0.8f, loop: true);
        if (t.Organic)
        {
            float phase = 0f;
            return Render(1f, (time, i) =>
            {
                phase += (190f + 15f * MathF.Sin(MathF.Tau * 3f * time)) / Rate;
                return ((Frac(phase) > 0.5f ? 1f : -1f) * 0.18f + n.Band(i, 380f, 0.3f) * 0.2f) * (0.7f + 0.3f * MathF.Sin(MathF.Tau * 9f * time));
            });
        }
        return Render(1f, (time, i) => MathF.Sin(MathF.Tau * 110f * time) * 0.3f + n.High(i, 0.2f) * 0.08f);
    }

    static float[] Roar(Noise n, float seconds, float level, bool loop = false) => Render(seconds, (time, i) =>
    {
        float env = loop ? 1f : MathF.Min(1f, time * 30f) * MathF.Exp(-time * 3f);
        float flutter = 0.75f + 0.25f * MathF.Sin(MathF.Tau * 13f * time) * MathF.Sin(MathF.Tau * 3.1f * time);
        return env * level * (n.Low(i, 0.18f) * 1.3f + n.Band(i, 900f, 0.08f) * 0.5f) * flutter;
    });

    // ---- The fight's own sounds -------------------------------------------------------------

    public static float[] Make(CombatSound kind)
    {
        var n = new Noise(0x9e3779b9u ^ (uint)(kind + 1) * 2246822519u);
        float phase = 0f;
        return kind switch
        {
            // A round into flesh: a wet slap over a low punch.
            CombatSound.Flesh => Render(0.2f, (time, i) => MathF.Sin(MathF.Tau * (110f - 160f * time) * time) * MathF.Exp(-time * 26f)
                + n.Band(i, 650f, 0.25f) * MathF.Exp(-time * 38f) * 0.8f + MathF.Exp(-time * 350f) * (n.Next() * 2f - 1f) * 0.5f),
            // A blow that lands: a deep, heavy thud.
            CombatSound.Blow => Render(0.3f, (time, i) =>
            {
                phase += (75f * MathF.Exp(-time * 6f) + 38f) / Rate;
                return MathF.Sin(MathF.Tau * phase) * MathF.Exp(-time * 16f) + n.Low(i, 0.1f) * MathF.Exp(-time * 22f) * 0.7f + MathF.Exp(-time * 200f) * (n.Next() * 2f - 1f) * 0.3f;
            }),
            // A swing: air torn by something moving fast, rising then falling.
            CombatSound.Whoosh => Render(0.32f, (time, i) => MathF.Pow(MathF.Sin(MathF.PI * time / 0.32f), 2f) * n.Band(i, 350f + 1100f * MathF.Sin(MathF.PI * time / 0.32f), 0.12f)),
            // A round past your head: the snap, then its whine falling away.
            CombatSound.Crack => Render(0.3f, (time, i) => MathF.Exp(-time * 260f) * n.High(i, 0.95f) * 1.4f
                + n.Band(i, 3200f - 2400f * time / 0.3f, 0.05f) * MathF.Exp(-time * 12f) * 0.5f),
            // A slower thing going by: a whiz that drops in pitch as it passes.
            CombatSound.Whiz => Render(0.4f, (time, i) => MathF.Pow(MathF.Sin(MathF.PI * time / 0.4f), 3f) * n.Band(i, 1900f - 1300f * time / 0.4f, 0.06f)),
            // Your hit landed: a solid thud and a short tick on top.
            CombatSound.Confirm => Render(0.18f, (time, i) => MathF.Sin(MathF.Tau * (130f - 120f * time) * time) * MathF.Exp(-time * 24f)
                + Click(time, 0f, 2400f, n) * 0.5f),
            // Lightning's crackle: a dense spatter of sharp electric snaps over a buzzing hiss.
            CombatSound.Crackle => Render(0.28f, (time, i) =>
            {
                float env = MathF.Exp(-time * 9f);
                float snap = n.Next() < 0.035f * env ? 1f : 0f;
                phase = MathF.Max(phase * 0.86f, snap);
                return (n.High(i, 0.97f) * (0.35f + phase * 2.2f) + MathF.Sin(MathF.Tau * 118f * time) * MathF.Sign(MathF.Sin(MathF.Tau * 59f * time)) * 0.12f) * env;
            }),
            // A thunderclap close by: the crack, then a low roll that rumbles away.
            CombatSound.Thunder => Render(1.1f, (time, i) => MathF.Exp(-time * 70f) * n.High(i, 0.9f) * 1.6f
                + n.Low(i, 0.035f) * (MathF.Exp(-time * 3.2f) * (0.8f + 0.35f * MathF.Sin(MathF.Tau * 5.5f * time + 1f))) * MathF.Min(1f, time * 60f) * 1.3f
                + MathF.Sin(MathF.Tau * (62f - 20f * time) * time) * MathF.Exp(-time * 5f) * 0.5f),
            // The repair cone: a soft shimmer, two gentle tones rising over a breath of air.
            CombatSound.Mend => Render(0.4f, (time, i) => MathF.Sin(MathF.PI * time / 0.4f)
                * ((MathF.Sin(MathF.Tau * (520f + 140f * time) * time) + 0.6f * MathF.Sin(MathF.Tau * (780f + 210f * time) * time)) * 0.35f + n.Band(i, 2400f, 0.2f) * 0.08f)),
            // A shield bubble bursting: weird glass shattering (owner, 21 Dec: "perhaps accompanied with a sound effect like weird glass
            // shattering"), made here: a hard crack, a fall of glass shards ringing at their own high pitches, and under them a glassy
            // tone sliding down through a slow warble.
            CombatSound.Shatter => Shatter(n),
            // Your kill: a heavier thud and a two-tone ring.
            _ => Render(0.5f, (time, i) => MathF.Sin(MathF.Tau * (95f - 70f * time) * time) * MathF.Exp(-time * 14f)
                + (MathF.Sin(MathF.Tau * 880f * time) + 0.7f * MathF.Sin(MathF.Tau * 1320f * time)) * 0.25f * MathF.Exp(-time * 7f) * MathF.Min(1f, time * 300f)),
        };
    }

    static float[] Shatter(Noise n)
    {
        const int Shards = 28;
        var at = new float[Shards];
        var pitch = new float[Shards];
        var fade = new float[Shards];
        var loud = new float[Shards];
        for (int k = 0; k < Shards; k++)
        {
            float u = n.Next();
            at[k] = 0.004f + 0.65f * u * u; // most fall at once, the last ones tinkle on
            pitch[k] = 2300f + 5200f * n.Next();
            fade[k] = 22f + 45f * n.Next();
            loud[k] = 0.25f + 0.45f * n.Next() * (1f - u * 0.6f);
        }
        float tone = 0f;
        return Render(1.3f, (time, i) =>
        {
            float s = MathF.Exp(-time * 90f) * n.High(i, 0.93f) * 1.5f; // the break
            for (int k = 0; k < Shards; k++)
            {
                float t = time - at[k];
                if (t < 0f || t > 0.25f) continue;
                float ring = MathF.Sin(MathF.Tau * pitch[k] * t) + 0.5f * MathF.Sin(MathF.Tau * pitch[k] * 2.76f * t); // glass rings out of tune with itself
                s += ring * MathF.Exp(-t * fade[k]) * MathF.Min(1f, t * 4000f) * loud[k];
            }
            tone += (1900f * MathF.Exp(-time * 1.6f) + 380f) / Rate;
            s += MathF.Sin(MathF.Tau * tone) * (0.55f + 0.45f * MathF.Sin(MathF.Tau * 23f * time)) * MathF.Exp(-time * 2.6f) * MathF.Min(1f, time * 30f) * 0.45f; // the weird part
            return s + n.Band(i, 5200f, 0.3f) * MathF.Exp(-time * 6f) * 0.2f;
        });
    }

    // ---- Building blocks ---------------------------------------------------------------------

    /// <summary>Drives a normalised sound into a soft clip, so it sits louder for the same peak: a gunshot.</summary>
    static float[] Loud(float[] s)
    {
        const float drive = 2.6f;
        float norm = 0.9f / MathF.Tanh(drive * 0.9f);
        for (int i = 0; i < s.Length; i++) s[i] = MathF.Tanh(s[i] * drive) * norm;
        return s;
    }

    static float Click(float time, float at, float freq, Noise n)
    {
        float t = time - at;
        if (t < 0f) return 0f;
        return MathF.Exp(-t * 180f) * (MathF.Sin(MathF.Tau * freq * t) * 0.6f + (n.Next() * 2f - 1f) * 0.5f);
    }

    static float Slide(float time, float at, float length, Noise n, int i)
    {
        float t = time - at;
        if (t < 0f || t > length) return 0f;
        return MathF.Sin(MathF.PI * t / length) * n.High(i, 0.4f) * 0.18f;
    }

    static float[] Render(float seconds, Func<float, int, float> f)
    {
        int count = Math.Max(1, (int)(seconds * Rate));
        var s = new float[count];
        float peak = 1e-4f;
        for (int i = 0; i < count; i++)
        {
            s[i] = f(i / (float)Rate, i);
            peak = MathF.Max(peak, MathF.Abs(s[i]));
        }
        // Normalised to a common peak, with a few milliseconds' fade at the end so nothing clicks.
        float gain = 0.9f / peak;
        int fade = Math.Min(count, Rate / 200);
        for (int i = 0; i < count; i++)
        {
            float g = i >= count - fade ? (count - i) / (float)fade : 1f;
            s[i] = Math.Clamp(s[i] * gain * g, -1f, 1f);
        }
        return s;
    }

    static float Frac(float x) => x - MathF.Floor(x);

    /// <summary>A small running noise source with one-pole filters (low, high and a resonant band), so each sound is its own.</summary>
    sealed class Noise
    {
        ulong _s;
        float _low, _high, _prev, _b1, _b2;
        int _lowAt = -1, _highAt = -1, _bandAt = -1;

        public Noise(uint seed) => _s = seed;

        public float Next() => Rng.Float(ref _s);

        float White() => Next() * 2f - 1f;

        public float Low(int i, float k)
        {
            if (i != _lowAt) { _low += (White() - _low) * k; _lowAt = i; }
            return _low * 1.6f;
        }

        public float High(int i, float k)
        {
            if (i != _highAt)
            {
                float x = White();
                _high = k * (_high + x - _prev);
                _prev = x;
                _highAt = i;
            }
            return _high;
        }

        /// <summary>White noise through a two-pole resonance at a frequency (Hz), q as a damping share.</summary>
        public float Band(int i, float freq, float damping)
        {
            if (i != _bandAt)
            {
                float w = MathF.Tau * Math.Clamp(freq, 20f, Rate * 0.45f) / Rate;
                float r = 1f - damping * w;
                float y = White() * damping + 2f * r * MathF.Cos(w) * _b1 - r * r * _b2;
                _b2 = _b1;
                _b1 = y;
                _bandAt = i;
            }
            return _b1 * 3f;
        }
    }
}

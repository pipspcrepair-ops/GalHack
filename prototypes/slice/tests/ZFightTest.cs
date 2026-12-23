using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Deco;
using GalHack.Items;
using GalHack.Geometry;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using GalHack.Testing;
using Godot;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Wildlife;
using static GalHack.Testing.Checks;
using NV3 = System.Numerics.Vector3;
using NV4 = System.Numerics.Vector4;
using Structure = GalHack.Structures.Structure;
using BlockType = GalHack.Structures.BlockType;
using Building = GalHack.Structures.Building;
using Int3 = GalHack.Structures.Int3;
using Block = PoiGenerator.Gen.Block;

namespace Slice.Tests;

/// <summary>
/// No faces z-fight, anywhere the game draws (T1.7). On a fresh world: every generated piece meshed as the game meshes
/// it (every block in every shape, every device, every deco model, fresh places of every family, the world's people and
/// animals, every ship form), then the drawn scene (<see cref="Staging"/>'s zfight stops: the start's place, a city lot,
/// the capital hulk, other families, a ruin, a base and a ship with every block and device, cargo containers, the
/// hover bike). Any two faces of different looks lying in one plane over each other, closer than the depth buffer
/// tells apart at the distance they are drawn to (<see cref="Coplanar.Apart"/>), fail.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/ZFightTest.tscn
/// </summary>
public partial class ZFightTest : Node
{
    IEnumerator<int> _run;
    Game.Game _game;
    /// <summary>The run's own rolls (the hulk's pose, the pieces' turns and seeds), from the world's seed: a seed counts the same every run.</summary>
    Random _rng;
    Coplanar.Depth Depth => CoplanarScene.Live(_game.Camera);

    public override void _Ready()
    {
        Backstop.Limit(14);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e) { Check(false, $"scenario threw: {e}"); more = false; }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        string[] args = OS.GetCmdlineUserArgs();
        WorldChoice world = WorldChoice.Tested;
        _rng = Rolls.From(world.Seed);
        // The rule itself, on the cases it once got wrong.
        Section = "rule";
        foreach (var (name, ok) in CoplanarCases.Run(_rng)) Check(ok, name);
        var (sliver, goes) = CoplanarCases.Slivers(Rolls.From(world.Seed ^ 0x511E6)); // on rolls of its own, as below
        Check(goes, sliver);
        if (args.Contains("--rule")) { Section = ""; yield break; }
        FarOut();
        // Rooms' dressing against itself and its room, set up directly from the library, on rolls of their own (the run's go on as before: they pose the hulk).
        Section = "dressing";
        Random own = Rolls.From(world.Seed ^ 0x5D2E55);
        foreach (var (name, ok) in DressingCases.Run(own)) Check(ok, name);
        Drawn(own);
        // A place's own meshes against each other, set up directly, on rolls of their own.
        Section = "places";
        PlaceCases(Rolls.From(world.Seed ^ 0x9A7E5));
        // A city and a capital hulk among the stops, as the zfight view asks (the hulk's pose is the seed's: it seats every place round it): the world asked
        // crowded before its roll, one roll; a world that plans no city says so at the city's stop, and every other stop is still drawn.
        int hulk = _rng.Next(4);
        world = world.Crowded() with { Places = new[] { HulkTest.Want(hulk) } };
        GD.Print($"-- the stops drawn again: Screenshot --view=zfight (or zshots) --seed={world.Seed} --hulk={hulk} --");
        _game = new Game.Game { Interactive = false, World = world, SkipIntro = true };
        AddChild(_game);
        GD.Print($"-- z-fighting, {_game.World} --");
        var drive = new Driver(_game);
        foreach (int x in drive.UntilPlaying()) yield return x;

        // The ground against what is set on it and into it, set up directly on the world's land, on rolls of their own.
        Section = "ground";
        GroundCases(Rolls.From(world.Seed ^ 0x6A0D));
        // The ground's own meshes over each other (far chunks' plants, the ground cover), as the streamer draws them round the start.
        Section = "terrain";
        foreach (int x in TerrainCases(Rolls.From(world.Seed ^ 0x7E44A))) yield return x;
        if (args.Contains("--ground")) { Section = ""; yield break; }

        Section = "pieces";
        Blocks();
        DeviceBase();
        ShipForms();
        Decos();
        Places();
        Bodies();
        Herbarium();

        if (args.Contains("--pieces")) { Section = ""; yield break; }
        Section = "scenes";
        var opts = new Dictionary<string, string> { ["check"] = "1" };
        foreach (string a in args)
            if (a.StartsWith("--") && a.IndexOf('=') is int eq and > 2) opts[a[2..eq]] = a[(eq + 1)..];
        foreach (int x in new Staging(_game, opts).ShotsFrom(GetViewport()).Run("zfight")) yield return x;
        Check(Thrown.NoNumbers == 0, $"nothing drawn hands the engine a direction that is no number ({Thrown.NoNumbers} warnings)");
        Section = "";
    }

    /// <summary>
    /// The drawn scene's check keeps a piece's millimetres 6 km out: a broken bed (its dents lean faces 3 degrees across each
    /// other, cut apart in its own frame), set down as a terrace row's was, turned a quarter, is gathered as drawn and none of
    /// its faces fight (each corner rounded to the world's floats first, its thin faces leant degrees and fought over 30 cm2).
    /// </summary>
    void FarOut()
    {
        var look = new DecoLook("home-bed", DecoState.Broken, DecoFall.None, false, DecoCover.Vines, "residential", false, DecoAge.OldWorld, true);
        int pairs = DrawnPairs(look, new Transform3D(new Basis(Vector3.Up, Mathf.Pi / 2f), new Vector3(6374.9f, 16.6f, 3578f)), new Vector3(6370.5f, 17.0089f, 3586.5f));
        Check(pairs == 0, $"a broken bed 6 km out keeps its millimetres in the drawn scene's check: none of its own faces fight ({pairs} pairs)");
    }

    /// <summary>
    /// Looks drawn as the engine draws them, their colours kept in eight bits a channel: none of a piece's own faces fight. The
    /// looks found fighting in drawn places (a broken workbench's top folded over itself, an overgrown valve assembly's vines,
    /// an overgrown sofa), each turned and set out in a place twenty times. (Every look's colours are the drawn ones in the
    /// pieces section's check of every deco model.)
    /// </summary>
    void Drawn(Random rng)
    {
        var looks = new List<DecoLook>
        {
            new("workbench", DecoState.Broken, DecoFall.None, false, DecoCover.Vines, "industrial", false, DecoAge.OldWorld, false),
            new("valve-assembly", DecoState.Overgrown, DecoFall.None, false, DecoCover.Vines, "industrial", false, DecoAge.OldWorld, false),
            new("sofa", DecoState.Overgrown, DecoFall.None, false, DecoCover.Vines, "residential", false, DecoAge.OldWorld, false),
        };
        int bad = 0;
        string seen = "";
        foreach (DecoLook look in looks.SelectMany(l => Enumerable.Repeat(l, 20)))
        {
            var origin = new Vector3(rng.Next(-300, 300), rng.Next(0, 60), rng.Next(-300, 300));
            var at = new Transform3D(new Basis(Vector3.Up, (float)(rng.NextDouble() * Math.Tau)), origin + new Vector3((float)rng.NextDouble() * 20f, (float)rng.NextDouble(), (float)rng.NextDouble() * 20f));
            int pairs = DrawnPairs(look, at, origin);
            if (pairs == 0) continue;
            bad++;
            if (seen.Length < 200) seen += $" {look.Piece} {look.State} {look.Age} ({pairs})";
        }
        Check(bad == 0, $"looks drawn, their colours as the engine keeps them: none of a piece's own faces fight ({bad} of {looks.Count * 20} set down:{seen})");
    }

    /// <summary>A look drawn where <paramref name="at"/> sets it and gathered as the drawn scene's check gathers it (round <paramref name="origin"/>): its own fighting pairs.</summary>
    int DrawnPairs(DecoLook look, Transform3D at, Vector3 origin)
    {
        var mesh = new MeshInstance3D { Mesh = GalHack.Deco.Engine.DecoGodot.ToMesh(Decor.Shared.Forge.Mesh(look)) };
        var holder = new Node3D();
        AddChild(holder);
        holder.AddChild(mesh);
        mesh.GlobalTransform = at;
        var scene = new CoplanarScene();
        scene.Gather(holder, origin, origin);
        int pairs = scene.Fighting(new Coplanar.Depth(true, 0.05f)).Count;
        holder.QueueFree();
        return pairs;
    }

    /// <summary>One piece's fighting pairs, and the worst kinds of them, under a label.</summary>
    sealed class Tally(string what, Coplanar.Depth depth)
    {
        public int Pieces, Bad, Pairs;
        readonly int[] _gaps = new int[4];
        readonly Dictionary<string, int> _by = new();
        /// <summary>The first piece that fights, its two faces' parts, where and how near (so a failure can be traced from its line alone).</summary>
        string _first;

        public void Add(string piece, List<Coplanar.Face> faces, float reach, Func<int, string> source = null)
        {
            Pieces++;
            List<Coplanar.Pair> pairs = Coplanar.Fighting(faces, _ => reach, depth);
            if (pairs.Count == 0) return;
            Bad++;
            Pairs += pairs.Count;
            foreach (Coplanar.Pair p in pairs) _gaps[p.Gap < 0.002f ? 0 : p.Gap < 0.005f ? 1 : p.Gap < 0.02f ? 2 : 3]++;
            if (_first == null)
            {
                Coplanar.Pair w = pairs.OrderByDescending(p => p.Area).First();
                Coplanar.Face f = faces[w.P], g = faces[w.Q];
                NV3 mid = (f.A + f.B + f.C) / 3f;
                string Of(Coplanar.Face x) => source?.Invoke(x.Source) ?? $"part {x.Source}";
                _first = $"{piece}: {Of(f)} and {Of(g)} at ({mid.X:F3}, {mid.Y:F3}, {mid.Z:F3}), {w.Gap * 1000f:F1} mm apart over {w.Area * 1e4f:F1} cm2";
            }
            if (source == null) _by[piece] = _by.GetValueOrDefault(piece) + pairs.Count;
            else foreach (var (k, n) in Coplanar.BySource(faces, pairs, source)) _by[$"{piece}: {k}"] = _by.GetValueOrDefault($"{piece}: {k}") + n;
        }

        public void Report()
        {
            foreach (var kv in _by.OrderByDescending(k => k.Value).Take(10)) GD.Print($"    {kv.Value,6}  {kv.Key}");
            GD.Print($"    by gap: {_gaps[0]} under 2 mm, {_gaps[1]} to 5 mm, {_gaps[2]} to 2 cm, {_gaps[3]} to 5 cm");
            Check(Pairs == 0, $"no two faces of {what} fight: {Pairs} pairs in {Bad} of {Pieces}{(_first == null ? "" : $"; the first, {_first}")}");
        }
    }

    /// <summary>The opaque faces of a block chunk as drawn: its colour and its pattern (accent and flags) are its look.</summary>
    static void Faces(MeshBuffers m, List<Coplanar.Face> into, int source = 0)
    {
        for (int t = 0; t + 2 < m.Indices.Count; t += 3)
        {
            int a = m.Indices[t], b = m.Indices[t + 1], c = m.Indices[t + 2];
            Color k = m.Colors[a];
            Vector2 uv2 = m.UV2s[a];
            Vector3 n = m.Normals[a] + m.Normals[b] + m.Normals[c];
            into.Add(new Coplanar.Face(N(m.Vertices[a]), N(m.Vertices[b]), N(m.Vertices[c]), N(n),
                Coplanar.Look(HashCode.Combine(uv2.X, uv2.Y), new NV4(k.R, k.G, k.B, k.A)), source));
        }
    }

    static NV3 N(Vector3 v) => new(v.X, v.Y, v.Z);

    /// <summary>Every block type, armour in every shape, each on its own, nothing culled.</summary>
    void Blocks()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var tally = new Tally("every block in every shape and every device", Depth);
        var s = new Structure(cat);
        foreach (BlockType t in cat.Types.Skip(1))
            foreach (ShapeDef shape in t.IsArmor ? cat.Shapes : new[] { (ShapeDef)null })
            {
                var faces = new List<Coplanar.Face>();
                Faces(ChunkMesher.BuildSingle(s, Building.Make(s, t, shape)).Opaque, faces);
                tally.Add(shape == null ? t.Id : $"{t.Id} {shape.Id}", faces, Coplanar.Reach.Structure);
            }
        tally.Report();
    }

    /// <summary>A base full of the devices whose sides are drawn, every style and tier turned four ways, side against side and then a walk apart.</summary>
    void DeviceBase()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var tally = new Tally("a base full of generators, capacitors and life support", Depth);
        foreach (int gap in new[] { 0, 1 })
        {
            Structure s = Staging.SidesBase(cat, gap).S;
            var faces = new List<Coplanar.Face>();
            foreach (Int3 chunk in s.Chunks.Keys.ToList()) Faces(ChunkMesher.Build(s, chunk, colliders: false).Opaque, faces);
            Drew(s, faces);
            tally.Add($"{gap} apart", faces, Coplanar.Reach.Structure, i => i == 0 ? "air" : cat.Types[i].Id);
        }
        tally.Report();
    }

    /// <summary>Who drew each face: the block a hair behind its middle (a cell is centred on its whole coordinates).</summary>
    static void Drew(Structure s, List<Coplanar.Face> faces)
    {
        for (int i = 0; i < faces.Count; i++)
        {
            Coplanar.Face f = faces[i];
            NV3 inside = (f.A + f.B + f.C) / 3f - Coplanar.Front(f) * 0.01f;
            var cell = new Int3((int)MathF.Round(inside.X), (int)MathF.Round(inside.Y), (int)MathF.Round(inside.Z));
            faces[i] = f with { Source = s.TryGet(cell, out var bl) && !bl.IsEmpty ? s.TypeOf(bl).Index : 0 };
        }
    }

    /// <summary>Every ship form a craft is rolled in, on fresh seeds, meshed chunk by chunk as a vessel draws it.</summary>
    void ShipForms()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var tally = new Tally("every ship form", Depth);
        var clock = new System.Diagnostics.Stopwatch();
        int chunks = 0;
        foreach (var (role, forms) in SmallCraft.FormsOf)
            foreach (CraftForm form in forms)
            {
                Structure s = SmallCraft.Roll(cat, role, CraftStyle.Freeholder, _rng.Next(), 9.81f, out _, form: form);
                if (s == null) continue;
                var faces = new List<Coplanar.Face>();
                foreach (Int3 chunk in s.Chunks.Keys.ToList())
                {
                    clock.Start();
                    ChunkMeshData built = ChunkMesher.Build(s, chunk, colliders: false);
                    clock.Stop();
                    chunks++;
                    Faces(built.Opaque, faces);
                }
                Drew(s, faces);
                tally.Add($"{role} {form}", faces, Coplanar.Reach.Structure, i => i == 0 ? "air" : cat.Types[i].Id);
            }
        GD.Print($"    meshing {chunks} chunks took {clock.Elapsed.TotalMilliseconds / Math.Max(1, chunks):F2} ms each");
        // A rebuild in play, warm (every device's look known, the code compiled), on the same blocks every run: a base
        // of every block and device, each chunk rebuilt five times, its middle time kept.
        Structure every = Staging.EveryBlock(cat);
        double warmMs = 0;
        int again = 0;
        foreach (Int3 chunk in every.Chunks.Keys.ToList())
        {
            ChunkMesher.Blocks(every, chunk, colliders: false);
            var times = new List<double>();
            for (int k = 0; k < 5; k++)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                ChunkMesher.Blocks(every, chunk, colliders: false);
                times.Add(System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
            }
            warmMs += times.Order().ElementAt(2);
            again++;
        }
        GD.Print($"    rebuilt warm, a base of every block: {warmMs / Math.Max(1, again):F2} ms a chunk on the main thread ({again} chunks)");
        tally.Report();
    }

    /// <summary>Every deco model: every piece in every state, fall and cover.</summary>
    void Decos()
    {
        if (Decor.Shared is not { } decor) { Check(false, "the decorations library loads"); return; }
        var tally = new Tally("every deco model", Depth);
        foreach (DecoPiece p in decor.Catalogue.Pieces)
            foreach (DecoState st in p.States)
                foreach (DecoFall f in st == DecoState.Knocked ? p.Falls : new[] { DecoFall.None })
                    foreach (DecoCover c in st == DecoState.Overgrown ? new[] { DecoCover.Vines, DecoCover.Bloom } : st == DecoState.Buried ? new[] { DecoCover.Snow } : new[] { DecoCover.Vines })
                    {
                        DecoMeshData m = decor.Forge.Mesh(new DecoLook(p.Id, st, f, true, c, p.Palette));
                        var faces = new List<Coplanar.Face>();
                        // Set down as a room sets it: turned any way, anywhere.
                        var at = System.Numerics.Matrix4x4.CreateRotationY((float)(_rng.NextDouble() * Math.Tau))
                            * System.Numerics.Matrix4x4.CreateTranslation((float)(_rng.NextDouble() * 200 - 100), (float)(_rng.NextDouble() * 40), (float)(_rng.NextDouble() * 200 - 100));
                        NV3 P(NV3 v) => NV3.Transform(v, at);
                        for (int si = 0; si < m.Surfaces.Length; si++)
                        {
                            if ((DecoSurface)si == DecoSurface.Glass) continue;
                            DecoSurfaceData d = m.Surfaces[si];
                            for (int t = 0; t + 2 < d.Positions.Count; t += 3)
                            {
                                NV3 front = NV3.TransformNormal(d.Normals[t] + d.Normals[t + 1] + d.Normals[t + 2], at);
                                faces.Add(new(P(d.Positions[t]), P(d.Positions[t + 1]), P(d.Positions[t + 2]), front, Coplanar.Look(si, d.Colors[t]), si));
                                // A leaf's card is drawn from both sides.
                                if ((DecoSurface)si == DecoSurface.Leaf) faces.Add(new(P(d.Positions[t]), P(d.Positions[t + 1]), P(d.Positions[t + 2]), -front, Coplanar.Look(si, d.Colors[t]), si));
                            }
                        }
                        tally.Add($"{p.Id} {st}", faces, Coplanar.Reach.Deco);
                    }
        tally.Report();
    }

    /// <summary>Fresh places of every family (city lots and the hulk among them), in whatever state they roll, meshed as the game meshes them.</summary>
    void Places()
    {
        PoiLibrary lib = WorldChoice.Library;
        var tally = new Tally("every family's places", Depth);
        foreach (FamilyDef f in lib.Families)
        {
            var states = Enum.GetValues<PoiState>().Where(s => f.StateWeights[(int)s] > 0f).ToList();
            if (states.Count == 0) continue;
            PoiInstance p;
            try { p = PoiFactory.Generate(lib, f, _rng.Next(f.Variants.Count), f.Rarity, states[_rng.Next(states.Count)], (ulong)_rng.NextInt64()); }
            catch (Exception) { continue; } // a family that refuses this roll is another check's business
            var faces = new List<Coplanar.Face>();
            var names = new List<string>();
            var ids = new Dictionary<string, int>();
            foreach (ChunkMesh chunk in Mesher.Build(p.Blocks, p.Layout.Occupied, new MeshOptions { Rock = false, Collision = false }))
                for (int si = 0; si < chunk.Surfaces.Length; si++)
                {
                    if ((PoiGenerator.Gen.Surface)si == PoiGenerator.Gen.Surface.Glass) continue;
                    MeshBuffer m = chunk.Surfaces[si];
                    for (int t = 0; t + 2 < m.Indices.Count; t += 3)
                    {
                        int i0 = m.Indices[t], i1 = m.Indices[t + 1], i2 = m.Indices[t + 2];
                        NV3 P(int i) => new(m.Positions[i * 3], m.Positions[i * 3 + 1], m.Positions[i * 3 + 2]);
                        NV3 Nm(int i) => new(m.Normals[i * 3], m.Normals[i * 3 + 1], m.Normals[i * 3 + 2]);
                        NV3 a = P(i0), b = P(i1), c = P(i2), n = Nm(i0) + Nm(i1) + Nm(i2);
                        // Who drew it: the block a hair behind the face's middle.
                        NV3 inside = (a + b + c) / 3f - NV3.Normalize(n == NV3.Zero ? NV3.UnitY : n) * 0.01f;
                        Block bl = p.Blocks.Get(new PoiGenerator.Gen.Int3((int)MathF.Floor(inside.X), (int)MathF.Floor(inside.Y), (int)MathF.Floor(inside.Z)));
                        string who = bl.IsAir ? "air" : $"{bl.Type}";
                        if (!ids.TryGetValue(who, out int id)) { ids[who] = id = names.Count; names.Add(who); }
                        var col = new NV4(m.Colors[i0 * 4], m.Colors[i0 * 4 + 1], m.Colors[i0 * 4 + 2], m.Colors[i0 * 4 + 3]);
                        faces.Add(new Coplanar.Face(a, b, c, n, Coplanar.Look(si * 1000 + (int)m.Codes[i0 * 2], col), id));
                    }
                }
            tally.Add(f.Id, faces, Coplanar.Reach.Place, i => names[i]);
        }
        tally.Report();
    }

    /// <summary>The world's people of every role and its animals, each piece of a body on its own bone, as drawn.</summary>
    void Bodies()
    {
        WorldLife life = _game.Zone.Wildlife.Life;
        if (life == null) { Check(false, "the world has life to draw"); return; }
        var tally = new Tally("the world's people and animals", Depth);
        var bodies = new List<(string Name, IReadOnlyList<Piece> Pieces)>();
        var people = new List<(string Name, Species Body)>();
        for (int i = 0; i < 20; i++)
        {
            var role = (PersonRole)(i % 10);
            Species p = life.People.Person((ulong)_rng.NextInt64(), role);
            bodies.Add(($"{p.Figure.Folk?.Covering ?? "human"} {role}", HumanBody.Build(p).Pieces));
            people.Add((bodies[^1].Name, p));
        }
        foreach (Species s in life.Fauna.Species) bodies.Add(($"{s.CommonName} ({s.Rig})", Rig.Create(s, null).Layout.Pieces));
        foreach (var (name, pieces) in bodies)
        {
            MeshBuilder.Prepared m = MeshBuilder.Skinning(pieces);
            var faces = new List<Coplanar.Face>();
            for (int t = 0; t + 2 < m.I.Length; t += 3)
            {
                int a = m.I[t], b = m.I[t + 1], c = m.I[t + 2];
                Color k = m.C[a];
                // Wound for the engine (clockwise from outside): the winding says which side is drawn. A wing beat's blur blends: it can't fight.
                if (pieces[m.Bones[a * 4]].Blur) continue;
                faces.Add(new Coplanar.Face(N(m.V[a]), N(m.V[c]), N(m.V[b]), NV3.Zero, Coplanar.Look((int)(m.Uv[a].Y * 16f), new NV4(k.R, k.G, k.B, k.A)), m.Bones[a * 4]));
            }
            // Pieces sit on their own bones, laid over each other in the arrays: only faces of one piece can fight.
            var one = new List<Coplanar.Face>();
            foreach (var g in faces.GroupBy(f => f.Source))
            {
                one.Clear();
                one.AddRange(g);
                tally.Add(name, one, Coplanar.Reach.Body);
            }
        }
        tally.Report();

        // A bent joint: the two pieces either side of a knee or an elbow, posed standing, a little bent to crouched, and seated, each on
        // its bone as drawn. The lower one's end ball turns inside the upper one's (HumanBody.JointInset); at one radius they lay over
        // each other, nearly face to face at a slight bend, and the shin showed through the thigh as a pale tab on the kneecap (T7.2:
        // the sleeper in the start bunker's Cryopod 1, its legs tucked 0.3 as off the ground, CharacterModel).
        var bent = new Tally("people's bent knees and elbows, standing to crouched and seated", Depth);
        people.Add(("the sleeper", Slice.Player.CharacterModel.Sleeper));
        foreach (var (name, p) in people)
            foreach (var (how, sit, crouch) in new[] { ("standing", 0f, 0f), ("tucked 0.15", 0f, 0.15f), ("tucked 0.3", 0f, 0.3f), ("crouched 0.6", 0f, 0.6f), ("crouched", 0f, 1f), ("seated", 1f, 0f) })
            {
                var rig = new HumanRig(p);
                rig.Drive(new Gesture { Sit = sit, Crouch = crouch });
                IReadOnlyList<Piece> pieces = rig.Layout.Pieces;
                MeshBuilder.Prepared m = MeshBuilder.Skinning(pieces);
                foreach (string limb in new[] { "leg0", "leg1", "arm0", "arm1" })
                {
                    int up = pieces.ToList().FindIndex(q => q.Name == limb + "u"), low = pieces.ToList().FindIndex(q => q.Name == limb + "l");
                    if (up < 0 || low < 0) continue;
                    var faces = new List<Coplanar.Face>();
                    for (int t = 0; t + 2 < m.I.Length; t += 3)
                    {
                        int a = m.I[t], b = m.I[t + 1], c = m.I[t + 2], bone = m.Bones[a * 4];
                        if (bone != up && bone != low) continue;
                        Transform3D at = rig.Pose[bone];
                        Color k = m.C[a];
                        faces.Add(new Coplanar.Face(N(at * m.V[a]), N(at * m.V[c]), N(at * m.V[b]), NV3.Zero, Coplanar.Look((int)(m.Uv[a].Y * 16f), new NV4(k.R, k.G, k.B, k.A)), bone));
                    }
                    bent.Add($"{name}, {how}, {limb}", faces, Coplanar.Reach.Body, bone => pieces[bone].Name);
                }
            }
        bent.Report();
    }
}

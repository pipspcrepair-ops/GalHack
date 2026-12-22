using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Deco;
using GalHack.Geometry;
using GalHack.Items;
using Slice.Places;
using NV3 = System.Numerics.Vector3;

namespace Slice.Tests;

/// <summary>
/// Rooms' dressing against itself and its room, on cases set up directly from the decorations library (engine-free), each
/// as it was found fighting in a drawn place (T1.7b slice 2): a tray set on a burnt or broken top at the top's declared
/// height, two screens set on a bank of desks into each other, a fallen or broken piece reaching into the next piece or
/// through its room's wall.
/// </summary>
static class DressingCases
{
    static readonly Coplanar.Depth Float = new(true, 0.05f);

    /// <summary>Rooms dressed for the room cases, and what each is (its id sets its set and recipe).</summary>
    static readonly string[] RoomIds = { "office", "control", "security", "canteen", "mess", "galley", "lab", "quarters", "living-room", "workshop", "storage", "ward", "kitchen", "hangar" };

    /// <summary>A look's mesh; one that can't be built says which it was.</summary>
    static DecoMeshData Built(DecoForge forge, DecoLook look)
    {
        try { return forge.Mesh(look); }
        catch (Exception e) { throw new InvalidOperationException($"building {look} threw", e); }
    }

    public static IEnumerable<(string Name, bool Ok)> Run(Random rng)
    {
        DecoForge forge = Decor.Shared.Forge;

        // A tray set on every top there is, burnt or broken (dented a centimetre and more), somewhere over its middle, at the
        // top's declared height as the planner sets it, then rested as a room's dressing is: none of its faces fights the
        // top's (a food tray stood 1.5 mm into a burnt serving counter).
        int tops = 0, fought = 0;
        string seen = "";
        foreach (DecoPiece p in forge.Catalogue.Pieces)
            foreach (DecoState st in new[] { DecoState.Burnt, DecoState.Broken })
            {
                if (p.Surface <= 0 || p.Mount != DecoMount.Floor || !p.Has(st)) continue;
                for (int k = 0; k < 3; k++)
                {
                    var under = new DecoPlacement { Piece = p.Id, State = st, Palette = p.Palette, Age = DecoAge.OldWorld, Exposed = rng.Next(2) == 0, X = 5f, Z = 5f, Yaw = (float)(rng.NextDouble() * 360) };
                    var at = DecoGeo.Yaw(new System.Numerics.Vector2((float)(rng.NextDouble() - 0.5) * 0.6f * p.Width, (float)(rng.NextDouble() - 0.5) * 0.6f * p.Depth), under.Yaw);
                    var tray = new DecoPlacement { Piece = "food-tray", Palette = forge.Catalogue.Piece("food-tray").Palette, Age = DecoAge.OldWorld, Support = 0, Y = p.Surface, X = 5f + at.X, Z = 5f + at.Y, Yaw = under.Yaw + 90 * rng.Next(4) };
                    var pls = new List<DecoPlacement> { under, tray };
                    DecoLayout.Rest(forge, pls);
                    tops++;
                    int n = Between(forge, pls);
                    if (n == 0) continue;
                    fought++;
                    if (seen.Length < 200) seen += $" {p.Id} {st} ({n})";
                }
            }
        yield return ($"a tray set on a burnt or broken top rests on it as it is drawn: none of their faces fight ({fought} of {tops} fought:{seen})", tops > 0 && fought == 0);

        // Two screens set on a bank of desks side by side, the second reaching onto the first's desk, are set one in the other:
        // the planner takes them for a clash, as two pieces standing in each other on a floor; a desk's width apart, they are
        // none (two CCTV banks were set into each other on a sewage works' desks).
        DecoPiece desk = forge.Catalogue.Piece("office-desk"), bank = forge.Catalogue.Piece("cctv-bank");
        float yaw = rng.Next(4) * 90f;
        System.Numerics.Vector2 Along(float s) => new System.Numerics.Vector2(5f, 5f) + DecoGeo.Yaw(new System.Numerics.Vector2(s, 0f), yaw);
        DecoPlacement On(DecoPiece p, int support, float s) => new() { Piece = p.Id, Palette = p.Palette, Support = support, Y = support >= 0 ? desk.Surface : 0f, X = Along(s).X, Z = Along(s).Y, Yaw = yaw };
        DecoPlacement screenA = On(bank, 0, 0f), into = On(bank, 1, bank.Width * 0.6f), apart = On(bank, 1, bank.Width + desk.Width);
        bool clash = DecoLayout.Clash(forge, screenA, into), clear = !DecoLayout.Clash(forge, screenA, apart);
        yield return ($"two screens set on a bank of desks, one reaching onto the other's, are a clash; a desk's width apart they are none (clash {clash}, clear {clear})", clash && clear);

        // Looks of every kind set down, in any state, standing or fallen, new, old or kept, in or out of the weather: what is drawn
        // stays within the footprint the planner places it by, a centimetre either way, so one set flush against a wall or the
        // next piece is drawn on its own side (an old back bar leant through the wall behind it; a fallen scarecrow lay a metre
        // off the footprint it was planned by, a fallen rock drill in a debris cell beside its own).
        var standers = forge.Catalogue.Pieces.Where(p => p.Mount is DecoMount.Floor or DecoMount.Top).ToList();
        int spilt = 0;
        string spiltSeen = "";
        for (int i = 0; i < 400; i++)
        {
            DecoPiece p = standers[rng.Next(standers.Count)];
            DecoState st = p.States[rng.Next(p.States.Count)];
            var age = (DecoAge)rng.Next(3);
            var pl = new DecoPlacement
            {
                Piece = p.Id, State = st, Fall = p.Falls.Count > 0 && rng.Next(2) == 0 ? p.Falls[rng.Next(p.Falls.Count)] : DecoFall.None, Palette = p.Palette,
                Cover = rng.Next(2) == 0 ? DecoCover.Vines : DecoCover.Bloom, Age = age, Exposed = age == DecoAge.OldWorld && rng.Next(2) == 0,
            };
            if (forge.Gone(pl)) { i--; continue; } // nothing left of it (old hay, burnt): no room sets it down
            DecoMeshData m = Built(forge, pl.Look);
            DecoRect foot = DecoLayout.Footprint(forge, pl).Shrink(-0.01f), drawn = DecoLayout.RectOf(m.Min, m.Max, 0f, 0f, 0f);
            if (drawn.Corners().All(foot.Contains)) continue;
            spilt++;
            if (spiltSeen.Length < 200) spiltSeen += $" {pl};";
        }
        yield return ($"looks of every kind set down: what is drawn stays within the footprint it is placed by ({spilt} of 400 reach past it:{spiltSeen})", spilt == 0);

        // Rooms of every kind dressed and left ruined, as a place's rooms are, half of them open to the weather (old timber leans).
        var rooms = new List<DecoPlan>();
        for (int i = 0; i < 60; i++)
        {
            var room = new DecoRoom
            {
                Width = rng.Next(6, 11), Depth = rng.Next(6, 11), Height = 3f, RoomId = RoomIds[rng.Next(RoomIds.Length)],
                State = "ruined", Exposed = i % 2 == 0, Seed = (ulong)rng.NextInt64(),
            };
            room.Doors.Add(new DecoDoor((DecoWall)rng.Next(4), 1.5f, 1.2f));
            rooms.Add(Decor.Shared.Poi.Dress(room));
        }
        // What each piece is drawn as: its box (seen from above and its heights), and whether it stands on the floor.
        int standing = 0, inside = 0;
        string insideSeen = "";
        foreach (DecoPlan plan in rooms)
        {
            List<DecoPlacement> pls = plan.Placements;
            var drawn = pls.Select(pl =>
            {
                DecoMeshData m = Built(forge, pl.Look);
                return (Rect: DecoLayout.RectOf(m.Min, m.Max, pl.X, pl.Z, pl.Yaw).Shrink(0.01f), Lo: pl.Y + m.Min.Y + 0.01f, Hi: pl.Y + m.Max.Y - 0.01f);
            }).ToList();
            bool Meet(int a, int b) => drawn[a].Lo < drawn[b].Hi && drawn[b].Lo < drawn[a].Hi && drawn[a].Rect.Overlaps(drawn[b].Rect);
            bool Floor(DecoPlacement pl) => pl.Support < 0 && forge.Catalogue.Piece(pl.Piece) is { WalkOver: false, Mount: DecoMount.Floor or DecoMount.Top };
            for (int a = 0; a < pls.Count; a++)
            {
                if (!Floor(pls[a])) continue;
                standing++;
                // Two standing on the floor, a broken or fallen piece reaching into the next: drawn one in the other.
                for (int b = a + 1; b < pls.Count; b++)
                {
                    if (!Floor(pls[b]) || pls[a].Assembly >= 0 && pls[a].Assembly == pls[b].Assembly || !Meet(a, b)) continue;
                    inside++;
                    if (insideSeen.Length < 160) insideSeen += $" {pls[a]} / {pls[b]};";
                }
            }
        }
        yield return ($"rooms dressed and left: no two pieces standing are drawn one in the other, fallen, broken or grown over as they are ({inside} pairs among {standing}:{insideSeen})", standing > 0 && inside == 0);
    }

    /// <summary>The pairs that fight between the placements' drawn faces (none within one piece: those are its own).</summary>
    static int Between(DecoForge forge, List<DecoPlacement> pls)
    {
        var faces = new List<Coplanar.Face>();
        var piece = new List<int>();
        for (int i = 0; i < pls.Count; i++)
        {
            DecoMeshData m = Built(forge, pls[i].Look);
            System.Numerics.Matrix4x4 at = pls[i].Transform;
            for (int s = 0; s < m.Surfaces.Length; s++)
            {
                if ((DecoSurface)s == DecoSurface.Glass) continue;
                DecoSurfaceData d = m.Surfaces[s];
                for (int t = 0; t + 2 < d.Positions.Count; t += 3)
                {
                    NV3 front = NV3.TransformNormal(d.Normals[t] + d.Normals[t + 1] + d.Normals[t + 2], at);
                    int look = Coplanar.Look(s, d.Colors[t]);
                    NV3 a = NV3.Transform(d.Positions[t], at), b = NV3.Transform(d.Positions[t + 1], at), c = NV3.Transform(d.Positions[t + 2], at);
                    faces.Add(new Coplanar.Face(a, b, c, front, look, i));
                    piece.Add(i);
                    if ((DecoSurface)s != DecoSurface.Leaf) continue;
                    faces.Add(new Coplanar.Face(a, b, c, -front, look, i));
                    piece.Add(i);
                }
            }
        }
        return Coplanar.Find(faces, Coplanar.Laid, group: piece).Count(p => Coplanar.Fights(p, Coplanar.Reach.Deco, Float));
    }
}

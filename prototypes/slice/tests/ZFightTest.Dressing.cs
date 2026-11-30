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

        // Rooms of every kind dressed and left ruined or abandoned, as a place's rooms are.
        var rooms = new List<DecoPlan>();
        for (int i = 0; i < 24; i++)
        {
            var room = new DecoRoom
            {
                Width = rng.Next(6, 11), Depth = rng.Next(6, 11), Height = 3f, RoomId = RoomIds[rng.Next(RoomIds.Length)],
                State = rng.Next(2) == 0 ? "ruined" : "abandoned", Exposed = rng.Next(3) == 0, Seed = (ulong)rng.NextInt64(),
            };
            room.Doors.Add(new DecoDoor((DecoWall)rng.Next(4), 1.5f, 1.2f));
            rooms.Add(Decor.Shared.Poi.Dress(room));
        }
        // What each piece is drawn as: its box (seen from above and its heights), and whether it stands on the floor.
        int onTops = 0, stacked = 0, standing = 0, inside = 0, through = 0;
        string stackedSeen = "", insideSeen = "", throughSeen = "";
        foreach (DecoPlan plan in rooms)
        {
            List<DecoPlacement> pls = plan.Placements;
            var drawn = pls.Select(pl =>
            {
                DecoMeshData m = forge.Mesh(pl.Look);
                return (Rect: DecoLayout.RectOf(m.Min, m.Max, pl.X, pl.Z, pl.Yaw).Shrink(0.01f), Lo: pl.Y + m.Min.Y + 0.01f, Hi: pl.Y + m.Max.Y - 0.01f);
            }).ToList();
            bool Meet(int a, int b) => drawn[a].Lo < drawn[b].Hi && drawn[b].Lo < drawn[a].Hi && drawn[a].Rect.Overlaps(drawn[b].Rect);
            bool Floor(DecoPlacement pl) => pl.Support < 0 && forge.Catalogue.Piece(pl.Piece) is { WalkOver: false, Mount: DecoMount.Floor or DecoMount.Top };
            for (int a = 0; a < pls.Count; a++)
            {
                if (pls[a].Support >= 0) onTops++;
                if (Floor(pls[a]))
                {
                    standing++;
                    if (!DecoLayout.Inside(plan.Room, drawn[a].Rect, 0.01f))
                    {
                        through++;
                        if (throughSeen.Length < 160) throughSeen += $" {pls[a]};";
                    }
                }
                for (int b = a + 1; b < pls.Count; b++)
                {
                    if (pls[a].Assembly >= 0 && pls[a].Assembly == pls[b].Assembly || !Meet(a, b)) continue;
                    // Two set on tops (two screens on a bank of desks), or two standing on the floor (a broken or fallen
                    // piece reaching into the next): drawn one in the other.
                    if (pls[a].Support >= 0 && pls[b].Support >= 0)
                    {
                        stacked++;
                        if (stackedSeen.Length < 160) stackedSeen += $" {pls[a].Piece} / {pls[b].Piece};";
                    }
                    else if (Floor(pls[a]) && Floor(pls[b]))
                    {
                        inside++;
                        if (insideSeen.Length < 160) insideSeen += $" {pls[a]} / {pls[b]};";
                    }
                }
            }
        }
        yield return ($"rooms dressed and left: no two pieces set on tops are drawn one in the other ({stacked} pairs among {onTops} set on tops:{stackedSeen})", onTops > 0 && stacked == 0);
        yield return ($"rooms dressed and left: no two pieces standing are drawn one in the other, fallen, broken or grown over as they are ({inside} pairs among {standing}:{insideSeen})", standing > 0 && inside == 0);
        yield return ($"rooms dressed and left: no piece standing is drawn through its room's walls ({through} of {standing}:{throughSeen})", standing > 0 && through == 0);
    }

    /// <summary>The pairs that fight between the placements' drawn faces (none within one piece: those are its own).</summary>
    static int Between(DecoForge forge, List<DecoPlacement> pls)
    {
        var faces = new List<Coplanar.Face>();
        var piece = new List<int>();
        for (int i = 0; i < pls.Count; i++)
        {
            DecoMeshData m = forge.Mesh(pls[i].Look);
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

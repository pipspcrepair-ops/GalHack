#nullable enable
using System;

namespace PoiGenerator.Gen;

/// <summary>
/// The way in to a typed place's part by its plan alone, in blocks of its own frame: where its builder lays its approach (<see cref="Plot.Approach(SitePart)"/>), and what a landing asks of a part
/// nobody has built (<see cref="TypePiece.WayIn"/>).
/// </summary>
public static class PartWays
{
    public static (int I, int K, Dir Facing) Of(SitePart part)
    {
        int fl = part.Int("fl"), i1 = fl / 2 - 1, k1 = part.Int("fd") / 2 - 1;
        (int, int, Dir) Round(double mid, double r) => ((int)Math.Floor(mid), (int)Math.Floor(mid - r) - 2, Dir.North);
        switch (part.Arg("what"))
        {
            case "terminal": return (i1 / 2, k1 + 2, Dir.South); // (out past its back wall, on the landside)
            case "tower" or "hangar" or "fuel": return (i1 / 2, -2, Dir.North);
            case "lights": return (Math.Max(1, fl / 4), -2, Dir.North);
            case "siding": return (fl / 4, -1, Dir.North);
            case "hub": return Round(fl / 4.0, Math.Max(4, part.Num("r", 12) / 2.0 - 0.5));
            case "authority": return Round(fl / 2 / 2.0, Math.Max(8, part.Num("r", 20) / 2.0 - 0.5));
            case "dome": return Round(fl / 4.0, fl / 4.0 - 0.5);
            case "pad":
                // At its ramp's foot, inside the cut.
                double mid = fl / 2.0, rim = part.Num("r", 26), gu = part.Num("gu", 0) / 100.0, gv = part.Num("gv", -100) / 100.0;
                int fu = (int)Math.Round(mid + gu * (rim - 4)), fv = (int)Math.Round(mid + gv * (rim - 4));
                return (fu / 2, fv / 2, Math.Abs(gu) >= Math.Abs(gv) ? (gu > 0 ? Dir.East : Dir.West) : (gv > 0 ? Dir.South : Dir.North));
            case "city": return (CityBlocks.DoorOf(part.Arg("kind"), part.Int("w", 18)), 1, Dir.North);
            default: throw new ArgumentException($"no way in to a '{part.Arg("what")}' by its plan");
        }
    }
}

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Godot;
using SInt3 = GalHack.Structures.Int3;

namespace Slice.Surface;

/// <summary>
/// Where the world stops light in a structure's own grid: a cell whose metre is rock, and a step between two cells with rock between their
/// metres. Its buffers are kept from flood to flood, one worker's alone.
/// </summary>
public sealed class Nearby
{
    const byte Free = 1, Own = 2, Rock = 4;
    const int Past = -1;
    /// <summary>What each metre of the box's reach is, and what is within a metre of it any way.</summary>
    byte[] _is = Array.Empty<byte>(), _near = Array.Empty<byte>(), _row = Array.Empty<byte>();
    /// <summary>The metre each cell stands for, and how it is asked: 0 no rock near it, 1 rock, 2 rock and one of its own walls.</summary>
    int[] _at = Array.Empty<int>();
    byte[] _kind = Array.Empty<byte>();
    /// <summary>For a cell in a metre of its own wall: the free ones about it that are joined to the one it stands for, a bit each of the eight from <see cref="_low"/>.</summary>
    byte[] _set = Array.Empty<byte>();
    int[] _low = Array.Empty<int>();
    byte _setNow; int _lowNow;
    int _x0, _y0, _z0, _sx, _sy, _sz, _layer;

    public void Stop(SkyAround round, SInt3 min, SInt3 size, float cell, byte[] solid, byte[] shut)
    {
        int count = size.X * size.Y * size.Z, up = size.X * size.Z;
        if (_at.Length < count) (_at, _kind, _set, _low) = (new int[count], new byte[count], new byte[count], new int[count]);
        Transform3D from = round.From;
        Survey(round.Field, round.Own, from, min, size, cell);
        float ax = from.Basis.Row0.X * cell, ay = from.Basis.Row1.X * cell, az = from.Basis.Row2.X * cell;
        float bx = from.Basis.Row0.Y * cell, by = from.Basis.Row1.Y * cell, bz = from.Basis.Row2.Y * cell;
        float cx = from.Basis.Row0.Z * cell, cy = from.Basis.Row1.Z * cell, cz = from.Basis.Row2.Z * cell;
        float ox = from.Origin.X + StructureSky.Lean + ax * min.X, oy = from.Origin.Y + StructureSky.Lean + ay * min.X, oz = from.Origin.Z + StructureSky.Lean + az * min.X;
        int[] at = _at;
        byte[] kind = _kind, near = _near, what = _is;
        for (int y = 0, i = 0; y < size.Y; y++)
        for (int z = 0; z < size.Z; z++)
        {
            float qx = ox + bx * (y + min.Y) + cx * (z + min.Z), qy = oy + by * (y + min.Y) + cy * (z + min.Z), qz = oz + bz * (y + min.Y) + cz * (z + min.Z);
            for (int x = 0; x < size.X; x++, i++)
            {
                if (solid[i] != 0) continue;
                float px = qx + ax * x, py = qy + ay * x, pz = qz + az * x;
                int mx = (int)MathF.Floor(px), my = (int)MathF.Floor(py), mz = (int)MathF.Floor(pz);
                if ((uint)mx >= SkyField.SizeX || (uint)my >= SkyField.SizeY || (uint)mz >= SkyField.SizeZ) { at[i] = Past; kind[i] = 0; continue; }
                int m = ((my - _y0) * _sz + mz - _z0) * _sx + mx - _x0;
                byte n = near[m];
                byte k = 0;
                if ((n & Rock) != 0)
                {
                    if (n == Rock) { solid[i] = 1; continue; }
                    if ((n & Own) == 0) { if (what[m] == Rock) { solid[i] = 1; continue; } k = 1; }
                    else { k = 2; bool wall = what[m] == Own; m = Stands(px, py, pz, m); if (m < 0) { solid[i] = 1; continue; } if (wall) { m = Joined(m); k = 6; _set[i] = _setNow; _low[i] = _lowNow; } }
                }
                at[i] = m;
                kind[i] = k;
                // (Each step once, from the later of its two cells.)
                if (x > 0 && solid[i - 1] == 0 && Near(kind[i - 1], k) && !Passes(i - 1, i)) { shut[i - 1] |= 1; shut[i] |= 2; }
                if (y > 0 && solid[i - up] == 0 && Near(kind[i - up], k) && !Passes(i - up, i)) { shut[i - up] |= 4; shut[i] |= 8; }
                if (z > 0 && solid[i - size.X] == 0 && Near(kind[i - size.X], k) && !Passes(i - size.X, i)) { shut[i - size.X] |= 16; shut[i] |= 32; }
            }
        }
    }

    /// <summary>Whether rock may stand between two cells a step apart: not with none within a metre of either, but one by a wall of its own may stand for a metre further off.</summary>
    static bool Near(int a, int b) => a != 0 && b != 0 || ((a | b) & 2) != 0;

    bool Passes(int from, int to)
    {
        int a = _at[from], b = _at[to], kinds = _kind[from] | _kind[to];
        if (a == b || a < 0 || b < 0) return true;
        int d = Math.Abs(a - b);
        if (d == 1 || d == _sx || d == _layer || Meet(a, b)) return true;
        if ((kinds & 4) == 0) return false;
        int sa = _kind[from] == 6 ? _set[from] : 0, sb = _kind[to] == 6 ? _set[to] : 0;
        for (int n = 0; n < 8; n++) if ((sa >> n & 1) != 0 && Meet(Of(_low[from], n), b)) return true;
        for (int k = 0; k < 8; k++)
        {
            if ((sb >> k & 1) == 0) continue;
            int t = Of(_low[to], k);
            if (Meet(a, t)) return true;
            for (int n = 0; n < 8; n++) if ((sa >> n & 1) != 0 && Meet(Of(_low[from], n), t)) return true;
        }
        return false;
    }

    int Of(int low, int n) => low + (n & 1) + (n >> 1 & 1) * _layer + (n >> 2) * _sx;

    readonly float[] _share = new float[8];

    /// <summary>Of the free ones among the eight last asked, those joined to one another with the most of the cell between them, into <see cref="_setNow"/>; the nearest of them.</summary>
    int Joined(int m)
    {
        int free = _setNow;
        if ((free & (free - 1)) == 0) return m;
        float best = 0f, most = 0f; int nearest = m;
        for (int n = 0; n < 8; n++)
        {
            if ((free >> n & 1) == 0) continue;
            int o = Of(_lowNow, n), set = 1 << n; float sum = _share[n];
            for (int k = 0; k < 8; k++) if (k != n && (free >> k & 1) != 0 && Meet(o, Of(_lowNow, k))) { set |= 1 << k; sum += _share[k]; }
            if (sum > best + 1e-4f || sum > best - 1e-4f && _share[n] > most) (best, nearest, _setNow, most) = (sum, o, (byte)set, _share[n]);
        }
        return nearest;
    }

    /// <summary>Whether light can go between two metres a step apart: by free ones in the box they are corners of, or past its own walls alone.</summary>
    bool Meet(int a, int b)
    {
        int dx = b % _sx - a % _sx, dz = b / _sx % _sz - a / _sx % _sz, dy = b / _layer - a / _layer;
        int sx = Math.Sign(dx), sy = Math.Sign(dy) * _layer, sz = Math.Sign(dz) * _sx;
        bool rock = false;
        return Go(a, Math.Abs(dx), Math.Abs(dy), Math.Abs(dz)) || !rock;
        bool Go(int at, int x, int y, int z)
        {
            if (at != a && at != b && _is[at] != Free) { rock |= _is[at] == Rock; return false; }
            if (x + y + z == 0) return true;
            return x > 0 && Go(at + sx, x - 1, y, z) || y > 0 && Go(at + sy, x, y - 1, z) || z > 0 && Go(at + sz, x, y, z - 1);
        }
    }

    /// <summary>The metre a cell by rock and a wall of its own stands for: its own if that is free, else by what is about it, its own walls left out; -1 for rock.</summary>
    int Stands(float x, float y, float z, int m)
    {
        if (_is[m] == Free) return m;
        x -= 0.5f; y -= 0.5f; z -= 0.5f;
        int bx = (int)MathF.Floor(x), by = (int)MathF.Floor(y), bz = (int)MathF.Floor(z);
        float fx = x - bx, fy = y - by, fz = z - bz, rock = 0f, air = 0f, most = 0f;
        bx -= _x0; by -= _y0; bz -= _z0;
        int stands = m;
        _setNow = 0; _lowNow = (by * _sz + bz) * _sx + bx;
        bool wall = _is[m] == Own;
        for (int n = 0; n < 8; n++)
        {
            int nx = bx + (n & 1), ny = by + ((n >> 1) & 1), nz = bz + (n >> 2);
            if ((uint)nx >= (uint)_sx || (uint)ny >= (uint)_sy || (uint)nz >= (uint)_sz) continue;
            int at = (ny * _sz + nz) * _sx + nx;
            byte w = _is[at];
            if (w == Own) { wall = true; continue; }
            float share = ((n & 1) != 0 ? fx : 1f - fx) * ((n & 2) != 0 ? fy : 1f - fy) * ((n & 4) != 0 ? fz : 1f - fz);
            if (w == Rock) { rock += share; continue; }
            air += share;
            _share[n] = share;
            _setNow |= (byte)(1 << n);
            if (share > most) (most, stands) = (share, at);
        }
        if (!wall || rock > air + StructureSky.Lean) return -1;
        return stands;
    }

    /// <summary>What each metre round the box is and has beside it, a machine word's worth at a time.</summary>
    void Survey(SkyField f, byte own, Transform3D from, SInt3 min, SInt3 size, float cell)
    {
        Godot.Vector3 lo = Godot.Vector3.Inf, hi = -Godot.Vector3.Inf;
        for (int i = 0; i < 8; i++)
        {
            Godot.Vector3 q = from * (new Godot.Vector3(min.X + (i & 1) * (size.X - 1), min.Y + ((i >> 1) & 1) * (size.Y - 1), min.Z + (i >> 2) * (size.Z - 1)) * cell);
            (lo, hi) = (lo.Min(q), hi.Max(q));
        }
        static (int, int) Span(float a, float b, int most) => (Math.Clamp((int)MathF.Floor(a) - 2, 0, most - 1), Math.Clamp((int)MathF.Floor(b) + 2, 0, most - 1));
        (int x0, int x1) = Span(lo.X, hi.X, SkyField.SizeX);
        (int y0, int y1) = Span(lo.Y, hi.Y, SkyField.SizeY);
        (int z0, int z1) = Span(lo.Z, hi.Z, SkyField.SizeZ);
        (_x0, _y0, _z0, _sx, _sy, _sz) = (x0, y0, z0, x1 - x0 + 1, y1 - y0 + 1, z1 - z0 + 1);
        _layer = _sx * _sz;
        int count = _layer * _sy, w = Vector<byte>.Count;
        if (_is.Length < count + w) (_is, _near, _row) = (new byte[count + w], new byte[count + w], new byte[count + w]);
        var mine = new Vector<byte>(own);
        for (int y = 0, r = 0; y < _sy; y++)
        for (int z = 0; z < _sz; z++, r += _sx)
        {
            int i = SkyField.Index(x0, y0 + y, z0 + z);
            ReadOnlySpan<byte> solid = f.Solid.AsSpan(i, _sx), owner = f.Owner.AsSpan(i, _sx);
            Span<byte> to = _is.AsSpan(r, _sx);
            int x = 0;
            for (; x + w <= _sx; x += w)
            {
                Vector<byte> mark = Vector.Equals(new Vector<byte>(owner[x..]), mine);
                Vector<byte> other = Vector.ConditionalSelect(Vector.Equals(new Vector<byte>(solid[x..]), Vector<byte>.Zero), new Vector<byte>(Free), new Vector<byte>(Rock));
                Vector.ConditionalSelect(mark, new Vector<byte>(Own), other).CopyTo(to[x..]);
            }
            for (; x < _sx; x++) to[x] = owner[x] == own ? Own : solid[x] != 0 ? Rock : Free;
        }
        // Spread a metre along x, then z, then y.
        Spread(_is, _near, 1, _sx, count / _sx);
        Spread(_near, _row, _sx, _layer, _sy);
        Spread(_row, _near, _layer, count, 1);
    }

    /// <summary>Each byte with those <paramref name="step"/> before and after it, within blocks of <paramref name="block"/>.</summary>
    static void Spread(byte[] from, byte[] to, int step, int block, int blocks)
    {
        int w = Vector<byte>.Count;
        for (int b = 0; b < blocks; b++)
        {
            ReadOnlySpan<byte> f = from.AsSpan(b * block, block);
            Span<byte> t = to.AsSpan(b * block, block);
            if (block <= step) { f.CopyTo(t); continue; }
            int i = 0;
            for (; i < step; i++) t[i] = (byte)(f[i] | f[i + step]);
            for (; i + step + w <= block; i += w) (new Vector<byte>(f[(i - step)..]) | new Vector<byte>(f[i..]) | new Vector<byte>(f[(i + step)..])).CopyTo(t[i..]);
            for (; i + step < block; i++) t[i] = (byte)(f[i - step] | f[i] | f[i + step]);
            for (; i < block; i++) t[i] = (byte)(f[i - step] | f[i]);
        }
    }
}

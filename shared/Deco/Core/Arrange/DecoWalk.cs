using System;
using System.Collections.Generic;

namespace GalHack.Deco;

/// <summary>
/// A walker <see cref="K"/> cells across on a room's floor (<see cref="Floor"/>, what stands on each cell) while a planner sets
/// pieces down a try at a time: the positions it fits at (its low corner cell), those it gets to from its starts, and how many of
/// those it gets to stand over each cell. A try lays its pieces (<see cref="Lay"/>), works out what they cost the walk
/// (<see cref="Settle"/>), and is kept (<see cref="Keep"/>) or taken up again (<see cref="Undo"/>). A piece only ever takes floor
/// away, so after a try the walk reaches what it reached before less the positions it no longer fits at, wherever the floor
/// round those still joins up; only where it may not is the floor flooded whole. Either way it is exactly what a whole flood
/// gives. (A market hall is tried tens of thousands of times: a whole flood of its 96,000 cells for each was most of a 20 s plan.)
/// </summary>
public sealed class DecoWalk
{
    public readonly DecoRaster Floor;
    public readonly int K;
    readonly int _nx, _nz;
    /// <summary>The positions a walk sets out from, where the walker fits there (null: every position it fits at).</summary>
    readonly List<int> _starts;
    readonly bool[] _start;
    readonly bool[] _fit;
    bool[] _reach, _reachWas;
    /// <summary>How many reached positions stand over each cell (null unless asked for).</summary>
    int[] _over, _overWas;

    // This try: the pieces laid, the cells they newly cover, the positions the walker no longer fits at, those of them it reached
    // before, and the cells no reached position stands over any more.
    readonly List<DecoRect> _laid = new();
    readonly List<int> _covered = new(), _unfit = new(), _gone = new(), _bare = new();
    bool _whole;

    // The search round a try's lost positions: a stamp a search, a queue kept between searches.
    readonly int[] _seen;
    int _stamp;
    readonly Queue<int> _queue = new();
    readonly List<int> _round = new();

    /// <param name="starts">The positions a walk sets out from (null: every position the walker fits at).</param>
    /// <param name="over">Keep how many reached positions stand over each cell (<see cref="Walked"/>).</param>
    public DecoWalk(DecoRaster floor, int k, List<int> starts, bool over)
    {
        Floor = floor;
        K = k;
        (_nx, _nz) = (floor.Nx, floor.Nz);
        _fit = (bool[])floor.Fits(k).Clone();
        if (starts != null)
        {
            _starts = new List<int>(starts);
            _start = new bool[_fit.Length];
            foreach (int s in starts) if (s >= 0 && s < _start.Length) _start[s] = true;
        }
        _reach = new bool[_fit.Length];
        _reachWas = new bool[_fit.Length];
        if (over) (_over, _overWas) = (new int[_fit.Length], new int[_fit.Length]);
        _seen = new int[_fit.Length];
        Flood();
    }

    /// <summary>Whether the walker stands at this position (its low corner cell) on its way from the starts.</summary>
    public bool Reached(int p) => _reach[p];

    /// <summary>Where the walker gets to, by position (read only).</summary>
    public bool[] Reach => _reach;

    /// <summary>Whether the walker stands over this cell anywhere it gets to (with <c>over</c> asked for).</summary>
    public bool Walked(int cell) => _over[cell] > 0;

    /// <summary>The last try was flooded whole: anything it may have cut off is to be looked at again, not only <see cref="Bare"/>.</summary>
    public bool Whole => _whole;

    /// <summary>The cells the last try left nobody standing over (with <c>over</c>, and not <see cref="Whole"/>).</summary>
    public IReadOnlyList<int> Bare => _bare;

    /// <summary>The positions the walker stopped fitting at in this try.</summary>
    public IReadOnlyList<int> Unfit => _unfit;

    /// <summary>A piece's footprint set down on the floor for this try.</summary>
    public void Lay(DecoRect r)
    {
        Floor.Add(r, 1, _covered);
        _laid.Add(r);
    }

    /// <summary>What this try's pieces cost the walk: where it no longer fits, and so where it no longer gets to.</summary>
    public void Settle()
    {
        foreach (int c in _covered)
        {
            int ci = c % _nx, cj = c / _nx;
            for (int j = Math.Max(0, cj - K + 1); j <= Math.Min(cj, _nz - K); j++)
                for (int i = Math.Max(0, ci - K + 1); i <= Math.Min(ci, _nx - K); i++)
                {
                    int p = j * _nx + i;
                    if (!_fit[p]) continue;
                    _fit[p] = false;
                    _unfit.Add(p);
                    if (_reach[p]) _gone.Add(p);
                }
        }
        _covered.Clear();
        if (_gone.Count == 0) return;
        if (_starts != null && !JoinedRound())
        {
            // Maybe cut off: flooded whole, what it was kept for Undo.
            (_reach, _reachWas) = (_reachWas, _reach);
            if (_over != null) (_over, _overWas) = (_overWas, _over);
            Flood();
            _whole = true;
            return;
        }
        foreach (int p in _gone)
        {
            _reach[p] = false;
            if (_over != null) Stand(p, -1, _bare);
        }
    }

    /// <summary>This try stands: what it laid stays.</summary>
    public void Keep() => Clear();

    /// <summary>This try is taken up again: the floor, the walk and where it stands as they were before it.</summary>
    public void Undo()
    {
        if (_whole)
        {
            (_reach, _reachWas) = (_reachWas, _reach);
            if (_over != null) (_over, _overWas) = (_overWas, _over);
        }
        else
            foreach (int p in _gone)
            {
                _reach[p] = true;
                if (_over != null) Stand(p, 1, null);
            }
        foreach (int p in _unfit) _fit[p] = true;
        foreach (DecoRect r in _laid) Floor.Add(r, -1);
        Clear();
    }

    void Clear()
    {
        _laid.Clear();
        _covered.Clear();
        _unfit.Clear();
        _gone.Clear();
        _bare.Clear();
        _whole = false;
    }

    /// <summary>Every position the walk gets to from its starts, and the cells they stand over.</summary>
    void Flood()
    {
        bool[] reach = _starts == null ? _fit : Floor.Reach(_starts, K, _fit);
        Array.Copy(reach, _reach, _reach.Length);
        if (_over == null) return;
        Array.Clear(_over);
        for (int p = 0; p < _reach.Length; p++)
            if (_reach[p]) Stand(p, 1, null);
    }

    /// <summary>The walker at a position stands over its k by k cells: counted in or out (those left with nobody into <paramref name="bare"/>).</summary>
    void Stand(int p, int delta, List<int> bare)
    {
        for (int dj = 0; dj < K; dj++)
            for (int di = 0; di < K; di++)
            {
                int c = p + dj * _nx + di;
                if ((_over[c] += delta) == 0) bare?.Add(c);
            }
    }

    /// <summary>The positions a try took that the walk reached were all walked round: every reached position beside them still
    /// joins every other, so whatever was reached through them is reached round them (none of them a start, where a walk sets out).</summary>
    bool JoinedRound()
    {
        foreach (int p in _gone)
            if (_start[p]) return false;
        // The reached positions beside those taken: each marked with this search's stamp, ready to be found.
        int mark = ++_stamp, found = ++_stamp;
        _round.Clear();
        foreach (int p in _gone)
            for (int way = 0; way < 4; way++)
                if (Step(p, way) is int q and >= 0 && _fit[q] && _reach[q] && _seen[q] != mark) { _seen[q] = mark; _round.Add(q); }
        if (_round.Count <= 1) return true;
        // From one of them, out over the floor until all of them are found; a search that runs long (a way cut through) gives up.
        int left = _round.Count - 1, budget = 4096 + 64 * _gone.Count;
        _queue.Clear();
        _queue.Enqueue(_round[0]);
        _seen[_round[0]] = found;
        while (_queue.Count > 0 && left > 0 && budget-- > 0)
        {
            int c = _queue.Dequeue();
            for (int way = 0; way < 4; way++)
            {
                int q = Step(c, way);
                if (q < 0 || !_fit[q] || _seen[q] == found) continue;
                if (_seen[q] == mark) left--;
                _seen[q] = found;
                _queue.Enqueue(q);
            }
        }
        return left == 0;
    }

    /// <summary>A position's neighbour one step east, west, south or north (<paramref name="way"/> 0 to 3), as the flood steps; -1 off the floor.</summary>
    public int Step(int p, int way)
    {
        int i = p % _nx, j = p / _nx;
        return way switch
        {
            0 => i + 1 < _nx ? p + 1 : -1,
            1 => i > 0 ? p - 1 : -1,
            2 => j + 1 < _nz ? p + _nx : -1,
            _ => j > 0 ? p - _nx : -1,
        };
    }
}

/// <summary>
/// The walk lines between a room's doorways as a planner furnishes it (none may be shut, or grow more than a metre, by what it
/// sets down): each doorway's steps out over a walker's floor (<see cref="DecoWalk"/>, every position it fits at), and one
/// shortest way on to each later doorway. A try that leaves every such way open leaves every line as long as it was (a piece
/// only takes floor away); a doorway one of whose ways it cuts is searched again.
/// </summary>
public sealed class DecoLines
{
    readonly DecoWalk _walk;
    readonly List<int>[] _starts;
    readonly int _cells;
    /// <summary>A search's steps from its doorway to each position (-1: not reached), made again for each search.</summary>
    readonly int[] _steps;
    readonly List<int>[,] _ways;
    readonly int[,] _length, _bare;
    // This try's searches: the doorway, and its ways and lengths before (Undo).
    readonly List<(int Door, List<int>[] Ways, int[] Lengths)> _was = new();
    readonly int[] _cut;
    int _stamp;
    readonly Queue<int> _queue = new();

    public DecoLines(DecoWalk walk, DecoRoom room)
    {
        _walk = walk;
        int n = room.Doors.Count;
        _starts = new List<int>[n];
        for (int d = 0; d < n; d++) _starts[d] = walk.Floor.DoorStarts(room, room.Doors[d], walk.K);
        _cells = walk.Reach.Length;
        _steps = new int[_cells];
        _ways = new List<int>[n, n];
        _length = new int[n, n];
        _cut = new int[_cells];
        for (int a = 0; a + 1 < n; a++) Search(a);
        _bare = (int[,])_length.Clone();
    }

    /// <summary>Whether, with this try's pieces laid on the walker's floor (and settled), no line the bare room had is shut or
    /// more than <paramref name="slack"/> steps longer.</summary>
    public bool Hold(int slack)
    {
        int cut = ++_stamp;
        foreach (int p in _walk.Unfit) _cut[p] = cut;
        for (int a = 0; a + 1 < _starts.Length; a++)
        {
            bool open = true;
            for (int b = a + 1; b < _starts.Length && open; b++)
                if (_ways[a, b] is { } way)
                    foreach (int p in way)
                        if (_cut[p] == cut) { open = false; break; }
            if (open) continue;
            var ways = new List<int>[_starts.Length];
            var lengths = new int[_starts.Length];
            for (int b = 0; b < _starts.Length; b++) (ways[b], lengths[b]) = (_ways[a, b], _length[a, b]);
            _was.Add((a, ways, lengths));
            Search(a);
        }
        for (int a = 0; a < _starts.Length; a++)
            for (int b = a + 1; b < _starts.Length; b++)
                if (_bare[a, b] >= 0 && (_length[a, b] < 0 || _length[a, b] - _bare[a, b] > slack)) return false;
        return true;
    }

    public void Keep() => _was.Clear();

    public void Undo()
    {
        foreach (var (a, ways, lengths) in _was)
            for (int b = 0; b < _starts.Length; b++) (_ways[a, b], _length[a, b]) = (ways[b], lengths[b]);
        _was.Clear();
    }

    /// <summary>A doorway's steps to every position the walker reaches from it, its line to each later doorway and one shortest way there.</summary>
    void Search(int a)
    {
        int[] steps = _steps;
        Array.Fill(steps, -1);
        _queue.Clear();
        foreach (int s in _starts[a])
            if (s >= 0 && s < _cells && _walk.Reached(s) && steps[s] < 0) { steps[s] = 0; _queue.Enqueue(s); }
        while (_queue.Count > 0)
        {
            int c = _queue.Dequeue();
            for (int way = 0; way < 4; way++)
                if (_walk.Step(c, way) is int q and >= 0 && _walk.Reached(q) && steps[q] < 0) { steps[q] = steps[c] + 1; _queue.Enqueue(q); }
        }
        for (int b = a + 1; b < _starts.Length; b++)
        {
            int best = -1, end = -1;
            foreach (int s in _starts[b])
                if (s >= 0 && s < _cells && steps[s] >= 0 && (best < 0 || steps[s] < best)) (best, end) = (steps[s], s);
            _length[a, b] = best;
            _ways[a, b] = best < 0 ? null : Back(steps, end);
        }
    }

    /// <summary>One shortest way back from a position to the doorway the steps were counted from.</summary>
    List<int> Back(int[] steps, int p)
    {
        var way = new List<int> { p };
        while (steps[p] > 0)
            for (int w = 0; w < 4; w++)
                if (_walk.Step(p, w) is int q and >= 0 && steps[q] == steps[p] - 1) { way.Add(p = q); break; }
        return way;
    }
}

using static NanameWalls.MeshSettings.SettingItem;

using NanameWalls;

namespace NanameWalls;

// States 0..7 describe adjacent cells and 8..11 describe N/E/S/W at distance two.
// Each state is 0 for empty, 1 for the same wall and 2 for another wall.
internal static class WallPreviewSimulation
{
    internal const int N = 0, E = 1, S = 2, W = 3, NE = 4, NW = 5, SE = 6, SW = 7;
    private const int Ne = 1, Nw = 2, Se = 4, Sw = 8, NoFinalize = 16;

    internal readonly record struct Instance(Condition Condition, bool Flipped, float X = 0f, float Z = 0f);

    // Match ClearFor's ordering. Explicit connection modes take precedence over automatic rules.
    private static bool Clear(int direction, int diagonal, bool allowed, int[] neighbors,
        ConnectionMode[] modes, bool roofed, bool forceDent, bool forceDentOpposite, int rotation)
    {
        var mode = modes[diagonal];
        var directionZ = direction == N ? 1 : direction == S ? -1 : 0;
        var diagonalZ = diagonal is NE or NW ? 1 : -1;
        var north = directionZ != Math.Max(0, diagonalZ);
        switch (mode)
        {
            case ConnectionMode.None: return false;
            case ConnectionMode.NoDent: return true;
            case ConnectionMode.DentNorth: return north;
            case ConnectionMode.DentSouth: return !north;
            case ConnectionMode.DentRoofed when roofed: return false;
        }
        return allowed && neighbors[direction] == 0 &&
            !(forceDent && rotation == direction) && !(forceDentOpposite && rotation == (direction + 2) % 4);
    }

    private static int Flags(int[] neighbors, bool allowV, Func<int, int, bool, bool> clear)
    {
        bool Has(int d) => neighbors[d] != 0;
        bool Far(int d) => !allowV && neighbors[8 + d] != 0;
        var flags = 0;
        if (Has(NE))
        {
            if (clear(E, NE, !Has(E) && !Far(E) && (allowV || !Has(SE))))
            {
                flags |= Se;
                if (Has(N)) flags |= NoFinalize;
            }
            if (clear(N, NE, !Has(N) && !Far(N) && (allowV || !Has(NW))))
            {
                flags |= Nw;
                if (Has(E)) flags |= NoFinalize;
            }
        }
        if (Has(NW))
        {
            if (clear(W, NW, !Has(W) && !Far(W) && (allowV || !Has(SW))))
            {
                flags |= Sw;
                if (Has(N)) flags |= NoFinalize;
            }
            if (clear(N, NW, !Has(N) && !Far(N) && (allowV || !Has(NE))))
            {
                flags |= Ne;
                if (Has(W)) flags |= NoFinalize;
            }
        }
        return flags;
    }

    internal static int AtlasMask(int[] neighbors, bool allowV, bool forceDent, bool forceDentOpposite,
        int rotation, ConnectionMode[] modes, bool roofed, bool keepOriginal)
    {
        bool Has(int d) => neighbors[d] != 0;
        bool ClearFor(int d, int diagonal, bool allowed) =>
            Clear(d, diagonal, allowed, neighbors, modes, roofed, forceDent, forceDentOpposite, rotation);
        bool Far(int d) => !allowV && neighbors[8 + d] != 0;
        var mask = (Has(N) ? 1 : 0) | (Has(E) ? 2 : 0) | (Has(S) ? 4 : 0) | (Has(W) ? 8 : 0);
        if (keepOriginal) return mask;
        var flags = Flags(neighbors, allowV, ClearFor);
        if ((flags & Ne) != 0 && Has(NE) || (flags & Nw) != 0 && Has(NW)) mask |= 1;
        if ((flags & Se) != 0 && Has(SE)) mask |= 2;
        if ((flags & Sw) != 0 && Has(SW)) mask |= 8;
        if ((mask & 2) == 0 && (Has(SE) && ClearFor(E, SE, !Far(E) && !Has(NE)) ||
                               Has(NE) && ClearFor(E, NE, !Far(E) && !Has(SE)))) mask |= 2;
        if ((mask & 8) == 0 && (Has(SW) && ClearFor(W, SW, !Far(W) && !Has(NW)) ||
                               Has(NW) && ClearFor(W, NW, !Far(W) && !Has(SW)))) mask |= 8;
        if ((mask & 4) == 0 && (Has(SE) && ClearFor(S, SE, !Far(S) && !Has(SW)) ||
                               Has(SW) && ClearFor(S, SW, !Far(S) && !Has(SE)))) mask |= 4;
        if ((mask & 1) == 0 && (Has(NE) && ClearFor(N, NE, !Far(N) && !Has(NW)) ||
                               Has(NW) && ClearFor(N, NW, !Far(N) && !Has(NE)))) mask |= 1;
        return mask;
    }

    internal static IEnumerable<Instance> GetInstances(int[] neighbors, bool allowV, bool forceDent,
        bool forceDentOpposite, int rotation, ConnectionMode[] modes, bool roofed)
    {
        bool Has(int d) => neighbors[d] != 0;
        bool Other(int d) => neighbors[d] == 2;
        bool ClearFor(int d, int diagonal, bool allowed) =>
            Clear(d, diagonal, allowed, neighbors, modes, roofed, forceDent, forceDentOpposite, rotation);
        var flags = Flags(neighbors, allowV, ClearFor);

        if (!Has(N) && !Has(S) && (Has(E) ^ Has(W)))
            yield return new Instance(Condition.HalfLinked, Has(E));
        if (!Has(N) && !Has(E) && !Has(S) && !Has(W))
            yield return new Instance(Condition.NoLinked, false);

        if ((flags & (Nw | Se)) == (Nw | Se) && Other(NE))
            yield return new Instance(Condition.LinkedOther, false);
        if ((flags & (Ne | Sw)) == (Ne | Sw) && Other(NW))
            yield return new Instance(Condition.LinkedOther, true);
        if (Has(SE) && ClearFor(S, SE, true) && Other(SE))
            yield return new Instance(Condition.LinkedOther, true, 1f, -1f);
        if (Has(SW) && ClearFor(S, SW, true) && Other(SW))
            yield return new Instance(Condition.LinkedOther, false, -1f, -1f);

        Instance Diagonal(int d, bool finish)
        {
            var north = d is Ne or Nw;
            var flipped = d is Ne or Sw;
            var condition = north
                ? finish ? Condition.SouthFinish : Condition.North
                : finish ? Condition.NorthFinish : Condition.South;
            return new Instance(condition, flipped);
        }
        foreach (var d in new[] { Ne, Nw, Se, Sw })
            if ((flags & d) != 0) yield return Diagonal(d, false);

        var automatic = (!Has(NE) || modes[NE] == ConnectionMode.Automatic) &&
                        (!Has(NW) || modes[NW] == ConnectionMode.Automatic);
        if (automatic)
        {
            if (flags != 0 && (flags & (flags - 1)) == 0 && flags != NoFinalize)
                yield return Diagonal(flags, true);
            if ((flags & (Se | Sw)) == (Se | Sw) && !Has(N))
            {
                yield return Diagonal(Se, true);
                yield return Diagonal(Sw, true);
            }
        }
        else
        {
            if ((flags & (Se | Nw)) == Se && !Has(N)) yield return Diagonal(Se, true);
            if ((flags & (Se | Nw)) == Nw && !Has(E)) yield return Diagonal(Nw, true);
            if ((flags & (Sw | Ne)) == Sw && !Has(N)) yield return Diagonal(Sw, true);
            if ((flags & (Sw | Ne)) == Ne && !Has(W)) yield return Diagonal(Ne, true);
        }
    }
}

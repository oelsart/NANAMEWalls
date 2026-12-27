using static NanameWalls.MeshSettings.SettingItem;
using Diagonals = NanameWalls.Graphic_LinkedDiagonal.Diagonals;

namespace NanameWalls;

internal interface IWallDrawingContext
{
  bool AllowV { get; }
  bool Has(int direction);
  bool Other(int direction);
  bool Clear(int direction, int diagonal, bool automaticAllowed);
  bool Automatic(int diagonal);
}

internal interface IWallClearContext
{
  bool InBounds { get; }
  ConnectionMode Mode { get; }
  bool North { get; }
  bool ForcedDent { get; }
  bool SubstructureBoundary { get; }
  bool OtherForcedDent { get; }
  bool Roofed { get; }
  bool Blocked { get; }
}

internal static class WallDrawing
{
  internal const int N = 0, E = 1, S = 2, W = 3, NE = 4, NW = 5, SE = 6, SW = 7, Far = 8;
  internal static readonly Diagonals[] FinalizeOrder =
    [Diagonals.SouthEast, Diagonals.NorthWest, Diagonals.SouthWest, Diagonals.NorthEast];

  internal readonly record struct Plan(Diagonals Flags, Diagonals Others, Diagonals Finish, bool HalfLinked,
    bool AnyLinked, bool East);

  internal static int OtherDirection(int direction, int diagonal) => direction is N or S
    ? diagonal is NE or SE ? W : E
    : diagonal is NE or NW ? S : N;

  internal static bool ClearFor<T>(T context, bool automaticAllowed) where T : struct, IWallClearContext
  {
    if (!context.InBounds) return false;
    var mode = context.Mode;
    switch (mode)
    {
      case ConnectionMode.None: return false;
      case ConnectionMode.NoDent: return true;
      case ConnectionMode.DentNorth: return context.North;
      case ConnectionMode.DentSouth: return !context.North;
      case ConnectionMode.Automatic:
      case ConnectionMode.DentRoofed:
      default:
	      break;
    }
    if (!automaticAllowed || context.ForcedDent) return false;
    if (context.SubstructureBoundary) return true;
    if (context.OtherForcedDent) return false;
    if (mode == ConnectionMode.DentRoofed && context.Roofed) return false;
    return !context.Blocked;
  }

  internal static Diagonals Flags<T>(ref T context) where T : struct, IWallDrawingContext
  {
    var north = context.Has(N);
    var east = context.Has(E);
    var west = context.Has(W);
    var northEast = context.Has(NE);
    var northWest = context.Has(NW);
    var southEast = context.Has(SE);
    var southWest = context.Has(SW);
    var north2 = !context.AllowV && context.Has(Far + N);
    var east2 = !context.AllowV && context.Has(Far + E);
    var west2 = !context.AllowV && context.Has(Far + W);
    var flags = Diagonals.None;
    if (northEast)
    {
      if (context.Clear(E, NE, !east && !east2 && (context.AllowV || !southEast)))
      {
        flags |= Diagonals.SouthEast;
        if (north) flags |= Diagonals.NoFinalize;
      }
      if (context.Clear(N, NE, !north && !north2 && (context.AllowV || !northWest)))
      {
        flags |= Diagonals.NorthWest;
        if (east) flags |= Diagonals.NoFinalize;
      }
    }
    if (northWest)
    {
      if (context.Clear(W, NW, !west && !west2 && (context.AllowV || !southWest)))
      {
        flags |= Diagonals.SouthWest;
        if (north) flags |= Diagonals.NoFinalize;
      }
      if (context.Clear(N, NW, !north && !north2 && (context.AllowV || !northEast)))
      {
        flags |= Diagonals.NorthEast;
        if (west) flags |= Diagonals.NoFinalize;
      }
    }
    return flags;
  }

  internal static int AtlasMask<T>(ref T context, Diagonals flags, bool keepOriginal)
    where T : struct, IWallDrawingContext
  {
    var north = context.Has(N);
    var east = context.Has(E);
    var south = context.Has(S);
    var west = context.Has(W);
    var mask = (north ? 1 : 0) | (east ? 2 : 0) | (south ? 4 : 0) | (west ? 8 : 0);
    if (keepOriginal) return mask;
    var northEast = context.Has(NE);
    var northWest = context.Has(NW);
    var southEast = context.Has(SE);
    var southWest = context.Has(SW);
    var north2 = !context.AllowV && context.Has(Far + N);
    var east2 = !context.AllowV && context.Has(Far + E);
    var south2 = !context.AllowV && context.Has(Far + S);
    var west2 = !context.AllowV && context.Has(Far + W);
    if ((flags & Diagonals.NorthEast) != 0 && northEast || (flags & Diagonals.NorthWest) != 0 && northWest) mask |= 1;
    if ((flags & Diagonals.SouthEast) != 0 && southEast) mask |= 2;
    if ((flags & Diagonals.SouthWest) != 0 && southWest) mask |= 8;
    if ((mask & 2) == 0 && (southEast && context.Clear(E, SE, !east2 && !northEast) ||
                           northEast && context.Clear(E, NE, !east2 && !southEast))) mask |= 2;
    if ((mask & 8) == 0 && (southWest && context.Clear(W, SW, !west2 && !northWest) ||
                           northWest && context.Clear(W, NW, !west2 && !southWest))) mask |= 8;
    if ((mask & 4) == 0 && (southEast && context.Clear(S, SE, !south2 && !southWest) ||
                           southWest && context.Clear(S, SW, !south2 && !southEast))) mask |= 4;
    if ((mask & 1) == 0 && (northEast && context.Clear(N, NE, !north2 && !northWest) ||
                           northWest && context.Clear(N, NW, !north2 && !northEast))) mask |= 1;
    return mask;
  }

  internal static Plan GetPlan<T>(ref T context, Diagonals flags) where T : struct, IWallDrawingContext
  {
    var north = context.Has(N);
    var east = context.Has(E);
    var south = context.Has(S);
    var west = context.Has(W);
    var northEast = context.Has(NE);
    var northWest = context.Has(NW);
    var others = Diagonals.None;
    if ((flags & (Diagonals.NorthWest | Diagonals.SouthEast)) == (Diagonals.NorthWest | Diagonals.SouthEast) &&
        context.Other(NE))
      others |= Diagonals.NorthEast;
    if ((flags & (Diagonals.NorthEast | Diagonals.SouthWest)) == (Diagonals.NorthEast | Diagonals.SouthWest) &&
        context.Other(NW))
      others |= Diagonals.NorthWest;
    if (context.Has(SE) && context.Clear(S, SE, true) && context.Other(SE))
      others |= Diagonals.SouthEast;
    if (context.Has(SW) && context.Clear(S, SW, true) && context.Other(SW))
      others |= Diagonals.SouthWest;
    var finish = Diagonals.None;
    if ((!northEast || context.Automatic(NE)) && (!northWest || context.Automatic(NW)))
    {
      if (flags != Diagonals.None && (flags & (flags - 1)) == Diagonals.None)
        finish |= flags;
      if ((flags & (Diagonals.SouthEast | Diagonals.SouthWest)) == (Diagonals.SouthEast | Diagonals.SouthWest) &&
          !north)
        finish |= Diagonals.SouthEast | Diagonals.SouthWest;
    }
    else
    {
      if ((flags & (Diagonals.SouthEast | Diagonals.NorthWest)) == Diagonals.SouthEast && !north)
        finish |= Diagonals.SouthEast;
      if ((flags & (Diagonals.SouthEast | Diagonals.NorthWest)) == Diagonals.NorthWest && !east)
        finish |= Diagonals.NorthWest;
      if ((flags & (Diagonals.SouthWest | Diagonals.NorthEast)) == Diagonals.SouthWest && !north)
        finish |= Diagonals.SouthWest;
      if ((flags & (Diagonals.SouthWest | Diagonals.NorthEast)) == Diagonals.NorthEast && !west)
        finish |= Diagonals.NorthEast;
    }
    return new Plan(flags, others, finish, !north && !south && (east ^ west),
      north || east || south || west, east);
  }

  internal static bool Flipped(Diagonals direction) => direction is Diagonals.NorthEast or Diagonals.SouthWest;

  internal static Condition DiagonalCondition(Diagonals direction, bool finish)
  {
    var north = direction is Diagonals.NorthEast or Diagonals.NorthWest;
    return north
      ? finish ? Condition.SouthFinish : Condition.North
      : finish ? Condition.NorthFinish : Condition.South;
  }
}

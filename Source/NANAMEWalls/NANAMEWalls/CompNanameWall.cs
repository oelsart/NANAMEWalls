using RimWorld;
using UnityEngine;
using Verse;

namespace NanameWalls;

[StaticConstructorOnStartup]
public class CompNanameWall : ThingComp
{
  private static readonly Texture2D[] cycleIcons =
  [
    ContentFinder<Texture2D>.Get("NanameWalls/UI/Automatic", false) ?? BaseContent.BadTex,
    ContentFinder<Texture2D>.Get("NanameWalls/UI/ForceDent", false) ?? BaseContent.BadTex,
    ContentFinder<Texture2D>.Get("NanameWalls/UI/NoDent", false) ?? BaseContent.BadTex,
    ContentFinder<Texture2D>.Get("NanameWalls/UI/DentNorth", false) ?? BaseContent.BadTex,
    ContentFinder<Texture2D>.Get("NanameWalls/UI/DentSouth", false) ?? BaseContent.BadTex,
    ContentFinder<Texture2D>.Get("NanameWalls/UI/None", false) ?? BaseContent.BadTex
  ];

  private ConnectionMode northEastMode;
  private ConnectionMode northWestMode;

  public ConnectionMode ModeFor(bool east) => east ? northEastMode : northWestMode;

  public override IEnumerable<Gizmo> CompGetGizmosExtra()
  {
    if (parent is { Faction.IsPlayer: true, Spawned: true, Graphic: Graphic_LinkedDiagonal graphic })
    {
      for (var i = 0; i < 2; i++)
      {
        var east = i == 0;
        var offset = east ? IntVec3.NorthEast : IntVec3.NorthWest;
        var target = parent.Position + offset;
        if (target.GetEdificeSafe(parent.Map) is null || !graphic.ShouldLinkWith(target, parent, false)) continue;
        yield return new Command_Cycle
        {
          defaultLabel = (east ? "NAW.ConnectionModeEast" : "NAW.ConnectionModeWest").Translate(),
          defaultDesc = "NAW.ConnectionModeDesc".Translate(),
          icon = cycleIcons[(int)ModeFor(east)],
          icons = cycleIcons,
          iconTexCoords = east ? new Rect(0f, 0f, 1f, 1f) : new Rect(1f, 0f, -1f, 1f),
          Order = east ? 52f : 51f,
          currentMode = () => ModeFor(east),
          setMode = mode =>
          {
            if (east) northEastMode = mode;
            else northWestMode = mode;
            var map = parent.Map;
            parent.DirtyMapMesh(map);
            map.mapDrawer.MapMeshDirty(parent.Position, MapMeshFlagDefOf.Buildings);
            var adjacent = parent.Position + offset;
            if (adjacent.InBounds(map))
              map.mapDrawer.MapMeshDirty(adjacent, MapMeshFlagDefOf.Buildings);
          }
        };
      }
    }

    if (!DebugSettings.godMode || parent.Graphic is not Graphic_LinkedDiagonal) yield break;
    yield return new Command_Action
    {
      defaultLabel = "NAW.NanameSettings".Translate(),
      Order = 10000f,
      action = () =>
      {
        Find.WindowStack.Add(new Dialog_ModSettings(NanameWalls.Mod)
        {
          draggable = true,
          resizeable = true
        });
        NanameWalls.Mod.selDef = NanameWalls.Mod.nanameWalls.FirstOrDefault(pair => pair.Value == parent.def).Key;
        NanameWalls.Mod.selThing = parent;
        Find.Selector.Deselect(parent);
      }
    };
    yield return new Command_Action
    {
      defaultLabel = "NAW.UpdateGraphic".Translate(),
      Order = 10001f,
      action = () =>
      {
        parent.Map.mapDrawer.MapMeshDirty(parent.Position, MapMeshFlagDefOf.Buildings);
      }
    };
  }

  public override void PostExposeData()
  {
	  Scribe_Values.Look(ref northEastMode, nameof(northEastMode));
	  Scribe_Values.Look(ref northWestMode, nameof(northWestMode));
  }
}
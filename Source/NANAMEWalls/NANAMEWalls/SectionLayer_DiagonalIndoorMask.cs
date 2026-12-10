using RimWorld;
using Verse;

namespace NanameWalls;

public class SectionLayer_DiagonalIndoorMask : SectionLayer
{
  public override bool Visible => DebugViewSettings.drawShadows;

  public SectionLayer_DiagonalIndoorMask(Section section) : base(section)
  {
    relevantChangeTypes = MapMeshFlagDefOf.Buildings | MapMeshFlagDefOf.Roofs | MapMeshFlagDefOf.FogOfWar;
  }

  public override void Regenerate()
  {
    ClearSubMeshes(MeshParts.All);
    foreach (var cell in section.CellRect.Cells)
    {
      if (IsIndoorWall(cell) && cell.GetEdifice(Map) is { Graphic: Graphic_LinkedDiagonal graphic } wall)
        graphic.Print(this, wall, 0f);
    }

    FinalizeMesh(MeshParts.Verts | MeshParts.Tris);
  }

  internal bool IsIndoorWall(IntVec3 cell)
  {
    if (!cell.InBounds(Map) || cell.GetEdifice(Map) is not { def.holdsRoof: true } wall) return false;
    var common = Map.fogGrid.IsFogged(cell) || cell.Roofed(Map);
    switch (common)
    {
	    case false when wall.def.building is not { isNaturalRock: true }:
		    return false;
	    case false:
		    return true;
	    default:
	    {
		    var room = cell.GetRoom(Map);
		    return room is { ProperRoom: true } || wall.def.Fillage == FillCategory.Full ||
		           cell.GetRoof(Map) is { isThickRoof: true };
	    }
    }
  }

  internal void ProjectAndDebug(LayerSubMesh mesh, int start)
  {
    var altitude = AltitudeLayer.MetaOverlays.AltitudeFor();
    for (var i = start; i < mesh.verts.Count; i++)
      mesh.verts[i] = mesh.verts[i].WithY(altitude);

    if (!DebugViewSettings.drawIndoorMask) return;
    var debug = GetSubMesh(MatBases.DebugOverlay);
    var offset = debug.verts.Count - start;
    for (var i = start; i < mesh.verts.Count; i++)
      debug.verts.Add(mesh.verts[i]);
    var firstTriangle = mesh.tris.Count - (mesh.verts.Count - start) / 4 * 6;
    for (var i = firstTriangle; i < mesh.tris.Count; i++)
      debug.tris.Add(mesh.tris[i] + offset);
  }
}

public static class Patch_LinkGrid_Notify_LinkerCreatedOrDestroyed
{
  private static readonly IntVec3[] offsets =
  [
    IntVec3.Zero,
    IntVec3.North * 2, IntVec3.South * 2, IntVec3.East * 2, IntVec3.West * 2,
    IntVec3.NorthEast, IntVec3.NorthWest, IntVec3.SouthEast, IntVec3.SouthWest
  ];

  public static void Postfix(Thing linker, Map ___map)
  {
    foreach (var origin in linker.OccupiedRect())
    {
      if (linker is not Building && origin.InBounds(___map))
        ___map.mapDrawer.MapMeshDirty(origin, MapMeshFlagDefOf.Buildings, true, false);

      foreach (var offset in offsets)
      {
        var cell = origin + offset;
        if (cell.InBounds(___map) &&
            cell.GetEdifice(___map) is
	            { def: { holdsRoof: true, graphicData.linkType: Graphic_LinkedDiagonal.LinkDrawerType } })
          ___map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.Buildings, false, false);
      }
    }
  }
}

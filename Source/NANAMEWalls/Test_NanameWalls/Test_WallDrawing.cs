using DevTools.Testing;
using RimWorld;
using UnityEngine;
using UnityEngine.Assertions;
using Verse;

namespace NanameWalls.Tests;

[TestFixture(TestType.Playing)]
public class Test_WallDrawing : IWorldGeneration
{
  WorldGenerationSettings IWorldGeneration.WorldGenerationSettings => new();

  [TestCase(ConnectionMode.Automatic, false, false, false, false, true, false, false, 6, 3)]
  [TestCase(ConnectionMode.NoDent, true, false, false, false, true, false, false, 22, 3)]
  [TestCase(ConnectionMode.DentRoofed, false, false, true, false, true, false, false, 0, 0)]
  [TestCase(ConnectionMode.Automatic, false, true, false, false, true, false, false, 2, 1)]
  [TestCase(ConnectionMode.NoDent, false, false, false, true, true, false, false, 6, 3)]
  [TestCase(ConnectionMode.NoDent, false, false, false, true, false, false, false, 0, 0)]
  [TestCase(ConnectionMode.Automatic, false, false, false, false, true, true, false, 4, 2)]
  [TestCase(ConnectionMode.Automatic, false, false, false, false, true, false, true, 2, 1)]
  private void PreviewMatchesMap(ConnectionMode mode, bool east, bool farEast, bool roofed, bool other,
    bool linkDifferent, bool forceDent, bool forceOpposite, int expectedFlags, int expectedAtlas)
  {
    var map = Find.CurrentMap;
    var pos = map.Center;
    var def = NanameWalls.Mod.nanameWalls[ThingDefOf.Wall];
    var settings = NanameWalls.Mod.Settings.meshSettings[ThingDefOf.Wall.defName];
    var oldAllowV = settings.allowVShaped;
    var oldForceDent = settings.forceDent;
    var oldForceOpposite = settings.forceDentOpposite;
    var oldLinkDifferent = NanameWalls.Mod.Settings.linkWithDifferentWall;
    var northRoof = map.roofGrid.RoofAt(pos + IntVec3.North);
    var eastRoof = map.roofGrid.RoofAt(pos + IntVec3.East);
    var walls = new List<Thing>();
    try
    {
      settings.allowVShaped = false;
      settings.forceDent = forceDent;
      settings.forceDentOpposite = forceOpposite;
      NanameWalls.Mod.Settings.linkWithDifferentWall = linkDifferent;
      map.roofGrid.SetRoof(pos + IntVec3.North, roofed ? RoofDefOf.RoofConstructed : null);
      map.roofGrid.SetRoof(pos + IntVec3.East, roofed ? RoofDefOf.RoofConstructed : null);

      Thing Spawn(IntVec3 offset, ThingDef stuff)
      {
        var wall = ThingMaker.MakeThing(def, stuff);
        wall.Rotation = Rot4.North;
        wall.SetFaction(Faction.OfPlayer);
        walls.Add(GenSpawn.Spawn(wall, pos + offset, map));
        return wall;
      }

      var owner = Spawn(IntVec3.Zero, ThingDefOf.Steel);
      Spawn(IntVec3.NorthEast, other ? ThingDefOf.WoodLog : ThingDefOf.Steel);
      if (east) Spawn(IntVec3.East, ThingDefOf.Steel);
      if (farEast) Spawn(IntVec3.East * 2, ThingDefOf.Steel);
      if (mode != ConnectionMode.Automatic && linkDifferent)
      {
        var command = owner.TryGetComp<CompNanameWall>().CompGetGizmosExtra()
          .OfType<Command_Cycle>().Single(gizmo => Mathf.Approximately(gizmo.Order, 52f));
        command.setMode(mode);
      }

      var neighbors = new int[12];
      neighbors[WallDrawing.NE] = other ? 2 : 1;
      if (east) neighbors[WallDrawing.E] = 1;
      if (farEast) neighbors[WallDrawing.Far + WallDrawing.E] = 1;
      var modes = new ConnectionMode[8];
      modes[WallDrawing.NE] = mode;
      var preview = new WallEditorWindow.PreviewContext(neighbors, modes, roofed, settings);
      var actual = new Graphic_LinkedDiagonal.DrawingContext((Graphic_LinkedDiagonal)owner.Graphic,
        owner, settings, pos);
      var previewFlags = WallDrawing.Flags(ref preview);
      var actualFlags = WallDrawing.Flags(ref actual);
      Assert.AreEqual(expectedFlags, (int)actualFlags);
      Assert.AreEqual(actualFlags, previewFlags);
      Assert.AreEqual(expectedAtlas, WallDrawing.AtlasMask(ref actual, actualFlags, false));
      Assert.AreEqual(WallDrawing.AtlasMask(ref actual, actualFlags, false),
        WallDrawing.AtlasMask(ref preview, previewFlags, false));
      Assert.AreEqual(WallDrawing.GetPlan(ref actual, actualFlags), WallDrawing.GetPlan(ref preview, previewFlags));
    }
    finally
    {
      foreach (var wall in walls)
        if (!wall.Destroyed) wall.Destroy();
      map.roofGrid.SetRoof(pos + IntVec3.North, northRoof);
      map.roofGrid.SetRoof(pos + IntVec3.East, eastRoof);
      settings.allowVShaped = oldAllowV;
      settings.forceDent = oldForceDent;
      settings.forceDentOpposite = oldForceOpposite;
      NanameWalls.Mod.Settings.linkWithDifferentWall = oldLinkDifferent;
    }
  }
}

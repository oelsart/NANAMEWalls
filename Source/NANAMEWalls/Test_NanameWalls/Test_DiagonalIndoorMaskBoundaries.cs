using DevTools.Testing;
using RimWorld;
using UnityEngine;
using UnityEngine.Assertions;
using Verse;

namespace NanameWalls.Tests;

[TestFixture(TestType.Playing)]
public class Test_DiagonalIndoorMaskBoundaries : IWorldGeneration
{
  WorldGenerationSettings IWorldGeneration.WorldGenerationSettings => new();

  [Test]
  private void BenchmarkScenariosCanRunOnCurrentMap()
  {
    try
    {
      Benchmark_DiagonalIndoorMask.Prepare();
      Benchmark_DiagonalIndoorMask.DiagonalLeast();
      Benchmark_DiagonalIndoorMask.DiagonalMost();
      Benchmark_DiagonalIndoorMask.VanillaLeast();
      Benchmark_DiagonalIndoorMask.VanillaMost();
      Benchmark_DiagonalIndoorMaskLinkGrid.Prepare();
      Benchmark_DiagonalIndoorMaskLinkGrid.BuildingLinker();
      Benchmark_DiagonalIndoorMaskLinkGrid.BlueprintLinker();
      Benchmark_DiagonalIndoorMaskLinkGrid.BoundaryBuildingLinker();
      Benchmark_DiagonalIndoorMaskLinkGrid.BoundaryBlueprintLinker();
    }
    finally
    {
      Benchmark_DiagonalIndoorMaskLinkGrid.Finish();
      Benchmark_DiagonalIndoorMask.Finish();
    }
  }

  [TestCase(true)]
  [TestCase(false)]
  private void DiagonalAcrossSectionCornerRequiresBothRoofs(bool east)
  {
    var map = Find.CurrentMap;
    var pos = map.Center;
    pos.x = pos.x / 17 * 17 + (east ? 16 : 0);
    pos.z = pos.z / 17 * 17 + 16;
    var target = pos + (east ? IntVec3.NorthEast : IntVec3.NorthWest);
    var ownerSection = map.mapDrawer.SectionAt(pos);
    Assert.IsFalse(ownerSection.CellRect.Contains(target));
    var previousFlags = ownerSection.dirtyFlags;
    var oldRoof = map.roofGrid.RoofAt(pos);
    var oldTargetRoof = map.roofGrid.RoofAt(target);
    var oldFog = pos.Fogged(map);
    var oldTargetFog = target.Fogged(map);
    var def = NanameWalls.Mod.nanameWalls[ThingDefOf.Wall];
    var walls = new List<Thing>();
    var layer = new SectionLayer_DiagonalIndoorMask(ownerSection);
    try
    {
      Thing Spawn(IntVec3 cell)
      {
        var thing = ThingMaker.MakeThing(def, ThingDefOf.Steel);
        thing.SetFaction(Faction.OfPlayer);
        walls.Add(GenSpawn.Spawn(thing, cell, map));
        return thing;
      }

      var owner = Spawn(pos);
      Spawn(target);
      map.fogGrid.Unfog(pos);
      map.fogGrid.Unfog(target);
      map.roofGrid.SetRoof(pos, RoofDefOf.RoofConstructed);
      map.roofGrid.SetRoof(target, RoofDefOf.RoofConstructed);
      owner.TryGetComp<CompNanameWall>().CompGetGizmosExtra().OfType<Command_Cycle>()
        .Single(command => Mathf.Approximately(command.Order, east ? 52f : 51f))
        .setMode(ConnectionMode.NoDent);

      layer.Regenerate();
      Assert.IsTrue(layer.GetSubMesh(MatBases.IndoorMask).verts.Count > 0);

      ownerSection.dirtyFlags = 0;
      map.roofGrid.SetRoof(target, null);
      Assert.IsTrue((ownerSection.dirtyFlags & (ulong)MapMeshFlagDefOf.Roofs) != 0);
      layer.Regenerate();
      Assert.AreEqual(0, layer.GetSubMesh(MatBases.IndoorMask).verts.Count);
    }
    finally
    {
      map.roofGrid.SetRoof(pos, oldRoof);
      map.roofGrid.SetRoof(target, oldTargetRoof);
      if (oldFog) map.fogGrid.Refog(CellRect.SingleCell(pos));
      if (oldTargetFog) map.fogGrid.Refog(CellRect.SingleCell(target));
      layer.Dispose();
      foreach (var wall in walls)
        if (!wall.Destroyed) wall.Destroy();
      ownerSection.dirtyFlags |= previousFlags;
    }
  }

  [TestCase(1, 0)]
  [TestCase(-1, 0)]
  [TestCase(0, 1)]
  [TestCase(0, -1)]
  [TestCase(1, 1)]
  [TestCase(-1, 1)]
  [TestCase(1, -1)]
  [TestCase(-1, -1)]
  private void NonBuildingLinkerDirtiesNeighboringSections(int dx, int dz)
  {
    var map = Find.CurrentMap;
    var pos = map.Center;
    pos.x = pos.x / 17 * 17 + (dx < 0 ? 0 : dx > 0 ? 16 : 8);
    pos.z = pos.z / 17 * 17 + (dz < 0 ? 0 : dz > 0 ? 16 : 8);
    var adjacent = map.mapDrawer.SectionAt(pos + new IntVec3(dx, 0, dz));
    Assert.AreNotEqual(map.mapDrawer.SectionAt(pos), adjacent);
    var previousFlags = adjacent.dirtyFlags;
    var linker = ThingMaker.MakeThing(ThingDefOf.Wall.blueprintDef);
    linker.Position = pos;
    try
    {
      adjacent.dirtyFlags = 0;
      map.linkGrid.Notify_LinkerCreatedOrDestroyed(linker);
      Assert.IsTrue((adjacent.dirtyFlags & (ulong)MapMeshFlagDefOf.Buildings) != 0);
    }
    finally
    {
      if (!linker.Destroyed) linker.Destroy();
      adjacent.dirtyFlags |= previousFlags;
    }
  }

  [TestCase(false, false)]
  [TestCase(false, true)]
  [TestCase(true, false)]
  [TestCase(true, true)]
  private void MapCornerDoesNotCreateOutOfBoundsMask(bool east, bool north)
  {
    var map = Find.CurrentMap;
    var pos = new IntVec3(east ? map.Size.x - 1 : 0, 0, north ? map.Size.z - 1 : 0);
    var oldRoof = map.roofGrid.RoofAt(pos);
    var oldFog = pos.Fogged(map);
    var def = NanameWalls.Mod.nanameWalls[ThingDefOf.Wall];
    var wall = GenSpawn.Spawn(ThingMaker.MakeThing(def, ThingDefOf.Steel), pos, map);
    var layer = new SectionLayer_DiagonalIndoorMask(map.mapDrawer.SectionAt(pos));
    try
    {
      map.fogGrid.Unfog(pos);
      map.roofGrid.SetRoof(pos, RoofDefOf.RoofConstructed);
      layer.Regenerate();
      Assert.AreEqual(0, layer.GetSubMesh(MatBases.IndoorMask).verts.Count);
    }
    finally
    {
      map.roofGrid.SetRoof(pos, oldRoof);
      if (oldFog) map.fogGrid.Refog(CellRect.SingleCell(pos));
      layer.Dispose();
      if (!wall.Destroyed) wall.Destroy();
    }
  }
}

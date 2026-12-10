using DevTools.Benchmarking;
using LudeonTK;
using RimWorld;
using Verse;

namespace NanameWalls.Tests;

[BenchmarkClass("NANAME Walls: IndoorMask layers", RunAsync = false,
  AllowedGameStates = AllowedGameStates.IsCurrentlyOnMap)]
[Measurement(Benchmark.Measurement.Microseconds)]
public static class Benchmark_DiagonalIndoorMask
{
  private static SectionLayer_DiagonalIndoorMask least;
  private static SectionLayer_DiagonalIndoorMask most;
  private static SectionLayer_IndoorMask vanillaLeast;
  private static SectionLayer_IndoorMask vanillaMost;

  [OneTimePrepare]
  public static void Prepare()
  {
    var map = Find.CurrentMap;
    Section leastSection = null;
    Section mostSection = null;
    var leastCount = int.MaxValue;
    var mostCount = -1;
    for (var x = 0; x < map.Size.x; x += 17)
    for (var z = 0; z < map.Size.z; z += 17)
    {
      var section = map.mapDrawer.SectionAt(new IntVec3(x, 0, z));
      var count = section.CellRect.Cells.Count(cell =>
        cell.GetEdifice(map) is
          { def: { holdsRoof: true, graphicData.linkType: Graphic_LinkedDiagonal.LinkDrawerType } });
      if (count < leastCount)
      {
        leastCount = count;
        leastSection = section;
      }
      if (count > mostCount)
      {
        mostCount = count;
        mostSection = section;
      }
    }

    least = new SectionLayer_DiagonalIndoorMask(leastSection);
    most = new SectionLayer_DiagonalIndoorMask(mostSection);
    vanillaLeast = new SectionLayer_IndoorMask(leastSection);
    vanillaMost = new SectionLayer_IndoorMask(mostSection);
    Log.Message($"[NanameWalls] IndoorMask benchmark: least={leastCount}, most={mostCount} diagonal roof holders.");
  }

  [Benchmark(Label = "Diagonal layer: fewest walls")]
  public static void DiagonalLeast() => least.Regenerate();

  [Benchmark(Label = "Diagonal layer: most walls")]
  public static void DiagonalMost() => most.Regenerate();

  [Benchmark(Label = "Vanilla layer: fewest diagonal walls")]
  public static void VanillaLeast() => vanillaLeast.Regenerate();

  [Benchmark(Label = "Vanilla layer: most diagonal walls")]
  public static void VanillaMost() => vanillaMost.Regenerate();

  [OneTimeOnFinish]
  public static void Finish()
  {
    least?.Dispose();
    most?.Dispose();
    vanillaLeast?.Dispose();
    vanillaMost?.Dispose();
    least = null;
    most = null;
    vanillaLeast = null;
    vanillaMost = null;
  }
}

[BenchmarkClass("NANAME Walls: LinkGrid patch", RunAsync = false,
  AllowedGameStates = AllowedGameStates.IsCurrentlyOnMap)]
[Measurement(Benchmark.Measurement.Microseconds)]
public static class Benchmark_DiagonalIndoorMaskLinkGrid
{
  private const int CallsPerSample = 100;
  private static Map map;
  private static Thing building;
  private static Thing blueprint;
  private static Thing boundaryBuilding;
  private static Thing boundaryBlueprint;

  [OneTimePrepare]
  public static void Prepare()
  {
    map = Find.CurrentMap;
    var pos = map.Center;
    var wall = map.listerThings.AllThings.FirstOrDefault(thing =>
      thing is Building && thing.def is
        { holdsRoof: true, graphicData.linkType: Graphic_LinkedDiagonal.LinkDrawerType });
    if (wall != null) pos = wall.Position;
    building = ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel);
    building.Position = pos;
    blueprint = ThingMaker.MakeThing(ThingDefOf.Wall.blueprintDef);
    blueprint.Position = pos;
    var boundary = new IntVec3(
      Math.Min(map.Size.x - 1, map.Center.x / 17 * 17 + 16), 0,
      Math.Min(map.Size.z - 1, map.Center.z / 17 * 17 + 16));
    boundaryBuilding = ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel);
    boundaryBuilding.Position = boundary;
    boundaryBlueprint = ThingMaker.MakeThing(ThingDefOf.Wall.blueprintDef);
    boundaryBlueprint.Position = boundary;
    Log.Message($"[NanameWalls] LinkGrid benchmark: position={pos}, diagonal wall present={wall != null}.");
  }

  [Benchmark(Label = "Building linker: 100 patch calls")]
  public static void BuildingLinker()
  {
    for (var i = 0; i < CallsPerSample; i++)
      Patch_LinkGrid_Notify_LinkerCreatedOrDestroyed.Postfix(building, map);
  }

  [Benchmark(Label = "Blueprint linker: 100 patch calls")]
  public static void BlueprintLinker()
  {
    for (var i = 0; i < CallsPerSample; i++)
      Patch_LinkGrid_Notify_LinkerCreatedOrDestroyed.Postfix(blueprint, map);
  }

  [Benchmark(Label = "Building linker at section corner: 100 patch calls")]
  public static void BoundaryBuildingLinker()
  {
    for (var i = 0; i < CallsPerSample; i++)
      Patch_LinkGrid_Notify_LinkerCreatedOrDestroyed.Postfix(boundaryBuilding, map);
  }

  [Benchmark(Label = "Blueprint linker at section corner: 100 patch calls")]
  public static void BoundaryBlueprintLinker()
  {
    for (var i = 0; i < CallsPerSample; i++)
      Patch_LinkGrid_Notify_LinkerCreatedOrDestroyed.Postfix(boundaryBlueprint, map);
  }

  [OneTimeOnFinish]
  public static void Finish()
  {
    if (building is { Destroyed: false }) building.Destroy();
    if (blueprint is { Destroyed: false }) blueprint.Destroy();
    if (boundaryBuilding is { Destroyed: false }) boundaryBuilding.Destroy();
    if (boundaryBlueprint is { Destroyed: false }) boundaryBlueprint.Destroy();
    building = null;
    blueprint = null;
    boundaryBuilding = null;
    boundaryBlueprint = null;
    map = null;
  }
}

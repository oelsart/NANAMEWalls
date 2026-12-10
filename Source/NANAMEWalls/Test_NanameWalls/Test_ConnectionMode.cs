using System.Reflection;
using DevTools.Testing;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using UnityEngine.Assertions;
using Verse;

namespace NanameWalls.Tests;

[TestFixture(TestType.Playing)]
public class Test_ConnectionMode : IWorldGeneration
{
  private static readonly FieldInfo DiagonalFlag =
   typeof(Graphic_LinkedDiagonal).GetField("diagonalFlag", BindingFlags.Instance | BindingFlags.NonPublic);
  private static readonly MethodInfo PrintDiagonal =
   AccessTools.Method(typeof(Graphic_LinkedDiagonal), "PrintDiagonal");
  private static readonly MethodInfo LinkedDrawMat =
    AccessTools.Method(typeof(Graphic_LinkedDiagonal), "LinkedDrawMatFrom");
  private static readonly MethodInfo ClearFor = AccessTools.Method(typeof(Graphic_LinkedDiagonal), "ClearFor");
  private static readonly FieldInfo SubGraphic = AccessTools.Field(typeof(Graphic_LinkedDiagonal), "subGraphic");
  private static readonly List<string> Finalized = [];
  private static Thing observed;

  WorldGenerationSettings IWorldGeneration.WorldGenerationSettings => new();

  [TestCase(true, ConnectionMode.Automatic, false, false)]
  [TestCase(false, ConnectionMode.Automatic, false, false)]
  [TestCase(true, ConnectionMode.NoDent, true, true)]
  [TestCase(false, ConnectionMode.NoDent, true, true)]
  [TestCase(true, ConnectionMode.DentNorth, true, false)]
  [TestCase(false, ConnectionMode.DentNorth, true, false)]
  [TestCase(true, ConnectionMode.DentSouth, false, true)]
  [TestCase(false, ConnectionMode.DentSouth, false, true)]
  [TestCase(true, ConnectionMode.None, false, false)]
  [TestCase(false, ConnectionMode.None, false, false)]
  private void ForcedModesOverrideOccupiedCells(bool east, ConnectionMode mode, bool lower, bool upper)
  {
    var map = Find.CurrentMap;
    var pos = map.Center;
    var offset = east ? IntVec3.NorthEast : IntVec3.NorthWest;
    var horizontal = east ? IntVec3.East : IntVec3.West;
    var diagonalDef = NanameWalls.Mod.nanameWalls[ThingDefOf.Wall];
    var walls = new List<Thing>();
    try
    {
      Thing Spawn(ThingDef def, IntVec3 cell)
      {
        var thing = ThingMaker.MakeThing(def, ThingDefOf.Steel);
        thing.SetFaction(Faction.OfPlayer);
        walls.Add(GenSpawn.Spawn(thing, cell, map));
        return thing;
      }

      var owner = Spawn(diagonalDef, pos);
      Spawn(diagonalDef, pos + offset);
      Spawn(ThingDefOf.Wall, pos + horizontal);
      Spawn(ThingDefOf.Wall, pos + IntVec3.North);

      var graphic = (Graphic_LinkedDiagonal)owner.Graphic;
      Assert.IsTrue(graphic.ShouldLinkWith(pos + offset, owner, false));
      var command = owner.TryGetComp<CompNanameWall>().CompGetGizmosExtra()
       .OfType<Command_Cycle>().Single(gizmo => Mathf.Approximately(gizmo.Order, east ? 52f : 51f));
      command.setMode(mode);

      var layer = new SectionLayer_ThingsGeneral(map.mapDrawer.SectionAt(pos));
      graphic.Print(layer, owner, 0f);
      var flags = Convert.ToInt32(DiagonalFlag.GetValue(graphic));
      int Flag(string name) => Convert.ToInt32(Enum.Parse(DiagonalFlag.FieldType, name));
      Assert.AreEqual(lower, (flags & Flag(east ? "SouthEast" : "SouthWest")) != 0);
      Assert.AreEqual(upper, (flags & Flag(east ? "NorthWest" : "NorthEast")) != 0);
    }
    finally
    {
      foreach (var wall in walls)
        if (wall is { Destroyed: false }) wall.Destroy();
    }
  }

  [TestCase(ConnectionMode.NoDent, ConnectionMode.NoDent, "", "")]
  [TestCase(ConnectionMode.NoDent, ConnectionMode.Automatic, "", "SouthWest")]
  [TestCase(ConnectionMode.Automatic, ConnectionMode.NoDent, "", "SouthEast")]
  [TestCase(ConnectionMode.NoDent, ConnectionMode.None, "", "")]
  [TestCase(ConnectionMode.DentNorth, ConnectionMode.None, "", "SouthEast")]
  [TestCase(ConnectionMode.None, ConnectionMode.DentSouth, "", "NorthEast")]
  [TestCase(ConnectionMode.NoDent, ConnectionMode.DentNorth, "", "SouthWest")]
  [TestCase(ConnectionMode.DentNorth, ConnectionMode.NoDent, "", "SouthEast")]
  [TestCase(ConnectionMode.DentSouth, ConnectionMode.NoDent, "", "NorthWest")]
  [TestCase(ConnectionMode.NoDent, ConnectionMode.DentSouth, "", "NorthEast")]
  [TestCase(ConnectionMode.None, ConnectionMode.DentNorth, "", "SouthWest")]
  [TestCase(ConnectionMode.Automatic, ConnectionMode.Automatic, "", "SouthEast,SouthWest")]
  [TestCase(ConnectionMode.DentSouth, ConnectionMode.DentNorth, "East", "SouthWest")]
  [TestCase(ConnectionMode.DentNorth, ConnectionMode.DentSouth, "West", "SouthEast")]
  [TestCase(ConnectionMode.DentNorth, ConnectionMode.DentNorth, "North", "")]
  private void FinalizesEachConnectionIndependently(ConnectionMode eastMode, ConnectionMode westMode, string blocker,
    string expected)
  {
    var map = Find.CurrentMap;
    var pos = map.Center;
    var diagonalDef = NanameWalls.Mod.nanameWalls[ThingDefOf.Wall];
    var settings = NanameWalls.Mod.Settings.meshSettings;
    var hadSettings = settings.TryGetValue(ThingDefOf.Wall.defName, out var previousSettings);
    var testSettings = MeshSettings.DeepCopyDefaultFor(ThingDefOf.Wall);
    testSettings.allowVShaped = false;
    settings[ThingDefOf.Wall.defName] = testSettings;
    var walls = new List<Thing>();
    var harmony = new Harmony("OELS.NanameWalls.Tests.Finalize");
    try
    {
      Thing Spawn(IntVec3 cell, ThingDef def = null)
      {
        var thing = ThingMaker.MakeThing(def ?? diagonalDef, ThingDefOf.Steel);
        thing.SetFaction(Faction.OfPlayer);
        walls.Add(GenSpawn.Spawn(thing, cell, map));
        return thing;
      }

      var owner = Spawn(pos);
      Spawn(pos + IntVec3.NorthEast);
      Spawn(pos + IntVec3.NorthWest);
      switch (blocker)
      {
	      case "East":
		      Spawn(pos + IntVec3.East, ThingDefOf.Wall);
		      break;
	      case "West":
		      Spawn(pos + IntVec3.West, ThingDefOf.Wall);
		      break;
	      case "North":
		      Spawn(pos + IntVec3.North, ThingDefOf.Wall);
		      break;
      }

      var commands = owner.TryGetComp<CompNanameWall>().CompGetGizmosExtra().OfType<Command_Cycle>().ToList();
      commands.Single(command => Mathf.Approximately(command.Order, 52f)).setMode(eastMode);
      commands.Single(command => Mathf.Approximately(command.Order, 51f)).setMode(westMode);

      Finalized.Clear();
      observed = owner;
      harmony.Patch(PrintDiagonal, prefix: new HarmonyMethod(typeof(Test_ConnectionMode), nameof(ObserveFinalize)));
      var layer = new SectionLayer_ThingsGeneral(map.mapDrawer.SectionAt(pos));
      ((Graphic_LinkedDiagonal)owner.Graphic).Print(layer, owner, 0f);
      Assert.AreEqual(expected, string.Join(",", Finalized.OrderBy(name => name, StringComparer.Ordinal)));
    }
    finally
    {
      observed = null;
      harmony.Unpatch(PrintDiagonal, HarmonyPatchType.Prefix, harmony.Id);
      if (hadSettings) settings[ThingDefOf.Wall.defName] = previousSettings;
      else settings.Remove(ThingDefOf.Wall.defName);
      foreach (var wall in walls)
        if (wall is { Destroyed: false }) wall.Destroy();
    }
  }

  [TestCase(false)]
  [TestCase(true)]
  private void AutomaticMatchesLegacyForEveryWallPlacement(bool allowVShaped)
  {
    var map = Find.CurrentMap;
    var pos = map.Center;
    var diagonalDef = NanameWalls.Mod.nanameWalls[ThingDefOf.Wall];
    var settings = NanameWalls.Mod.Settings.meshSettings;
    var hadSettings = settings.TryGetValue(ThingDefOf.Wall.defName, out var previousSettings);
    var testSettings = MeshSettings.DeepCopyDefaultFor(ThingDefOf.Wall);
    testSettings.allowVShaped = allowVShaped;
    testSettings.noChangeLinkState = false;
    testSettings.forceDent = false;
    testSettings.forceDentOpposite = false;
    settings[ThingDefOf.Wall.defName] = testSettings;
    IntVec3[] offsets =
    [
      IntVec3.North, IntVec3.East, IntVec3.South, IntVec3.West,
      IntVec3.NorthEast, IntVec3.NorthWest, IntVec3.SouthEast, IntVec3.SouthWest,
      IntVec3.North * 2, IntVec3.East * 2, IntVec3.South * 2, IntVec3.West * 2
    ];
    var walls = new List<Thing>();
    var harmony = new Harmony("OELS.NanameWalls.Tests.Automatic");
    try
    {
      Thing MakeWall()
      {
        var thing = ThingMaker.MakeThing(diagonalDef, ThingDefOf.Steel);
        thing.SetFaction(Faction.OfPlayer);
        walls.Add(thing);
        return thing;
      }

      var owner = MakeWall();
      GenSpawn.Spawn(owner, pos, map);
      var neighbors = offsets.Select(_ => MakeWall()).ToArray();
      var graphic = (Graphic_LinkedDiagonal)owner.Graphic;
      var subGraphic = (Graphic)SubGraphic.GetValue(graphic);
      observed = owner;
      harmony.Patch(PrintDiagonal, prefix: new HarmonyMethod(typeof(Test_ConnectionMode), nameof(ObserveFinalize)));

      var previousMask = 0;
      for (var i = 0; i < 1 << offsets.Length; i++)
      {
        var mask = i ^ i >> 1;
        if (i != 0)
        {
          var bit = System.Numerics.BitOperations.TrailingZeroCount((uint)(mask ^ previousMask));
          if ((mask & 1 << bit) != 0) GenSpawn.Spawn(neighbors[bit], pos + offsets[bit], map);
          else neighbors[bit].DeSpawn();
        }
        previousMask = mask;

        var expected = LegacyAutomatic(mask, allowVShaped);
        Finalized.Clear();
        var layer = new SectionLayer_ThingsGeneral(map.mapDrawer.SectionAt(pos));
        graphic.Print(layer, owner, 0f);
        var actualFlags = Convert.ToInt32(DiagonalFlag.GetValue(graphic));
        var context = $"allowVShaped={allowVShaped}, wall mask={mask}";
        Assert.AreEqual(expected.flags, actualFlags, context);
        Assert.AreEqual(expected.finishes, string.Join(",", Finalized.OrderBy(name => name, StringComparer.Ordinal)),
          context);
        var actualMaterial = LinkedDrawMat.Invoke(graphic, [owner, pos]);
        var expectedMaterial = MaterialAtlasPool.SubMaterialFromAtlas(subGraphic!.MatSingleFor(owner), expected.links);
        Assert.AreEqual(expectedMaterial, actualMaterial, context);
      }
    }
    finally
    {
      observed = null;
      harmony.Unpatch(PrintDiagonal, HarmonyPatchType.Prefix, harmony.Id);
      if (hadSettings) settings[ThingDefOf.Wall.defName] = previousSettings;
      else settings.Remove(ThingDefOf.Wall.defName);
      foreach (var wall in walls)
        if (!wall.Destroyed) wall.Destroy();
    }
  }

  private static (int flags, string finishes, LinkDirections links) LegacyAutomatic(int mask, bool allowVShaped)
  {
	  var north = Has(0);
    var east = Has(1);
    var south = Has(2);
    var west = Has(3);
    var northEast = Has(4);
    var northWest = Has(5);
    var southEast = Has(6);
    var southWest = Has(7);
    var north2 = !allowVShaped && Has(8);
    var east2 = !allowVShaped && Has(9);
    var south2 = !allowVShaped && Has(10);
    var west2 = !allowVShaped && Has(11);
    const int ne = 1, nw = 2, se = 4, sw = 8, noFinalize = 16;
    var flags = 0;
    if (northEast && !east && !east2 && (allowVShaped || !southEast))
      flags |= se | (north ? noFinalize : 0);
    if (northEast && !north && !north2 && (allowVShaped || !northWest))
      flags |= nw | (east ? noFinalize : 0);
    if (northWest && !west && !west2 && (allowVShaped || !southWest))
      flags |= sw | (north ? noFinalize : 0);
    if (northWest && !north && !north2 && (allowVShaped || !northEast))
      flags |= ne | (west ? noFinalize : 0);

    var finishes = new List<string>();
    if (flags != 0 && (flags & flags - 1) == 0)
      finishes.Add(flags switch { ne => "NorthEast", nw => "NorthWest", se => "SouthEast", sw => "SouthWest", _ => "" });
    if ((flags & (se | sw)) == (se | sw) && !north)
    {
      finishes.Add("SouthEast");
      finishes.Add("SouthWest");
    }
    finishes.Sort(StringComparer.Ordinal);

    var links = LinkDirections.None;
    if (north) links |= LinkDirections.Up;
    if (east) links |= LinkDirections.Right;
    if (south) links |= LinkDirections.Down;
    if (west) links |= LinkDirections.Left;
    if ((flags & ne) != 0 && northEast || (flags & nw) != 0 && northWest) links |= LinkDirections.Up;
    if ((flags & se) != 0 && southEast) links |= LinkDirections.Right;
    if ((flags & sw) != 0 && southWest) links |= LinkDirections.Left;
    if ((links & LinkDirections.Right) == 0 && !east2 && (southEast ^ northEast) && !east)
      links |= LinkDirections.Right;
    if ((links & LinkDirections.Left) == 0 && !west2 && (southWest ^ northWest) && !west)
      links |= LinkDirections.Left;
    if ((links & LinkDirections.Down) == 0 && !south2 && (southEast ^ southWest) && !south)
      links |= LinkDirections.Down;
    if ((links & LinkDirections.Up) == 0 && !north2 && (northEast ^ northWest) && !north)
      links |= LinkDirections.Up;
    return (flags, string.Join(",", finishes), links);
    bool Has(int bit) => (mask & 1 << bit) != 0;
  }

  [Test]
  private void AutomaticClearanceMatchesLegacyWithBlockersAndSettings()
  {
    var map = Find.CurrentMap;
    var pos = map.Center;
    var gap = pos + IntVec3.East;
    var previousRoof = map.roofGrid.RoofAt(gap);
    var diagonalDef = NanameWalls.Mod.nanameWalls[ThingDefOf.Wall];
    var settings = NanameWalls.Mod.Settings.meshSettings;
    var hadSettings = settings.TryGetValue(ThingDefOf.Wall.defName, out var previousSettings);
    var testSettings = MeshSettings.DeepCopyDefaultFor(ThingDefOf.Wall);
    settings[ThingDefOf.Wall.defName] = testSettings;
    var walls = new List<Thing>();
    try
    {
      Thing SpawnWall(IntVec3 cell)
      {
        var thing = ThingMaker.MakeThing(diagonalDef, ThingDefOf.Steel);
        walls.Add(thing);
        return GenSpawn.Spawn(thing, cell, map);
      }

      var lower = SpawnWall(pos);
      var upper = SpawnWall(pos + IntVec3.NorthEast);
      for (var blocker = 0; blocker < 4; blocker++)
      {
        Thing obstacle = null;
        try
        {
          if (blocker == 1)
            obstacle = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), gap, map);
          else if (blocker >= 2)
            obstacle = GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("TorchWallLamp")), gap, map,
              blocker == 2 ? Rot4.North : Rot4.South);

          for (var roofed = 0; roofed < 2; roofed++)
          {
            map.roofGrid.SetRoof(gap, roofed == 1 ? RoofDefOf.RoofConstructed : null);
            for (var force = 0; force < 4; force++)
            for (var lowerRot = 0; lowerRot < 4; lowerRot++)
            for (var upperRot = 0; upperRot < 4; upperRot++)
            {
              testSettings.forceDent = (force & 1) != 0;
              testSettings.forceDentOpposite = (force & 2) != 0;
              lower.Rotation = new Rot4(lowerRot);
              upper.Rotation = new Rot4(upperRot);
              Check(lower, Rot4.East, Rot4.South);
              Check(upper, Rot4.South, Rot4.East);
              continue;

              void Check(Thing thing, Rot4 rot, Rot4 rot2)
              {
                var expected = LegacyClearFor(testSettings, rot, rot2, thing);
                var actual = (bool)ClearFor.Invoke(null, [testSettings, rot, rot2, thing, true])!;
                Assert.AreEqual(expected, actual,
                  $"blocker={blocker}, roofed={roofed}, force={force}, rotations={lowerRot},{upperRot}, rot={rot}");
              }
            }
          }
        }
        finally
        {
          map.roofGrid.SetRoof(gap, previousRoof);
          if (obstacle is { Destroyed: false }) obstacle.Destroy();
        }
      }
    }
    finally
    {
      if (hadSettings) settings[ThingDefOf.Wall.defName] = previousSettings;
      else settings.Remove(ThingDefOf.Wall.defName);
      foreach (var wall in walls)
        if (!wall.Destroyed) wall.Destroy();
    }
  }

  private static bool LegacyClearFor(MeshSettings settings, Rot4 rot, Rot4 rot2, Thing thing)
  {
    if (settings.forceDent && thing.Rotation == rot || settings.forceDentOpposite && thing.Rotation == rot.Opposite)
      return false;
    var pos = thing.Position + rot.AsIntVec3;
    var map = thing.Map;
    if (!pos.InBounds(map)) return false;
    if (ModsConfig.OdysseyActive)
    {
      var terrain = map.terrainGrid.FoundationAt(pos);
      var substructure = terrain is { IsSubstructure: true };
      terrain = map.terrainGrid.FoundationAt(thing.Position);
      if (substructure != terrain is { IsSubstructure: true }) return true;
    }

    var other = (pos + rot2.Opposite.FacingCell).GetEdificeSafe(map);
    if (other is not null &&
        NanameWalls.Mod.originalDefs.TryGetValue(other.def, out var originalDef) &&
        NanameWalls.Mod.Settings.meshSettings.TryGetValue(originalDef.defName, out var otherSettings) &&
        (otherSettings.forceDent && other.Rotation == rot2 ||
         otherSettings.forceDentOpposite && other.Rotation == rot2.Opposite))
      return false;
    if (pos.GetEdifice(map) is not null) return false;
    return !pos.GetThingList(map).Any(t => t.def.building is { isAttachment: true } &&
      (t.Rotation == rot.Opposite || t.Rotation == rot2.Opposite));
  }

  private static void ObserveFinalize(Thing thing, object __5, bool finishPrint)
  {
    if (thing == observed && finishPrint) Finalized.Add(__5.ToString());
  }
}

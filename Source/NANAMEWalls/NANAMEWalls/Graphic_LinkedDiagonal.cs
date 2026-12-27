using RimWorld;
using UnityEngine;
using Verse;
using static NanameWalls.MeshSettings.SettingItem;
using static NanameWalls.ModCompat;

namespace NanameWalls;

[StaticConstructorOnStartup]
public class Graphic_LinkedDiagonal(Graphic subGraphic) : Graphic_LinkedCornerFiller(subGraphic)
{
  private static readonly Dictionary<Material, Material> materialCache = [];
  private const float AltitudeOffset = 0.015f;
  private static readonly int[] TrisIndex = [0, 1, 2, 0, 2, 3];
  private static readonly int[] TrisIndexFlipped = [0, 2, 1, 0, 3, 2];
  private static Material Bottom;
  static Graphic_LinkedDiagonal()
  {
    if (!ModsConfig.OdysseyActive) return;
    LongEventHandler.ExecuteWhenFinished(() =>
    {
      Bottom = new Material(
        MaterialPool.MatFrom("Terrain/Surfaces/Substructure/SubstructureProps_Bottom", ShaderDatabase.CutoutFlying))
        {
          renderQueue = 2899
        };
    });
  }
  
  private static readonly Vector3[] SubstructureBottomUVs =
  [
    new(0f, 0f),
    new(0f, 1f),
    new(1f, 1f),
    new(1f, 0f)
  ];

  private static readonly Vector3[] SubstructureBottomVerts =
  [
    new(0.5f, 0f, -1.5f),
    new(0.5f, 0f, -0.5f),
    new(1.5f, 0f, 0.5f),
    new(1.5f, 0f, -0.5f),
  ];

  private static readonly Vector2[] CornerFillerUVs =
  [
    new(0.5f, 0.6f),
    new(0.5f, 0.6f),
    new(0.5f, 0.6f),
    new(0.5f, 0.6f)
  ];

  private static readonly Color32[] DefaultColors =
  [
    new(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue),
    new(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue),
    new(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue),
    new(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue)
  ];

  protected Diagonals diagonalFlag;

  public const int LinkerNumber = 217;

  public const LinkDrawerType LinkDrawerType = (LinkDrawerType)LinkerNumber;

  [Obsolete("Changed to a constant.")] public static LinkDrawerType LinkerTypeStatic => (LinkDrawerType)LinkerNumber;

  public override LinkDrawerType LinkerType => (LinkDrawerType)LinkerNumber;

  public override Graphic GetColoredVersion(Shader newShader, Color newColor, Color newColorTwo)
  {
    return new Graphic_LinkedDiagonal(subGraphic.GetColoredVersion(newShader, newColor, newColorTwo))
    {
      data = data
    };
  }

  public override bool ShouldLinkWith(IntVec3 c, Thing parent)
  {
    return ShouldLinkWith(c, parent, true);
  }

  public bool ShouldLinkWith(IntVec3 c, Thing parent, bool linkWithNormal = true)
  {
    var flag = base.ShouldLinkWith(c, parent);
    if (VehicleMapFramework.Active)
    {
      var offset = c - parent.Position;
      var rotated = offset.RotatedBy(VehicleMapFramework.RotForPrintCounter());
      c = rotated + parent.Position;
    }

    var map = parent.Map;
    var edifice = c.GetEdificeSafe(map);
    if (edifice is null)
      return flag;
    if (!linkWithNormal &&
        !NanameWalls.Mod.originalDefs.ContainsKey(edifice.def.IsBlueprint
          ? edifice.def.entityDefToBuild as ThingDef ?? edifice.def
          : edifice.def))
    {
      return false;
    }

    if (NanameWalls.Mod.Settings.linkWithDifferentWall)
    {
      return flag;
    }

    return flag && edifice.def == parent.def && edifice.Stuff == parent.Stuff;
  }

  protected override Material LinkedDrawMatFrom(Thing parent, IntVec3 cell)
  {
    var entityDef = parent.def.IsBlueprint ? parent.def.entityDefToBuild as ThingDef ?? parent.def : parent.def;
    var originalDef = NanameWalls.Mod.originalDefs.GetValueOrDefault(entityDef, entityDef);
    var defName = originalDef.defName;
    if (!NanameWalls.Mod.Settings.meshSettings.TryGetValue(defName, out var settings))
    {
      settings = NanameWalls.Mod.Settings.meshSettings[defName] = MeshSettings.DeepCopyDefaultFor(entityDef);
    }

    if (settings.noChangeLinkState || ReGrowth.Active && ReGrowth.printingSnow())
    {
      return base.LinkedDrawMatFrom(parent, cell);
    }

    var context = new DrawingContext(this, parent, settings, cell);
    var linkDirections = (LinkDirections)WallDrawing.AtlasMask(ref context, diagonalFlag, false);
    return MaterialAtlasPool.SubMaterialFromAtlas(subGraphic.MatSingleFor(parent), linkDirections);
  }

  internal struct DrawingContext(Graphic_LinkedDiagonal graphic, Thing thing, MeshSettings settings, IntVec3 cell)
    : IWallDrawingContext
  {
    private static readonly IntVec3[] Offsets =
    [
      IntVec3.North, IntVec3.East, IntVec3.South, IntVec3.West,
      IntVec3.NorthEast, IntVec3.NorthWest, IntVec3.SouthEast, IntVec3.SouthWest
    ];
    private int queried;
    private int linked;

    public bool AllowV => settings.allowVShaped;

    public bool Has(int direction)
    {
      var bit = 1 << direction;
      if ((queried & bit) != 0) return (linked & bit) != 0;
      var far = direction >= WallDrawing.Far;
      var offset = far ? Offsets[direction - WallDrawing.Far] * 2 : Offsets[direction];
      var origin = direction < WallDrawing.NE ? cell : thing.Position;
      if (direction < WallDrawing.NE
            ? graphic.ShouldLinkWith(origin + offset, thing)
            : graphic.ShouldLinkWith(origin + offset, thing, false)) linked |= bit;
      queried |= bit;
      return (linked & bit) != 0;
    }

    public bool Other(int direction)
    {
      var other = (thing.Position + Offsets[direction]).GetEdificeSafe(thing.Map);
      return other is not null && (other.def != thing.def || other.Stuff != thing.Stuff);
    }

    public bool Clear(int direction, int diagonal, bool automaticAllowed)
    {
      var rot = new Rot4(direction);
      var rot2 = new Rot4(WallDrawing.OtherDirection(direction, diagonal));
      return ClearFor(settings, rot, rot2, thing, automaticAllowed);
    }

    public bool Automatic(int diagonal)
    {
      var offset = Offsets[diagonal];
      if (VehicleMapFramework.Active) offset = offset.RotatedBy(VehicleMapFramework.RotForPrintCounter());
      var otherPos = thing.Position + offset;
      return ModeBetween(thing, otherPos, otherPos.GetEdificeSafe(thing.Map)) == ConnectionMode.Automatic;
    }
  }

  private Material GetMaterial(Thing thing, UVSource source)
  {
    var baseMat = source == UVSource.Whole
      ? subGraphic.MatSingleFor(thing)
      : MaterialAtlasPool.SubMaterialFromAtlas(subGraphic.MatSingleFor(thing), (LinkDirections)source);
    if (materialCache.TryGetValue(baseMat, out var mat))
    {
      return mat;
    }

    mat = new Material(baseMat);
    // ZWriteがOffであろう半透明シェーダーのキューの場合はいっこ後にしとく
    if (mat.renderQueue >= 3000)
    {
      mat.renderQueue++;
    }

    materialCache[baseMat] = mat;
    return mat;
  }

  private static bool ClearFor(MeshSettings settings, Rot4 rot, Rot4 rot2, Thing thing, bool automaticAllowed = true)
  {
    if (VehicleMapFramework.Active)
    {
      var rotForPrintCounter = VehicleMapFramework.RotForPrintCounter();
      rot.AsInt += rotForPrintCounter.AsInt;
      rot2.AsInt += rotForPrintCounter.AsInt;
    }

    return WallDrawing.ClearFor(new MapClearContext(settings, rot, rot2, thing), automaticAllowed);
  }

  private readonly struct MapClearContext(MeshSettings settings, Rot4 rot, Rot4 rot2, Thing thing)
    : IWallClearContext
  {
    private IntVec3 Pos => thing.Position + rot.AsIntVec3;
    private IntVec3 OtherPos => Pos + rot2.Opposite.FacingCell;
    public bool InBounds => Pos.InBounds(thing.Map);
    public ConnectionMode Mode => ModeBetween(thing, OtherPos, OtherPos.GetEdificeSafe(thing.Map));
    public bool North => Pos.z != Math.Max(thing.Position.z, OtherPos.z);
    public bool ForcedDent => settings.forceDent && thing.Rotation == rot ||
                              settings.forceDentOpposite && thing.Rotation == rot.Opposite;

    // Substructure edges do not dent because their props cannot be drawn correctly.
    public bool SubstructureBoundary => ModsConfig.OdysseyActive &&
      (thing.Map.terrainGrid.FoundationAt(Pos) is { IsSubstructure: true }) !=
      (thing.Map.terrainGrid.FoundationAt(thing.Position) is { IsSubstructure: true });

    public bool OtherForcedDent
    {
      get
      {
        var other = OtherPos.GetEdificeSafe(thing.Map);
        return other is not null &&
               NanameWalls.Mod.originalDefs.TryGetValue(other.def, out var originalDef) &&
               NanameWalls.Mod.Settings.meshSettings.TryGetValue(originalDef.defName, out var otherSettings) &&
               (otherSettings.forceDent && other.Rotation == rot2 ||
                otherSettings.forceDentOpposite && other.Rotation == rot2.Opposite);
      }
    }

    public bool Roofed => Pos.Roofed(thing.Map);
    public bool Blocked
    {
      get
      {
        if (Pos.GetEdifice(thing.Map) is not null) return true;
        var opposite = rot.Opposite;
        var opposite2 = rot2.Opposite;
        foreach (var attachment in Pos.GetThingList(thing.Map))
          if (attachment.def.building is { isAttachment: true } &&
              (attachment.Rotation == opposite || attachment.Rotation == opposite2)) return true;
        return false;
      }
    }
  }

  private static ConnectionMode ModeBetween(Thing thing, IntVec3 otherPos, Thing other)
  {
    var lower = otherPos.z > thing.Position.z ? thing : other;
    var upperPos = otherPos.z > thing.Position.z ? otherPos : thing.Position;
    return lower?.TryGetComp<CompNanameWall>()?.ModeFor(upperPos.x > lower.Position.x) ?? ConnectionMode.Automatic;
  }

  public override void Print(SectionLayer layer, Thing thing, float extraRotation)
  {
    var maskLayer = layer as SectionLayer_DiagonalIndoorMask;
    var entityDef = thing.def.IsBlueprint ? thing.def.entityDefToBuild as ThingDef ?? thing.def : thing.def;
    var originalDef = NanameWalls.Mod.originalDefs.GetValueOrDefault(entityDef, entityDef);
    var defName = originalDef.defName;
    MeshSettings settings;
    if (ReGrowth.Active && ReGrowth.printingSnow())
    {
	    settings = MeshSettings.DefaultSettingsFor(ReGrowth.SnowSettings);
    }
    else if (!NanameWalls.Mod.Settings.meshSettings.TryGetValue(defName, out settings))
    {
      settings = NanameWalls.Mod.Settings.meshSettings[defName] = MeshSettings.DeepCopyDefaultFor(entityDef);
    }

    var pos = thing.Position;
    var context = new DrawingContext(this, thing, settings, pos);
    var north = context.Has(WallDrawing.N);
    var east = context.Has(WallDrawing.E);
    var west = context.Has(WallDrawing.W);
    var south = context.Has(WallDrawing.S);
    var flag = WallDrawing.Flags(ref context);
    diagonalFlag = flag;

    var center = thing.TrueCenter().WithYOffset(AltitudeOffset);

    // Original printing
    var anyLinked = north || south || east || west;
    var halfLinked = !north && !south && east ^ west;
    var cornerFiller = originalDef.graphicData?.linkType == LinkDrawerType.CornerFiller;
    if (maskLayer is null && (!settings.skipOriginalPrint || anyLinked && !halfLinked))
    {
      if (OpenTheWindows.Active && thing.def.thingClass.SameOrSubclassOf(OpenTheWindows.Building_Window))
      {
        subGraphic.Print(layer, thing, extraRotation);
      }
      else if (cornerFiller)
      {
        base.Print(layer, thing, extraRotation);
      }
      else
      {
        var material = LinkedDrawMatFrom(thing, thing.Position);
        Printer_Plane.PrintPlane(layer, thing.TrueCenter(), new Vector2(1f, 1f), material, extraRotation);
        ShadowGraphic?.Print(layer, thing, 0f);
      }
    }

    var plan = WallDrawing.GetPlan(ref context, flag);
    if (maskLayer is null && plan.HalfLinked)
      PrintConditional(layer, thing, settings, center, extraRotation, plan.East, Condition.HalfLinked, null);
    if (maskLayer is null && !plan.AnyLinked)
      PrintConditional(layer, thing, settings, center, extraRotation, false, Condition.NoLinked, null);
    if ((plan.Others & Diagonals.NorthEast) != 0 &&
        (maskLayer is null || maskLayer.IsIndoorWall(pos + IntVec3.NorthEast)))
      PrintConditional(layer, thing, settings, center, extraRotation, false, Condition.LinkedOther, maskLayer);
    if ((plan.Others & Diagonals.NorthWest) != 0 &&
        (maskLayer is null || maskLayer.IsIndoorWall(pos + IntVec3.NorthWest)))
      PrintConditional(layer, thing, settings, center, extraRotation, true, Condition.LinkedOther, maskLayer);
    if ((plan.Others & Diagonals.SouthEast) != 0 &&
        (maskLayer is null || maskLayer.IsIndoorWall(pos + IntVec3.SouthEast)))
      PrintConditional(layer, thing, settings, center + new Vector3(1f, 0f, -1f), extraRotation, true,
        Condition.LinkedOther, maskLayer);
    if ((plan.Others & Diagonals.SouthWest) != 0 &&
        (maskLayer is null || maskLayer.IsIndoorWall(pos + IntVec3.SouthWest)))
      PrintConditional(layer, thing, settings, center + new Vector3(-1f, 0f, -1f), extraRotation, false,
        Condition.LinkedOther, maskLayer);
    for (var i = 0; i < 4; i++)
    {
      var direction = (Diagonals)(1 << i);
      if ((flag & direction) != 0)
        PrintDiagonal(layer, thing, settings, center, extraRotation, direction, false, maskLayer);
    }
    foreach (var direction in WallDrawing.FinalizeOrder)
      if ((plan.Finish & direction) != Diagonals.None)
        PrintDiagonal(layer, thing, settings, center, extraRotation, direction, true, maskLayer);

    if (maskLayer is not null) return;

    // Substructure props
    var terrGrid = thing.Map.terrainGrid;
    if (NanameWalls.Mod.Settings.renderSubstructure &&
        ModsConfig.OdysseyActive &&
        terrGrid.FoundationAt(pos) is { IsSubstructure: true })
    {
      if ((flag & Diagonals.SouthEast) > Diagonals.None &&
          terrGrid.FoundationAt(pos + IntVec3.NorthEast) is { IsSubstructure: true } &&
          terrGrid.FoundationAt(pos + IntVec3.East) is not { IsSubstructure: true })
      {
        PrintSubstructureBottom(layer, center, false, extraRotation);
      }

      if ((flag & Diagonals.SouthWest) > Diagonals.None &&
          terrGrid.FoundationAt(pos + IntVec3.NorthWest) is { IsSubstructure: true } &&
          terrGrid.FoundationAt(pos + IntVec3.West) is not { IsSubstructure: true })
      {
        PrintSubstructureBottom(layer, center, true, extraRotation);
      }
    }

    if (!cornerFiller) return;

    // CornerFillers
    var mat = GetMaterial(thing, UVSource.None);
    if (north)
    {
      if ((flag & Diagonals.SouthEast) > Diagonals.None)
      {
        Printer_Plane.PrintPlane(layer, center + new Vector3(0.4f, 0f, 0.75f).RotatedBy(extraRotation),
          Vector2.one * 0.75f, mat, extraRotation, false, CornerFillerUVs);
      }

      if ((flag & Diagonals.SouthWest) > Diagonals.None)
      {
        Printer_Plane.PrintPlane(layer, center + new Vector3(-0.4f, 0f, 0.75f).RotatedBy(extraRotation),
          Vector2.one * 0.75f, mat, extraRotation, false, CornerFillerUVs);
      }
    }

    if (east && (flag & Diagonals.NorthWest) > Diagonals.None)
    {
      Printer_Plane.PrintPlane(layer, center + new Vector3(0.55f, 0f, 0.5f).RotatedBy(extraRotation),
        Vector2.one * 0.75f, mat, extraRotation, false, CornerFillerUVs);
      Printer_Plane.PrintPlane(layer, center + new Vector3(0.75f, 0f, 0.75f).RotatedBy(extraRotation),
        Vector2.one * 0.5f, mat, extraRotation, false, CornerFillerUVs);
    }

    if (west && (flag & Diagonals.NorthEast) > Diagonals.None)
    {
      Printer_Plane.PrintPlane(layer, center + new Vector3(-0.55f, 0f, 0.5f).RotatedBy(extraRotation),
        Vector2.one * 0.75f, mat, extraRotation, false, CornerFillerUVs);
      Printer_Plane.PrintPlane(layer, center + new Vector3(-0.75f, 0f, 0.75f).RotatedBy(extraRotation),
        Vector2.one * 0.5f, mat, extraRotation, false, CornerFillerUVs);
    }
  }

  private void PrintConditional(SectionLayer layer, Thing thing, MeshSettings settings, Vector3 center,
    float extraRotation, bool flipped, Condition condition, SectionLayer_DiagonalIndoorMask maskLayer)
  {
    var index = flipped ? TrisIndexFlipped : TrisIndex;

    foreach (var vertsItem in settings.settingItems.Values)
    {
      if (!vertsItem.visible || vertsItem.condition != condition ||
          !settings.settingItems.TryGetValue(vertsItem.link, out var linkUVs)) continue;

      var mat = maskLayer is not null ? MatBases.IndoorMask : GetMaterial(thing, linkUVs.source);
      var subMesh = layer.GetSubMesh(mat);
      var count = subMesh.verts.Count;
      var count2 = count;
      var verts = vertsItem.vectors;
      var uvs = linkUVs.vectors;
      var repeat = RepeatCount(settings, vertsItem.label);

      for (var i = 0; i < repeat; i++)
      {
        var num = i / (float)repeat;
        var num2 = (i + 1) / (float)repeat;
        subMesh.verts.Add(verts[0] + (verts[3] - verts[0]) * num);
        subMesh.verts.Add(verts[1] + (verts[2] - verts[1]) * num);
        subMesh.verts.Add(verts[1] + (verts[2] - verts[1]) * num2);
        subMesh.verts.Add(verts[0] + (verts[3] - verts[0]) * num2);
        if (maskLayer is null)
        {
          subMesh.uvs.AddRange(uvs);
          subMesh.colors.AddRange(DefaultColors);
        }

        for (var j = 0; j < 6; j++)
        {
          subMesh.tris.Add(count2 + index[j]);
        }

        count2 += 4;
      }

      FinalizeVerts(subMesh, count, center, flipped, extraRotation);
      maskLayer?.ProjectAndDebug(subMesh, count);
    }
  }

  private void PrintDiagonal(SectionLayer layer, Thing thing, MeshSettings settings, Vector3 center,
    float extraRotation, Diagonals direction, bool finishPrint, SectionLayer_DiagonalIndoorMask maskLayer)
  {
    if (maskLayer is not null)
    {
      var offset = direction is Diagonals.SouthEast or Diagonals.NorthWest
        ? IntVec3.NorthEast
        : IntVec3.NorthWest;
      if (VehicleMapFramework.Active) offset = offset.RotatedBy(VehicleMapFramework.RotForPrintCounter());
      if (!maskLayer.IsIndoorWall(thing.Position + offset)) return;
    }

    var flipped = WallDrawing.Flipped(direction);
    var index = flipped ? TrisIndexFlipped : TrisIndex;

    var vertsDirection = WallDrawing.DiagonalCondition(direction, finishPrint);
    foreach (var vertsItem in settings.settingItems.Values)
    {
      if (!vertsItem.visible || vertsItem.condition != vertsDirection ||
          !settings.settingItems.TryGetValue(vertsItem.link, out var linkUVs)) continue;

      var mat = maskLayer is not null ? MatBases.IndoorMask : GetMaterial(thing, linkUVs.source);
      var subMesh = layer.GetSubMesh(mat);
      var count = subMesh.verts.Count;
      var count2 = count;
      var verts = vertsItem.vectors;
      var uvs = linkUVs.vectors;
      var repeat = RepeatCount(settings, vertsItem.label);

      for (var i = 0; i < repeat; i++)
      {
        var num = i / (float)repeat;
        var num2 = (i + 1) / (float)repeat;
        subMesh.verts.Add(verts[0] + (verts[3] - verts[0]) * num);
        subMesh.verts.Add(verts[1] + (verts[2] - verts[1]) * num);
        subMesh.verts.Add(verts[1] + (verts[2] - verts[1]) * num2);
        subMesh.verts.Add(verts[0] + (verts[3] - verts[0]) * num2);
        if (maskLayer is null)
        {
          subMesh.uvs.AddRange(uvs);
          subMesh.colors.AddRange(DefaultColors);
        }
        for (var j = 0; j < 6; j++)
        {
          subMesh.tris.Add(count2 + index[j]);
        }

        count2 += 4;
      }

      FinalizeVerts(subMesh, count, center, flipped, extraRotation);
      maskLayer?.ProjectAndDebug(subMesh, count);
    }
  }

  private static void PrintSubstructureBottom(SectionLayer layer, Vector3 center, bool flipped, float extraRotation)
  {
    var index = flipped ? TrisIndexFlipped : TrisIndex;
    var subMesh = layer.GetSubMesh(Bottom);
    var count = subMesh.verts.Count;

    subMesh.verts.AddRange(SubstructureBottomVerts);
    subMesh.uvs.AddRange(SubstructureBottomUVs);
    subMesh.colors.AddRange(DefaultColors);
    for (var i = 0; i < 6; i++)
    {
      subMesh.tris.Add(count + index[i]);
    }

    FinalizeVerts(subMesh, count, center, flipped, extraRotation);
    var altitude = AltitudeLayer.TerrainScatter.AltitudeFor(0.1f);
    subMesh.verts[count] = subMesh.verts[count].WithY(altitude);
    subMesh.verts[count + 1] = subMesh.verts[count + 1].WithY(altitude);
    subMesh.verts[count + 2] = subMesh.verts[count + 2].WithY(altitude);
    subMesh.verts[count + 3] = subMesh.verts[count + 3].WithY(altitude);
  }

  private static int RepeatCount(MeshSettings settings, string link)
  {
    foreach (var item in settings.settingItems.Values)
    {
      if (item.link == link)
      {
        return item.repeat;
      }
    }

    return 1;
  }

  private static void FinalizeVerts(LayerSubMesh subMesh, int skip, Vector3 center, bool flipped, float rot)
  {
    for (var i = skip; i < subMesh.verts.Count; i++)
    {
      var vert = subMesh.verts[i];
      if (rot != 0)
      {
        vert = vert.RotatedBy(flipped ? -rot : rot);
      }

      if (flipped)
      {
        vert.x = -vert.x;
      }

      vert += center;
      if (ReGrowth.Active && ReGrowth.printingSnow())
      {
	      vert.y += 0.18f;
      }
      subMesh.verts[i] = vert;
    }
  }

  [Flags]
  protected internal enum Diagonals
  {
    None = 0,
    NorthEast = 1 << 0,
    NorthWest = 1 << 1,
    SouthEast = 1 << 2,
    SouthWest = 1 << 3,
    NoFinalize = 1 << 4
  }
}
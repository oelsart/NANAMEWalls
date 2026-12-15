using System.Reflection.Emit;
using HarmonyLib;
using JetBrains.Annotations;
using RimWorld;
using UnityEngine;
using Verse;

namespace NanameWalls;

[PublicAPI]
[StaticConstructorOnStartup]
public class NanameWalls : Mod
{
  public static NanameWalls Mod { get; private set; }

  public Settings Settings { get; private set; }

  internal Harmony Harmony { get; private set; }

  public const string Suffix = "_NAWDiagonal";

  public readonly HashSet<DesignationCategoryDef> designationCategories = [];

  public readonly HashSet<ThingCategoryDef> thingCategories = [];

  public readonly Dictionary<ThingDef, ThingDef> originalDefs = [];

  public readonly Dictionary<ThingDef, ThingDef> nanameWalls = [];

  private readonly List<TabRecord> tabs = [];

  private readonly List<SettingsTabDrawer> tabDrawers = [];

  public Thing selThing;

  public ThingDef selDef;

  internal SettingsTabDrawer CurrentTab { get; set; }

  public NanameWalls(ModContentPack content) : base(content)
  {
    Mod = this;
    MeshSettings.Init();
    Settings = GetSettings<Settings>();
    Harmony = new Harmony("OELS.NanameWalls");
    Harmony.Patch(
      AccessTools.Method(typeof(GraphicUtility), nameof(GraphicUtility.WrapLinked)),
      prefix: ((Delegate)Patch_GraphicUtility_WrapLinked.Prefix).Method);
    Harmony.Patch(
      AccessTools.Method(typeof(LinkGrid), nameof(LinkGrid.Notify_LinkerCreatedOrDestroyed)),
      postfix: ((Delegate)Patch_LinkGrid_Notify_LinkerCreatedOrDestroyed.Postfix).Method);
    if (ModCompat.ReGrowth.Active)
		{
			Harmony.Patch(
				AccessTools.Method("ReGrowthCore.WallSnowManager:GetSnowOverlayGraphic"),
				transpiler: ((Delegate)Patch_WallSnowManager_GetSnowOverlayGraphic.Transpiler).Method);
		}
  }
  
  public void ReloadSettings()
  {
	  AccessTools.Field(typeof(Mod), "modSettings")?.SetValue(this, null);
    Settings = GetSettings<Settings>();
  }

  public override string SettingsCategory()
  {
    if (CurrentTab == null)
    {
      InitializeTabs();
    }

    return tabDrawers.Count != 0 ? "NANAME Walls" : "";
  }

  public override void WriteSettings()
  {
    base.WriteSettings();
    tabDrawers.Do(tab => tab.PreClose());
  }

  private void InitializeTabs()
  {
    tabs.Clear();
    tabDrawers.AddRange(typeof(SettingsTabDrawer).AllSubclassesNonAbstract()
      .Select(Activator.CreateInstance).Cast<SettingsTabDrawer>()
      .OrderBy(tab => tab.Index));
    CurrentTab = tabDrawers.FirstOrDefault();
    tabs.AddRange(tabDrawers.Select(tab => new TabRecord(tab.Label, () => CurrentTab = tab, () => CurrentTab == tab)));
  }

  public override void DoSettingsWindowContents(Rect inRect)
  {
    if (CurrentTab == null)
    {
      InitializeTabs();
    }

    base.DoSettingsWindowContents(inRect);
    var rect = new Rect(inRect.x, inRect.y + TabDrawer.TabHeight, inRect.width, inRect.height - TabDrawer.TabHeight);
    Widgets.DrawMenuSection(rect);
    TabDrawer.DrawTabs(rect, tabs);
    CurrentTab?.Draw(rect.ContractedBy(5f));
  }
}

public static class Patch_GraphicUtility_WrapLinked
{
  public static bool Prefix(Graphic subGraphic, LinkDrawerType linkDrawerType, ref Graphic_Linked __result)
  {
    if (linkDrawerType != Graphic_LinkedDiagonal.LinkDrawerType) return true;
    __result = new Graphic_LinkedDiagonal(subGraphic);
    return false;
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

public static class Patch_WallSnowManager_GetSnowOverlayGraphic
{
	public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		foreach (var instruction in instructions)
		{
			if (instruction.LoadsConstant(LinkDrawerType.CornerFiller))
			{
				instruction.opcode = OpCodes.Ldc_I4_S;
				instruction.operand = Graphic_LinkedDiagonal.LinkerNumber;
			}

			yield return instruction;
		}
	}
}
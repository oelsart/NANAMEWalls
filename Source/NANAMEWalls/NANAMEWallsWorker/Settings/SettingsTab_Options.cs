using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace NanameWalls;

internal class SettingsTab_Options : SettingsTabDrawer
{
	public override int Index => 1;

	public override string Label => "NAW.Settings.Options".Translate();

	protected override bool DrawDefaultButton => true;

	protected override void ResetSettings()
	{
		NanameWalls.Mod.Settings.groupNanameWalls = Settings.Default.groupNanameWalls;
		base.ResetSettings();
	}

	public override void Draw(Rect inRect)
	{
		base.Draw(inRect);
		var listing_Standard = new Listing_Standard();
		listing_Standard.Begin(inRect);
		listing_Standard.CheckboxLabeled("NAW.Settings.GroupNanameWalls".Translate(),
			ref NanameWalls.Mod.Settings.groupNanameWalls);
		listing_Standard.CheckboxLabeled("NAW.Settings.LinkWithDifferentWall".Translate(),
			ref NanameWalls.Mod.Settings.linkWithDifferentWall);
		listing_Standard.CheckboxLabeled("NAW.Settings.RenderSubstructure".Translate(),
			ref NanameWalls.Mod.Settings.renderSubstructure);
		if (listing_Standard.ButtonText("NAW.Settings.ReloadDefaultSettings".Translate(), widthPct: 0.3f))
		{
			ReloadDefaultSettings();
		}

		listing_Standard.End();
	}

	private static void ReloadDefaultSettings()
	{
		MeshSettings.Init();
		NanameWalls.Mod.ReloadSettings();
		if (Current.Game is not null && Find.Selector?.SingleSelectedThing is { } thing)
			thing.DirtyMapMesh(thing.Map);
		SoundDefOf.Click.PlayOneShotOnCamera();
	}
}
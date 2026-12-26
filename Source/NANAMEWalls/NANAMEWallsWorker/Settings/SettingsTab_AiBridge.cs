using RimWorld;
using UnityEngine;
using Verse;

namespace NanameWalls;

internal class SettingsTab_AiBridge : SettingsTabDrawer
{
	private const float PreviewHeight = 220f;
	private const float PreviewGap = 8f;
	private const float ProgressHeight = 16f;
	private const float ProgressWidthFraction = 0.25f;
	private const float ProgressMaxWidth = 80f;
	private const float ProgressSpeed = 120f;
	private static readonly Color ProgressBackgroundColor = new(0.12f, 0.12f, 0.12f, 1f);
	private static readonly Color ProgressColor = new(0.3f, 0.75f, 1f, 1f);
	private static readonly Color CompleteColor = new(0.4f, 0.9f, 0.4f, 1f);
	private static readonly AiBridgeService Service = new();

	public override int Index => 2;

	public override string Label => "NAW.AiBridge.Tab".Translate() + " (Experimental)";

	protected override bool DrawDefaultButton => false;

	protected bool Enabled { get; set; }
	
	protected string TargetDefName { get; set; }

	public override void Draw(Rect inRect)
	{
		if (Service.IsEnabled)
		{
			Enabled = true;
		}

		if (Enabled && !Service.IsEnabled && !TargetDefName.NullOrEmpty())
		{
			Service.TryRestore(TargetDefName);
		}

		if (Event.current.type == EventType.Repaint)
		{
			Service.Poll();
		}

		base.Draw(inRect);
		var listing = new Listing_Standard();
		listing.Begin(inRect);
		listing.Label("NAW.AiBridge.Instructions".Translate());

		var selectedDef = NanameWalls.Mod.selDef;
		if (selectedDef == null && !Enabled)
		{
			listing.Label("NAW.AiBridge.SelectWall".Translate());
			listing.End();
			return;
		}

		var enabled = Enabled;
		listing.CheckboxLabeled("NAW.AiBridge.Tab".Translate(), ref enabled);
		if (enabled != Enabled)
		{
			if (enabled)
			{
				if (selectedDef == null)
				{
					Messages.Message("NAW.AiBridge.SelectWall".Translate(),
						MessageTypeDefOf.RejectInput, false);
				}
				else
				{
					try
					{
						Service.Enable(selectedDef);
						TargetDefName = selectedDef.defName;
						Enabled = true;
					}
					catch (Exception ex)
					{
						Log.Error($"[NANAME Walls] Could not enable the AI Bridge: {ex}");
						Enabled = false;
						Service.Disable();
						Messages.Message("NAW.AiBridge.EnableError".Translate(), MessageTypeDefOf.RejectInput,
							false);
					}
				}
			}
			else
			{
				Enabled = false;
				Service.Disable();
			}
		}

		if (Enabled)
		{
			var sessionLoggingEnabled = Service.LoggingEnabled;
			listing.CheckboxLabeled("NAW.AiBridge.LoggingLabel".Translate(), ref sessionLoggingEnabled);
			if (sessionLoggingEnabled != Service.LoggingEnabled)
			{
				Service.SetLogging(sessionLoggingEnabled);
			}
			listing.Label("NAW.AiBridge.LoggingNote".Translate());
			if (Service.IsEnabled && Service.IsComplete)
			{
				var previousColor = GUI.color;
				GUI.color = CompleteColor;
				listing.Label("NAW.AiBridge.StatusComplete".Translate());
				GUI.color = previousColor;
			}
			else
			{
				listing.Label(Service.IsEnabled
					? "NAW.AiBridge.StatusOn".Translate()
					: "NAW.AiBridge.StatusWaiting".Translate());
			}
			if (Service.LoggingEnabled && listing.ButtonText("NAW.AiBridge.DebugCapture".Translate()))
			{
				Service.DebugCapture();
			}
			if (listing.ButtonText("NAW.AiBridge.CopyPrompt".Translate()))
			{
				GUIUtility.systemCopyBuffer = Service.GetPrompt();
				Messages.Message("NAW.AiBridge.PromptCopied".Translate(), MessageTypeDefOf.PositiveEvent, false);
			}
			if (Service.IsEnabled)
			{
				if (!Service.IsComplete) DrawProgressAnimation(listing);
				listing.Gap(PreviewGap);
				listing.Label("NAW.AiBridge.LatestPreview".Translate());
				if (Service.PreviewImage is { } previewImage)
				{
					Widgets.DrawTextureFitted(listing.GetRect(PreviewHeight), previewImage, 1f);
					if (!Service.PreviewStatus.NullOrEmpty())
					{
						listing.Label(Service.PreviewStatus);
					}
				}
				else
				{
					listing.Label("NAW.AiBridge.NoPreview".Translate());
				}
			}
		}

		listing.End();
	}

	private static void DrawProgressAnimation(Listing_Standard listing)
	{
		var rect = listing.GetRect(ProgressHeight);
		Widgets.DrawBoxSolid(rect, ProgressBackgroundColor);
		var segmentWidth = Mathf.Min(rect.width * ProgressWidthFraction, ProgressMaxWidth);
		var travel = rect.width - segmentWidth;
		if (travel <= 0f)
		{
			return;
		}

		var segmentX = Mathf.PingPong(Time.realtimeSinceStartup * ProgressSpeed, travel);
		Widgets.DrawBoxSolid(new Rect(rect.x + segmentX, rect.y, segmentWidth, rect.height), ProgressColor);
	}

	public override void PreClose()
	{
		Enabled = false;
		TargetDefName = null;
		Service.Disable();
	}
}
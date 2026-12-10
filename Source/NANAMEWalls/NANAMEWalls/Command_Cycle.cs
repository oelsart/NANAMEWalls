using UnityEngine;
using Verse;

namespace NanameWalls;

public class Command_Cycle : Command
{
  public Func<ConnectionMode> currentMode;
  public Action<ConnectionMode> setMode;
  public IReadOnlyList<Texture2D> icons;

  private const int ModeCount = (int)ConnectionMode.None + 1;

  public override string Desc => $"{defaultDesc}\n{"NAW.ConnectionModeCurrent".Translate()}: {$"NAW.ConnectionMode.{currentMode()}".Translate()}";

  public override void DrawIcon(Rect rect, Material buttonMat, GizmoRenderParms parms)
  {
    icon = icons[(int)currentMode()];
    base.DrawIcon(rect, buttonMat, parms);
  }

  public override void ProcessInput(Event ev)
  {
    base.ProcessInput(ev);
    setMode((ConnectionMode)(((int)currentMode() + 1) % ModeCount));
    icon = icons[(int)currentMode()];
  }

  public override bool InheritInteractionsFrom(Gizmo other)
  {
    return other is Command_Cycle command && command.currentMode() == currentMode();
  }
}

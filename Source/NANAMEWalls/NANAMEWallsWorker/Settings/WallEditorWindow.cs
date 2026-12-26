using UnityEngine;
using Verse;

namespace NanameWalls;

internal sealed class WallEditorWindow : Window
{
    private readonly SettingsTab_WallEditor editor;

    public override Vector2 InitialSize => new(1100f, 820f);

    internal WallEditorWindow(SettingsTab_WallEditor editor)
    {
        this.editor = editor;
        draggable = true;
        resizeable = true;
        doCloseX = true;
        closeOnClickedOutside = false;
        absorbInputAroundWindow = false;
    }

    public override void DoWindowContents(Rect inRect) => editor.DrawEditor(inRect);

    public override void PostClose()
    {
        base.PostClose();
        editor.WindowClosed();
    }
}

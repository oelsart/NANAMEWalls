using UnityEngine;
using Verse;
using static NanameWalls.MeshSettings;
using static NanameWalls.MeshSettings.SettingItem;

using NanameWalls;


namespace NanameWalls;

internal sealed class SettingsTab_WallEditor : SettingsTabDrawer
{
    public override int Index => 1;
    public override string Label => T("Tab");
    protected override bool DrawDefaultButton => false;


    private readonly int[] neighbors = new int[12];
    private readonly int[,] placement = new int[5, 5];
    private readonly ConnectionMode[] modes = new ConnectionMode[8];
    private bool roofed;
    private bool zoomAtlas;
    private int previewSpan = 3;
    private bool snap;
    private float gridStep = 0.125f;
    private string gridStepBuffer = "0.125";
    private bool windowOpen;
    private int rotation;
    private static readonly string[] Directions = ["N", "E", "S", "W", "NE", "NW", "SE", "SW"];
    private static readonly Color[] PointColors = [Color.red, Color.green, Color.cyan, Color.yellow];
    private ThingDef lastDef;
    private string selected;
    private int dragIndex = -1;
    private int dragPanel;
    private int preferredPoint;
    private Vector2 scroll;
    private Vector2 squareScroll;
    private bool categoriesChanged;
    private SquareCopy clipboard;
    private MeshSettings wallClipboard;
    private WallPreviewSimulation.Instance dragInstance;

    private sealed class SquareCopy
    {
        internal List<Vector3> Verts;
        internal List<Vector3> Uvs;
        internal UVSource Source;
        internal Condition Condition;
        internal bool Visible;
        internal int Repeat;
    }

    private static string T(string key) => ("NAW.VisualEditor." + key).Translate().ToString();

    public SettingsTab_WallEditor()
    {
        placement[3, 1] = 1;
    }

    public override void PreClose()
    {
        dragIndex = -1;
        if (categoriesChanged)
        {
            foreach (var category in NanameWalls.Mod.designationCategories) category.ResolveReferences();
            foreach (var category in NanameWalls.Mod.thingCategories) category.ResolveReferences();
            categoriesChanged = false;
        }
        NanameWalls.Mod.selThing = null;
    }

    public override void Draw(Rect rect)
    {
        var launch = new Rect(rect.x, rect.y, rect.width, 32f);
        if (Widgets.ButtonText(launch, T("OpenWindow")))
        {
            OpenWindow();
        }
        if (windowOpen)
        {
            Widgets.Label(new Rect(rect.x, rect.y + 40f, rect.width, 28f), T("WindowOpen"));
            return;
        }
        DrawEditor(new Rect(rect.x, rect.y + 40f, rect.width, rect.height - 40f));
    }

    internal void OpenWindow()
    {
        if (windowOpen) return;
        windowOpen = true;
        Find.WindowStack.Add(new WallEditorWindow(this));
    }
    internal void WindowClosed()
    {
        windowOpen = false;
        PreClose();
        NanameWalls.Mod.WriteSettings();
    }

    internal void DrawEditor(Rect rect)
    {
        var mod = NanameWalls.Mod;
        var row = new Rect(rect.x, rect.y, rect.width, 28f);
        if (Widgets.ButtonText(row.LeftPart(0.48f), mod.selDef?.LabelCap.ToString() ?? T("ChooseWall")))
        {
            var options = mod.nanameWalls.Keys.OrderBy(d => d.LabelCap.ToString())
                .Select(d => new FloatMenuOption(d.LabelCap, () =>
                {
                    mod.selDef = d;
                    mod.selThing = null;
                })).ToList();
            Find.WindowStack.Add(new FloatMenu(options));
        }
        if (mod.selDef == null) return;
        var def = mod.selDef;
        if (!mod.nanameWalls.ContainsKey(def)) return;
        if (lastDef != def)
        {
            lastDef = def;
            selected = null;
            dragIndex = -1;
        }
        if (!mod.Settings.meshSettings.TryGetValue(def.defName, out var settings))
            settings = mod.Settings.meshSettings[def.defName] = DeepCopyDefaultFor(def);

        var squares = settings.settingItems.Values.Where(i => i.type == SettingType.Verts).ToList();
        var item = squares.FirstOrDefault(i => i.label == selected) ?? squares.FirstOrDefault();
        selected = item?.label;
        var enabled = settings.enabled;
        Widgets.CheckboxLabeled(row.RightPart(0.48f), "NAW.Settings.EnableNaname".Translate(), ref enabled);
        if (enabled != settings.enabled)
        {
            settings.enabled = enabled;
            mod.nanameWalls[def].designationCategory = enabled ? def.designationCategory : null;
            categoriesChanged = true;
        }

        var wallRow = new Rect(rect.x, rect.y + 32f, rect.width, 28f);
        if (Widgets.ButtonText(wallRow.LeftPart(0.48f), T("CopyWall")))
            wallClipboard = CloneSettings(def, settings);
        var wasEnabled = GUI.enabled;
        GUI.enabled = wasEnabled && wallClipboard != null;
        if (Widgets.ButtonText(wallRow.RightPart(0.48f), T("PasteWall")))
        {
            Find.WindowStack.Add(new Dialog_Confirm(T("ConfirmWall"), () =>
            {
                var replacement = CloneSettings(def, wallClipboard);
                mod.Settings.meshSettings[def.defName] = replacement;
                mod.nanameWalls[def].designationCategory = replacement.enabled ? def.designationCategory : null;
                categoriesChanged = true;
                selected = null;
                dragIndex = -1;
            }));
        }
        GUI.enabled = wasEnabled;
        SyncPlacement();
        var body = new Rect(rect.x, rect.y + 66f, rect.width, Mathf.Max(1f, rect.height - 66f));
        var listWidth = Mathf.Clamp(body.width * 0.23f, 145f, 280f);
        var listRect = new Rect(body.x, body.y, listWidth, body.height);
        DrawSquareList(listRect, settings, squares, item);
        Widgets.DrawLineVertical(listRect.xMax + 4f, body.y, body.height);
        var editorRect = new Rect(listRect.xMax + 10f, body.y, Mathf.Max(1f, body.width - listWidth - 10f), body.height);
        var contentWidth = Mathf.Max(1f, editorRect.width - 20f);
        var size = Mathf.Clamp((contentWidth - 8f) / 2f, 100f, 900f);
        var gridCell = Mathf.Clamp(contentWidth / 5f, 16f, 55f);
        var view = new Rect(0f, 0f, contentWidth, size + 650f + gridCell * 5f);
        Widgets.BeginScrollView(editorRect, ref scroll, view);
        try { DrawContents(view, size, def, settings, squares, item); }
        finally { Widgets.EndScrollView(); }
    }

    private static List<SettingItem> DeleteGroup(MeshSettings settings, SettingItem square)
    {
        var group = new List<SettingItem> { square };
        group.AddRange(settings.settingItems.Values.Where(i => i.type == SettingType.Repeat && i.link == square.label));
        if (settings.settingItems.TryGetValue(square.link ?? "", out var uv) && uv.type == SettingType.UVs &&
            !settings.settingItems.Values.Any(i => i != square && i.type == SettingType.Verts && i.link == uv.label))
            group.Add(uv);
        return group;
    }

    private static Dictionary<string, string> RenameMap(MeshSettings settings, SettingItem square, string name)
    {
        var map = new Dictionary<string, string> { [square.label] = name + "Verts" };
        if (settings.settingItems.TryGetValue(square.link ?? "", out var uv) && uv.type == SettingType.UVs)
            map[uv.label] = name + "UVs";
        var repeats = settings.settingItems.Values.Where(i => i.type == SettingType.Repeat && i.link == square.label).ToList();
        for (var i = 0; i < repeats.Count; i++)
            map[repeats[i].label] = name + "Repeat" + (i == 0 ? "" : (i + 1).ToString());
        return map;
    }

    private static string ValidateRename(MeshSettings settings, SettingItem square, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return T("InvalidName");
        try
        {
            System.Xml.XmlConvert.VerifyNCName(name + "Verts");
            System.Xml.XmlConvert.VerifyNCName(name + "UVs");
        }
        catch (System.Xml.XmlException) { return T("InvalidName"); }
        var map = RenameMap(settings, square, name);
        if (map.Values.Distinct().Count() != map.Count ||
            map.Values.Any(n => settings.settingItems.ContainsKey(n) && !map.ContainsKey(n)))
            return T("NameInUse");
        return null;
    }

    private void RenameSquare(MeshSettings settings, SettingItem square, string name)
    {
        if (ValidateRename(settings, square, name) != null) return;
        var map = RenameMap(settings, square, name);
        var entries = map.Keys.Select(k => settings.settingItems[k]).ToList();
        foreach (var key in map.Keys) settings.settingItems.Remove(key);
        foreach (var entry in entries)
        {
            entry.label = map[entry.label];
            settings.settingItems.Add(entry.label, entry);
        }
        foreach (var entry in settings.settingItems.Values)
            if (entry.link != null && map.TryGetValue(entry.link, out var link)) entry.link = link;
        selected = square.label;
        dragIndex = -1;
    }

    private sealed class RenameSquareWindow : Window
    {
        private string name;
        private readonly Func<string, string> validate;
        private readonly Action<string> apply;
        public override Vector2 InitialSize => new(440f, 190f);

        internal RenameSquareWindow(string name, Func<string, string> validate, Action<string> apply)
        {
            this.name = name;
            this.validate = validate;
            this.apply = apply;
            doCloseX = true;
            forcePause = true;
            absorbInputAroundWindow = true;
        }

        public override void DoWindowContents(Rect rect)
        {
            Widgets.Label(new Rect(0f, 0f, rect.width, 26f), T("RenameBase"));
            name = Widgets.TextField(new Rect(0f, 28f, rect.width, 28f), name);
            var error = validate(name);
            Widgets.Label(new Rect(0f, 58f, rect.width, 26f), error ?? T("RenameHelp"));
            if (Widgets.ButtonText(new Rect(0f, 88f, rect.width / 2f - 3f, 30f), "Cancel".Translate())) Close();
            var enabled = GUI.enabled;
            GUI.enabled = enabled && error == null;
            if (Widgets.ButtonText(new Rect(rect.width / 2f + 3f, 88f, rect.width / 2f - 3f, 30f), T("Rename")))
            {
                apply(name);
                Close();
            }
            GUI.enabled = enabled;
        }
    }

    private void DrawSquareList(Rect rect, MeshSettings settings, List<SettingItem> squares, SettingItem item)
    {
        Widgets.Label(new Rect(rect.x, rect.y, rect.width, 26f), T("Squares"));
        var button = new Rect(rect.x, rect.y + 28f, rect.width, 26f);
        var wasEnabled = GUI.enabled;
        GUI.enabled = wasEnabled && item != null;
        if (Widgets.ButtonText(button, T("Copy"))) clipboard = Capture(settings, item);
        button.y += 28f;
        GUI.enabled = wasEnabled && clipboard != null && item != null;
        if (Widgets.ButtonText(button, T("Overwrite"))) Apply(settings, item, clipboard, false);
        button.y += 28f;
        GUI.enabled = wasEnabled && clipboard != null;
        if (Widgets.ButtonText(button, T("Add")))
        {
            var added = Apply(settings, null, clipboard, true);
            if (added != null) selected = added.label;
        }
        GUI.enabled = wasEnabled;
        button.y += 28f;
        GUI.enabled = wasEnabled && item != null;
        if (Widgets.ButtonText(button, T("Rename")))
        {
            var square = item;
            Find.WindowStack.Add(new RenameSquareWindow(square.label.EndsWith("Verts", StringComparison.Ordinal)
                    ? square.label.Substring(0, square.label.Length - 5) : square.label,
                name => ValidateRename(settings, square, name),
                name => RenameSquare(settings, square, name)));
        }
        button.y += 28f;
        if (Widgets.ButtonText(button, T("Delete")))
        {
            var square = item;
            var related = DeleteGroup(settings, square);
            Find.WindowStack.Add(new Dialog_Confirm(T("ConfirmDelete") + "\n" +
                string.Join(", ", related.Select(i => i.label)), () =>
            {
                foreach (var entry in related) settings.settingItems.Remove(entry.label);
                selected = null;
                dragIndex = -1;
            }));
        }
        GUI.enabled = wasEnabled;

        var active = WallPreviewSimulation.GetInstances(neighbors, settings.allowVShaped,
            settings.forceDent, settings.forceDentOpposite, rotation, modes, roofed).Select(i => i.Condition).ToHashSet();
        var outRect = new Rect(rect.x, button.y + 32f, rect.width, Mathf.Max(1f, rect.yMax - button.y - 32f));
        var view = new Rect(0f, 0f, Mathf.Max(1f, rect.width - 20f), squares.Count * 26f);
        Widgets.BeginScrollView(outRect, ref squareScroll, view);
        try
        {
            for (var i = 0; i < squares.Count; i++)
            {
                var square = squares[i];
                var r = new Rect(0f, i * 26f, view.width, 25f);
                var shown = square.visible && active.Contains(square.condition) &&
                    settings.settingItems.TryGetValue(square.link ?? "", out var linkedUv) &&
                    linkedUv.vectors is { Count: 4 } && square.vectors is { Count: 4 };
                if (shown) Widgets.DrawBoxSolid(r, new Color(0.18f, 0.38f, 0.24f));
                if (square == item) Widgets.DrawHighlightSelected(r);
                Widgets.LabelEllipses(r.ContractedBy(3f), (shown ? "● " : "– ") + square.label);
                if (Widgets.ButtonInvisible(r))
                {
                    selected = square.label;
                    dragIndex = -1;
                }
            }
        }
        finally { Widgets.EndScrollView(); }
    }

    private void DrawContents(Rect area, float size, ThingDef def, MeshSettings settings,
        List<SettingItem> squares, SettingItem item)
    {
        var row = new Rect(0f, 0f, area.width, 28f);
        Widgets.Label(row.LeftPart(0.48f), item?.label ?? T("ChooseSquare"));
        SettingItem uv = null;
        if (item != null) settings.settingItems.TryGetValue(item.link ?? "", out uv);
        if (uv?.type != SettingType.UVs) uv = null;
        if (item != null && Widgets.ButtonText(row.RightPart(0.48f), item.condition.ToString()))
            Find.WindowStack.Add(new FloatMenu(Enum.GetValues<Condition>().Where(c => c != Condition.None)
                .Select(c => new FloatMenuOption(c.ToString(), () => item.condition = c)).ToList()));

        if (item == null) return;

        row.y += 30f;
        var half = (area.width - 8f) / 2f;
        if (Widgets.ButtonText(new Rect(0f, row.y, half, 24f), T("Simulation") + " · " + previewSpan + "×" + previewSpan))
            previewSpan = previewSpan == 3 ? 5 : 3;
        Widgets.Label(new Rect(half + 8f, row.y, half, 24f), T("Texture"));
        row.y += 24f;
        var left = new Rect(0f, row.y, size, size);
        var right = new Rect(half + 8f, row.y, size, size);
        var graphic = def.graphicData?.Graphic;
        var mat = graphic is Graphic_Linked linked ? linked.SubGraphic?.MatSingle : graphic?.MatSingle;
        var instances = WallPreviewSimulation.GetInstances(neighbors, settings.allowVShaped,
            settings.forceDent, settings.forceDentOpposite, rotation, modes, roofed).ToList();
        var instance = instances.FirstOrDefault(i => i.Condition == item.condition);
        if (instance.Condition != item.condition)
            instance = new WallPreviewSimulation.Instance(item.condition, false);
        if (dragIndex >= 0 && dragPanel == 1) instance = dragInstance;
        DrawSimulation(left, mat, settings, item, uv, instances, instance);
        DrawTexture(right, mat, uv);
        HandleDrag(left, 1, item, uv, instance);
        HandleDrag(right, 2, item, uv, instance);

        row.y += size + 4f;
        Widgets.Label(new Rect(0f, row.y, 100f, 24f), T("Point"));
        for (var i = 0; i < 4; i++)
        {
            var r = new Rect(100f + i * 32f, row.y, 30f, 24f);
            if (preferredPoint == i) Widgets.DrawHighlightSelected(r);
            if (Widgets.ButtonText(r, (i + 1).ToString())) preferredPoint = i;
        }
        if (uv != null && Widgets.ButtonText(new Rect(half + 8f, row.y, half, 24f), T("Atlas") + ": " + uv.source))
            Find.WindowStack.Add(new FloatMenu(Enum.GetValues<UVSource>().Select(s =>
                new FloatMenuOption(s.ToString(), () => uv.source = s)).ToList()));

        row.y += 28f;
        if (Widgets.ButtonText(new Rect(0f, row.y, half, 26f), T("ZoomAtlas") + ": " + OnOff(zoomAtlas)))
            zoomAtlas = !zoomAtlas;
        if (Widgets.ButtonText(new Rect(half + 8f, row.y, half, 26f), T("Snap") + ": " + OnOff(snap)))
            snap = !snap;
        row.y += 30f;
        Widgets.Label(new Rect(0f, row.y, 100f, 26f), T("GridStep"));
        Widgets.TextFieldNumeric(new Rect(100f, row.y, 110f, 26f), ref gridStep, ref gridStepBuffer, 0.001f, 2f);
        row.y += 30f;
        Widgets.Label(new Rect(0f, row.y, area.width, 24f), T("Connections"));
        row.y += 24f;
        var cell = Mathf.Clamp(area.width / 5f, 16f, 55f);
        var gridX = (area.width - cell * 5f) / 2f;
        var offText = T("Off");
        var onText = T("On");
        var otherText = T("Other");
        for (var y = 0; y < 5; y++)
        for (var x = 0; x < 5; x++)
        {
            var r = new Rect(gridX + x * cell, row.y + y * cell, cell - 1f, cell - 1f);
            var dx = Math.Abs(x - 2);
            var dy = Math.Abs(y - 2);
            if (dx == 0 && dy == 0)
            {
                Widgets.DrawBoxSolid(r, new Color(0.22f, 0.45f, 0.65f));
                Widgets.Label(r, "●");
                continue;
            }
            // Only adjacent cells and the four cardinal cells at distance two affect Print.
            if (!(dx <= 1 && dy <= 1 || dx + dy == 2 && (dx == 0 || dy == 0))) continue;
            var state = placement[x, y];
            var oldColor = GUI.color;
            if (state != 0) GUI.color = state == 1 ? new Color(0.65f, 1f, 0.65f) : new Color(1f, 0.75f, 0.5f);
            var clicked = Widgets.ButtonText(r, state == 0 ? offText : state == 1 ? onText : otherText);
            GUI.color = oldColor;
            if (clicked) placement[x, y] = (state + 1) % 3;
        }
        row.y += cell * 5f + 4f;
        Widgets.Label(new Rect(0f, row.y, area.width, 24f), T("ConnectionHelp"));
        row.y += 28f;
        Widgets.Label(new Rect(0f, row.y, area.width, 24f), T("ConnectionModes"));
        row.y += 26f;
        for (var i = 4; i < 8; i++)
        {
            if (neighbors[i] == 0) continue;
            var index = i;
            var r = new Rect((i - 4) % 2 * (half + 8f), row.y + (i - 4) / 2 * 28f, half, 26f);
            if (Widgets.ButtonText(r, Directions[i] + " · " + modes[i]))
                Find.WindowStack.Add(new FloatMenu(Enum.GetValues<ConnectionMode>().Select(m =>
                    new FloatMenuOption(m.ToString(), () => modes[index] = m)).ToList()));
        }
        row.y += 58f;
        Widgets.CheckboxLabeled(new Rect(0f, row.y, half, 26f), T("Roofed"), ref roofed);
        if (Widgets.ButtonText(new Rect(half + 8f, row.y, half, 26f), T("Rotation") + ": " + Directions[rotation]))
            Find.WindowStack.Add(new FloatMenu(Enumerable.Range(0, 4).Select(i =>
                new FloatMenuOption(Directions[i], () => rotation = i)).ToList()));
        row.y += 30f;        var visible = item.visible;
        Widgets.CheckboxLabeled(new Rect(0f, row.y, half, 24f), T("Visible"), ref visible);
        item.visible = visible;
        var repeatItem = settings.settingItems.Values.FirstOrDefault(i => i.type == SettingType.Repeat && i.link == item.label);
        var repeat = repeatItem?.repeat ?? 1;
        Widgets.Label(new Rect(half + 8f, row.y, 90f, 24f), T("Repeat") + ": " + repeat);
        if (Widgets.ButtonText(new Rect(half + 100f, row.y, 26f, 24f), "−"))
            SetRepeat(settings, item, Math.Max(1, repeat - 1));
        if (Widgets.ButtonText(new Rect(half + 130f, row.y, 26f, 24f), "+"))
            SetRepeat(settings, item, Math.Min(9, repeat + 1));

        row.y += 28f;
        if (Widgets.ButtonText(new Rect(0f, row.y, area.width, 26f), T("LinkedUV") + ": " + item.link))
            Find.WindowStack.Add(new FloatMenu(settings.settingItems.Values.Where(i => i.type == SettingType.UVs)
                .Select(i => new FloatMenuOption(i.label, () => item.link = i.label)).ToList()));
        row.y += 30f;
        Widgets.CheckboxLabeled(new Rect(0f, row.y, half, 24f), "NAW.Settings.NoChangeLinkState".Translate(), ref settings.noChangeLinkState);
        Widgets.CheckboxLabeled(new Rect(half + 8f, row.y, half, 24f), "NAW.Settings.SkipOriginalPrint".Translate(), ref settings.skipOriginalPrint);
        row.y += 26f;
        Widgets.CheckboxLabeled(new Rect(0f, row.y, half, 24f), "NAW.Settings.AllowVShaped".Translate(), ref settings.allowVShaped);
        row.y += 26f;
        Widgets.CheckboxLabeled(new Rect(0f, row.y, half, 24f), "NAW.Settings.ForceDent".Translate(), ref settings.forceDent);
        Widgets.CheckboxLabeled(new Rect(half + 8f, row.y, half, 24f), "NAW.Settings.ForceDentOpposite".Translate(), ref settings.forceDentOpposite);
    }

    private static string OnOff(bool value) => value ? T("On") : T("Off");

    private void SyncPlacement()
    {
        for (var y = 1; y <= 3; y++)
        for (var x = 1; x <= 3; x++)
        {
            var d = GridDirection(x - 1, y - 1);
            if (d >= 0) neighbors[d] = placement[x, y];
        }
        neighbors[8 + WallPreviewSimulation.N] = placement[2, 0];
        neighbors[8 + WallPreviewSimulation.E] = placement[4, 2];
        neighbors[8 + WallPreviewSimulation.S] = placement[2, 4];
        neighbors[8 + WallPreviewSimulation.W] = placement[0, 2];
    }
    private static void SetRepeat(MeshSettings settings, SettingItem item, int value)
    {
        var repeat = settings.settingItems.Values.FirstOrDefault(i => i.type == SettingType.Repeat && i.link == item.label);
        if (repeat == null)
        {
            var index = 1;
            while (settings.settingItems.ContainsKey("SquareRepeat" + index)) index++;
            repeat = new SettingItem { label = "SquareRepeat" + index, type = SettingType.Repeat, link = item.label };
            settings.settingItems.Add(repeat.label, repeat);
        }
        repeat.repeat = value;
    }

    private Vector2 Project(Vector3 v, float size, WallPreviewSimulation.Instance instance)
    {
        var x = (instance.Flipped ? -v.x : v.x) + instance.X;
        var z = v.z + instance.Z;
        return new Vector2(size / 2f + x * size / previewSpan, size / 2f - z * size / previewSpan);
    }

    private static Vector2 AtlasUV(Vector3 uv, UVSource source)
    {
        if (source == UVSource.Whole) return new Vector2(uv.x, uv.y);
        var n = (int)source;
        return new Vector2(n % 4 * 0.25f + 0.03125f + uv.x * 0.1875f,
            n / 4 * 0.25f + 0.03125f + uv.y * 0.1875f);
    }

    private Rect AtlasView(UVSource source)
    {
        if (!zoomAtlas || source == UVSource.Whole) return new Rect(0f, 0f, 1f, 1f);
        var n = (int)source;
        return new Rect(n % 4 * 0.25f, n / 4 * 0.25f, 0.25f, 0.25f);
    }

    private Vector2 TexturePoint(Vector3 uv, UVSource source, float size)
    {
        var p = AtlasUV(uv, source);
        var view = AtlasView(source);
        return new Vector2((p.x - view.x) / view.width * size, (view.yMax - p.y) / view.height * size);
    }

    private static int RepeatFor(MeshSettings settings, string label) =>
        Mathf.Clamp(settings.settingItems.Values.FirstOrDefault(i => i.type == SettingType.Repeat && i.link == label)?.repeat ?? 1, 1, 9);

    private void DrawSimulation(Rect rect, Material mat, MeshSettings settings, SettingItem selectedItem, SettingItem selectedUv,
        List<WallPreviewSimulation.Instance> instances, WallPreviewSimulation.Instance selectedInstance)
    {
        Widgets.BeginGroup(rect);
        try
        {
            var size = rect.width;
            Widgets.DrawBoxSolid(new Rect(0f, 0f, size, size), new Color(0.10f, 0.10f, 0.10f));
            // Show the surrounding cells in the same coordinate system as the wall mesh.
            var cell = size / previewSpan;
            var start = (5 - previewSpan) / 2;
            for (var x = 0; x < previewSpan; x++)
            for (var y = 0; y < previewSpan; y++)
            {
                var r = new Rect(x * cell, y * cell, cell, cell);
                var gx = x + start;
                var gy = y + start;
                var state = placement[gx, gy];
                if ((gx != 4 || gy != 4) && state != 0)
                {
                    Widgets.DrawBoxSolid(r, state == 1
                        ? new Color(0.23f, 0.32f, 0.38f) : new Color(0.38f, 0.26f, 0.22f));
                    if (state == 1 && mat?.mainTexture != null)
                    {
                        bool Connected(int px, int py)
                        {
                            if (px < 0 || px >= 5 || py < 0 || py >= 5) return false;
                            return px == 2 && py == 2 || placement[px, py] != 0;
                        }
                        var source = (UVSource)((Connected(gx, gy - 1) ? 1 : 0) |
                            (Connected(gx + 1, gy) ? 2 : 0) | (Connected(gx, gy + 1) ? 4 : 0) |
                            (Connected(gx - 1, gy) ? 8 : 0));
                        DrawAtlas(r, mat, source);
                    }
                }
                Widgets.DrawBox(r);
            }
            var halfLinked = neighbors[0] == 0 && neighbors[2] == 0 &&
                             ((neighbors[1] != 0) ^ (neighbors[3] != 0));
            var anyLinked = neighbors.Take(4).Any(n => n != 0);
            if (mat?.mainTexture != null && (!settings.skipOriginalPrint || anyLinked && !halfLinked))
            {
                var source = (UVSource)WallPreviewSimulation.AtlasMask(neighbors, settings.allowVShaped,
                    settings.forceDent, settings.forceDentOpposite, rotation, modes, roofed, settings.noChangeLinkState);
                DrawAtlas(new Rect((previewSpan / 2) * cell, (previewSpan / 2) * cell, cell, cell), mat, source);
            }
            if (snap) DrawSimulationGrid(size);
            foreach (var instance in instances)
            foreach (var item in settings.settingItems.Values)
            {
                if (item.type != SettingType.Verts || !item.visible || item.condition != instance.Condition) continue;
                if (!settings.settingItems.TryGetValue(item.link ?? "", out var uv)) continue;
                DrawMeshQuad(size, item, uv, mat, instance, RepeatFor(settings, item.label));
            }
            if (selectedItem.vectors is { Count: 4 })
            {
                if ((!selectedItem.visible || !instances.Any(i => i.Condition == selectedItem.condition)) && selectedUv != null)
                    DrawMeshQuad(size, selectedItem, selectedUv, mat, selectedInstance, RepeatFor(settings, selectedItem.label));
                var points = selectedItem.vectors.Select(v => Project(v, size, selectedInstance)).ToArray();
                DrawHandles(points);
            }
        }
        finally { Widgets.EndGroup(); }
    }

    private static int GridDirection(int x, int y) => (x, y) switch
    {
        (1, 0) => WallPreviewSimulation.N, (2, 1) => WallPreviewSimulation.E,
        (1, 2) => WallPreviewSimulation.S, (0, 1) => WallPreviewSimulation.W,
        (2, 0) => WallPreviewSimulation.NE, (0, 0) => WallPreviewSimulation.NW,
        (2, 2) => WallPreviewSimulation.SE, (0, 2) => WallPreviewSimulation.SW,
        _ => -1
    };

    private static void DrawAtlas(Rect rect, Material mat, UVSource source)
    {
        var a = AtlasUV(Vector3.zero, source);
        var b = AtlasUV(new Vector3(1f, 1f), source);
        GUI.DrawTextureWithTexCoords(rect, mat.mainTexture, new Rect(a.x, a.y, b.x - a.x, b.y - a.y));
    }


    private void DrawMeshQuad(float size, SettingItem item, SettingItem uv, Material mat,
        WallPreviewSimulation.Instance instance, int repeat)
    {
        if (item.vectors is not { Count: 4 } || uv.vectors is not { Count: 4 }) return;
        var points = item.vectors.Select(v =>
        {
            var p = Project(v, size, instance);
            return new Vector3(p.x, p.y, 0f);
        }).ToList();
        var coords = uv.vectors.Select(v => AtlasUV(v, uv.source)).ToList();
        QuadRenderer.DrawQuadFilled(points, mat == null ? new Color(1f, 0.9f, 0.4f, 0.5f) : Color.white,
            mat, coords, repeat);
    }

    private void DrawTexture(Rect rect, Material mat, SettingItem uv)
    {
        Widgets.BeginGroup(rect);
        try
        {
            var r = new Rect(0f, 0f, rect.width, rect.height);
            Widgets.DrawBoxSolid(r, new Color(0.1f, 0.1f, 0.1f));
            if (mat?.mainTexture != null)
                GUI.DrawTextureWithTexCoords(r, mat.mainTexture, AtlasView(uv?.source ?? UVSource.Whole));
            if (snap && uv != null) DrawUvGrid(rect.width, uv.source);
            if (uv?.vectors is { Count: 4 })
                DrawHandles(uv.vectors.Select(v => TexturePoint(v, uv.source, rect.width)).ToArray());
        }
        finally { Widgets.EndGroup(); }
    }

    private static void DrawHandles(Vector2[] points)
    {
        for (var i = 0; i < points.Length; i++)
        {
            Widgets.DrawLine(points[i], points[(i + 1) % points.Length], PointColors[i], 1.5f);
            var p = points[i];
            Widgets.DrawBoxSolid(new Rect(p.x - 4f, p.y - 4f, 8f, 8f), PointColors[i]);
            Widgets.Label(new Rect(p.x + 5f, p.y - 10f, 20f, 20f), (i + 1).ToString());
        }
    }

    private void DrawSimulationGrid(float size)
    {
        if (gridStep <= 0f) return;
        var stride = Mathf.Max(1, Mathf.CeilToInt(4f / (gridStep * size / previewSpan)));
        var step = gridStep * stride;
        var color = new Color(1f, 1f, 1f, 0.18f);
        for (var i = Mathf.CeilToInt(-previewSpan / 2f / step); i <= Mathf.FloorToInt(previewSpan / 2f / step); i++)
        {
            var p = size / 2f + i * step * size / previewSpan;
            Widgets.DrawLine(new Vector2(p, 0f), new Vector2(p, size), color, 1f);
            Widgets.DrawLine(new Vector2(0f, p), new Vector2(size, p), color, 1f);
        }
    }

    private void DrawUvGrid(float size, UVSource source)
    {
        if (gridStep <= 0f) return;
        var view = AtlasView(source);
        var scale = source == UVSource.Whole ? 1f : 0.1875f;
        var stride = Mathf.Max(1, Mathf.CeilToInt(4f / (gridStep * size * scale / view.width)));
        var step = gridStep * stride;
        var color = new Color(1f, 1f, 1f, 0.18f);
        for (var i = 0; i <= Mathf.FloorToInt(1f / step); i++)
        {
            var p = i * step;
            var a = TexturePoint(new Vector3(p, 0f), source, size);
            var b = TexturePoint(new Vector3(p, 1f), source, size);
            var c = TexturePoint(new Vector3(0f, p), source, size);
            var d = TexturePoint(new Vector3(1f, p), source, size);
            Widgets.DrawLine(a, b, color, 1f);
            Widgets.DrawLine(c, d, color, 1f);
        }
    }

    private void HandleDrag(Rect rect, int panel, SettingItem item, SettingItem uv,
        WallPreviewSimulation.Instance instance)
    {
        var vectors = panel == 1 ? item.vectors : uv?.vectors;
        if (vectors is not { Count: 4 }) return;
        var e = Event.current;
        var mouse = e.mousePosition - rect.position;
        if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
        {
            var best = 13f;
            var index = -1;
            for (var i = 0; i < 4; i++)
            {
                var p = panel == 1 ? Project(vectors[i], rect.width, instance) : TexturePoint(vectors[i], uv.source, rect.width);
                var distance = Vector2.Distance(p, mouse);
                if (distance < best || i == preferredPoint && distance <= best + 0.01f)
                {
                    best = distance;
                    index = i;
                }
            }
            if (index >= 0)
            {
                dragIndex = index;
                dragPanel = panel;
                dragInstance = instance;
                preferredPoint = index;
                e.Use();
            }
        }
        if (dragIndex < 0 || dragPanel != panel) return;
        if (e.rawType == EventType.MouseUp)
        {
            dragIndex = -1;
            if (e.type == EventType.MouseUp) e.Use();
            return;
        }
        if (e.type != EventType.MouseDrag) return;
        var value = vectors[dragIndex];
        if (panel == 1)
        {
            var p = (mouse - Vector2.one * (rect.width / 2f)) * (previewSpan / rect.width);
            value.x = Mathf.Clamp(Snap((p.x - dragInstance.X) * (dragInstance.Flipped ? -1f : 1f)), -0.75f, 1.75f);
            value.z = Mathf.Clamp(Snap(-p.y - dragInstance.Z), -0.75f, 1.75f);
        }
        else
        {
            var view = AtlasView(uv.source);
            var p = new Vector2(view.x + mouse.x / rect.width * view.width,
                view.yMax - mouse.y / rect.width * view.height);
            if (uv.source != UVSource.Whole)
            {
                var n = (int)uv.source;
                p = (p - new Vector2(n % 4 * 0.25f + 0.03125f, n / 4 * 0.25f + 0.03125f)) / 0.1875f;
            }
            value.x = Mathf.Clamp01(Snap(p.x));
            value.y = Mathf.Clamp01(Snap(p.y));
        }
        vectors[dragIndex] = value;
        e.Use();
    }

    private float Snap(float value) => snap && gridStep > 0f ? Mathf.Round(value / gridStep) * gridStep : value;

    private static SquareCopy Capture(MeshSettings settings, SettingItem item)
    {
        if (!settings.settingItems.TryGetValue(item.link ?? "", out var uv) || uv.type != SettingType.UVs) return null;
        return new SquareCopy
        {
            Verts = [.. item.vectors], Uvs = [.. uv.vectors], Source = uv.source,
            Condition = item.condition, Visible = item.visible, Repeat = RepeatFor(settings, item.label)
        };
    }

    private static MeshSettings CloneSettings(ThingDef def, MeshSettings source)
    {
        var copy = DeepCopyDefaultFor(def);
        copy.enabled = source.enabled;
        copy.noChangeLinkState = source.noChangeLinkState;
        copy.skipOriginalPrint = source.skipOriginalPrint;
        copy.allowVShaped = source.allowVShaped;
        copy.forceDent = source.forceDent;
        copy.forceDentOpposite = source.forceDentOpposite;
        copy.settingItems.Clear();
        foreach (var pair in source.settingItems) copy.settingItems.Add(pair.Key, pair.Value.DeepCopy());
        return copy;
    }

    private static SettingItem Apply(MeshSettings settings, SettingItem target, SquareCopy copy, bool add)
    {
        if (copy == null || !add && target == null) return null;
        string Unique(string stem)
        {
            var i = 1;
            while (settings.settingItems.ContainsKey(stem + i)) i++;
            return stem + i;
        }
        if (add)
        {
            target = new SettingItem { label = Unique("SquareVerts"), type = SettingType.Verts };
            settings.settingItems.Add(target.label, target);
        }
        // A UV item can be shared by several squares. Give the edited square its own copy.
        if (!settings.settingItems.TryGetValue(target.link ?? "", out var uv) || uv.type != SettingType.UVs ||
            settings.settingItems.Values.Any(i => i != target && i.type == SettingType.Verts && i.link == target.link))
        {
            uv = new SettingItem { label = Unique("SquareUVs"), type = SettingType.UVs };
            settings.settingItems.Add(uv.label, uv);
            target.link = uv.label;
        }
        target.vectors = [.. copy.Verts];
        target.condition = copy.Condition;
        target.visible = copy.Visible;
        uv.vectors = [.. copy.Uvs];
        uv.source = copy.Source;
        var repeat = settings.settingItems.Values.FirstOrDefault(i => i.type == SettingType.Repeat && i.link == target.label);
        if (repeat == null && copy.Repeat != 1)
        {
            repeat = new SettingItem { label = Unique("SquareRepeat"), type = SettingType.Repeat, link = target.label };
            settings.settingItems.Add(repeat.label, repeat);
        }
        if (repeat != null) repeat.repeat = copy.Repeat;
        return target;
    }
}

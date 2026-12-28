using System.Xml;
using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;
using Verse;

namespace NanameWalls;

public class MeshSettings : IExposable
{
  private const string DefaultName = "NAW_DefaultWall";

  private static Dictionary<string, MeshSettings> defaultSettings;

  [Option] public bool enabled;
  [Option] public bool noChangeLinkState;
  [Option] public bool skipOriginalPrint;
  [Option] public bool allowVShaped;
  [Option] public bool forceDent;
  [Option] public bool forceDentOpposite;

  public SortedDictionary<string, SettingItem> settingItems = [];

  private static readonly List<string> OptionNames =
  [
	  .. typeof(MeshSettings).GetFields()
		  .Where(f => f.HasAttribute<OptionAttribute>())
		  .Select(f => f.Name)
  ];

  private static MeshSettings CommonDefaultSettings => defaultSettings.GetValueOrDefault(DefaultName);

  private MeshSettings()
  {
  }

  public static void Init()
  {
    defaultSettings = [];
    Dictionary<string, string> redirectSettings = [];
    Load(NanameWalls.Mod.Content);
    foreach (var mod in LoadedModManager.RunningModsListForReading)
    {
	    if (mod == NanameWalls.Mod.Content)
		    continue;
	    Load(mod);
    }

    foreach (var key in redirectSettings.Keys.ToArray())
    {
	    if (ResolveRedirect(key, redirectSettings, [], out var settings))
	    {
		    defaultSettings[key] = settings;
	    }
    }
    return;

    void Load(ModContentPack mod)
    {
	    string filePath = null;
	    foreach (var loadedFolder in mod.foldersToLoadDescendingOrder)
	    {
		    if (!Directory.Exists(loadedFolder))
			    continue;

		    var directory = Directory.EnumerateDirectories(loadedFolder).FirstOrDefault(static d =>
			    string.Compare(Path.GetFileName(d), "NanameWalls", StringComparison.CurrentCultureIgnoreCase) == 0);
		    if (directory is null)
			    continue;

		    var settingsFilename = GenFile.ResolveCaseInsensitiveFilePath(directory, "DefaultSettings.xml");
		    if (File.Exists(settingsFilename))
		    {
			    filePath = settingsFilename;
			    break;
		    }
	    }
	    if (filePath is null)
		    return;

	    try
	    {
		    Scribe.loader.InitLoading(filePath);
		    try
		    {
			    var children = Scribe.loader.curXmlParent.ChildNodes;

			    foreach (XmlNode child in children)
			    {
				    if (child.Attributes?.GetNamedItem("Redirect") is { Value: { } value })
				    {
					    redirectSettings[child.Name] = value;
					    defaultSettings.Remove(child.Name);
				    }
				    else
				    {
					    MeshSettings settings = null;
					    Scribe_Deep.Look(ref settings, child.Name);
					    if (settings is not null)
					    {
						    defaultSettings[child.Name] = settings;
						    redirectSettings.Remove(child.Name);
					    }
				    }
			    }
		    }
		    finally
		    {
			    Scribe.loader.FinalizeLoading();
		    }
	    }
	    catch (Exception ex)
	    {
		    Log.Warning(
			    $"[NANAME Walls] Caught exception while loading default settings data from {mod.Name}. The exception was: {ex}");
	    }
    }

    static bool ResolveRedirect(string key, Dictionary<string, string> redirects,
	    HashSet<string> resolving, out MeshSettings settings)
    {
	    if (!resolving.Add(key))
	    {
		    Log.Warning($"[NANAME Walls] Redirect cycle detected at '{key}' in default settings.");
		    settings = null;
		    return false;
	    }

	    try
	    {
		    if (!redirects.TryGetValue(key, out var target))
		    {
			    return defaultSettings.TryGetValue(key, out settings);
		    }

		    if (ResolveRedirect(target, redirects, resolving, out settings))
		    {
			    return true;
		    }

		    Log.Warning($"[NANAME Walls] Redirect target '{target}' for '{key}' was not found.");
		    return false;
	    }
	    finally
	    {
		    resolving.Remove(key);
	    }
    }
  }

  public static MeshSettings DefaultSettingsFor(ThingDef def)
  {
    var defName = def?.defName;
    return DefaultSettingsFor(defName);
  }

  public static MeshSettings DefaultSettingsFor(string defName)
  {
    if (!defName.NullOrEmpty() && defaultSettings.TryGetValue(defName, out var settings))
    {
      return settings;
    }

    return CommonDefaultSettings;
  }

  public static MeshSettings DeepCopyDefaultFor(ThingDef def)
  {
    var settings = DefaultSettingsFor(def);
    var enabled = settings == CommonDefaultSettings ? IsWallProbably(def) : settings.enabled;
    var copy = new MeshSettings
    {
      enabled = enabled,
      noChangeLinkState = settings.noChangeLinkState,
      skipOriginalPrint = settings.skipOriginalPrint,
      allowVShaped = settings.allowVShaped,
      forceDent = settings.forceDent,
      forceDentOpposite = settings.forceDentOpposite
    };
    foreach (var item in settings.settingItems)
    {
      copy.settingItems[item.Key] = item.Value.DeepCopy();
    }

    return copy;
  }

  private static bool IsWallProbably(ThingDef def) =>
    (def.IsWall || def.defName.Contains("Wall")) &&
    def.passability == Traversability.Impassable;

  public void ExposeData()
  {
    var key = Scribe_StringKeyDictionary.ProcessingKey;
    var curDefault = DefaultSettingsFor(Scribe_StringKeyDictionary.ProcessingKey);
    var def = key != null ? DefDatabase<ThingDef>.GetNamedSilentFail(key) : null;
    var enabledDefault = curDefault != CommonDefaultSettings && def != null ? IsWallProbably(def) : curDefault?.enabled;
    Scribe_Values.Look(ref enabled, nameof(enabled), enabledDefault ?? false);
    Scribe_Values.Look(ref noChangeLinkState, nameof(noChangeLinkState), curDefault?.noChangeLinkState ?? false);
    Scribe_Values.Look(ref skipOriginalPrint, nameof(skipOriginalPrint), curDefault?.skipOriginalPrint ?? false);
    Scribe_Values.Look(ref allowVShaped, nameof(allowVShaped), curDefault?.allowVShaped ?? false);
    Scribe_Values.Look(ref forceDent, nameof(forceDent), curDefault?.forceDent ?? false);
    Scribe_Values.Look(ref forceDentOpposite, nameof(forceDentOpposite), curDefault?.forceDentOpposite ?? false);
    switch (Scribe.mode)
    {
      case LoadSaveMode.LoadingVars:
      {
        settingItems ??= [];
        List<string> ignoreList = [];
        var children = Scribe.loader.curXmlParent.ChildNodes;
        foreach (XmlNode child in children)
        {
          if (OptionNames.Contains(child.Name)) continue;
          var xmlAttribute = child.Attributes?["IsNull"];
          if (xmlAttribute != null && xmlAttribute.Value.Equals("true", StringComparison.InvariantCultureIgnoreCase))
          {
            ignoreList.Add(child.Name);
            continue;
          }

          SettingItem item = new();
          if (!LookBackCompatibility(ref item, child.Name))
          {
            Scribe_Deep.Look(ref item, child.Name);
          }

          settingItems[item.label] = item;
        }

        if (curDefault != null)
        {
          foreach (var defaultItem in curDefault.settingItems.Values.Where(i =>
                     !settingItems.ContainsKey(i.label) && !ignoreList.Contains(i.label)))
          {
            settingItems[defaultItem.label] = defaultItem.DeepCopy();
          }
        }

        break;
      }
      case LoadSaveMode.Saving:
      {
        foreach (var item in settingItems)
        {
          var value = item.Value;
          if (curDefault != null)
          {
            if (!curDefault.settingItems.TryGetValue(item.Key, out var item2) || !value.Equals(item2))
            {
              Scribe_Deep.Look(ref value, $"{item.Key}_{value.type}");
            }
          }
        }

        if (curDefault != null)
        {
          SettingItem item = null;
          foreach (var defaultItem in curDefault.settingItems.Values.Where(i => !settingItems.ContainsKey(i.label)))
          {
            Scribe_Deep.Look(ref item, defaultItem.label);
          }
        }

        break;
      }
      case LoadSaveMode.Inactive:
      case LoadSaveMode.ResolvingCrossRefs:
      case LoadSaveMode.PostLoadInit:
        break;
      default:
        throw new ArgumentOutOfRangeException();
    }
  }

  private static bool LookBackCompatibility(ref SettingItem item, string label)
  {
    switch (label)
    {
      case "repeatNorth":
        Scribe_Values.Look(ref item.repeat, label);
        item.label = "NorthVertsRepeat";
        item.type = SettingItem.SettingType.Repeat;
        item.link = "NorthVerts";
        return true;

      case "repeatSouth":
        Scribe_Values.Look(ref item.repeat, label);
        item.label = "SouthVertsRepeat";
        item.type = SettingItem.SettingType.Repeat;
        item.link = "SouthVerts";
        return true;

      case "northUVs":
      case "northUVsFinish":
      case "borderFillerUVs":
      case "southUVs":
      case "southUVsFinish":
      case "topFillerUVs":
        Scribe_Collections.Look(ref item.vectors, label);
        item.label = label.CapitalizeFirst();
        item.type = SettingItem.SettingType.UVs;
        return true;

      case "northVerts":
        Scribe_Collections.Look(ref item.vectors, label);
        item.label = label.CapitalizeFirst();
        item.link = "NorthUVs";
        item.type = SettingItem.SettingType.Verts;
        item.condition = SettingItem.Condition.North;
        return true;

      case "northVertsFiller":
        Scribe_Collections.Look(ref item.vectors, label);
        item.label = label.CapitalizeFirst();
        item.link = "TopFillerUVs";
        item.type = SettingItem.SettingType.Verts;
        item.condition = SettingItem.Condition.North;
        return true;

      case "northVertsFinish":
        Scribe_Collections.Look(ref item.vectors, label);
        item.label = label.CapitalizeFirst();
        item.link = "NorthUVsFinish";
        item.type = SettingItem.SettingType.Verts;
        item.condition = SettingItem.Condition.NorthFinish;
        return true;

      case "northVertsFinishBorder":
        Scribe_Collections.Look(ref item.vectors, label);
        item.label = label.CapitalizeFirst();
        item.link = "BorderFillerUVs";
        item.type = SettingItem.SettingType.Verts;
        item.condition = SettingItem.Condition.NorthFinish;
        return true;

      case "southVerts":
        Scribe_Collections.Look(ref item.vectors, label);
        item.label = label.CapitalizeFirst();
        item.link = "SouthUVs";
        item.type = SettingItem.SettingType.Verts;
        item.condition = SettingItem.Condition.South;
        return true;

      case "southVertsFiller":
        Scribe_Collections.Look(ref item.vectors, label);
        item.label = label.CapitalizeFirst();
        item.link = "TopFillerUVs";
        item.type = SettingItem.SettingType.Verts;
        item.condition = SettingItem.Condition.South;
        return true;

      case "southVertsFinish":
        Scribe_Collections.Look(ref item.vectors, label);
        item.label = label.CapitalizeFirst();
        item.link = "SouthUVsFinish";
        item.type = SettingItem.SettingType.Verts;
        item.condition = SettingItem.Condition.SouthFinish;
        return true;

      default:
        return false;
    }
  }

  public class SettingItem : IExposable, IRenameable
  {
    public string label = "";
    public SettingType type;
    public bool visible = true;
    public UVSource source;
    public Condition condition;
    public int repeat = 1;
    public string link = "";

    public List<Vector3> vectors =
    [
      new(0f, 0f, 0f),
      new(0f, 0f, 0f),
      new(0f, 0f, 0f),
      new(0f, 0f, 0f)
    ];

    public string RenamableLabel
    {
      get => label;
      set => label = value;
    }

    public string BaseLabel => label;

    public string InspectLabel => label;

    public void ExposeData()
    {
      if (Scribe.mode == LoadSaveMode.LoadingVars)
      {
        var name = Scribe.loader.curXmlParent.Name;
        var values = name.Split("_");
        var last = values.Last();
        label = string.Join("_", values.Except(last));
        if (!Enum.IsDefined(typeof(SettingType), last))
        {
          Log.Error($"[NanameWalls] Invalid element in settings: {name}");
          return;
        }

        Enum.TryParse(last, true, out type);
      }

      switch (type)
      {
        case SettingType.UVs:
          Scribe_Collections.Look(ref vectors, "UVs", LookMode.Value);
          Scribe_Values.Look(ref source, nameof(source));
          break;

        case SettingType.Verts:
          Scribe_Values.Look(ref visible, nameof(visible), true);
          Scribe_Values.Look(ref link, "linkUVs");
          Scribe_Values.Look(ref condition, nameof(condition));
          LoadWithOldName(ref condition, "direction");
          Scribe_Collections.Look(ref vectors, "Verts", LookMode.Value);
          break;

        case SettingType.Repeat:
          Scribe_Values.Look(ref link, "linkVerts");
          Scribe_Values.Look(ref repeat, nameof(repeat));
          break;
        default:
          throw new ArgumentOutOfRangeException();
      }
    }

    private static void LoadWithOldName<T>(ref T value, string name, T defaultValue = default) where T : struct
    {
      if (Scribe.mode != LoadSaveMode.LoadingVars || !value.Equals(defaultValue))
        return;
      var childNodes = Scribe.loader.curXmlParent?.ChildNodes;
      if (childNodes == null)
        return;
      for (var i = 0; i < childNodes.Count; i++)
      {
        var child = childNodes[i];
        if (child?.Name == name)
        {
          Scribe_Values.Look(ref value, name, defaultValue);
          return;
        }
      }
    }

    public bool Equals(SettingItem other)
    {
      if (other is null) return false;
      if (type != other.type) return false;
      if (condition != other.condition) return false;
      if (repeat != other.repeat) return false;
      var flag = vectors != null;
      var flag2 = other.vectors != null;
      if (flag ^ flag2 || flag && !SequenceApproximatelyEqual(vectors, other.vectors)) return false;
      return link == other.link;
    }
    
    private static bool SequenceApproximatelyEqual(List<Vector3> first, List<Vector3> second)
    {
	    if (first.Count != second.Count) return false;
	    for (var i = 0; i < first.Count; i++)
	    {
		    var a = first[i];
		    var b = second[i];
		    if (Mathf.Approximately(a.x, b.x) && Mathf.Approximately(a.y, b.y) && Mathf.Approximately(a.z, b.z))
			    continue;
		    return false;
	    }
	    return true;
    }

    public SettingItem DeepCopy()
    {
      return AccessTools.MakeDeepCopy<SettingItem>(this);
    }

    public enum SettingType
    {
      UVs,
      Verts,
      Repeat
    }

    [UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
    public enum UVSource
    {
      None,
      Up,
      Right,
      UpRight,
      Down,
      UpDown,
      DownRight,
      UpDownRight,
      Left,
      LeftUp,
      LeftRight,
      LeftUpRight,
      DownLeft,
      DownLeftUp,
      DownLeftRight,
      All,
      Whole
    }

    public enum Condition
    {
      None,
      North,
      NorthFinish,
      South,
      SouthFinish,
      NoLinked,
      HalfLinked,
      LinkedOther
    }
  }

  [AttributeUsage(AttributeTargets.Field)]
  private class OptionAttribute : Attribute;
}
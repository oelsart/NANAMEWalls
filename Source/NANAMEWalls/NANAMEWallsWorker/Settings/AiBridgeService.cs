using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using HarmonyLib;
using UnityEngine;
using Verse;
using Object = UnityEngine.Object;

namespace NanameWalls;

internal sealed class AiBridgeService
{
	private static class Tools
	{
		public const string ApplyAndCapture = "apply_and_capture";
		public const string CaptureCurrent = "capture_current";
		public const string Complete = "complete";
		public const string GetState = "get_state";
		public const string Reset = "reset";
	}
	
	private const string IdProperty = "id";
	private const string ActionProperty = "action";
	private const string PatchProperty = "patch";
	private const string OptionsProperty = "options";
	private const string CaptureIdProperty = "captureId";
	private const string RequestObjectName = "request";
	private const string SettingItemsPath = PatchProperty + "." + nameof(MeshSettings.settingItems);
	private const string OptionsPath = PatchProperty + "." + OptionsProperty;
	private const string BridgeDirectoryName = "NanameWalls";
	private const string LogFileName = "log.jsonl";
	private const string GuidFormat = "N";
	private const string WallDefNameFragment = "Wall";
	private const string RequestFileName = "request.json";
	private const string ResponseFileName = "response.json";
	private const string StateFileName = "state.json";
	private const string PreviewFileName = "preview.png";
	private const string BaselinePreviewFileName = "baseline.png";
	private const string BaselineSettingsFileName = "baseline_settings.json";
	private const string AtlasFileName = "atlas.png";
	private const string SkillFileName = "SKILL.md";
	private const string PromptFileName = "PROMPT.md";
	private const string ModBridgeDirectoryName = "Bridge";
	private const string SkillTemplateFileName = "AiBridgeSkillTemplate.md";
	private const string PromptTemplateFileName = "AiBridgePrompt.md";
	private const string ReferenceImageResourcePrefix = "NANAMEWalls.BridgeReferences.";
	private const string BridgeDirectoryPlaceholder = "{{BRIDGE_DIRECTORY}}";
	private const string TemporaryFileSuffix = ".tmp";
	private const string LogLineEnding = "\n";
	private const int MaxRequestBytes = 64 * 1024;
	private const int RequestReadBufferSize = 8192;
	private const int InitialPreviewTextureSize = 2;
	private const int MaxSettingItemLabelLength = 128;
	private const int QuadVertexCount = 4;
	private const int VectorComponentCount = 3;
	private const int MinRepeatCount = 1;
	private const int MaxRepeatCount = 32;
	private const float MinUvCoordinate = 0f;
	private const float MaxUvCoordinate = 1f;
	private const float MinVertexCoordinate = -2f;
	private const float MaxVertexCoordinate = 2f;
	private const float MinVertexHeight = -0.1f;
	private const float MaxVertexHeight = 0.1f;
	private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);
	private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };
	private static readonly JsonSerializerOptions LogSerializerOptions = new();
	private static readonly Encoding Utf8WithoutBom = new UTF8Encoding(false);
	private static readonly string[] ReferenceImageFileNames =
		["preview_Wall.png", "preview_Barricade.png", "preview_Fence.png"];
	private static readonly (string DefName, string FileName)[] ReferenceSettings =
	[
		("NAW_DefaultWall", "reference_DefaultWall.json"),
		("Sandstone", "reference_Sandstone.json"),
		("Barricade", "reference_Barricade.json"),
		("Fence", "reference_Fence.json")
	];
	private static readonly HashSet<string> RequestProperties = [IdProperty, ActionProperty, PatchProperty, CaptureIdProperty];
	private static readonly HashSet<string> PatchProperties = [OptionsProperty, nameof(MeshSettings.settingItems)];
	private static readonly HashSet<string> MeshOptionProperties =
		[nameof(MeshSettings.noChangeLinkState), nameof(MeshSettings.skipOriginalPrint),
			nameof(MeshSettings.allowVShaped), nameof(MeshSettings.forceDent), nameof(MeshSettings.forceDentOpposite)];

	private readonly Stopwatch pollClock = Stopwatch.StartNew();
	private readonly WallPreviewCapturer previewCapturer = new();
	private ThingDef targetDef;
	private long? lastAppliedCaptureId;
	private string lastAppliedSettings;

	public bool IsEnabled { get; private set; }

	public bool IsComplete { get; private set; }

	public string BridgeDirectory { get; } = Path.Combine(GenFilePaths.ConfigFolderPath, BridgeDirectoryName);

	public bool LoggingEnabled { get; private set; }

	public Texture2D PreviewImage { get; private set; }

	public string PreviewStatus { get; private set; }

	public void Enable(ThingDef def)
	{
		ArgumentNullException.ThrowIfNull(def);
		ClearPreviewImage();
		RecreateBridgeDirectory();
		targetDef = def;
		var savedSettings = NanameWalls.Mod.Settings.meshSettings;
		if (!savedSettings.ContainsKey(def.defName))
		{
			savedSettings[def.defName] = MeshSettings.DeepCopyDefaultFor(def);
		}
		ClearCompletion();
		if (LoggingEnabled)
		{
			StartSessionLog();
		}
		RecordSessionLog("bridge_enabled", new { targetDefName = def.defName });
		WriteAtlasFile();
		WriteBaseline();
		WriteStateFile();
		WriteReferenceImages();
		WriteReferenceSettings();
		WriteSkillFile();
		WritePromptFile();
		IsEnabled = true;
	}

	public void SetLogging(bool enabled)
	{
		if (LoggingEnabled == enabled)
		{
			return;
		}

		if (enabled)
		{
			LoggingEnabled = true;
			if (IsEnabled)
			{
				StartSessionLog();
			}
			return;
		}

		RecordSessionLog("logging_disabled", null);
		LoggingEnabled = false;
	}

	public void TryRestore(string defName)
	{
		if (DefDatabase<ThingDef>.GetNamedSilentFail(defName) is not { } def)
			return;

		try
		{
			Enable(def);
		}
		catch (IOException ex)
		{
			Log.Error($"[NANAME Walls] Could not restore the AI Bridge: {ex}");
		}
		catch (UnauthorizedAccessException ex)
		{
			Log.Error($"[NANAME Walls] Could not restore the AI Bridge: {ex}");
		}
		catch (InvalidOperationException ex)
		{
			Log.Error($"[NANAME Walls] Could not restore the AI Bridge: {ex}");
		}
	}

	public void Disable()
	{
		RecordSessionLog("bridge_disabled", null);
		IsEnabled = false;
		targetDef = null;
		ClearCompletion();
		ClearPreviewImage();
		PreviewStatus = null;
		DeleteBridgeDirectory();
	}

	public void Poll()
	{
		if (!IsEnabled || pollClock.Elapsed < PollInterval)
		{
			return;
		}

		pollClock.Restart();
		try
		{
			InvalidateChangedCompletion();
			WriteStateFile();
		}
		catch (IOException ex)
		{
			Log.Warning($"[NANAME Walls] Could not refresh AI Bridge state: {ex.Message}");
			return;
		}
		catch (UnauthorizedAccessException ex)
		{
			Log.Warning($"[NANAME Walls] Could not refresh AI Bridge state: {ex.Message}");
			return;
		}

		var requestPath = Path.Combine(BridgeDirectory, RequestFileName);
		if (!File.Exists(requestPath))
		{
			return;
		}

		string requestJson = null;
		Exception readError = null;
		try
		{
			requestJson = ReadRequestFile(requestPath);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
		{
			readError = ex;
		}
		finally
		{
			TryDeleteFile(requestPath);
		}

		if (readError is not null)
		{
			RecordSessionLog("request_read_error", new { error = readError.ToString() });
			WriteErrorResponse(0, readError.Message);
			return;
		}

		RecordSessionLog("request", new { json = requestJson });
		ProcessRequest(requestJson);
	}

	private void ProcessRequest(string json)
	{
		long id = 0;
		try
		{
			using var document = JsonDocument.Parse(json);
			var root = document.RootElement;
			EnsureObject(root, RequestObjectName);
			EnsureAllowedProperties(root, RequestProperties, RequestObjectName);
			id = GetInt64(root, IdProperty);
			var action = GetString(root, ActionProperty);

			switch (action)
			{
				case Tools.GetState:
					WriteAtlasFile();
					WriteStateFile();
					RecordSessionLog("state", SerializeSettings(GetCurrentSettings()));
					WriteResponse(id, true, null, AtlasFileName, [], null);
					break;
				case Tools.ApplyAndCapture:
					ApplyAndCapture(root, id);
					break;
				case Tools.CaptureCurrent:
					EnsureAllowedProperties(root, [IdProperty, ActionProperty], RequestObjectName);
					CaptureCurrent(id);
					break;
				case Tools.Reset:
					ResetAndCapture(id);
					break;
				case Tools.Complete:
					Complete(root, id);
					break;
				default:
					throw new InvalidDataException($"Unsupported action: {action}");
			}
		}
		catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException
			                           or ArgumentException or OverflowException)
		{
			RecordSessionLog("request_failed", new { exception = ex.ToString() });
			WriteErrorResponse(id, ex.Message);
		}
		catch (Exception ex)
		{
			Log.Error($"[NANAME Walls] AI Bridge request failed: {ex}");
			RecordSessionLog("request_failed", new { exception = ex.ToString() });
			WriteErrorResponse(id, "Request failed while applying settings or capturing an image.");
		}
	}

	private void ApplyAndCapture(JsonElement root, long id)
	{
		if (!root.TryGetProperty(PatchProperty, out var patch))
		{
			throw new InvalidDataException("Missing patch object.");
		}

		EnsureObject(patch, PatchProperty);
		EnsureAllowedProperties(patch, PatchProperties, PatchProperty);
		if (!patch.TryGetProperty(nameof(MeshSettings.settingItems), out var settingItemsPatch))
		{
			throw new InvalidDataException("patch.settingItems is required.");
		}

		var updated = AccessTools.MakeDeepCopy<MeshSettings>(GetCurrentSettings());
		var warnings = new List<string>();
		var applied = new Dictionary<string, object>();
		ApplyOptions(updated, patch, applied);
		ReplaceSettingItems(updated, settingItemsPatch, warnings, applied);
		var png = WallPreviewCapturer.Capture(targetDef, updated, out var diagnostics);
		var previewWarning = GetPreviewWarning(diagnostics);
		if (previewWarning is not null)
		{
			warnings.Add(previewWarning);
		}
		RecordPreviewDiagnostics(diagnostics);

		NanameWalls.Mod.Settings.meshSettings[targetDef.defName] = updated;
		ClearCompletion();
		NanameWalls.Mod.Settings.Write();
		MarkSelectedThingDirty();
		WriteStateFile();
		RecordSessionLog("state", SerializeSettings(updated));
		AtomicWrite(Path.Combine(BridgeDirectory, PreviewFileName), png);
		UpdatePreviewImage(png, previewWarning);
		lastAppliedCaptureId = id;
		lastAppliedSettings = SerializeSettingsSnapshot(updated);
		WriteStateFile();
		WriteResponse(id, true, applied, PreviewFileName, warnings, null);
	}

	private void WriteBaseline()
	{
		var current = GetCurrentSettings();
		var png = WallPreviewCapturer.Capture(targetDef, current, out var diagnostics);
		var warning = GetPreviewWarning(diagnostics);
		RecordPreviewDiagnostics(diagnostics);
		var baseline = new { targetDefName = targetDef.defName, settings = SerializeSettings(current), previewWarning = warning };
		AtomicWrite(Path.Combine(BridgeDirectory, BaselineSettingsFileName),
			JsonSerializer.SerializeToUtf8Bytes(baseline, SerializerOptions));
		AtomicWrite(Path.Combine(BridgeDirectory, BaselinePreviewFileName), png);
		AtomicWrite(Path.Combine(BridgeDirectory, PreviewFileName), png);
		UpdatePreviewImage(png, warning);
		RecordSessionLog("baseline_captured", baseline);
	}

	private void CaptureCurrent(long id)
	{
		var png = WallPreviewCapturer.Capture(targetDef, GetCurrentSettings(), out var diagnostics);
		var warning = GetPreviewWarning(diagnostics);
		var warnings = warning is null ? new List<string>() : [warning];
		RecordPreviewDiagnostics(diagnostics);
		AtomicWrite(Path.Combine(BridgeDirectory, PreviewFileName), png);
		UpdatePreviewImage(png, warning);
		WriteStateFile();
		WriteResponse(id, true, null, PreviewFileName, warnings, null);
	}

	private void ResetAndCapture(long id)
	{
		var updated = MeshSettings.CreateEmpty(true);
		var png = WallPreviewCapturer.Capture(targetDef, updated, out var diagnostics);
		var previewWarning = GetPreviewWarning(diagnostics);
		var warnings = previewWarning is null ? new List<string>() : [previewWarning];
		RecordPreviewDiagnostics(diagnostics);
		NanameWalls.Mod.Settings.meshSettings[targetDef.defName] = updated;
		ClearCompletion();
		NanameWalls.Mod.Settings.Write();
		MarkSelectedThingDirty();
		WriteStateFile();
		RecordSessionLog("state", SerializeSettings(updated));
		AtomicWrite(Path.Combine(BridgeDirectory, PreviewFileName), png);
		UpdatePreviewImage(png, previewWarning);
		WriteResponse(id, true, SerializeSettings(updated), PreviewFileName, warnings, null);
	}

	private void Complete(JsonElement root, long id)
	{
		EnsureAllowedProperties(root, [IdProperty, ActionProperty, CaptureIdProperty], RequestObjectName);
		var captureId = GetInt64(root, CaptureIdProperty);
		InvalidateChangedCompletion();
		if (lastAppliedCaptureId != captureId)
		{
			throw new InvalidDataException("captureId must match the latest successful apply_and_capture for the current settings.");
		}

		IsComplete = true;
		WriteStateFile();
		WriteResponse(id, true, null, null, [], null);
		RecordSessionLog("session_completed", new { captureId });
	}

	private void ClearCompletion()
	{
		IsComplete = false;
		lastAppliedCaptureId = null;
		lastAppliedSettings = null;
	}

	private void InvalidateChangedCompletion()
	{
		if (lastAppliedSettings is not null &&
		    lastAppliedSettings != SerializeSettingsSnapshot(GetCurrentSettings()))
		{
			ClearCompletion();
		}
	}

	private static string SerializeSettingsSnapshot(MeshSettings settings) =>
		JsonSerializer.Serialize(SerializeSettings(settings), LogSerializerOptions);

	internal void DebugCapture()
	{
		var png = WallPreviewCapturer.Capture(targetDef, NanameWalls.Mod.Settings.meshSettings[targetDef.defName], out _);
		AtomicWrite(Path.Combine(BridgeDirectory, PreviewFileName), png);
		UpdatePreviewImage(png, null);
	}

	private void UpdatePreviewImage(byte[] png, string previewWarning)
	{
		var updatedImage = new Texture2D(InitialPreviewTextureSize, InitialPreviewTextureSize, TextureFormat.RGBA32, false);
		try
		{
			if (!updatedImage.LoadImage(png))
			{
				throw new InvalidDataException("The generated preview image could not be loaded.");
			}
		}
		catch
		{
			Object.Destroy(updatedImage);
			throw;
		}

		var previousImage = PreviewImage;
		PreviewImage = updatedImage;
		PreviewStatus = previewWarning;
		if (previousImage is not null)
		{
			Object.Destroy(previousImage);
		}
	}

	private void ClearPreviewImage()
	{
		if (PreviewImage == null)
		{
			return;
		}

		Object.Destroy(PreviewImage);
		PreviewImage = null;
	}

	private void StartSessionLog()
	{
		try
		{
			Directory.CreateDirectory(BridgeDirectory);
			File.WriteAllText(Path.Combine(BridgeDirectory, LogFileName), string.Empty, Utf8WithoutBom);
			RecordSessionLog("session_started", new { targetDefName = targetDef?.defName });
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			Log.Warning($"[NANAME Walls] Could not start AI Bridge session logging: {ex.Message}");
		}
	}

	private void RecordSessionLog(string eventName, object data)
	{
		if (!LoggingEnabled)
		{
			return;
		}

		var entry = new
		{
			timestampUtc = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
			eventName,
			targetDefName = targetDef?.defName,
			data
		};
		try
		{
			var line = JsonSerializer.Serialize(entry, LogSerializerOptions) + LogLineEnding;
			File.AppendAllText(Path.Combine(BridgeDirectory, LogFileName), line, Utf8WithoutBom);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			Log.Warning($"[NANAME Walls] Could not append to AI Bridge session log: {ex.Message}");
		}
	}

	private void RecordPreviewDiagnostics(WallPreviewCapturer.PreviewCaptureDiagnostics diagnostics)
	{
		RecordSessionLog("preview_captured", new
		{
			diagnostics.VertexCount,
			diagnostics.TriangleCount,
			boundsMin = ToArray(diagnostics.Bounds.min),
			boundsMax = ToArray(diagnostics.Bounds.max),
			diagnostics.VisiblePixelCount,
			diagnostics.VisiblePanelCount,
			diagnostics.UsedFallbackShader,
			diagnostics.AppearsBlank
		});
	}

	private static string GetPreviewWarning(WallPreviewCapturer.PreviewCaptureDiagnostics diagnostics)
	{
		if (diagnostics.AppearsBlank)
		{
			return diagnostics.TriangleCount == 0
				? "NAW.AiBridge.PreviewNoTriangles".Translate()
				: "NAW.AiBridge.PreviewBlank".Translate();
		}

		return diagnostics.UsedFallbackShader
			? "NAW.AiBridge.PreviewFallbackShader".Translate()
			: null;
	}

	private static void ReplaceSettingItems(MeshSettings settings, JsonElement patch, List<string> warnings,
		Dictionary<string, object> applied)
	{
		EnsureObject(patch, SettingItemsPath);
		var updatedItems = new SortedDictionary<string, MeshSettings.SettingItem>(StringComparer.Ordinal);
		foreach (var itemPatch in patch.EnumerateObject())
		{
			if (string.IsNullOrWhiteSpace(itemPatch.Name) || itemPatch.Name.Length > MaxSettingItemLabelLength)
			{
				throw new InvalidDataException($"Setting item labels must contain 1 to {MaxSettingItemLabelLength} non-whitespace characters.");
			}

			EnsureObject(itemPatch.Value, $"{SettingItemsPath}.{itemPatch.Name}");
			var item = ReadSettingItem(itemPatch.Name, itemPatch.Value, warnings);
			if (!updatedItems.TryAdd(item.label, item))
			{
				throw new InvalidDataException($"Duplicate setting item label: {item.label}");
			}

			applied[item.label] = SerializeSettingItem(item);
		}

		ValidateSettingItemLinks(updatedItems);
		settings.settingItems = updatedItems;
	}

	private static void ApplyOptions(MeshSettings settings, JsonElement patch, Dictionary<string, object> applied)
	{
		if (!patch.TryGetProperty(OptionsProperty, out var options))
		{
			return;
		}

		EnsureObject(options, OptionsPath);
		EnsureAllowedProperties(options, MeshOptionProperties, OptionsPath);
		foreach (var option in options.EnumerateObject())
		{
			var value = GetBoolean(options, option.Name);
			switch (option.Name)
			{
				case nameof(settings.noChangeLinkState):
					settings.noChangeLinkState = value;
					break;
				case nameof(settings.skipOriginalPrint):
					settings.skipOriginalPrint = value;
					break;
				case nameof(settings.allowVShaped):
					settings.allowVShaped = value;
					break;
				case nameof(settings.forceDent):
					settings.forceDent = value;
					break;
				case nameof(settings.forceDentOpposite):
					settings.forceDentOpposite = value;
					break;
			}

			applied[option.Name] = value;
		}
	}

	private static MeshSettings.SettingItem ReadSettingItem(string label, JsonElement value, List<string> warnings)
	{
		var type = GetEnum<MeshSettings.SettingItem.SettingType>(value, nameof(MeshSettings.SettingItem.type));
		var item = new MeshSettings.SettingItem { label = label, type = type };
		switch (type)
		{
			case MeshSettings.SettingItem.SettingType.UVs:
				EnsureAllowedProperties(value,
					[
						nameof(MeshSettings.SettingItem.type),
						nameof(MeshSettings.SettingItem.source),
						nameof(MeshSettings.SettingItem.vectors)
					],
					$"{SettingItemsPath}.{label}");
				item.source = GetEnum<MeshSettings.SettingItem.UVSource>(value, nameof(MeshSettings.SettingItem.source));
				item.vectors = ReadVectors(value, label, type, warnings);
				break;
			case MeshSettings.SettingItem.SettingType.Verts:
				EnsureAllowedProperties(value,
					[
						nameof(MeshSettings.SettingItem.type),
						nameof(MeshSettings.SettingItem.visible),
						nameof(MeshSettings.SettingItem.condition),
						nameof(MeshSettings.SettingItem.link),
						nameof(MeshSettings.SettingItem.vectors)
					],
					$"{SettingItemsPath}.{label}");
				item.visible = GetBoolean(value, nameof(MeshSettings.SettingItem.visible));
				item.condition = GetEnum<MeshSettings.SettingItem.Condition>(value, nameof(MeshSettings.SettingItem.condition));
				if (item.condition == MeshSettings.SettingItem.Condition.None)
				{
					throw new InvalidDataException($"{label}.condition cannot be None.");
				}

				item.link = GetString(value, nameof(MeshSettings.SettingItem.link));
				item.vectors = ReadVectors(value, label, type, warnings);
				break;
			case MeshSettings.SettingItem.SettingType.Repeat:
				EnsureAllowedProperties(value,
					[
						nameof(MeshSettings.SettingItem.type),
						nameof(MeshSettings.SettingItem.link),
						nameof(MeshSettings.SettingItem.repeat)
					],
					$"{SettingItemsPath}.{label}");
				item.link = GetString(value, nameof(MeshSettings.SettingItem.link));
				var repeatValue = GetRequiredProperty(value, nameof(MeshSettings.SettingItem.repeat));
				if (repeatValue.ValueKind != JsonValueKind.Number || !repeatValue.TryGetInt32(out var repeat))
				{
					throw new InvalidDataException($"{label}.repeat must be an integer.");
				}

				item.repeat = Mathf.Clamp(repeat, MinRepeatCount, MaxRepeatCount);
				if (item.repeat != repeat)
				{
					warnings.Add($"{label}.repeat was clamped to {item.repeat}.");
				}

				break;
			default:
				throw new InvalidDataException($"Unsupported setting item type: {label}");
		}

		return item;
	}

	private static List<Vector3> ReadVectors(JsonElement itemValue, string label,
		MeshSettings.SettingItem.SettingType type, List<string> warnings)
	{
		var vectorsValue = GetRequiredProperty(itemValue, nameof(MeshSettings.SettingItem.vectors));
		if (vectorsValue.ValueKind != JsonValueKind.Array || vectorsValue.GetArrayLength() != QuadVertexCount)
		{
			throw new InvalidDataException($"{label}.vectors must contain exactly four vectors.");
		}

		var vectors = new List<Vector3>(QuadVertexCount);
		var index = 0;
		foreach (var vectorValue in vectorsValue.EnumerateArray())
		{
			if (vectorValue.ValueKind != JsonValueKind.Array || vectorValue.GetArrayLength() != VectorComponentCount)
			{
				throw new InvalidDataException($"{label}.vectors[{index}] must contain three numbers.");
			}

			var components = vectorValue.EnumerateArray().Select(ReadFiniteSingle).ToArray();
			var min = type == MeshSettings.SettingItem.SettingType.UVs ? MinUvCoordinate : MinVertexCoordinate;
			var max = type == MeshSettings.SettingItem.SettingType.UVs ? MaxUvCoordinate : MaxVertexCoordinate;
			var x = Mathf.Clamp(components[0], min, max);
			var y = type == MeshSettings.SettingItem.SettingType.UVs
				? Mathf.Clamp(components[1], min, max)
				: Mathf.Clamp(components[1], MinVertexHeight, MaxVertexHeight);
			var z = type == MeshSettings.SettingItem.SettingType.UVs ? 0f : Mathf.Clamp(components[2], min, max);
			if (!Mathf.Approximately(x, components[0])) warnings.Add($"{label}.vectors[{index}].x was clamped to {x}.");
			if (!Mathf.Approximately(y, components[1])) warnings.Add($"{label}.vectors[{index}].y was clamped to {y}.");
			if (type == MeshSettings.SettingItem.SettingType.Verts && !Mathf.Approximately(z, components[2]))
			{
				warnings.Add($"{label}.vectors[{index}].z was clamped to {z}.");
			}

			vectors.Add(new Vector3(x, y, z));
			index++;
		}

		return vectors;
	}

	private static void ValidateSettingItemLinks(SortedDictionary<string, MeshSettings.SettingItem> items)
	{
		var repeatLinks = new HashSet<string>();
		foreach (var item in items.Values)
		{
			switch (item.type)
			{
				case MeshSettings.SettingItem.SettingType.Verts when
					!items.TryGetValue(item.link, out var uvItem) ||
					uvItem.type != MeshSettings.SettingItem.SettingType.UVs:
					throw new InvalidDataException($"{item.label}.link must refer to a UVs item.");
				case MeshSettings.SettingItem.SettingType.Repeat when
					!items.TryGetValue(item.link, out var vertsItem) ||
					vertsItem.type != MeshSettings.SettingItem.SettingType.Verts:
					throw new InvalidDataException($"{item.label}.link must refer to a Verts item.");
				case MeshSettings.SettingItem.SettingType.Repeat when !repeatLinks.Add(item.link):
					throw new InvalidDataException($"Only one Repeat item may link to {item.link}.");
				case MeshSettings.SettingItem.SettingType.UVs:
				default:
					break;
			}
		}
	}

	private static float ReadFiniteSingle(JsonElement value)
	{
		if (value.ValueKind != JsonValueKind.Number || !value.TryGetSingle(out var number) || !float.IsFinite(number))
		{
			throw new InvalidDataException("Vector components must be finite numbers.");
		}

		return number;
	}

	private MeshSettings GetCurrentSettings()
	{
		if (targetDef is null)
		{
			throw new InvalidOperationException("No target wall is selected.");
		}

		if (!NanameWalls.Mod.Settings.meshSettings.TryGetValue(targetDef.defName, out var current) || current is null)
		{
			throw new InvalidOperationException("AI Bridge settings are missing for the selected wall.");
		}

		return current;
	}

	private void WriteStateFile()
	{
		var current = targetDef is null ? null : GetCurrentSettings();
		var state = new
		{
			targetDefName = targetDef?.defName,
			isComplete = IsComplete,
			lastAppliedCaptureId,
			target = targetDef is null ? null : new
			{
				targetDef.defName,
				label = targetDef.LabelCap.ToString(),
				isProbablySolidWall = (targetDef.IsWall || targetDef.defName.Contains(WallDefNameFragment)) &&
				                      targetDef.passability == Traversability.Impassable
			},
			settings = current is null ? null : SerializeSettings(current),
			constraints = new
			{
				vertex = new
				{
					xMin = MinVertexCoordinate, xMax = MaxVertexCoordinate,
					yMin = MinVertexHeight, yMax = MaxVertexHeight,
					zMin = MinVertexCoordinate, zMax = MaxVertexCoordinate
				},
				uv = new { xMin = MinUvCoordinate, xMax = MaxUvCoordinate, yMin = MinUvCoordinate, yMax = MaxUvCoordinate },
				repeat = new { min = MinRepeatCount, max = MaxRepeatCount },
				requestMaxBytes = MaxRequestBytes
			}
		};
		AtomicWrite(Path.Combine(BridgeDirectory, StateFileName),
			JsonSerializer.SerializeToUtf8Bytes(state, SerializerOptions));
	}

	private void WriteAtlasFile()
	{
		var atlas = WallPreviewCapturer.CaptureAtlas(targetDef);
		AtomicWrite(Path.Combine(BridgeDirectory, AtlasFileName), atlas);
		RecordSessionLog("atlas_captured", new { bytes = atlas.Length });
	}

	private static object SerializeSettings(MeshSettings settings) => new
	{
		settings.enabled,
		settings.noChangeLinkState,
		settings.skipOriginalPrint,
		settings.allowVShaped,
		settings.forceDent,
		settings.forceDentOpposite,
		settingItems = settings.settingItems.Values.Select(SerializeSettingItem).ToArray()
	};

	private static object SerializeSettingItem(MeshSettings.SettingItem item) => new
	{
		item.label,
		type = item.type.ToString(),
		item.visible,
		source = item.source.ToString(),
		condition = item.condition.ToString(),
		item.repeat,
		item.link,
		vectors = item.vectors?.Select(ToArray).ToArray()
	};

	private static float[] ToArray(Vector3 vector) => [vector.x, vector.y, vector.z];

	private void WriteResponse(long id, bool ok, object applied, string image, List<string> warnings, string error)
	{
		var response = new { id, ok, applied, image, warnings, error };
		AtomicWrite(Path.Combine(BridgeDirectory, ResponseFileName),
			JsonSerializer.SerializeToUtf8Bytes(response, SerializerOptions));
		RecordSessionLog("response", response);
	}

	private void WriteErrorResponse(long id, string error)
	{
		try
		{
			WriteResponse(id, false, null, null, [], error);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			Log.Error($"[NANAME Walls] Could not write AI Bridge error response: {ex.Message}");
		}
	}

	private void WriteSkillFile()
	{
		var templatePath = Path.Combine(NanameWalls.Mod.Content.RootDir, ModBridgeDirectoryName, SkillTemplateFileName);
		var skill = File.ReadAllText(templatePath, Encoding.UTF8)
			.Replace(BridgeDirectoryPlaceholder, BridgeDirectory, StringComparison.Ordinal);
		AtomicWrite(Path.Combine(BridgeDirectory, SkillFileName), Encoding.UTF8.GetBytes(skill));
	}

	private void WritePromptFile()
	{
		var templatePath = Path.Combine(NanameWalls.Mod.Content.RootDir, ModBridgeDirectoryName, PromptTemplateFileName);
		var prompt = File.ReadAllText(templatePath, Encoding.UTF8)
			.Replace(BridgeDirectoryPlaceholder, BridgeDirectory, StringComparison.Ordinal);
		AtomicWrite(Path.Combine(BridgeDirectory, PromptFileName), Encoding.UTF8.GetBytes(prompt));
	}

	public string GetPrompt()
	{
		var promptPath = Path.Combine(BridgeDirectory, PromptFileName);
		return File.Exists(promptPath)
			? File.ReadAllText(promptPath, Encoding.UTF8)
			: "Use the NANAME Walls file bridge at " + BridgeDirectory + ".";
	}

	private void WriteReferenceImages()
	{
		var assembly = typeof(AiBridgeService).Assembly;
		foreach (var fileName in ReferenceImageFileNames)
		{
			var resourceName = ReferenceImageResourcePrefix + fileName;
			using var stream = assembly.GetManifestResourceStream(resourceName)
			                   ?? throw new InvalidOperationException($"The AI Bridge reference image resource is missing: {resourceName}");
			using var buffer = new MemoryStream();
			stream.CopyTo(buffer);
			AtomicWrite(Path.Combine(BridgeDirectory, fileName), buffer.ToArray());
		}
	}

	private void WriteReferenceSettings()
	{
		var common = MeshSettings.DefaultSettingsFor(ReferenceSettings[0].DefName)
		             ?? throw new InvalidOperationException("The default wall reference settings are unavailable.");
		foreach (var (defName, fileName) in ReferenceSettings)
		{
			var settings = MeshSettings.DefaultSettingsFor(defName);
			if (settings is null || defName != ReferenceSettings[0].DefName && ReferenceEquals(settings, common))
			{
				throw new InvalidOperationException($"The AI Bridge reference settings are unavailable: {defName}");
			}

			var reference = new { defName, settings = SerializeSettings(settings) };
			AtomicWrite(Path.Combine(BridgeDirectory, fileName), JsonSerializer.SerializeToUtf8Bytes(reference, SerializerOptions));
		}
	}

	private void RecreateBridgeDirectory()
	{
		if (Directory.Exists(BridgeDirectory))
		{
			Directory.Delete(BridgeDirectory, true);
		}

		Directory.CreateDirectory(BridgeDirectory);
	}

	private void DeleteBridgeDirectory()
	{
		if (LoggingEnabled)
			return;
		try
		{
			if (Directory.Exists(BridgeDirectory))
			{
				Directory.Delete(BridgeDirectory, true);
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			Log.Warning($"[NANAME Walls] Could not fully remove the AI Bridge directory: {ex.Message}");
		}
	}

	private static string ReadRequestFile(string path)
	{
		using var stream = File.OpenRead(path);
		if (stream.Length > MaxRequestBytes)
		{
			throw new InvalidDataException($"{RequestFileName} exceeds the {MaxRequestBytes}-byte limit.");
		}

		using var buffer = new MemoryStream();
		var chunk = new byte[RequestReadBufferSize];
		int count;
		while ((count = stream.Read(chunk, 0, chunk.Length)) > 0)
		{
			if (buffer.Length + count > MaxRequestBytes)
			{
				throw new InvalidDataException($"{RequestFileName} exceeds the {MaxRequestBytes}-byte limit.");
			}

			buffer.Write(chunk, 0, count);
		}

		return Encoding.UTF8.GetString(buffer.ToArray());
	}

	private static void AtomicWrite(string path, byte[] bytes)
	{
		var tempPath = path + TemporaryFileSuffix;
		File.WriteAllBytes(tempPath, bytes);
		File.Move(tempPath, path, true);
	}

	private static void TryDeleteFile(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			Log.Warning($"[NANAME Walls] Could not delete consumed AI Bridge request: {ex.Message}");
		}
	}

	private static void MarkSelectedThingDirty()
	{
		if (NanameWalls.Mod.selThing is { Map: not null } thing)
		{
			thing.DirtyMapMesh(thing.Map);
		}
	}

	private static void EnsureObject(JsonElement value, string name)
	{
		if (value.ValueKind != JsonValueKind.Object)
		{
			throw new InvalidDataException($"{name} must be a JSON object.");
		}
	}

	private static void EnsureAllowedProperties(JsonElement value, HashSet<string> allowed, string name)
	{
		foreach (var property in value.EnumerateObject())
		{
			if (!allowed.Contains(property.Name))
			{
				throw new InvalidDataException($"Unknown {name} property: {property.Name}");
			}
		}
	}

	private static long GetInt64(JsonElement value, string name)
	{
		if (!value.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Number ||
		    !element.TryGetInt64(out var number))
		{
			throw new InvalidDataException($"{name} must be an integer.");
		}

		return number;
	}

	private static string GetString(JsonElement value, string name)
	{
		if (!value.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
		{
			throw new InvalidDataException($"{name} must be a string.");
		}

		return element.GetString();
	}

	private static bool GetBoolean(JsonElement value, string name)
	{
		var element = GetRequiredProperty(value, name);
		if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
		{
			throw new InvalidDataException($"{name} must be a boolean.");
		}

		return element.GetBoolean();
	}

	private static T GetEnum<T>(JsonElement value, string name) where T : struct, Enum
	{
		var text = GetString(value, name);
		if (!Enum.GetNames<T>().Contains(text, StringComparer.OrdinalIgnoreCase) ||
		    !Enum.TryParse(text, true, out T parsed) || !Enum.IsDefined(parsed))
		{
			throw new InvalidDataException($"{name} must be a recognized {typeof(T).Name} name.");
		}

		return parsed;
	}

	private static JsonElement GetRequiredProperty(JsonElement value, string name)
	{
		return !value.TryGetProperty(name, out var element)
			? throw new InvalidDataException($"Missing required property: {name}")
			: element;
	}
}
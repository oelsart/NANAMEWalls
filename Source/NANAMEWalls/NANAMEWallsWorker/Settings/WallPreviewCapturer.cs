using UnityEngine;
using Verse;
using Object = UnityEngine.Object;

namespace NanameWalls;

internal sealed class WallPreviewCapturer
{
	private const int PanelSize = 512;
	private const int ImageWidth = PanelSize * 3;
	private const int ImageHeight = PanelSize * 2;
	private const int PanelHeaderHeight = 32;
	private const int PanelRenderHeight = PanelSize - PanelHeaderHeight;
	private const int PanelBorderWidth = 2;
	private const int LabelScale = 3;
	private const int GlyphWidth = 5;
	private const int GlyphHeight = 7;
	private const int GlyphSpacing = 1;
	private const int LabelLeftPadding = 12;
	private const int LabelTopPadding = 5;
	private const int PreviewLayer = 31;
	private const int DepthBufferBits = 24;
	private const int QuadVertexCount = 4;
	private const int MinRepeatCount = 1;
	private const int MaxRepeatCount = 32;
	private const float MinOrthographicSize = 1.5f;
	private const float CameraPadding = 1.2f;
	private const float PreviewAspect = (float)PanelSize / PanelRenderHeight;
	private const int BackgroundColorTolerance = 8;
	private const int MinimumVisiblePixelCount = 16;
	private const float WallOffset = 0.5f;
	private const float WallHeight = -0.02f;
	private const float AtlasTileSize = 0.25f;
	private const float AtlasPadding = 0.03125f;
	private const float AtlasContentSize = 0.1875f;
	private const int AtlasColumns = 4;
	private const string CameraObjectName = "NANAME Walls AI Bridge Camera";
	private const string PreviewMeshName = "NANAME Walls AI Bridge Preview";
	private const int MaterialPass = 0;
	private static readonly Vector3 CameraOffset = new(0f, 10f, 0f);
	private static readonly Quaternion CameraRotation = Quaternion.Euler(90f, 0f, 0f);
	private static readonly Color BackgroundColor = new(0.16f, 0.16f, 0.16f, 1f);
	private static readonly Color FallbackColor = Color.white;
	private static readonly Color32 HeaderColor = new(34, 39, 45, 255);
	private static readonly Color32 BorderColor = new(105, 115, 125, 255);
	private static readonly Color32 LabelColor = new(240, 240, 240, 255);
	private static readonly MeshSettings.SettingItem.Condition[] PanelConditions =
	[
		MeshSettings.SettingItem.Condition.North, MeshSettings.SettingItem.Condition.South,
		MeshSettings.SettingItem.Condition.NorthFinish, MeshSettings.SettingItem.Condition.SouthFinish
	];
	private static readonly Dictionary<char, string[]> LabelGlyphs = new()
	{
		['B'] = ["11110", "10001", "10001", "11110", "10001", "10001", "11110"],
		['N'] = ["10001", "11001", "10101", "10011", "10001", "10001", "10001"],
		['O'] = ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],
		['R'] = ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],
		['T'] = ["11111", "00100", "00100", "00100", "00100", "00100", "00100"],
		['H'] = ["10001", "10001", "10001", "11111", "10001", "10001", "10001"],
		['S'] = ["01111", "10000", "10000", "01110", "00001", "00001", "11110"],
		['U'] = ["10001", "10001", "10001", "10001", "10001", "10001", "01110"],
		['F'] = ["11111", "10000", "10000", "11110", "10000", "10000", "10000"],
		['I'] = ["11111", "00100", "00100", "00100", "00100", "00100", "11111"]
	};

	public static byte[] Capture(ThingDef def, MeshSettings settings, out PreviewCaptureDiagnostics diagnostics)
	{
		var sourceMaterial = GetSourceMaterial(def);
		GameObject cameraObject = null;
		Material material = null;
		Material fallbackMaterial = null;
		RenderTexture renderTexture = null;
		Texture2D image = null;
		Texture2D panelImage = null;
		var previousActive = RenderTexture.active;
		try
		{
			cameraObject = new GameObject(CameraObjectName);
			var camera = cameraObject.AddComponent<Camera>();
			camera.enabled = false;
			camera.clearFlags = CameraClearFlags.SolidColor;
			camera.backgroundColor = BackgroundColor;
			camera.orthographic = true;
			camera.aspect = PreviewAspect;
			camera.cullingMask = 1 << PreviewLayer;

			material = new Material(sourceMaterial)
			{
				mainTextureScale = Vector2.one,
				mainTextureOffset = Vector2.zero
			};
			fallbackMaterial = new Material(ShaderDatabase.SolidColor) { color = FallbackColor };

			renderTexture = new RenderTexture(PanelSize, PanelRenderHeight, DepthBufferBits, RenderTextureFormat.ARGB32);
			if (!renderTexture.Create())
			{
				throw new InvalidOperationException("Failed to create wall preview render texture.");
			}
			camera.targetTexture = renderTexture;
			image = new Texture2D(ImageWidth, ImageHeight, TextureFormat.RGB24, false);
			panelImage = new Texture2D(PanelSize, PanelRenderHeight, TextureFormat.RGB24, false);
			var pixels = Enumerable.Repeat((Color32)BackgroundColor, ImageWidth * ImageHeight).ToArray();
			var visiblePixelCount = 0;
			var visiblePanelCount = 0;
			var vertexCount = 0;
			var triangleCount = 0;
			var bounds = new Bounds();
			var hasBounds = false;
			var usedFallbackShader = false;
			for (var panel = 0; panel <= PanelConditions.Length; panel++)
			{
				var combined = panel == PanelConditions.Length;
				var condition = combined ? MeshSettings.SettingItem.Condition.North : PanelConditions[panel];
				var mesh = BuildMesh(settings, condition, combined, sourceMaterial.mainTextureScale, sourceMaterial.mainTextureOffset);
				try
				{
					vertexCount += mesh.vertexCount;
					triangleCount += mesh.triangles.Length / 3;
					if (mesh.vertexCount > 0)
					{
						if (hasBounds) bounds.Encapsulate(mesh.bounds);
						else bounds = mesh.bounds;
						hasBounds = true;
					}
					FrameCamera(camera, mesh.bounds);
					RenderPreview(camera, mesh, material);
					ReadRenderedImage(panelImage, renderTexture);
					var panelVisiblePixels = CountVisiblePixels(panelImage);
					if (panelVisiblePixels <= MinimumVisiblePixelCount && mesh.vertexCount > 0)
					{
						RenderPreview(camera, mesh, fallbackMaterial);
						ReadRenderedImage(panelImage, renderTexture);
						panelVisiblePixels = CountVisiblePixels(panelImage);
						usedFallbackShader = true;
					}

					visiblePixelCount += panelVisiblePixels;
					if (panelVisiblePixels > MinimumVisiblePixelCount) visiblePanelCount++;
					CopyPanel(pixels, panelImage.GetPixels32(), panel, combined ? "BOTH" : condition.ToString().ToUpperInvariant());
				}
				finally
				{
					Object.Destroy(mesh);
				}
			}

			image.SetPixels32(pixels);
			image.Apply();
			diagnostics = new PreviewCaptureDiagnostics(vertexCount, triangleCount, bounds,
				visiblePixelCount, visiblePanelCount, usedFallbackShader);
			return image.EncodeToPNG();
		}
		finally
		{
			RenderTexture.active = previousActive;
			if (cameraObject is not null) Object.Destroy(cameraObject);
			if (material is not null) Object.Destroy(material);
			if (fallbackMaterial is not null) Object.Destroy(fallbackMaterial);
			if (renderTexture is not null)
			{
				renderTexture.Release();
				Object.Destroy(renderTexture);
			}

			if (image is not null) Object.Destroy(image);
			if (panelImage is not null) Object.Destroy(panelImage);
		}
	}

	private static void RenderPreview(Camera camera, Mesh mesh, Material material)
	{
		Camera.onPreRender += DrawPreview;
		try
		{
			camera.Render();
		}
		finally
		{
			Camera.onPreRender -= DrawPreview;
		}
		return;

		void DrawPreview(Camera renderingCamera)
		{
			if (renderingCamera != camera) return;
			if (!material.SetPass(MaterialPass))
			{
				throw new InvalidOperationException("Failed to set the wall preview material pass.");
			}

			Graphics.DrawMeshNow(mesh, Matrix4x4.identity);
		}
	}

	private static void CopyPanel(Color32[] output, Color32[] panelPixels, int panel, string label)
	{
		var left = (panel == PanelConditions.Length ? 2 : panel % 2) * PanelSize;
		var bottom = (panel == PanelConditions.Length ? 1 : 1 - panel / 2) * PanelSize;
		for (var y = 0; y < PanelSize; y++)
		{
			for (var x = 0; x < PanelSize; x++)
			{
				var border = x < PanelBorderWidth || x >= PanelSize - PanelBorderWidth ||
				             y < PanelBorderWidth || y >= PanelSize - PanelBorderWidth;
				output[(bottom + y) * ImageWidth + left + x] = border ? BorderColor :
					y >= PanelRenderHeight ? HeaderColor : panelPixels[y * PanelSize + x];
			}
		}

		for (var character = 0; character < label.Length; character++)
		{
			var glyph = LabelGlyphs[label[character]];
			for (var row = 0; row < GlyphHeight; row++)
			{
				for (var column = 0; column < GlyphWidth; column++)
				{
					if (glyph[row][column] != '1') continue;
					for (var dy = 0; dy < LabelScale; dy++)
					{
						for (var dx = 0; dx < LabelScale; dx++)
						{
							var x = left + LabelLeftPadding + character * (GlyphWidth + GlyphSpacing) * LabelScale +
							        column * LabelScale + dx;
							var y = bottom + PanelSize - LabelTopPadding - 1 - row * LabelScale - dy;
							output[y * ImageWidth + x] = LabelColor;
						}
					}
				}
			}
		}
	}

	private static void FrameCamera(Camera camera, Bounds bounds)
	{
		var target = bounds.center;
		camera.transform.position = target + CameraOffset;
		camera.transform.rotation = CameraRotation;

		var horizontalExtent = 0f;
		var verticalExtent = 0f;
		for (var x = 0; x < 2; x++)
		{
			for (var y = 0; y < 2; y++)
			{
				for (var z = 0; z < 2; z++)
				{
					var corner = new Vector3(
						x == 0 ? bounds.min.x : bounds.max.x,
						y == 0 ? bounds.min.y : bounds.max.y,
						z == 0 ? bounds.min.z : bounds.max.z);
					var cameraSpace = camera.transform.InverseTransformPoint(corner);
					horizontalExtent = Mathf.Max(horizontalExtent, Mathf.Abs(cameraSpace.x));
					verticalExtent = Mathf.Max(verticalExtent, Mathf.Abs(cameraSpace.y));
				}
			}
		}

		camera.orthographicSize = Mathf.Max(MinOrthographicSize,
			Mathf.Max(verticalExtent, horizontalExtent / camera.aspect) * CameraPadding);
	}

	private static void ReadRenderedImage(Texture2D image, RenderTexture renderTexture)
	{
		RenderTexture.active = renderTexture;
		image.ReadPixels(new Rect(0, 0, PanelSize, PanelRenderHeight), 0, 0);
		image.Apply();
	}

	private static int CountVisiblePixels(Texture2D image)
	{
		var background = (Color32)BackgroundColor;
		return image.GetPixels32().Count(pixel =>
			Mathf.Abs(pixel.r - background.r) > BackgroundColorTolerance ||
			Mathf.Abs(pixel.g - background.g) > BackgroundColorTolerance ||
			Mathf.Abs(pixel.b - background.b) > BackgroundColorTolerance);
	}

	internal readonly record struct PreviewCaptureDiagnostics(
		int VertexCount,
		int TriangleCount,
		Bounds Bounds,
		int VisiblePixelCount,
		int VisiblePanelCount,
		bool UsedFallbackShader)
	{
		public bool AppearsBlank => VisiblePanelCount == 0;
	}

	public static byte[] CaptureAtlas(ThingDef def)
	{
		var texture = GetSourceMaterial(def).mainTexture;
		if (texture is null)
		{
			throw new InvalidOperationException($"Wall {def.defName} does not have an atlas texture.");
		}

		RenderTexture renderTexture = null;
		Texture2D image = null;
		var previousActive = RenderTexture.active;
		try
		{
			renderTexture = new RenderTexture(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
			if (!renderTexture.Create())
			{
				throw new InvalidOperationException("Failed to create wall atlas render texture.");
			}
			Graphics.Blit(texture, renderTexture);
			RenderTexture.active = renderTexture;
			image = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
			image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
			image.Apply();
			return image.EncodeToPNG();
		}
		finally
		{
			RenderTexture.active = previousActive;
			if (image is not null) Object.Destroy(image);
			if (renderTexture is not null)
			{
				renderTexture.Release();
				Object.Destroy(renderTexture);
			}

		}
	}

	private static Material GetSourceMaterial(ThingDef def)
	{
		var selected = NanameWalls.Mod.selThing;
		var thing = NanameWalls.Mod.selDef == def ? selected : null;
		var graphic = thing is not null ? thing.Graphic : def.graphicData?.Graphic;
		var source = graphic is Graphic_Linked linked ? linked.SubGraphic : graphic;
		return (thing is not null ? source?.MatSingleFor(thing) : source?.MatSingle)
		       ?? throw new InvalidOperationException($"Wall {def.defName} does not have a preview material.");
	}

	private static Mesh BuildMesh(MeshSettings settings, MeshSettings.SettingItem.Condition condition,
		bool combined, Vector2 textureScale, Vector2 textureOffset)
	{
		var vertices = new List<Vector3>();
		var uvs = new List<Vector2>();
		var triangles = new List<int>();
		if (!settings.skipOriginalPrint)
		{
			AddWalls();
		}

		foreach (var item in settings.settingItems.Values)
		{
			if (item.type != MeshSettings.SettingItem.SettingType.Verts || !item.visible ||
			    item.vectors is not { Count: QuadVertexCount } || !settings.settingItems.TryGetValue(item.link, out var uvItem) ||
			    uvItem.vectors is not { Count: QuadVertexCount } ||
			    item.condition != condition && item.condition != MeshSettings.SettingItem.Condition.NoLinked &&
			    !(combined && item.condition == MeshSettings.SettingItem.Condition.South))
			{
				continue;
			}

			var repeat = Math.Clamp(settings.settingItems.Values.FirstOrDefault(repeatItem =>
					repeatItem.type == MeshSettings.SettingItem.SettingType.Repeat && repeatItem.link == item.label)?.repeat ?? MinRepeatCount,
				MinRepeatCount, MaxRepeatCount);

			AddItem(Vector3.zero);
			if (item.condition == MeshSettings.SettingItem.Condition.NoLinked)
			{
				AddItem(new Vector3(WallOffset * 2f, 0f, WallOffset * 2f));
			}

			void AddItem(Vector3 offset)
			{
				for (var part = 0; part < repeat; part++)
				{
					var start = part / (float)repeat;
					var end = (part + 1) / (float)repeat;
					var quad = new[]
					{
						Vector3.Lerp(item.vectors[0], item.vectors[3], start),
						Vector3.Lerp(item.vectors[1], item.vectors[2], start),
						Vector3.Lerp(item.vectors[1], item.vectors[2], end),
						Vector3.Lerp(item.vectors[0], item.vectors[3], end)
					};
					var startIndex = vertices.Count;
					foreach (var vertex in quad)
					{
						vertices.Add(vertex + offset);
					}

					uvs.AddRange(uvItem.vectors.Select(vector => AtlasUv(new Vector2(vector.x, vector.y), uvItem.source,
						textureScale, textureOffset)));
					triangles.AddRange([startIndex, startIndex + 1, startIndex + 2, startIndex, startIndex + 2, startIndex + 3]);
				}
			}
		}

		if (vertices.Count == 0)
		{
			var emptyMesh = new Mesh { name = PreviewMeshName };
			emptyMesh.SetVertices(vertices);
			emptyMesh.SetUVs(0, uvs);
			emptyMesh.SetTriangles(triangles, 0);
			return emptyMesh;
		}

		var mesh = new Mesh { name = PreviewMeshName };
		mesh.SetVertices(vertices);
		mesh.SetUVs(0, uvs);
		mesh.SetColors(Enumerable.Repeat((Color32)Color.white, vertices.Count).ToList());
		mesh.SetTriangles(triangles, 0);
		mesh.RecalculateBounds();
		return mesh;

		void AddWalls()
		{
			AddWall(0f, 0f,
				settings.noChangeLinkState ? MeshSettings.SettingItem.UVSource.None : MeshSettings.SettingItem.UVSource.UpRight);
			AddWall(WallOffset * 2f, WallOffset * 2f,
				settings.noChangeLinkState ? MeshSettings.SettingItem.UVSource.None : MeshSettings.SettingItem.UVSource.DownLeft);
		}

		void AddWall(float x, float z, MeshSettings.SettingItem.UVSource source)
		{
			var start = vertices.Count;
			vertices.AddRange([
				new Vector3(x - WallOffset, WallHeight, z - WallOffset),
				new Vector3(x - WallOffset, WallHeight, z + WallOffset),
				new Vector3(x + WallOffset, WallHeight, z + WallOffset),
				new Vector3(x + WallOffset, WallHeight, z - WallOffset)
			]);
			uvs.AddRange([
				AtlasUv(new Vector2(0f, 0f), source, textureScale, textureOffset),
				AtlasUv(new Vector2(0f, 1f), source, textureScale, textureOffset),
				AtlasUv(new Vector2(1f, 1f), source, textureScale, textureOffset),
				AtlasUv(new Vector2(1f, 0f), source, textureScale, textureOffset)
			]);
			triangles.AddRange([start, start + 1, start + 2, start, start + 2, start + 3]);
		}
	}

	private static Vector2 AtlasUv(Vector2 uv, MeshSettings.SettingItem.UVSource source, Vector2 textureScale,
		Vector2 textureOffset)
	{
		if (source == MeshSettings.SettingItem.UVSource.Whole) return Vector2.Scale(uv, textureScale) + textureOffset;
		var index = (int)source;
		var column = index % AtlasColumns;
		var row = index / AtlasColumns;
		return new Vector2(column * AtlasTileSize + AtlasPadding + uv.x * AtlasContentSize,
			row * AtlasTileSize + AtlasPadding + uv.y * AtlasContentSize);
	}
}
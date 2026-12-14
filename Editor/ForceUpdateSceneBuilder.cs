using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace ForceUpdateKit.Editor
{
    /// <summary>
    /// Generates the popup sprites, the popup prefab and ForceUpdateScene from code, so the whole
    /// look can be rebuilt (or restyled by editing the constants below) with one menu click.
    /// </summary>
    internal static class ForceUpdateSceneBuilder
    {
        private static string _root;

        /// <summary>
        /// Folder of the package: <c>Assets/ForceUpdate</c> after a .unitypackage import, or
        /// <c>Packages/com.blackgems.forceupdate</c> when installed with the Package Manager.
        /// </summary>
        internal static string Root
        {
            get
            {
                if (_root == null)
                {
                    string asmdef = UnityEditor.Compilation.CompilationPipeline
                        .GetAssemblyDefinitionFilePathFromAssemblyName("ForceUpdate.Editor");
                    _root = string.IsNullOrEmpty(asmdef)
                        ? "Assets/ForceUpdate"
                        : Path.GetDirectoryName(Path.GetDirectoryName(asmdef)).Replace('\\', '/');
                }

                return _root;
            }
        }

        /// <summary>True when the package was installed from Git or a registry: its files cannot be changed.</summary>
        internal static bool IsReadOnlyInstall
        {
            get
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(Root);
                return info != null &&
                       info.source != UnityEditor.PackageManager.PackageSource.Embedded &&
                       info.source != UnityEditor.PackageManager.PackageSource.Local;
            }
        }

        internal static string PrefabPath { get { return Root + "/Prefabs/ForceUpdatePopup.prefab"; } }
        internal static string ScenePath { get { return Root + "/Scenes/ForceUpdateScene.unity"; } }
        internal static string FontPath { get { return Root + "/Fonts/ForceUpdateFont SDF.asset"; } }
        private static string SpritesDir { get { return Root + "/Sprites"; } }

        // The popup is English only: printable ASCII plus the usual typographic punctuation.
        private const string FontCharacters =
            " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~" +
            "\u2018\u2019\u201C\u201D\u2013\u2014\u2026\u2022\u00A9\u00AE\u2122";

        private static TMP_FontAsset _font;

        private const int UiLayer = 5;

        private static readonly Color BackdropColor = new Color32(0x0F, 0x17, 0x2A, 0xFF);
        private static readonly Color CardColor = Color.white;
        private static readonly Color AccentColor = new Color32(0x25, 0x63, 0xEB, 0xFF);
        private static readonly Color BadgeColor = new Color32(0xE6, 0xEE, 0xFF, 0xFF);
        private static readonly Color TitleColor = new Color32(0x0F, 0x17, 0x2A, 0xFF);
        private static readonly Color MessageColor = new Color32(0x47, 0x55, 0x69, 0xFF);
        private static readonly Color FootnoteColor = new Color32(0x94, 0xA3, 0xB8, 0xFF);

        [MenuItem("Tools/Force Update/Advanced/Rebuild Popup Prefab And Scene", true)]
        private static bool RebuildMenuValidate()
        {
            return !IsReadOnlyInstall;
        }

        [MenuItem("Tools/Force Update/Advanced/Rebuild Popup Prefab And Scene", priority = 200)]
        private static void RebuildMenu()
        {
            if (EditorUtility.DisplayDialog("Force Update",
                    "Rebuild the popup prefab and ForceUpdateScene from code?\nManual edits to them will be lost.",
                    "Rebuild", "Cancel"))
            {
                Rebuild();
            }
        }

        internal static void Rebuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[ForceUpdate] Leave Play mode before rebuilding the popup.");
                return;
            }

            if (IsReadOnlyInstall)
            {
                Debug.LogWarning("[ForceUpdate] The package is installed read-only (Git or registry). " +
                                 "Embed it or import the .unitypackage to rebuild the popup.");
                return;
            }

            if (SceneManager.GetSceneByPath(ScenePath).isLoaded)
            {
                Debug.LogWarning("[ForceUpdate] Close ForceUpdateScene before rebuilding it.");
                return;
            }

            Directory.CreateDirectory(SpritesDir);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));

            Sprite rounded = WriteSprite("fu_rounded.png", 128, 48, (x, y) => Coverage(RoundedBox(x - 64f, y - 64f, 64f, 48f)));
            Sprite circle = WriteSprite("fu_circle.png", 256, 0, (x, y) => Coverage(Length(x - 128f, y - 128f) - 127f));
            Sprite arrow = WriteSprite("fu_arrow.png", 256, 0, ArrowAlpha);
            Sprite shadow = WriteSprite("fu_shadow.png", 256, 112,
                (x, y) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(64f, -24f, RoundedBox(x - 128f, y - 128f, 64f, 48f))));

            _font = EnsureFont();

            GameObject popup = BuildPopup(rounded, circle, arrow, shadow);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(popup, PrefabPath);
            UnityEngine.Object.DestroyImmediate(popup);

            BuildScene(prefab);

            AssetDatabase.SaveAssets();
            Debug.Log("[ForceUpdate] Rebuilt " + PrefabPath + " and " + ScenePath);
        }

        // ------------------------------------------------------------------ popup

        private static GameObject BuildPopup(Sprite rounded, Sprite circle, Sprite arrow, Sprite shadow)
        {
            var root = new GameObject("ForceUpdatePopup", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            root.layer = UiLayer;

            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;

            // Expand on a square reference keeps the card the same share of the short side in
            // portrait and in landscape.
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            RectTransform backdrop = Child("Backdrop", root.transform);
            Stretch(backdrop, 0f, 0f, 0f, 0f);
            AddImage(backdrop, null, BackdropColor, true);

            RectTransform safeArea = Child("SafeArea", root.transform);
            Stretch(safeArea, 0f, 0f, 0f, 0f);
            safeArea.gameObject.AddComponent<SafeAreaFitter>();

            RectTransform card = Child("Card", safeArea);
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(860f, 0f);

            var layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(64, 64, 60, 40);
            layout.spacing = 26f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = card.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            RectTransform shadowRect = Child("Shadow", card);
            shadowRect.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Stretch(shadowRect, -64f, -84f, -64f, -44f);
            AddImage(shadowRect, shadow, new Color(0f, 0f, 0f, 0.55f), false).type = Image.Type.Sliced;

            RectTransform background = Child("Background", card);
            background.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Stretch(background, 0f, 0f, 0f, 0f);
            AddImage(background, rounded, CardColor, false).type = Image.Type.Sliced;

            RectTransform iconHolder = Child("Icon", card);
            SetHeight(iconHolder, 176f);

            RectTransform badge = Child("Badge", iconHolder);
            badge.anchorMin = badge.anchorMax = badge.pivot = new Vector2(0.5f, 0.5f);
            badge.sizeDelta = new Vector2(176f, 176f);
            AddImage(badge, circle, BadgeColor, false);

            RectTransform arrowRect = Child("Arrow", badge);
            arrowRect.anchorMin = arrowRect.anchorMax = arrowRect.pivot = new Vector2(0.5f, 0.5f);
            arrowRect.sizeDelta = new Vector2(108f, 108f);
            AddImage(arrowRect, arrow, AccentColor, false);

            TMP_Text title = AddText(Child("Title", card), "Update required", 60f, FontStyles.Bold, TitleColor);
            TMP_Text message = AddText(Child("Message", card),
                "A new version of the game is available. Please update to keep playing.", 36f, FontStyles.Normal, MessageColor);
            message.lineSpacing = 8f;

            SetHeight(Child("Spacer", card), 6f);

            RectTransform buttonRect = Child("UpdateButton", card);
            SetHeight(buttonRect, 132f);
            Image buttonImage = AddImage(buttonRect, rounded, AccentColor, true);
            buttonImage.type = Image.Type.Sliced;

            var button = buttonRect.gameObject.AddComponent<Button>();
            button.targetGraphic = buttonImage;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(0.94f, 0.94f, 0.94f, 1f);
            colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
            colors.selectedColor = Color.white;
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;

            RectTransform labelRect = Child("Label", buttonRect);
            Stretch(labelRect, 24f, 0f, 24f, 0f);
            TMP_Text buttonLabel = AddText(labelRect, "Update", 46f, FontStyles.Bold, Color.white);

            TMP_Text version = AddText(Child("Version", card), "v1.0.0 (1)", 24f, FontStyles.Normal, FootnoteColor);

            var popup = root.AddComponent<ForceUpdatePopup>();
            var serialized = new SerializedObject(popup);
            serialized.FindProperty("_title").objectReferenceValue = title;
            serialized.FindProperty("_message").objectReferenceValue = message;
            serialized.FindProperty("_buttonLabel").objectReferenceValue = buttonLabel;
            serialized.FindProperty("_versionLabel").objectReferenceValue = version;
            serialized.FindProperty("_updateButton").objectReferenceValue = button;
            serialized.FindProperty("_card").objectReferenceValue = card;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            return root;
        }

        private static void BuildScene(GameObject prefab)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener), typeof(ForceUpdateSceneCamera));
                cameraObject.tag = "MainCamera";
                SceneManager.MoveGameObjectToScene(cameraObject, scene);

                var camera = cameraObject.GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = BackdropColor;
                camera.cullingMask = 0;
                camera.orthographic = true;
                camera.useOcclusionCulling = false;
                camera.allowHDR = false;
                camera.allowMSAA = false;

                PrefabUtility.InstantiatePrefab(prefab, scene);
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        // ------------------------------------------------------------------ ui helpers

        private static RectTransform Child(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = UiLayer;
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private static void SetHeight(RectTransform rect, float height)
        {
            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.minHeight = height;
            element.preferredHeight = height;
        }

        private static Image AddImage(RectTransform rect, Sprite sprite, Color color, bool raycastTarget)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = raycastTarget;
            return image;
        }

        private static TMP_Text AddText(RectTransform rect, string text, float size, FontStyles style, Color color)
        {
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (_font != null)
            {
                label.font = _font;
            }

            label.text = text;
            label.fontSize = size;
            label.fontStyle = style;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            return label;
        }

        // ------------------------------------------------------------------ font

        /// <summary>
        /// The popup uses its own static font asset, so it looks the same in every game and never
        /// depends on the game's fonts. It is baked once from Liberation Sans (TMP Essentials).
        /// </summary>
        private static TMP_FontAsset EnsureFont()
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (existing != null)
            {
                return existing;
            }

            Font source = null;
            foreach (string guid in AssetDatabase.FindAssets("LiberationSans t:Font"))
            {
                source = AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(guid));
                if (source != null)
                {
                    break;
                }
            }

            if (source == null)
            {
                Debug.LogWarning("[ForceUpdate] LiberationSans.ttf (TMP Essentials) was not found, the popup font cannot be baked.");
                return null;
            }

            TMP_FontAsset font = TMP_FontAsset.CreateFontAsset(source, 72, 8, GlyphRenderMode.SDFAA, 1024, 1024,
                AtlasPopulationMode.Dynamic, false);
            if (!font.TryAddCharacters(FontCharacters, out string missing))
            {
                Debug.LogWarning("[ForceUpdate] Characters that did not fit the popup font atlas: " + missing);
            }

            font.atlasPopulationMode = AtlasPopulationMode.Static;
            font.name = "ForceUpdateFont SDF";

            Directory.CreateDirectory(Path.GetDirectoryName(FontPath));
            AssetDatabase.CreateAsset(font, FontPath);

            Texture2D atlas = font.atlasTextures[0];
            atlas.name = "ForceUpdateFont Atlas";
            AssetDatabase.AddObjectToAsset(atlas, font);

            Material material = font.material;
            material.name = "ForceUpdateFont Material";
            AssetDatabase.AddObjectToAsset(material, font);

            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(FontPath);
            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        }

        // ------------------------------------------------------------------ sprites

        private static Sprite WriteSprite(string fileName, int size, int border, Func<float, float, float> alphaAt)
        {
            string path = SpritesDir + "/" + fileName;

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float alpha = Mathf.Clamp01(alphaAt(x + 0.5f, y + 0.5f));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 100f;
            importer.spriteBorder = new Vector4(border, border, border, border);
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Signed distance to a rounded square centred on the origin.</summary>
        private static float RoundedBox(float x, float y, float half, float radius)
        {
            float qx = Mathf.Abs(x) - (half - radius);
            float qy = Mathf.Abs(y) - (half - radius);
            float outside = Length(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f));
            float inside = Mathf.Min(Mathf.Max(qx, qy), 0f);
            return outside + inside - radius;
        }

        /// <summary>A "download" glyph: arrow pointing down onto a tray line.</summary>
        private static float ArrowAlpha(float x, float y)
        {
            const float stroke = 15f;
            var p = new Vector2(x, y);
            float d = Segment(p, new Vector2(128f, 208f), new Vector2(128f, 96f));
            d = Mathf.Min(d, Segment(p, new Vector2(76f, 146f), new Vector2(128f, 94f)));
            d = Mathf.Min(d, Segment(p, new Vector2(180f, 146f), new Vector2(128f, 94f)));
            d = Mathf.Min(d, Segment(p, new Vector2(66f, 46f), new Vector2(190f, 46f)));
            return Coverage(d - stroke);
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        private static float Length(float x, float y)
        {
            return Mathf.Sqrt(x * x + y * y);
        }

        /// <summary>Anti-aliased coverage for a signed distance in pixels.</summary>
        private static float Coverage(float distance)
        {
            return Mathf.Clamp01(0.5f - distance);
        }
    }
}

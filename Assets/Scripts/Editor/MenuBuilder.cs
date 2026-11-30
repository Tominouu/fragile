using System.Collections.Generic;
using System.IO;
using Fragile.UI;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Fragile.EditorTools
{
    /// <summary>
    /// Fragile > Construire le menu : scène Menu d'après la maquette Figma « FRAGILE » (écran 1280×720) :
    /// fond du bar, deux bandeaux « FRAGILE », PLAY GAME (-> Trailer), CRÉDITS (fenêtre), QUIT (ferme le jeu).
    /// Le panneau flotte devant le joueur XR (rayon des manettes / mains, souris dans l'éditeur).
    /// Relançable : la scène Menu est reconstruite entièrement. Place aussi Menu en tête des scènes du build.
    /// </summary>
    public static class MenuBuilder
    {
        const string ScenePath = "Assets/Scenes/Menu.unity";
        const string Folder = "Assets/Menu";
        const string XROriginPrefab = "Assets/VRTemplateAssets/Prefabs/Setup/Complete XR Origin Set Up Hands Variant.prefab";
        const string HandsPermissionsPrefab = "Assets/VRTemplateAssets/Prefabs/Setup/Hands Permissions Manager.prefab";

        // Panneau : 1280×720 unités = 2,43 m de large, à 2,3 m devant le joueur.
        const float PanelScale = 0.0019f;
        static readonly Vector3 PanelPosition = new Vector3(0f, 1.5f, 2.3f);

        // Maquette : formes dessinées à 4 pixels par unité (net dans le casque).
        const int S = 4;

        static readonly Color Pale = Hex("E5E5E5"), Dark = Hex("1F1F1F"), Red = Hex("E1072A"), Grey = Hex("4D4C4C");
        const float Tracking = -3f;   // -0,03 em (letter-spacing de la maquette)

        static TMP_FontAsset s_Bold, s_ExtraBold;

        [MenuItem("Fragile/Construire le menu")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[Fragile] Quitte le mode Play d'abord."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            ImportImages();
            s_Bold = FontAsset("Poppins-Bold");
            s_ExtraBold = FontAsset("Poppins-ExtraBold");

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects()) Object.DestroyImmediate(root);

            // Ambiance : espace sombre, le panneau éclairé par lui-même (UI non éclairée).
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.25f, 0.24f, 0.23f);
            var sun = new GameObject("Directional Light").AddComponent<UnityEngine.Light>();
            sun.type = LightType.Directional; sun.intensity = 0.8f; sun.color = new Color(1f, 0.95f, 0.88f);
            sun.transform.rotation = Quaternion.Euler(40f, -30f, 0f);

            // Sol : le joueur XR a la gravité (sans sol, il tombe sans fin dès le lancement).
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Sol";
            floor.transform.localScale = new Vector3(4f, 1f, 4f);   // 40 × 40 m
            var floorMat = AssetDatabase.LoadAssetAtPath<Material>($"{Folder}/Sol.mat");
            if (floorMat == null)
            {
                floorMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(floorMat, $"{Folder}/Sol.mat");
            }
            floorMat.color = new Color(0.06f, 0.055f, 0.05f);
            floorMat.SetFloat("_Smoothness", 0.35f);
            EditorUtility.SetDirty(floorMat);
            floor.GetComponent<MeshRenderer>().sharedMaterial = floorMat;

            // Joueur XR (rayons et doigts capables de cliquer sur l'UI).
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(XROriginPrefab), scene);
            var cam = rig.GetComponentInChildren<Camera>(true);
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.035f, 0.033f, 0.032f);
            }
            var perm = AssetDatabase.LoadAssetAtPath<GameObject>(HandsPermissionsPrefab);
            if (perm != null) PrefabUtility.InstantiatePrefab(perm, scene);
            new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));

            BuildPanel();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            SetBuildOrder();
            AssetDatabase.SaveAssets();
            Debug.Log("[Fragile] Menu construit (Assets/Scenes/Menu.unity), placé en tête du build.");
        }

        // ------------------------------------------------------------------ panneau

        static void BuildPanel()
        {
            var canvasGo = new GameObject("Menu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster), typeof(TrackedDeviceGraphicRaycaster));
            canvasGo.layer = 5;
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var crt = (RectTransform)canvasGo.transform;
            crt.sizeDelta = new Vector2(1280f, 720f);
            crt.localScale = Vector3.one * PanelScale;
            crt.position = PanelPosition;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 4f; scaler.referencePixelsPerUnit = 100f;

            // Cadre 1280×720 : tout ce qui déborde (fond, bandeaux) est coupé, comme le cadre Figma.
            var frame = Place(crt, "Écran principal", 0f, 0f, 1280f, 720f);
            frame.gameObject.AddComponent<RectMask2D>();

            // Fond : capture du bar (object-cover) assombrie à 27 %.
            Img(frame, "Ambiance_Bar", -304f, -192f, 1627f, 915f, LoadSprite("Images/Ambiance_Bar"));
            Img(frame, "Voile", -304f, -192f, 1627f, 915f, null, new Color(14 / 255f, 14 / 255f, 14 / 255f, 0.27f));

            // Bandeaux « FRAGILE » (ordre de la maquette : le second passe par-dessus).
            Tape(frame, "Bandeau 1", new Vector2(805.12f, 208.74f), 6, 7.87f);
            Tape(frame, "Bandeau 2", new Vector2(618.49f, 243.37f), 5, -3.31f);

            var menu = canvasGo.AddComponent<MainMenu>();

            var play = MakeButton(frame, "PLAY GAME", 440f, 386f, 382f, 83f, Rounded("Bouton_Principal", 13f, 6f, Pale, Red), 50f);
            var credits = MakeButton(frame, "CRÉDITS", 514f, 498f, 234f, 57f, Rounded("Bouton", 8f, 0f, Pale, Pale), 30.628f);
            var quit = MakeButton(frame, "QUIT", 514f, 584f, 234f, 57f, Rounded("Bouton", 8f, 0f, Pale, Pale), 30.628f);
            UnityEventTools.AddPersistentListener(play.onClick, menu.Play);
            UnityEventTools.AddPersistentListener(credits.onClick, menu.OpenCredits);
            UnityEventTools.AddPersistentListener(quit.onClick, menu.Quit);

            var panel = Credits(frame, out var close);
            UnityEventTools.AddPersistentListener(close.onClick, menu.CloseCredits);

            var so = new SerializedObject(menu);
            so.FindProperty("m_Credits").objectReferenceValue = panel;
            var hidden = so.FindProperty("m_HiddenWithCredits");
            hidden.arraySize = 1;
            hidden.GetArrayElementAtIndex(0).objectReferenceValue = quit.gameObject;   // absent de l'écran des crédits
            so.ApplyModifiedPropertiesWithoutUndo();
            panel.SetActive(false);   // fermée au lancement
        }

        /// <summary>Bandeau incliné : bande claire avec ombre portée, mots « FRAGILE » rouges.</summary>
        static void Tape(RectTransform parent, string name, Vector2 center, int words, float rotZ)
        {
            const float pad = 25.357f, wordW = 255f, gap = 72.449f, h = 97.806f, blur = 11.5f;
            float w = pad * 2f + words * wordW + (words - 1) * gap;
            var tape = Place(parent, name, center.x - w / 2f, center.y - h / 2f, w, h, rotZ);
            // drop-shadow(0 0 11.5px rgba(0,0,0,.43)) : flou gaussien (sigma = rayon / 2), étendu à 3 sigma.
            float m = 3f * blur / 2f;
            var shadow = Img(tape, "Ombre", -m, -m, w + 2f * m, h + 2f * m, ShadowSprite(blur / 2f, 0.43f));
            shadow.pixelsPerUnitMultiplier = S;
            Img(tape, "Bande", 0f, 0f, w, h, null, Pale);
            for (int i = 0; i < words; i++)
                Label(tape, "FRAGILE", s_ExtraBold, 65.204f, Red, pad + i * (wordW + gap), 0f, wordW, h);
        }

        static Button MakeButton(RectTransform parent, string text, float x, float y, float w, float h, Sprite sprite, float size)
        {
            var bg = Img(parent, text, x, y, w, h, sprite);
            bg.pixelsPerUnitMultiplier = S;
            bg.raycastTarget = true;   // cliquable (rayon, doigt, souris)
            var b = bg.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            var c = b.colors;
            c.normalColor = Color.white; c.highlightedColor = new Color(0.86f, 0.86f, 0.86f);
            c.pressedColor = new Color(0.72f, 0.72f, 0.72f); c.selectedColor = Color.white; c.fadeDuration = 0.08f;
            b.colors = c;
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
            Label((RectTransform)bg.transform, text, s_Bold, size, Dark, 0f, 0f, w, h);
            return b;
        }

        /// <summary>Fenêtre des crédits (maquette « Group 753 » et photos de l'équipe).</summary>
        static GameObject Credits(RectTransform frame, out Button close)
        {
            var root = Place(frame, "Crédits", 0f, 0f, 1280f, 720f);
            // Bloque les clics vers le menu derrière la fenêtre.
            Img(root, "Bloqueur", 0f, 0f, 1280f, 720f, null, new Color(0f, 0f, 0f, 0f)).raycastTarget = true;

            Sliced(root, "Fenêtre", 209f, 87f, 862f, 545f, Rounded("Fenetre", 22f, 8f, Pale, Dark));
            Label(root, "CRÉDITS", s_Bold, 50f, Dark, 540f, 132f, 201f, 75f);

            // MADE BY : cadre des noms, étiquette sombre par-dessus le trait du cadre.
            Sliced(root, "Cadre équipe", 277f, 246f, 726f, 211f, Rounded("Cadre", 9.18f, 5f, Color.clear, Dark));
            Tag(root, "MADE BY", 351f, 226f, 109f);
            string[] left = { "NOÉ BLANQUART", "CHARLOTTE DUCONSEIL", "TOM DETAEVERNIER" };
            string[] right = { "LILI-JEANNE FLOUREZ", "TOM LECLERCQ", "YWAN NOBILET" };
            for (int i = 0; i < 3; i++)
            {
                Label(root, left[i], s_Bold, 23.485f, Grey, 354f, 290.06f + i * 51.44f, 265f, 35f);
                Label(root, right[i], s_Bold, 23.485f, Grey, 720f, 290f + i * 51f, 239f, 35f);
            }

            // Photos (casque VR) devant chaque nom.
            Photo(root, "Photo_Noe", 333f, 282f, 50f);
            Photo(root, "Photo_LiliJeanne", 663f, 281f, 55f);
            Photo(root, "Photo_Tom", 693f, 331f, 58f);
            Photo(root, "Photo_Ywan", 697f, 387f, 52f);
            Photo(root, "Photo_Tom2", 324f, 387f, 48f);
            Photo(root, "Photo_Charlotte", 322.38f - 26.115f, 357.38f - 26.115f, 52.23f, 13.18f);

            Info(root, "SFX BY", "MAJIN7", 330f, 158f, 342.065f, 85.786f, 366f, 87f);
            Info(root, "MADE WITH", "UNITY", 519f, 188f, 529f, 134.786f, 570f, 87f);
            Info(root, "TYPOGRAPHIE", "POPPINS", 737f, 212f, 750f, 159.786f, 786f, 115f);

            // Croix de fermeture.
            var bg = Sliced(root, "Fermer", 1011f, 114f, 30f, 30f, Rounded("Fermer", 3.529f, 2.496f, Pale, Dark));
            bg.raycastTarget = true;
            close = bg.gameObject.AddComponent<Button>();
            close.targetGraphic = bg;
            var c = close.colors; c.highlightedColor = new Color(0.86f, 0.86f, 0.86f); c.pressedColor = new Color(0.72f, 0.72f, 0.72f); close.colors = c;
            var icon = Img((RectTransform)bg.transform, "Croix", 1016.7f - 1011f, 119.99f - 114f, 18.529f, 17.912f, LoadSprite("Images/Fermer"));
            icon.raycastTarget = false;

            return root.gameObject;
        }

        /// <summary>Encadré du bas : cadre, étiquette sombre, valeur.</summary>
        static void Info(RectTransform parent, string tag, string value, float boxX, float boxW, float tagX, float tagW, float valueX, float valueW)
        {
            Sliced(parent, "Cadre " + tag, boxX, 503f, boxW, 74f, Rounded("Cadre", 9.18f, 5f, Color.clear, Dark));
            Tag(parent, tag, tagX, 483.864f, tagW);
            Label(parent, value, s_Bold, 23.485f, Grey, valueX, 529f, valueW, 35f);
        }

        static void Tag(RectTransform parent, string text, float x, float y, float w)
        {
            var bg = Sliced(parent, "Étiquette " + text, x, y, w, 35.136f, Rounded("Etiquette", 7.68f, 0f, Dark, Dark));
            Label((RectTransform)bg.transform, text, s_Bold, 21.332f, Pale, 0f, 0f, w, 35.136f);
        }

        static void Photo(RectTransform parent, string file, float x, float y, float size, float rotZ = 0f)
        {
            var img = Img(parent, file, x, y, size, size, LoadSprite("Images/" + file));
            img.transform.localRotation = Quaternion.Euler(0f, 0f, rotZ);
            img.preserveAspect = true;
        }

        // ------------------------------------------------------------------ briques UI

        /// <summary>Rectangle placé comme dans Figma : (x, y) = coin haut-gauche dans le parent, rotation autour du centre.</summary>
        static RectTransform Place(Transform parent, string name, float x, float y, float w, float h, float rotZ = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x + w / 2f, -(y + h / 2f));
            rt.localRotation = Quaternion.Euler(0f, 0f, rotZ);
            return rt;
        }

        static Image Img(RectTransform parent, string name, float x, float y, float w, float h, Sprite sprite, Color? color = null)
        {
            var img = Place(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color ?? Color.white;
            img.raycastTarget = false;
            if (sprite != null && sprite.border != Vector4.zero) img.type = Image.Type.Sliced;
            return img;
        }

        static Image Sliced(RectTransform parent, string name, float x, float y, float w, float h, Sprite sprite)
        {
            var img = Img(parent, name, x, y, w, h, sprite);
            img.pixelsPerUnitMultiplier = S;
            return img;
        }

        static TextMeshProUGUI Label(RectTransform parent, string text, TMP_FontAsset font, float size, Color color, float x, float y, float w, float h)
        {
            var t = Place(parent, text, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.characterSpacing = Tracking;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            return t;
        }

        static Color Hex(string hex) { ColorUtility.TryParseHtmlString("#" + hex, out var c); return c; }

        // ------------------------------------------------------------------ ressources

        static Sprite LoadSprite(string pathNoExt) => AssetDatabase.LoadAssetAtPath<Sprite>($"{Folder}/{pathNoExt}.png");

        static void ImportImages()
        {
            foreach (var file in Directory.GetFiles($"{Folder}/Images", "*.png"))
            {
                var path = file.Replace('\\', '/');
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                if (imp == null) continue;
                bool background = path.EndsWith("Ambiance_Bar.png");
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.alphaIsTransparency = true;
                imp.mipmapEnabled = true;
                imp.maxTextureSize = background ? 2048 : path.EndsWith("Fermer.png") ? 128 : 256;
                imp.textureCompression = path.EndsWith("Fermer.png") ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
                imp.SaveAndReimport();
            }
        }

        /// <summary>Police TextMeshPro (SDF) créée depuis le .ttf Poppins (licence OFL, Assets/Menu/Fonts/OFL.txt).
        /// Rangée dans Resources : le panneau des missions la charge en jeu.</summary>
        static TMP_FontAsset FontAsset(string name)
        {
            string path = $"{Folder}/Resources/{name} SDF.asset";
            var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (fa != null) return fa;
            var font = AssetDatabase.LoadAssetAtPath<Font>($"{Folder}/Fonts/{name}.ttf");
            fa = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic);
            fa.name = name + " SDF";
            AssetDatabase.CreateAsset(fa, path);
            fa.atlasTextures[0].name = name + " Atlas";
            AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
            fa.material.name = name + " Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
            fa.TryAddCharacters("ABCDEFGHIJKLMNOPQRSTUVWXYZÉÈÀÇ0123456789-' ");
            EditorUtility.SetDirty(fa);
            AssetDatabase.SaveAssets();
            return fa;
        }

        /// <summary>
        /// Rectangle arrondi découpable en 9 (bordure CSS intérieure), dessiné à S pixels par unité avec anticrénelage.
        /// </summary>
        static Sprite Rounded(string name, float radius, float stroke, Color fill, Color strokeColor)
        {
            string path = $"{Folder}/Resources/Sprites/{name}.png";
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (existing != null) return existing;

            float R = radius * S, W = stroke * S;
            int border = Mathf.CeilToInt(Mathf.Max(R, W)) + 1, size = border * 2 + 2;
            float half = size / 2f;
            var px = new Color[size * size];
            const int ss = 4;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Vector4 acc = Vector4.zero;
                    for (int sy = 0; sy < ss; sy++)
                        for (int sx = 0; sx < ss; sx++)
                        {
                            var p = new Vector2(x + (sx + 0.5f) / ss - half, y + (sy + 0.5f) / ss - half);
                            var q = new Vector2(Mathf.Abs(p.x) - (half - R), Mathf.Abs(p.y) - (half - R));
                            float d = Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - R;
                            if (d >= 0f) continue;
                            var c = W > 0f && d > -W ? strokeColor : fill;
                            acc += new Vector4(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
                        }
                    acc /= ss * ss;
                    px[y * size + x] = acc.w > 0f ? new Color(acc.x / acc.w, acc.y / acc.w, acc.z / acc.w, acc.w) : new Color(0f, 0f, 0f, 0f);
                }
            return SaveSprite(path, size, size, px, border);
        }

        /// <summary>Ombre portée floue (gaussienne) d'un rectangle, découpable en 9.</summary>
        static Sprite ShadowSprite(float sigma, float opacity)
        {
            string path = $"{Folder}/Resources/Sprites/Ombre_Bandeau.png";
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (existing != null) return existing;
            int m = Mathf.CeilToInt(3f * sigma * S), size = m * 2 + 2;
            float sg = sigma * S * Mathf.Sqrt(2f);
            // Rectangle de 2 px au centre, bords à m px des bords de la texture.
            float a0 = m, a1 = size - m;
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float fx = 0.5f * (Erf((x + 0.5f - a0) / sg) - Erf((x + 0.5f - a1) / sg));
                    float fy = 0.5f * (Erf((y + 0.5f - a0) / sg) - Erf((y + 0.5f - a1) / sg));
                    px[y * size + x] = new Color(0f, 0f, 0f, opacity * fx * fy);
                }
            return SaveSprite(path, size, size, px, m);
        }

        static float Erf(float x)
        {
            // Abramowitz & Stegun 7.1.26
            float t = 1f / (1f + 0.3275911f * Mathf.Abs(x));
            float y = 1f - (((((1.061405429f * t - 1.453152027f) * t) + 1.421413741f) * t - 0.284496736f) * t + 0.254829592f) * t * Mathf.Exp(-x * x);
            return x >= 0f ? y : -y;
        }

        static Sprite SaveSprite(string path, int w, int h, Color[] px, int border)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spriteBorder = new Vector4(border, border, border, border);
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = false;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.wrapMode = TextureWrapMode.Clamp;
            var settings = new TextureImporterSettings();
            imp.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            imp.SetTextureSettings(settings);
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Menu en premier dans le build, puis Trailer et Bar (les autres scènes gardent leur état).</summary>
        static void SetBuildOrder()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == ScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}

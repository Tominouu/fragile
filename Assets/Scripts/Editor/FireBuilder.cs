using System.Collections.Generic;
using System.IO;
using Fragile.Breakables;
using Fragile.Fire;
using Fragile.Grab;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Fragile.EditorTools
{
    /// <summary>
    /// Fragile > Feu > Préparer le feu :
    /// - textures (flamme, fumée, suie) et matériaux de particules URP du feu, rangés dans Resources (FireAssets) ;
    /// - l'extincteur du Bar devient fonctionnel : la bouteille se sépare de son socle (qui reste au sol), elle se prend
    ///   par la poignée ou par le corps, et la gâchette déclenche le jet de poudre (<see cref="FireExtinguisher"/>).
    /// Le bois du Bar n'a rien à préparer : chaque objet cassable en bois devient inflammable au lancement (<see cref="Flammable"/>).
    /// Relançable.
    /// </summary>
    public static class FireBuilder
    {
        const string Folder = "Assets/Bar/Feu";
        const string BarScene = "Assets/Scenes/Bar.unity";
        const string ExtinguisherModel = "Assets/Bar/Models/Mobilier/korean_fire_extinguisher_01/korean_fire_extinguisher_01.fbx";

        [MenuItem("Fragile/Feu/Préparer le feu")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[Fragile] Quitte le mode Play d'abord."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory($"{Folder}/Resources");

            var assets = BuildAssets();
            var scene = EditorSceneManager.OpenScene(BarScene, OpenSceneMode.Single);
            bool ok = SetupExtinguisher();
            bool placed = PlaceFlamethrower();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Fragile] Feu prêt : matériaux ({AssetDatabase.GetAssetPath(assets)}), extincteur {(ok ? "fonctionnel" : "INTROUVABLE")}, " +
                      $"lance-flammes {(placed ? "sur son râtelier (mur ouest, au-dessus de l'extincteur)" : "MODÈLE ABSENT")}.");
        }

        // ------------------------------------------------------------------ lance-flammes

        const string FlamethrowerModel = "Assets/Bar/Armes/Modeles/Lance_Flammes";
        // Repères du modèle (Blender, mesurés à l'export), une fois tourné canon vers +Z et la poignée à l'origine.
        static readonly Vector3 GripInModel = new Vector3(0f, -0.0745f, 0.2879f);       // centre de la poignée-pistolet
        static readonly Vector3 TipInModel = new Vector3(0f, -0.0678f, -0.5605f);       // bout de la lance (le jet part vers -Z du modèle)
        static readonly Vector3 GripAxis = new Vector3(0f, 0.961f, 0.276f);             // poignée inclinée vers l'arrière

        /// <summary>
        /// Lance-flammes artisanal (tube d'acier, tête de chalumeau en laiton, bouteille de gaz sous le tube, poignée en
        /// noyer), sur un râtelier du mur ouest juste au-dessus de l'extincteur : le danger et le remède côte à côte.
        /// Il se prend par la poignée (prise d'arme : la lance suit la main) ; gâchette = jet (<see cref="Flamethrower"/>).
        /// </summary>
        static bool PlaceFlamethrower()
        {
            BlenderModelImporter.ImportFolder(FlamethrowerModel);
            var fbx = $"{FlamethrowerModel}/Lance_Flammes.fbx";
            if (AssetImporter.GetAtPath(fbx) is ModelImporter mi && !mi.isReadable) { mi.isReadable = true; mi.SaveAndReimport(); }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (model == null) return false;

            var old = GameObject.Find("Lance-flammes (râtelier)");
            if (old != null) Object.DestroyImmediate(old);
            var group = new GameObject("Lance-flammes (râtelier)").transform;

            // --- l'arme : racine = centre de la poignée, canon vers +Z.
            var root = new GameObject("Lance-flammes");
            root.transform.SetParent(group, false);
            var visuals = new GameObject("Visuals").transform; visuals.SetParent(root.transform, false);
            var m = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(m, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            m.name = "Modèle";
            m.transform.SetParent(visuals, false);
            var turn = Quaternion.Euler(0f, 180f, 0f);
            m.transform.localRotation = turn;
            m.transform.localPosition = -(turn * GripInModel);
            foreach (var r in m.GetComponentsInChildren<MeshRenderer>())
            {
                r.receiveGI = ReceiveGI.LightProbes;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            Vector3 InRoot(Vector3 modelPoint) => m.transform.localPosition + turn * modelPoint;

            var nozzle = new GameObject("Bouche").transform;
            nozzle.SetParent(visuals, false);
            nozzle.localPosition = InRoot(TipInModel) + Vector3.forward * 0.01f;

            // Poignée invisible mesurée par la prise (cylindre aux dimensions de la crosse en noyer).
            var grip = new GameObject("Poignée (prise)").transform;
            grip.SetParent(visuals, false);
            grip.localRotation = Quaternion.FromToRotation(Vector3.up, GripAxis.normalized);
            grip.localScale = new Vector3(0.032f, 0.06f, 0.046f);
            grip.gameObject.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");

            // Colliders : tube, tête, bouteille, poignée.
            var tubeY = InRoot(new Vector3(0f, 0f, 0f)).y;
            AddBox(root, new Vector3(0f, tubeY, InRoot(new Vector3(0, 0, 0.0475f)).z), new Vector3(0.05f, 0.05f, 0.6f));
            AddBox(root, new Vector3(0f, tubeY - 0.03f, InRoot(new Vector3(0, 0, -0.405f)).z), new Vector3(0.05f, 0.09f, 0.32f));
            var tank = root.AddComponent<CapsuleCollider>();
            tank.direction = 2; tank.radius = 0.094f; tank.height = 0.29f;
            tank.center = new Vector3(0f, tubeY - 0.122f, InRoot(new Vector3(0, 0, 0.0055f)).z);
            AddBox(root, new Vector3(0f, -0.005f, 0f), new Vector3(0.035f, 0.13f, 0.06f));

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 4.5f;                        // bouteille de gaz pleine + tube et tête
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.isKinematic = true;                 // posé sur son râtelier jusqu'à ce qu'on le prenne

            var surface = root.AddComponent<GripSurface>();
            var gso = new SerializedObject(surface);
            gso.FindProperty("m_LocalAxis").vector3Value = GripAxis.normalized;
            gso.FindProperty("m_Source").objectReferenceValue = grip;
            gso.FindProperty("m_EndMargin").floatValue = 0.01f;
            gso.FindProperty("m_FixedAim").boolValue = true;
            gso.FindProperty("m_AimLocal").vector3Value = Vector3.forward;
            gso.FindProperty("m_UpLocal").vector3Value = Vector3.up;
            gso.ApplyModifiedPropertiesWithoutUndo();

            var grab = root.AddComponent<HandGripGrabInteractable>();
            grab.selectMode = InteractableSelectMode.Single;
            grab.useDynamicAttach = true;
            grab.matchAttachPosition = true; grab.matchAttachRotation = true;
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;   // la lance suit la main sans traîne : on vise
            grab.throwOnDetach = true;
            grab.predictedVisualsTransform = visuals;
            var hso = new SerializedObject(grab);
            hso.FindProperty("m_FreeOnRelease").boolValue = true;
            hso.FindProperty("m_ThrowBoost").floatValue = 0.95f;
            hso.FindProperty("m_MaxThrowSpeed").floatValue = 9f;
            hso.ApplyModifiedPropertiesWithoutUndo();
            root.AddComponent<UnityEngine.XR.Interaction.Toolkit.Transformers.XRGeneralGrabTransformer>();

            var ft = root.AddComponent<Flamethrower>();
            var fso = new SerializedObject(ft);
            fso.FindProperty("m_Nozzle").objectReferenceValue = nozzle;
            fso.ApplyModifiedPropertiesWithoutUndo();

            // --- le râtelier : mur ouest, au-dessus de l'extincteur, lance vers le nord.
            var probe = new Vector3(-4.2f, 1.55f, -0.5f);   // au nord de la porte de sortie (z < -1,13), au-dessus de l'extincteur
            float wallX = -5.0f;
            foreach (var h in Physics.RaycastAll(probe, Vector3.left, 3f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.GetComponentInParent<Rigidbody>() == null && h.normal.x > 0.7f) { wallX = Mathf.Max(wallX, h.point.x); }
            const float board = 0.02f, halfWidth = 0.097f, tubeHeight = 1.55f;
            var forward = Vector3.forward;   // la lance pointe vers le nord, le long du mur
            root.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            // Centre de l'arme (du talon au bout de la lance) sur le point visé, flanc contre la planchette.
            float rearZ = InRoot(new Vector3(0, 0, 0.345f)).z, tipZ = nozzle.localPosition.z;
            float centerOffset = (rearZ + tipZ) / 2f;
            root.transform.position = new Vector3(wallX + board + halfWidth + 0.004f, tubeHeight - tubeY, probe.z - centerOffset);

            var wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/Bar/Lighting/Corniche_Bois.mat");
            var brass = AssetDatabase.LoadAssetAtPath<Material>("Assets/Bar/Lighting/Laiton.mat");
            var rack = new GameObject("Râtelier").transform;
            rack.SetParent(group, false);
            var inward = Vector3.right;
            float tubeBottom = tubeHeight - 0.022f;
            // Planchette de noyer derrière l'arme, de la bouteille au-dessus du tube.
            float top = tubeHeight + 0.07f, bottom = tubeHeight - 0.27f;
            float length = tipZ - rearZ + 0.1f;
            Prim(rack, "Planchette", PrimitiveType.Cube, new Vector3(wallX + board / 2f, (top + bottom) / 2f, probe.z),
                Quaternion.LookRotation(inward), new Vector3(length, top - bottom, board), wood);
            // Deux chevilles en laiton sous le tube : derrière la bouteille et devant elle.
            foreach (var along in new[] { InRoot(new Vector3(0, 0, 0.16f)).z, InRoot(new Vector3(0, 0, -0.18f)).z })
            {
                var z = root.transform.position.z + along;
                float depth = halfWidth * 2f + 0.02f;
                Prim(rack, "Cheville", PrimitiveType.Cylinder, new Vector3(wallX + board + depth / 2f, tubeBottom - 0.008f, z),
                    Quaternion.FromToRotation(Vector3.up, inward), new Vector3(0.016f, depth / 2f, 0.016f), brass);
                var tip = Prim(rack, "Bout", PrimitiveType.Sphere, new Vector3(wallX + board + depth, tubeBottom - 0.002f, z),
                    Quaternion.identity, Vector3.one * 0.022f, brass);
                Object.DestroyImmediate(tip.GetComponent<Collider>());
            }
            Undo.RegisterCreatedObjectUndo(group.gameObject, "Lance-flammes");
            return true;
        }

        static void AddBox(GameObject go, Vector3 center, Vector3 size)
        {
            var b = go.AddComponent<BoxCollider>(); b.center = center; b.size = size;
        }

        static GameObject Prim(Transform parent, string name, PrimitiveType type, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            if (mat != null) r.sharedMaterial = mat;
            r.receiveGI = ReceiveGI.LightProbes;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        // ------------------------------------------------------------------ matériaux

        public static FireAssets BuildAssets()
        {
            var flameTex = Texture($"{Folder}/Flamme.png", 128, FlameAt, Color.white);
            var smokeTex = Texture($"{Folder}/Fumee.png", 128, SmokeAt, Color.white);
            var sootTex = Texture($"{Folder}/Suie.png", 128, SootAt, Color.black);
            var dot = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Bar/FX/Particule_Rond.png");

            string path = $"{Folder}/Resources/FireAssets.asset";
            var a = AssetDatabase.LoadAssetAtPath<FireAssets>(path);
            if (a == null) { a = ScriptableObject.CreateInstance<FireAssets>(); AssetDatabase.CreateAsset(a, path); }
            a.flame = Particle("Flamme", flameTex, Color.white, additive: true);
            a.smoke = Particle("Fumée", smokeTex, Color.white, additive: false);
            a.ember = Particle("Braise", dot != null ? dot : flameTex, Color.white, additive: true);
            a.powder = Particle("Poudre extincteur", smokeTex, Color.white, additive: false);
            a.scorch = Particle("Suie", sootTex, new Color(0.03f, 0.025f, 0.02f, 0.85f), additive: false);
            EditorUtility.SetDirty(a);
            return a;
        }

        /// <summary>Matériau de particules URP (non éclairé) : additif pour ce qui brille, transparent sinon.</summary>
        static Material Particle(string name, Texture2D tex, Color color, bool additive)
        {
            string path = $"{Folder}/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);
            m.SetFloat("_ColorMode", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = 3000;
            m.SetOverrideTag("RenderType", "Transparent");
            EditorUtility.SetDirty(m);
            return m;
        }

        delegate float Mask(float x, float y);   // x, y dans [-1, 1]

        static Texture2D Texture(string path, int size, Mask mask, Color rgb)
        {
            var px = new Color[size * size];
            for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    float x = (i + 0.5f) / size * 2f - 1f, y = (j + 0.5f) / size * 2f - 1f;
                    var c = rgb; c.a = Mathf.Clamp01(mask(x, y));
                    px[j * size + i] = c;
                }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.SetPixels(px); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = true;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float Fbm(float x, float y, int octaves = 4)
        {
            float v = 0f, a = 0.5f, f = 1f;
            for (int o = 0; o < octaves; o++) { v += a * Mathf.PerlinNoise(x * f + 13.7f * o, y * f + 7.1f * o); f *= 2f; a *= 0.5f; }
            return v / 0.9375f;
        }

        /// <summary>Langue de flamme : dégradé doux (gaussien), plus large en bas, effilé en haut, légèrement irrégulier.</summary>
        static float FlameAt(float x, float y)
        {
            float width = Mathf.Lerp(0.62f, 0.3f, (y + 1f) * 0.5f);
            float dx = x / width, dy = (y + 0.12f) / 0.9f;
            float r2 = dx * dx + dy * dy;
            float n = Fbm(x * 1.8f + 3f, y * 1.8f + 5f, 3);
            float edge = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.75f, 1f, Mathf.Max(Mathf.Abs(x), Mathf.Abs(y))));
            return Mathf.Exp(-r2 * 2.6f) * (0.78f + 0.3f * n) * edge;
        }

        /// <summary>Volute de fumée : boule douce aux contours cotonneux.</summary>
        static float SmokeAt(float x, float y)
        {
            float r2 = x * x + y * y;
            float n = Fbm(x * 2f + 11f, y * 2f + 2f, 4);
            float edge = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.8f, 1f, Mathf.Sqrt(r2)));
            return Mathf.Exp(-r2 * 2.4f) * (0.5f + 0.6f * n) * edge;
        }

        /// <summary>Tache de suie : noire au centre, irrégulière, qui s'estompe vers l'extérieur.</summary>
        static float SootAt(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float n = Fbm(x * 3f + 21f, y * 3f + 9f);
            return Mathf.SmoothStep(1f, 0f, r * 1.05f + (n - 0.5f) * 0.8f) * (0.6f + 0.4f * n);
        }

        // ------------------------------------------------------------------ extincteur

        /// <summary>
        /// La bouteille se détache de son socle : deux maillages (le socle est un bloc séparé du modèle). La bouteille est
        /// posée dans son socle (immobile) jusqu'à ce qu'on la prenne, ensuite libre.
        /// </summary>
        static bool SetupExtinguisher()
        {
            GameObject go = null;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
                if (mf.name == "Extincteur") { go = mf.gameObject; break; }
            if (go == null) return false;
            Undo.RegisterFullObjectHierarchyUndo(go, "Extincteur fonctionnel");

            var imp = (ModelImporter)AssetImporter.GetAtPath(ExtinguisherModel);
            if (imp != null && !imp.isReadable) { imp.isReadable = true; imp.SaveAndReimport(); }
            Mesh source = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(ExtinguisherModel)) if (o is Mesh m) source = m;
            var renderer = go.GetComponent<MeshRenderer>();
            var mats = renderer.sharedMaterials;

            // 1) Maillages séparés (bouteille / socle).
            Split(source, out var bottle, out var stand);

            // 2) Socle : objet immobile à part, à la place exacte.
            var standGo = go.transform.parent != null ? go.transform.parent.Find("Support extincteur")?.gameObject : null;
            if (standGo == null) standGo = new GameObject("Support extincteur");
            standGo.transform.SetParent(go.transform.parent, false);
            standGo.transform.SetPositionAndRotation(go.transform.position, go.transform.rotation);
            standGo.transform.localScale = go.transform.localScale;
            standGo.isStatic = go.isStatic;
            if (!standGo.TryGetComponent<MeshFilter>(out var smf)) smf = standGo.AddComponent<MeshFilter>();
            smf.sharedMesh = stand;
            if (!standGo.TryGetComponent<MeshRenderer>(out var smr)) smr = standGo.AddComponent<MeshRenderer>();
            smr.sharedMaterials = new[] { mats[0] };
            if (!standGo.TryGetComponent<BoxCollider>(out var sbox)) sbox = standGo.AddComponent<BoxCollider>();
            sbox.center = stand.bounds.center; sbox.size = stand.bounds.size;

            // 3) Bouteille : prise, jet de poudre. Plus de Breakable (un extincteur ne vole pas en éclats).
            go.GetComponent<MeshFilter>().sharedMesh = bottle;
            if (go.TryGetComponent<Breakable>(out var br)) Object.DestroyImmediate(br);
            foreach (var c in go.GetComponents<Collider>()) Object.DestroyImmediate(c);
            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.center = new Vector3(0f, 0.33f, 0.03f);
            capsule.radius = 0.095f; capsule.height = 0.58f;
            var head = go.AddComponent<BoxCollider>();   // tête : levier et poignée
            head.center = new Vector3(-0.035f, 0.61f, 0.03f); head.size = new Vector3(0.15f, 0.09f, 0.06f);

            if (!go.TryGetComponent<Rigidbody>(out var rb)) rb = go.AddComponent<Rigidbody>();
            rb.mass = 6f;                         // extincteur à poudre de 3 kg, plein
            rb.isKinematic = true;                // dans son socle jusqu'à ce qu'on le prenne
            rb.useGravity = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            // Sortie de la poudre : la tête de l'extincteur (le jet part juste devant, dans la direction de la main).
            var nozzle = go.transform.Find("Buse");
            if (nozzle == null) { nozzle = new GameObject("Buse").transform; nozzle.SetParent(go.transform, false); }
            nozzle.localPosition = new Vector3(0.055f, 0.578f, 0.03f);
            nozzle.localRotation = Quaternion.identity;

            // Prise : la bouteille à pleine main, debout dans le poing (on vise avec la main, comme un vrai lance-poudre).
            if (!go.TryGetComponent<GripSurface>(out var grip)) grip = go.AddComponent<GripSurface>();
            var gso = new SerializedObject(grip);
            gso.FindProperty("m_EndMargin").floatValue = 0.015f;
            gso.ApplyModifiedPropertiesWithoutUndo();
            if (!go.TryGetComponent<GripBars>(out var bars)) bars = go.AddComponent<GripBars>();
            bars.bars = new[]
            {
                // Axes mesurés sur le modèle (pas de recentrage automatique : le tuyau collé à la bouteille le fausserait).
                new GripBars.Bar { name = "Bouteille", from = new Vector3(0f, 0.14f, 0.03f), to = new Vector3(0f, 0.5f, 0.03f), radius = 0.1f },
            };
            EditorUtility.SetDirty(bars);

            if (!go.TryGetComponent<XRGrabInteractable>(out var grab)) grab = go.AddComponent<HandGripGrabInteractable>();
            grab.selectMode = InteractableSelectMode.Multiple;
            grab.useDynamicAttach = true;
            grab.matchAttachPosition = true; grab.matchAttachRotation = true;
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grab.throwOnDetach = true;
            grab.predictedVisualsTransform = null;
            grab.velocityScale = 0.9f; grab.angularVelocityScale = 0.8f;
            var hso = new SerializedObject(grab);
            hso.FindProperty("m_FreeOnRelease").boolValue = true;
            hso.FindProperty("m_ThrowBoost").floatValue = 1f;
            hso.FindProperty("m_MaxThrowSpeed").floatValue = 11f;
            hso.ApplyModifiedPropertiesWithoutUndo();

            if (!go.TryGetComponent<FireExtinguisher>(out var ext)) ext = go.AddComponent<FireExtinguisher>();
            var eso = new SerializedObject(ext);
            eso.FindProperty("m_Nozzle").objectReferenceValue = nozzle;
            eso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(go);
            return true;
        }

        /// <summary>Sépare le socle (bloc bas et large du modèle) de la bouteille, en gardant les sous-maillages et matériaux.</summary>
        static void Split(Mesh source, out Mesh bottle, out Mesh stand)
        {
            var v = source.vertices;
            // Îlots de triangles connectés (sommets soudés par position).
            var key = new Dictionary<Vector3Int, int>();
            var weld = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(v[i].x * 10000f), Mathf.RoundToInt(v[i].y * 10000f), Mathf.RoundToInt(v[i].z * 10000f));
                if (!key.TryGetValue(k, out var id)) { id = key.Count; key[k] = id; }
                weld[i] = id;
            }
            var parent = new int[key.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int s = 0; s < source.subMeshCount; s++)
            {
                var t = source.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    int a = Find(weld[t[i]]);
                    parent[Find(weld[t[i + 1]])] = a;
                    parent[Find(weld[t[i + 2]])] = a;
                }
            }
            // Le socle : l'îlot dont tout est sous 0,13 m et qui couvre toute l'empreinte.
            var islandMaxY = new Dictionary<int, float>();
            var islandWidth = new Dictionary<int, float>();
            foreach (var i in System.Linq.Enumerable.Range(0, v.Length))
            {
                int r = Find(weld[i]);
                islandMaxY[r] = Mathf.Max(islandMaxY.TryGetValue(r, out var y) ? y : float.MinValue, v[i].y);
                islandWidth[r] = Mathf.Max(islandWidth.TryGetValue(r, out var w) ? w : 0f, Mathf.Abs(v[i].x));
            }
            bool IsStand(int vertex) { int r = Find(weld[vertex]); return islandMaxY[r] < 0.13f && islandWidth[r] > 0.12f; }

            bottle = Extract(source, i => !IsStand(i), "Extincteur_Bouteille");
            stand = Extract(source, IsStand, "Extincteur_Socle");
        }

        static Mesh Extract(Mesh source, System.Func<int, bool> keep, string name)
        {
            // Seuls les sommets utilisés sont gardés (les limites du maillage, et donc ses colliders, sont justes).
            var sv = source.vertices; var sn = source.normals; var st = source.tangents; var su = source.uv;
            var remap = new Dictionary<int, int>();
            var verts = new List<Vector3>(); var normals = new List<Vector3>(); var tangents = new List<Vector4>(); var uvs = new List<Vector2>();
            var subs = new List<List<int>>();
            for (int s = 0; s < source.subMeshCount; s++)
            {
                var t = source.GetTriangles(s);
                var kept = new List<int>();
                for (int i = 0; i < t.Length; i += 3)
                {
                    if (!keep(t[i])) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int o = t[i + k];
                        if (!remap.TryGetValue(o, out var n))
                        {
                            n = verts.Count; remap[o] = n;
                            verts.Add(sv[o]);
                            if (sn.Length > 0) normals.Add(sn[o]);
                            if (st.Length > 0) tangents.Add(st[o]);
                            if (su.Length > 0) uvs.Add(su[o]);
                        }
                        kept.Add(n);
                    }
                }
                subs.Add(kept);
            }
            var m = new Mesh { name = name };
            m.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.SetVertices(verts);
            if (normals.Count == verts.Count) m.SetNormals(normals);
            if (tangents.Count == verts.Count) m.SetTangents(tangents);
            if (uvs.Count == verts.Count) m.SetUVs(0, uvs);
            m.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++) m.SetTriangles(subs[s], s);
            m.RecalculateBounds();
            string path = $"{Folder}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { EditorUtility.CopySerialized(m, existing); Object.DestroyImmediate(m); m = existing; }
            else AssetDatabase.CreateAsset(m, path);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}

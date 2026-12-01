using System.Collections.Generic;
using Fragile.Breakables;
using Fragile.Grab;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Fragile.EditorTools
{
    /// <summary>
    /// Fragile > Rendre les chaises attrapables : les tabourets et les fauteuils en bois du Bar se prennent à la main,
    /// se balancent et se lancent.
    /// - Prise réaliste : la main se referme sur la barre la plus proche (pied, accoudoir), doigts posés sur sa vraie forme
    ///   (<see cref="GripBars"/>), à une ou deux mains.
    /// - Poids réel (tabouret 6 kg, fauteuil 9 kg) : la chaise suit la main avec un peu d'inertie et part moins vite
    ///   qu'une bouteille.
    /// - Posée, elle reste immobile (Rigidbody cinématique : l'intro du Trailer n'y touche pas). Une fois prise, elle est
    ///   libre : elle tombe, roule, se lance.
    /// - Lancée, elle casse au premier choc franc ; tenue en main, elle s'abîme à chaque coup jusqu'à casser.
    /// Relançable : les réglages sont réappliqués.
    /// </summary>
    public static class ChairGrabBuilder
    {
        const string BarScene = "Assets/Scenes/Bar.unity";

        struct ChairType
        {
            public string name, model;
            public float mass;
            public GripBars.Bar[] bars;
        }

        static GripBars.Bar Bar(string name, Vector3 from, Vector3 to, float radius) =>
            new GripBars.Bar { name = name, from = from, to = to, radius = radius };

        static readonly ChairType[] Types =
        {
            // Tabouret métal : 4 pieds en biais (pieds au sol -> sous l'assise), repère du maillage.
            new ChairType
            {
                name = "Tabouret", model = "Assets/Bar/Models/Mobilier/metal_stool_02/metal_stool_02.fbx", mass = 6f,
                bars = new[]
                {
                    Leg("Pied 1", new Vector2(-0.05f, -0.22f)), Leg("Pied 2", new Vector2(0.21f, -0.07f)),
                    Leg("Pied 3", new Vector2(0.05f, 0.22f)), Leg("Pied 4", new Vector2(-0.21f, 0.07f)),
                },
            },
            // Fauteuil bois : accoudoirs, pieds avant droits, pieds arrière en biais.
            new ChairType
            {
                name = "Fauteuil", model = "Assets/Bar/Models/Mobilier/modern_arm_chair_01/modern_arm_chair_01.fbx", mass = 9f,
                bars = new[]
                {
                    Bar("Accoudoir gauche", new Vector3(-0.37f, 0.725f, 0.34f), new Vector3(-0.37f, 0.655f, -0.29f), 0.05f),
                    Bar("Accoudoir droit", new Vector3(0.37f, 0.725f, 0.34f), new Vector3(0.37f, 0.655f, -0.29f), 0.05f),
                    Bar("Pied avant gauche", new Vector3(-0.37f, 0.03f, 0.37f), new Vector3(-0.37f, 0.55f, 0.34f), 0.04f),
                    Bar("Pied avant droit", new Vector3(0.37f, 0.03f, 0.37f), new Vector3(0.37f, 0.55f, 0.34f), 0.04f),
                    Bar("Pied arrière gauche", new Vector3(-0.325f, 0.03f, -0.53f), new Vector3(-0.335f, 0.40f, -0.345f), 0.04f),
                    Bar("Pied arrière droit", new Vector3(0.325f, 0.03f, -0.53f), new Vector3(0.335f, 0.40f, -0.345f), 0.04f),
                },
            },
        };

        /// <summary>Pied du tabouret : il part du sol et rentre vers le centre en montant (un cinquième sur sa hauteur).</summary>
        static GripBars.Bar Leg(string name, Vector2 foot) =>
            Bar(name, new Vector3(foot.x, 0.03f, foot.y), new Vector3(foot.x * 0.8f, 0.37f, foot.y * 0.8f), 0.03f);

        [MenuItem("Fragile/Rendre les chaises attrapables")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[Fragile] Quitte le mode Play d'abord."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            // La prise mesure la vraie forme des pieds : maillages lisibles en jeu.
            foreach (var t in Types)
            {
                var imp = (ModelImporter)AssetImporter.GetAtPath(t.model);
                if (imp != null && !imp.isReadable) { imp.isReadable = true; imp.SaveAndReimport(); }
            }

            var scene = EditorSceneManager.OpenScene(BarScene, OpenSceneMode.Single);
            var count = new Dictionary<string, int>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                    foreach (var t in Types)
                    {
                        if (mf.name != t.name || mf.sharedMesh == null || AssetDatabase.GetAssetPath(mf.sharedMesh) != t.model) continue;
                        Setup(mf.gameObject, t);
                        count[t.name] = count.TryGetValue(t.name, out var n) ? n + 1 : 1;
                    }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            foreach (var kv in count) Debug.Log($"[Fragile] Chaises attrapables : {kv.Value} × {kv.Key}.");
            if (count.Count == 0) Debug.LogWarning("[Fragile] Aucune chaise trouvée dans la scène Bar.");
        }

        /// <summary>
        /// Recentre la barre sur la matière : près de chaque bout, centre des sommets de la barre (coupe perpendiculaire),
        /// puis la limite de mesure est ramenée à son épaisseur réelle (+ marge). La main se referme alors au contact.
        /// </summary>
        public static GripBars.Bar Center(Mesh mesh, GripBars.Bar bar)
        {
            if (mesh == null || !mesh.isReadable) return bar;
            var verts = mesh.vertices;
            for (int pass = 0; pass < 3; pass++)
            {
                var axis = (bar.to - bar.from).normalized;
                float len = (bar.to - bar.from).magnitude;
                Vector3 Slice(float t)
                {
                    var c = bar.from + axis * (len * t);
                    Vector3 sum = Vector3.zero; int n = 0;
                    foreach (var v in verts)
                    {
                        var d = v - c;
                        float along = Vector3.Dot(d, axis);
                        if (Mathf.Abs(along) > 0.03f) continue;
                        var radial = d - axis * along;
                        if (radial.sqrMagnitude > bar.radius * bar.radius) continue;
                        sum += radial; n++;
                    }
                    return n > 0 ? c + sum / n : c;
                }
                var a = Slice(0.2f); var b = Slice(0.8f);
                var dir = b - a;
                if (dir.sqrMagnitude < 1e-6f) break;
                // Prolonge la droite recentrée jusqu'aux bouts d'origine.
                var ndir = dir.normalized;
                bar.from = a + ndir * Vector3.Dot(bar.from - a, ndir);
                bar.to = a + ndir * Vector3.Dot(bar.to - a, ndir);
            }
            // Épaisseur réelle : plus grande distance à l'axe des sommets de la barre (sur sa partie centrale).
            {
                var axis = (bar.to - bar.from).normalized;
                float len = (bar.to - bar.from).magnitude, rMax = 0f;
                var sorted = new List<float>();
                foreach (var v in verts)
                {
                    var d = v - bar.from;
                    float along = Vector3.Dot(d, axis);
                    if (along < len * 0.15f || along > len * 0.85f) continue;
                    float r = (d - axis * along).magnitude;
                    if (r <= bar.radius) sorted.Add(r);
                }
                if (sorted.Count > 8)
                {
                    sorted.Sort();
                    rMax = sorted[Mathf.FloorToInt(sorted.Count * 0.95f)];   // sans les rares sommets d'une pièce voisine
                    bar.radius = Mathf.Clamp(rMax * 1.25f + 0.004f, 0.012f, bar.radius);
                }
            }
            return bar;
        }

        static void Setup(GameObject go, ChairType t)
        {
            Undo.RegisterFullObjectHierarchyUndo(go, "Chaise attrapable");

            // Corps : poids réel, immobile tant que personne ne l'a prise (libérée au premier lâcher).
            if (!go.TryGetComponent<Rigidbody>(out var rb)) rb = go.AddComponent<Rigidbody>();
            rb.mass = t.mass;
            rb.isKinematic = true;
            rb.useGravity = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;   // lancée vite, elle ne traverse pas les murs
            // Un corps libre exige un collider convexe.
            foreach (var mc in go.GetComponents<MeshCollider>()) mc.convex = true;

            // Casse : lancée, au premier choc franc ; tenue, s'abîme coup après coup.
            if (go.TryGetComponent<Breakable>(out var br))
            {
                var so = new SerializedObject(br);
                so.FindProperty("m_Mass").floatValue = t.mass;
                so.FindProperty("m_BreakWhenThrown").boolValue = true;
                so.FindProperty("m_ThrownBreakSpeed").floatValue = 3.5f;
                so.FindProperty("m_ThrownWindow").floatValue = 4f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // Prise : surface réglée à chaque saisie sur la barre la plus proche de la main.
            if (!go.TryGetComponent<GripSurface>(out var grip)) grip = go.AddComponent<GripSurface>();
            var gso = new SerializedObject(grip);
            gso.FindProperty("m_EndMargin").floatValue = 0.03f;
            gso.ApplyModifiedPropertiesWithoutUndo();
            if (!go.TryGetComponent<GripBars>(out var bars)) bars = go.AddComponent<GripBars>();
            var mesh = go.GetComponent<MeshFilter>().sharedMesh;
            var refined = new GripBars.Bar[t.bars.Length];
            for (int i = 0; i < refined.Length; i++) refined[i] = Center(mesh, t.bars[i]);
            bars.bars = refined;
            EditorUtility.SetDirty(bars);

            if (!go.TryGetComponent<XRGrabInteractable>(out var grab)) grab = go.AddComponent<HandGripGrabInteractable>();
            grab.selectMode = InteractableSelectMode.Multiple;   // à deux mains aussi
            grab.useDynamicAttach = true;
            grab.matchAttachPosition = true; grab.matchAttachRotation = true;
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;   // tenue, elle cogne vraiment
            grab.throwOnDetach = true;
            grab.predictedVisualsTransform = null;
            // Un peu d'inertie : elle pèse dans la main.
            grab.velocityScale = 0.85f;
            grab.angularVelocityScale = 0.7f;
            var hso = new SerializedObject(grab);
            var free = hso.FindProperty("m_FreeOnRelease"); if (free != null) free.boolValue = true;
            var boost = hso.FindProperty("m_ThrowBoost"); if (boost != null) boost.floatValue = 0.95f;
            var max = hso.FindProperty("m_MaxThrowSpeed"); if (max != null) max.floatValue = 10f;
            hso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(go);
        }
    }
}

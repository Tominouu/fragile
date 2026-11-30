using System.Collections.Generic;
using Fragile.Grab;
using Fragile.Music;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Fragile.EditorTools
{
    /// <summary>
    /// Fragile > Rendre le ukulélé jouable : le ukulélé du mur (« Ukulélé », Poly Haven ukulele_01) se prend par le manche
    /// et se joue (<see cref="Ukulele"/>). Relançable. À relancer après « Meubler le Bar » (qui repose le ukulélé).
    /// Mesures du modèle (repère local, échelle 1,3 dans la scène) : caisse 0..0,245, rosace ~0,165, chevalet ~0,06,
    /// manche 0,25..0,41 (touche à z = 0,025, dos du manche à z = 0,008), sillet ~0,415, tête jusqu'à 0,527.
    /// </summary>
    public static class UkuleleBuilder
    {
        const string ObjectName = "Ukulélé";
        const string Model = "Assets/Bar/Models/Mobilier/Ukulele_01/Ukulele_01.fbx";
        const string MeshPath = "Assets/Bar/Models/Mobilier/Ukulele_01/Prise_Manche.asset";

        [MenuItem("Fragile/Rendre le ukulélé jouable")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[Fragile] Quitte le mode Play d'abord."); return; }
            var go = GameObject.Find(ObjectName);
            if (go == null) { Debug.LogError($"[Fragile] « {ObjectName} » introuvable dans la scène."); return; }
            var t = go.transform;

            // Le maillage doit être lisible (mesure de la prise et des cordes).
            if (AssetImporter.GetAtPath(Model) is ModelImporter imp && !imp.isReadable) { imp.isReadable = true; imp.SaveAndReimport(); }

            foreach (var name in new[] { "Prise du manche", "Son", "Accord" })
            {
                var old = t.Find(name);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }

            // Prise : cylindre invisible autour du manche (rayon 2,2 cm, en mètres pour la main), de la caisse au sillet.
            var grip = new GameObject("Prise du manche").transform;
            grip.SetParent(t, false);
            grip.gameObject.AddComponent<MeshFilter>().sharedMesh = NeckMesh(0.022f, 0.27f, 0.405f, 0.016f);

            if (!go.TryGetComponent<GripSurface>(out _) || !go.TryGetComponent<XRGrabInteractable>(out _))
                GrabbableBuilder.MakeGrabbable(go);
            var gs = new SerializedObject(go.GetComponent<GripSurface>());
            gs.FindProperty("m_LocalAxis").vector3Value = Vector3.up;            // manche vers le haut du modèle
            gs.FindProperty("m_AxisOffset").vector3Value = new Vector3(0f, 0f, 0.016f);   // axe au centre du manche
            gs.FindProperty("m_Source").objectReferenceValue = grip;
            gs.FindProperty("m_EndMargin").floatValue = 0.01f;
            gs.ApplyModifiedPropertiesWithoutUndo();
            var grab = go.GetComponent<XRGrabInteractable>();
            grab.selectMode = InteractableSelectMode.Single;                     // une main tient, l'autre gratte

            // Le son sort de la rosace.
            var sound = new GameObject("Son").transform;
            sound.SetParent(t, false);
            sound.localPosition = new Vector3(0f, 0.165f, 0.021f);

            // Nom de l'accord sur la face de la tête du manche, lisible par le joueur.
            var label = new GameObject("Accord").transform;
            label.SetParent(t, false);
            label.localPosition = new Vector3(0f, 0.475f, 0.03f);
            label.localRotation = Quaternion.Euler(0f, 180f, 90f);               // face avant, le long du manche
            var tmp = label.gameObject.AddComponent<TMPro.TextMeshPro>();
            tmp.rectTransform.sizeDelta = new Vector2(0.09f, 0.035f);
            tmp.alignment = TMPro.TextAlignmentOptions.Center;
            tmp.enableAutoSizing = true; tmp.fontSizeMin = 0.05f; tmp.fontSizeMax = 0.25f;
            tmp.fontStyle = TMPro.FontStyles.Bold;
            tmp.color = new Color(1f, 0.92f, 0.75f);
            tmp.text = "Do";
            // (TextMeshPro remplace le Transform par un RectTransform : passer par le composant.)
            tmp.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tmp.gameObject.SetActive(false);

            if (!go.TryGetComponent<Ukulele>(out var uke)) uke = go.AddComponent<Ukulele>();
            var us = new SerializedObject(uke);
            us.FindProperty("m_SoundPoint").objectReferenceValue = sound;
            us.FindProperty("m_ChordLabel").objectReferenceValue = tmp;
            us.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(go);
            EditorSceneManager.MarkSceneDirty(go.scene);
            EditorSceneManager.SaveScene(go.scene);
            Debug.Log("[Fragile] Ukulélé jouable : prise au manche, grattage à l'index de l'autre main, accords aux boutons.");
        }

        /// <summary>Cylindre le long de Y (de y0 à y1), centré sur (0, z) : surface mesurée par GripSurface.</summary>
        static Mesh NeckMesh(float radius, float y0, float y1, float z)
        {
            const int seg = 16;
            var v = new List<Vector3>(); var tri = new List<int>();
            foreach (float y in new[] { y0, y1 })
                for (int i = 0; i < seg; i++)
                {
                    float a = i * Mathf.PI * 2f / seg;
                    v.Add(new Vector3(Mathf.Cos(a) * radius, y, z + Mathf.Sin(a) * radius));
                }
            for (int i = 0; i < seg; i++)
            {
                int j = (i + 1) % seg;
                tri.AddRange(new[] { i, seg + i, j, j, seg + i, seg + j });
            }
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (m == null) { m = new Mesh(); AssetDatabase.CreateAsset(m, MeshPath); }
            m.Clear();
            m.SetVertices(v); m.SetTriangles(tri, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            return m;
        }
    }
}

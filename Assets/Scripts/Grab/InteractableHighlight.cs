using System.Collections.Generic;
using Fragile.Breakables;
using Fragile.Music;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Fragile.Grab
{
    /// <summary>
    /// Surbrillance d'un objet interactif (bouteille, batte, bouton, poignée...) quand une main peut le saisir ou l'actionner :
    /// liseré lumineux (shader Fragile/Surbrillance) dessiné par-dessus ses maillages. Éteinte pendant qu'on le tient.
    /// Ajoutée automatiquement à tous les interactables de la scène au lancement (et aux objets créés ensuite qui l'appellent).
    /// <see cref="hint"/> l'allume aussi plus doucement sans survol (rappel des objets jamais touchés, cible de mission).
    /// </summary>
    [DisallowMultipleComponent]
    public class InteractableHighlight : MonoBehaviour
    {
        static Material s_Material;
        static readonly List<Material> s_Mats = new List<Material>();
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static MaterialPropertyBlock s_Block;

        /// <summary>Toutes les surbrillances actives (pour les rappels et les missions).</summary>
        public static readonly List<InteractableHighlight> all = new List<InteractableHighlight>();

        XRBaseInteractable m_Interactable;
        readonly List<GameObject> m_Overlays = new List<GameObject>();
        readonly List<Renderer> m_OverlayRenderers = new List<Renderer>();
        bool m_Built, m_Hover;
        float m_Level = -1f;

        /// <summary>Allumage sans survol (0..1), piloté de l'extérieur (rappels, missions). Le survol l'emporte.</summary>
        public float hint { get; set; }
        /// <summary>L'objet a déjà été pris / actionné une fois : il ne fait plus l'objet de rappels.</summary>
        public bool used { get; private set; }
        public XRBaseInteractable interactable => m_Interactable;

        /// <summary>Ajoute la surbrillance à un interactable (sans doublon).</summary>
        public static void Ensure(XRBaseInteractable interactable)
        {
            if (interactable != null && !interactable.TryGetComponent<InteractableHighlight>(out _))
                interactable.gameObject.AddComponent<InteractableHighlight>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            AddToAll();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene s, LoadSceneMode m) => AddToAll();

        static void AddToAll()
        {
            foreach (var i in Object.FindObjectsByType<XRBaseInteractable>(FindObjectsInactive.Include)) Ensure(i);
        }

        void Awake() => m_Interactable = GetComponent<XRBaseInteractable>();

        void OnEnable()
        {
            all.Add(this);
            if (m_Interactable == null) return;
            m_Interactable.hoverEntered.AddListener(OnChanged);
            m_Interactable.hoverExited.AddListener(OnChanged);
            m_Interactable.selectEntered.AddListener(OnChanged);
            m_Interactable.selectExited.AddListener(OnChanged);
        }

        void OnDisable()
        {
            all.Remove(this);
            hint = 0f;
            if (m_Interactable != null)
            {
                m_Interactable.hoverEntered.RemoveListener(OnChanged);
                m_Interactable.hoverExited.RemoveListener(OnChanged);
                m_Interactable.selectEntered.RemoveListener(OnChanged);
                m_Interactable.selectExited.RemoveListener(OnChanged);
            }
            m_Hover = false;
            Apply(0f);
        }

        void OnChanged(BaseInteractionEventArgs _)
        {
            if (m_Interactable.isSelected) used = true;
            m_Hover = m_Interactable.isHovered && !m_Interactable.isSelected && m_Interactable.enabled;
        }

        void LateUpdate()
        {
            float level = m_Interactable == null || m_Interactable.isSelected || !m_Interactable.enabled ? 0f
                        : m_Hover ? 1f : Mathf.Clamp01(hint);
            Apply(level);
        }

        /// <summary>Intensité du liseré (0 = éteint, 1 = survol). Additif : baisser la couleur l'atténue.</summary>
        void Apply(float level)
        {
            if (Mathf.Abs(level - m_Level) < 0.01f && (level > 0f) == (m_Level > 0f)) return;
            m_Level = level;
            bool on = level > 0.005f;
            if (on && !m_Built) Build();
            if (s_Material == null) return;
            if (s_Block == null) s_Block = new MaterialPropertyBlock();
            s_Block.SetColor(ColorId, s_Material.GetColor(ColorId) * level);
            for (int i = 0; i < m_Overlays.Count; i++)
            {
                var o = m_Overlays[i];
                if (o == null) continue;
                if (o.activeSelf != on) o.SetActive(on);
                if (on) m_OverlayRenderers[i].SetPropertyBlock(s_Block);
            }
        }

        /// <summary>Calque de surbrillance sur chaque maillage visible de l'objet (même maillage, tous les sous-maillages).</summary>
        void Build()
        {
            m_Built = true;
            // Matériau dans Resources : son shader est ainsi inclus dans le build.
            if (s_Material == null) s_Material = Resources.Load<Material>("Surbrillance");
            if (s_Material == null) return;
            foreach (var r in Targets())
            {
                if (!r.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) continue;
                var go = new GameObject("Surbrillance");
                go.transform.SetParent(r.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var mr = go.AddComponent<MeshRenderer>();
                s_Mats.Clear();
                for (int i = 0; i < mf.sharedMesh.subMeshCount; i++) s_Mats.Add(s_Material);
                mr.SetSharedMaterials(s_Mats);
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                go.SetActive(false);
                m_Overlays.Add(go);
                m_OverlayRenderers.Add(mr);
            }
        }

        /// <summary>Maillages qui représentent l'objet : les siens (sauf vitres, éclats, autres interactables et maillages statiques fusionnés).</summary>
        IEnumerable<MeshRenderer> Targets()
        {
            Transform root = transform;
            if (m_Interactable is PanelKnob knob && knob.model != null) root = knob.model;
            if (m_Interactable is TonearmHandle arm && arm.model != null) root = arm.model;
            // Poignée d'arme (pompe, culasse, levier) : on allume la pièce qu'elle déplace.
            if (m_Interactable is Fragile.Weapons.GunHandle handle && handle.highlightRoot != null) root = handle.highlightRoot;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.isPartOfStaticBatch || r.GetComponentInParent<GlassPane>() != null) continue;
                if (r.name == "Surbrillance" || r.name == "Aide") continue;   // calques déjà posés (aide au rechargement)
                var owner = r.GetComponentInParent<XRBaseInteractable>(true);
                if (owner != null && owner != m_Interactable && root == transform) continue;
                yield return r;
            }
        }
    }
}

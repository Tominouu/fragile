using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

namespace Fragile.Grab
{
    /// <summary>
    /// Portée vers le sol : plus la main est basse, plus sa zone de saisie grandit et descend, pour ramasser
    /// un objet par terre (batte, bouteille…) sans avoir à se baisser jusqu'au sol dans la vraie vie.
    /// Main à hauteur normale : zone d'origine (sphère de 10 cm). L'objet saisi vient se caler dans la main
    /// (HandGripGrabInteractable), la surbrillance montre ce qui est à portée.
    /// Ajoutée automatiquement à toutes les mains (Near-Far Interactor) au chargement de chaque scène.
    /// </summary>
    [DefaultExecutionOrder(-200)]   // avant le XR Interaction Manager : la zone est à jour quand il cherche les objets
    [DisallowMultipleComponent]
    public class GroundReach : MonoBehaviour
    {
        [Tooltip("Hauteur de main (au-dessus du sol) à partir de laquelle la portée commence à grandir (m).")]
        [SerializeField] float m_StartHeight = 1.05f;
        [Tooltip("Hauteur de main où la portée est maximale (m).")]
        [SerializeField] float m_FullHeight = 0.6f;
        [Tooltip("Rayon de la zone de saisie à portée maximale (m).")]
        [SerializeField] float m_MaxRadius = 0.42f;
        [Tooltip("Descente du centre de la zone sous la main à portée maximale (m).")]
        [SerializeField] float m_MaxDrop = 0.36f;

        SphereInteractionCaster m_Caster;
        Transform m_HandOrigin, m_Zone;
        float m_BaseRadius;
        XROrigin m_Rig;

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
            foreach (var n in FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include))
                if (n.nearInteractionCaster is SphereInteractionCaster && !n.TryGetComponent<GroundReach>(out _))
                    n.gameObject.AddComponent<GroundReach>();
        }

        void Awake()
        {
            m_Caster = GetComponent<NearFarInteractor>().nearInteractionCaster as SphereInteractionCaster;
            if (m_Caster == null) { enabled = false; return; }
            m_HandOrigin = m_Caster.castOrigin != null ? m_Caster.castOrigin : m_Caster.transform;
            m_BaseRadius = m_Caster.castRadius;
            // Point de départ de la zone : suit la main, déplacé vers le bas selon sa hauteur.
            m_Zone = new GameObject("Portée au sol").transform;
            m_Zone.SetParent(m_HandOrigin, false);
            m_Caster.castOrigin = m_Zone;
        }

        void Update()
        {
            if (m_Rig == null) m_Rig = GetComponentInParent<XROrigin>();
            float floor = m_Rig != null ? m_Rig.transform.position.y : 0f;
            float height = m_HandOrigin.position.y - floor;
            float k = Mathf.Clamp01(Mathf.InverseLerp(m_StartHeight, m_FullHeight, height));
            k = k * k * (3f - 2f * k);   // transition douce
            m_Zone.position = m_HandOrigin.position + Vector3.down * (m_MaxDrop * k);
            m_Zone.rotation = m_HandOrigin.rotation;
            m_Caster.castRadius = Mathf.Lerp(m_BaseRadius, m_MaxRadius, k);
        }

        void OnDestroy()
        {
            if (m_Caster == null) return;
            m_Caster.castOrigin = m_HandOrigin;
            m_Caster.castRadius = m_BaseRadius;
        }
    }
}

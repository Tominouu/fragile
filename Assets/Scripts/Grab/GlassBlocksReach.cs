using System.Collections.Generic;
using Fragile.Breakables;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Fragile.Grab
{
    /// <summary>
    /// On n'attrape rien à travers une vitre intacte (frigos vitrines…) : entre la main et l'objet, aucune vitre ne doit
    /// se trouver. Pour prendre une bouteille du frigo, il faut ouvrir la porte (ou casser la vitre).
    /// Filtre de survol et de saisie ajouté automatiquement à toutes les mains (Near-Far Interactor).
    /// </summary>
    [DisallowMultipleComponent]
    public class GlassBlocksReach : MonoBehaviour, IXRHoverFilter, IXRSelectFilter
    {
        static readonly RaycastHit[] s_Hits = new RaycastHit[16];

        XRBaseInteractor m_Interactor;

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
                if (!n.TryGetComponent<GlassBlocksReach>(out _)) n.gameObject.AddComponent<GlassBlocksReach>();
        }

        void Awake() => m_Interactor = GetComponent<XRBaseInteractor>();

        void OnEnable()
        {
            if (m_Interactor == null) return;
            m_Interactor.hoverFilters.Add(this);
            m_Interactor.selectFilters.Add(this);
        }

        void OnDisable()
        {
            if (m_Interactor == null) return;
            m_Interactor.hoverFilters.Remove(this);
            m_Interactor.selectFilters.Remove(this);
        }

        public bool canProcess => isActiveAndEnabled;

        public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable interactable) => Reachable(interactable);

        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            // Une prise déjà en cours continue (objet sorti du frigo puis passé derrière une autre vitre, etc.).
            return interactable.isSelected && interactable.interactorsSelecting.Contains(interactor) || Reachable(interactable);
        }

        /// <summary>Faux si une vitre intacte sépare la main de l'objet.</summary>
        bool Reachable(IXRInteractable interactable)
        {
            var from = transform.position;
            var to = Target(interactable);
            var d = to - from;
            float dist = d.magnitude;
            if (dist < 1e-3f) return true;
            int n = Physics.RaycastNonAlloc(from, d / dist, s_Hits, dist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var pane = s_Hits[i].collider.GetComponent<GlassPane>();
                if (pane != null && !pane.broken) return false;
            }
            return true;
        }

        /// <summary>Centre des colliders de l'objet (son origine peut être sous lui : pied de bouteille).</summary>
        static Vector3 Target(IXRInteractable interactable)
        {
            if (interactable is XRBaseInteractable b)
                foreach (var c in b.colliders)
                    if (c != null && c.enabled) return c.bounds.center;
            return interactable.transform.position;
        }
    }
}

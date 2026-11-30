using System.Collections.Generic;
using Fragile.Breakables;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Fragile.Hands
{
    /// <summary>
    /// La main affichée bute contre les vitres intactes (frigos vitrines…) : la vraie main peut passer « derrière »,
    /// mais la main virtuelle reste plaquée à la surface du verre, côté joueur. Purement visuel ; ne s'applique pas
    /// pendant une prise (c'est alors l'objet tenu qui bute). Ajouté automatiquement aux mains (ControllerHandPose).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(500)]
    public class HandGlassStop : MonoBehaviour
    {
        const float Gap = 0.008f;        // écart laissé devant le verre (m)
        const float EdgeMargin = 0.02f;  // la main bute aussi un peu au-delà des bords du verre
        const float MaxPush = 0.7f;      // au-delà, la main est passée autrement (porte ouverte, par le côté) : rien

        static readonly List<GlassPane> s_Panes = new List<GlassPane>();
        static float s_NextScan;

        ControllerHandPose m_Pose;
        Transform m_HomeParent;
        Vector3 m_HomeLocal;
        bool m_HasHome, m_Pushed;
        Transform[] m_Probes;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_Panes.Clear(); s_NextScan = 0f; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            AddToAll();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene s, LoadSceneMode m) { AddToAll(); s_NextScan = 0f; }

        static void AddToAll()
        {
            foreach (var h in FindObjectsByType<ControllerHandPose>(FindObjectsInactive.Include))
                if (!h.TryGetComponent<HandGlassStop>(out _)) h.gameObject.AddComponent<HandGlassStop>();
        }

        void Awake() => m_Pose = GetComponent<ControllerHandPose>();

        void OnEnable() => Application.onBeforeRender += Stop;
        void OnDisable() { Application.onBeforeRender -= Stop; Restore(); }

        void LateUpdate() => Stop();

        void Restore()
        {
            if (m_Pushed && m_HasHome && transform.parent == m_HomeParent) transform.localPosition = m_HomeLocal;
            m_Pushed = false;
        }

        void Stop()
        {
            if (m_Pose == null) return;
            if (m_Pose.isHolding) { m_Pushed = false; return; }
            // Place de la main sur la manette (prise la première fois qu'elle est libre).
            if (!m_HasHome || transform.parent != m_HomeParent)
            {
                m_HomeParent = transform.parent; m_HomeLocal = transform.localPosition; m_HasHome = true; m_Pushed = false;
            }
            Restore();

            var cam = Camera.main;
            if (cam == null) return;
            if (Time.unscaledTime >= s_NextScan)
            {
                s_NextScan = Time.unscaledTime + 2f;
                s_Panes.Clear();
                s_Panes.AddRange(FindObjectsByType<GlassPane>(FindObjectsInactive.Exclude));
            }
            if (m_Probes == null || m_Probes.Length == 0 || m_Probes[0] == null)
                m_Probes = m_Pose.indexTip != null ? new[] { transform, m_Pose.indexTip } : new[] { transform };

            var head = cam.transform.position;
            Vector3 push = Vector3.zero; float best = 0f;
            foreach (var pane in s_Panes)
            {
                if (pane == null || pane.broken || !(pane.paneCollider is BoxCollider box) || !box.enabled) continue;
                var t = box.transform;
                var c = box.center; var e = box.size * 0.5f;
                var h = t.InverseTransformPoint(head);
                float side = Mathf.Sign(h.z - c.z);            // côté du joueur
                float face = c.z + side * (e.z + Gap / Mathf.Max(1e-4f, t.lossyScale.z));
                foreach (var probe in m_Probes)
                {
                    var p = t.InverseTransformPoint(probe.position);
                    if (Mathf.Abs(p.x - c.x) > e.x + EdgeMargin || Mathf.Abs(p.y - c.y) > e.y + EdgeMargin) continue;
                    float depth = (face - p.z) * side;             // > 0 : la main est passée dans ou derrière le verre
                    if (depth <= 0f) continue;
                    var delta = t.TransformPoint(new Vector3(p.x, p.y, face)) - probe.position;
                    float len = delta.magnitude;
                    if (len > MaxPush || len <= best) continue;
                    best = len; push = delta;
                }
            }
            if (best <= 0f) return;
            transform.position += push;
            m_Pushed = true;
        }
    }
}

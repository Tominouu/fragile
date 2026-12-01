using UnityEngine;

namespace Fragile.Grab
{
    /// <summary>
    /// Objet saisi par l'une de ses barres (chaise : un pied, un accoudoir…), comme dans la vraie vie : la main se
    /// referme sur la barre la plus proche d'elle, pas autour de tout l'objet. À la prise,
    /// <see cref="HandGripGrabInteractable"/> demande la barre la plus proche et règle la <see cref="GripSurface"/> dessus.
    /// </summary>
    [RequireComponent(typeof(GripSurface))]
    public class GripBars : MonoBehaviour
    {
        [System.Serializable]
        public struct Bar
        {
            public string name;
            [Tooltip("Bouts de la barre, repère local de l'objet.")]
            public Vector3 from, to;
            [Tooltip("Distance maximale à l'axe des sommets de la barre (m, repère local) : un peu plus que son épaisseur.")]
            public float radius;
        }

        [SerializeField] Bar[] m_Bars = new Bar[0];
        [Tooltip("Les mains s'accrochent à l'objet lui-même : sa hiérarchie n'est pas réorganisée (ex. télé, dont les " +
                 "enfants sont retrouvés par leur nom).")]
        [SerializeField] bool m_HandsOnRoot;

        public bool handsOnRoot { get => m_HandsOnRoot; set => m_HandsOnRoot = value; }

        GripSurface m_Surface;
        int m_Current = -1;

        public Bar[] bars { get => m_Bars; set => m_Bars = value; }

        void Awake() => m_Surface = GetComponent<GripSurface>();

        /// <summary>Règle la surface de prise sur la barre la plus proche de <paramref name="worldPoint"/> (la main).</summary>
        public void Choose(Vector3 worldPoint)
        {
            if (m_Bars == null || m_Bars.Length == 0) return;
            if (m_Surface == null) m_Surface = GetComponent<GripSurface>();
            int best = 0; float bestDist = float.MaxValue;
            for (int i = 0; i < m_Bars.Length; i++)
            {
                var a = transform.TransformPoint(m_Bars[i].from);
                var b = transform.TransformPoint(m_Bars[i].to);
                var ab = b - a;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(worldPoint - a, ab) / ab.sqrMagnitude) : 0f;
                float d = (a + ab * t - worldPoint).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = i; }
            }
            if (best == m_Current) return;
            m_Current = best;
            m_Surface.SetBar(m_Bars[best].from, m_Bars[best].to, m_Bars[best].radius);
        }

        void OnDrawGizmosSelected()
        {
            if (m_Bars == null) return;
            Gizmos.color = new Color(1f, 0.6f, 0.1f);
            foreach (var bar in m_Bars)
                Gizmos.DrawLine(transform.TransformPoint(bar.from), transform.TransformPoint(bar.to));
        }
    }
}

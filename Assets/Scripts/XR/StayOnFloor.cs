using Fragile.Trailer;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Fragile.XR
{
    /// <summary>
    /// Le joueur reste au sol dans le Bar (sol entièrement plat) : il ne monte plus sur le comptoir, les tabourets ou les bancs.
    /// - marche franchissable réduite (15 cm : on passe une bouteille ou la batte par terre, pas un banc ni un repose-pieds) ;
    /// - en se penchant au-dessus d'un meuble, la capsule du corps (qui suit la tête) le chevauche et la physique la
    ///   repousse vers le haut : le joueur est remis au sol aussitôt, avant l'affichage de l'image.
    /// Inactif pendant l'intro et l'outro du Trailer (la mise en scène place le joueur elle-même).
    /// Ajouté automatiquement au XR Origin dans les scènes qui ont un sol nommé « Floor ».
    /// </summary>
    [DefaultExecutionOrder(1000)]   // après les déplacements (gravité, joystick, corps) de l'image
    public class StayOnFloor : MonoBehaviour
    {
        [Tooltip("Hauteur de marche franchissable (m).")]
        [SerializeField] float m_StepOffset = 0.15f;

        XROrigin m_Origin;
        CharacterController m_Body;
        float m_Floor, m_Rest;   // dessus du sol ; hauteur de repos du rig (le corps flotte de sa marge de contact)
        bool m_Active;
        float m_NextCheck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            AddIfBar();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene s, LoadSceneMode m) => AddIfBar();

        static void AddIfBar()
        {
            if (GameObject.Find("Floor") == null) return;
            foreach (var origin in FindObjectsByType<XROrigin>(FindObjectsInactive.Exclude))
                if (!origin.TryGetComponent<StayOnFloor>(out _)) origin.gameObject.AddComponent<StayOnFloor>();
        }

        void Awake()
        {
            m_Origin = GetComponent<XROrigin>();
            m_Body = GetComponentInChildren<CharacterController>(true);
            if (m_Body != null) m_Body.stepOffset = Mathf.Min(m_Body.stepOffset, m_StepOffset);
            // Niveau du sol : le dessus du collider « Floor » sous le joueur, sinon la hauteur de départ du rig.
            m_Floor = transform.position.y;
            var floor = GameObject.Find("Floor");
            var col = floor != null ? floor.GetComponent<Collider>() : null;
            if (col != null) m_Floor = col.bounds.max.y;
            m_Rest = m_Floor + 0.05f;
        }

        void OnEnable() => Application.onBeforeRender += Clamp;
        void OnDisable() => Application.onBeforeRender -= Clamp;

        void LateUpdate()
        {
            if (Time.unscaledTime >= m_NextCheck)
            {
                m_NextCheck = Time.unscaledTime + 0.5f;
                // Le joueur a la main : plus de metteur en scène du Trailer, pas d'outro en cours.
                var outro = FindAnyObjectByType<TrailerOutro>();
                m_Active = FindAnyObjectByType<TrailerDirector>() == null && (outro == null || !outro.Running);
            }
            Clamp();
        }

        /// <summary>Remet le rig à sa hauteur de repos s'il a été soulevé de plus de 10 cm (sur un meuble).</summary>
        void Clamp()
        {
            if (!m_Active) return;
            var p = transform.position;
            if (p.y < m_Rest) m_Rest = Mathf.Max(p.y, m_Floor - 0.01f);   // hauteur de repos réelle, au sol
            if (p.y <= m_Rest + 0.1f) return;
            transform.position = new Vector3(p.x, m_Rest, p.z);
            Physics.SyncTransforms();   // la capsule repart du sol à la prochaine étape physique
        }
    }
}

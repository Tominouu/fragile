using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Fragile.UI
{
    /// <summary>
    /// Menu principal (scène Menu) : PLAY GAME lance le Trailer, CRÉDITS ouvre la fenêtre des crédits
    /// (la croix la referme), QUIT ferme le jeu. Panneau construit par « Fragile > Construire le menu ».
    /// Le panneau se place face au regard du joueur dès que la tête est suivie, et revient doucement devant lui
    /// s'il sort de son champ de vision (le casque peut regarder n'importe où au lancement).
    /// Fin du jeu : l'outro (TrailerOutro) revient sur ce menu avec <see cref="ShowReplay"/> ; PLAY GAME devient alors
    /// REJOUER (même bouton, même action : la partie recommence depuis l'intro).
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        [Tooltip("Scène chargée par PLAY GAME.")]
        [SerializeField] string m_PlayScene = "Trailer";
        [Tooltip("Fenêtre des crédits (fermée au lancement).")]
        [SerializeField] GameObject m_Credits;
        [Tooltip("Éléments du menu masqués pendant que les crédits sont ouverts (comme sur la maquette).")]
        [SerializeField] GameObject[] m_HiddenWithCredits = new GameObject[0];
        [Tooltip("Distance du panneau devant le joueur (m).")]
        [SerializeField] float m_Distance = 2.3f;
        [Tooltip("Au-delà de cet angle entre le regard et le panneau, celui-ci revient devant le joueur (°).")]
        [SerializeField] float m_RecenterAngle = 55f;
        [Tooltip("Texte du bouton principal quand on revient de la fin du jeu.")]
        [SerializeField] string m_ReplayText = "REJOUER";

        /// <summary>Mis par la fin du jeu avant de charger le menu : le bouton principal affiche REJOUER.</summary>
        public static bool ShowReplay;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetReplay() => ShowReplay = false;   // chaque lancement du jeu commence par PLAY GAME

        bool m_Loading, m_Placed;
        float m_OutOfView;
        Vector3 m_TargetPos; Quaternion m_TargetRot;

        void Awake()
        {
            ShowCredits(false);
            if (ShowReplay)
            {
                ShowReplay = false;   // une seule fois : un lancement suivant du menu affiche PLAY GAME
                foreach (var t in GetComponentsInChildren<TMP_Text>(true))
                    if (t.text == "PLAY GAME") t.text = m_ReplayText;
            }
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var head = cam.transform;
            // Pose de tête pas encore valide (Link démarre le suivi) : on attend une hauteur plausible.
            if (!m_Placed)
            {
                if (head.position.y < 0.6f) return;
                var canvas = GetComponentInParent<Canvas>();
                if (canvas != null && canvas.worldCamera == null) canvas.worldCamera = cam;   // souris dans l'éditeur
                Target(head);
                transform.SetPositionAndRotation(m_TargetPos, m_TargetRot);
                m_Placed = true;
                return;
            }
            // Sorti du champ de vision, ou trop près / trop loin (placé avant que le casque soit suivi) :
            // il revient devant le regard.
            var toPanel = Vector3.ProjectOnPlane(transform.position - head.position, Vector3.up);
            float angle = Vector3.Angle(Vector3.ProjectOnPlane(head.forward, Vector3.up), toPanel);
            bool misplaced = angle > m_RecenterAngle || Mathf.Abs(toPanel.magnitude - m_Distance) > 0.6f;
            m_OutOfView = misplaced ? m_OutOfView + Time.deltaTime : 0f;
            if (m_OutOfView > 0.5f) { Target(head); m_OutOfView = 0f; }
            float k = 1f - Mathf.Exp(-6f * Time.deltaTime);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, m_TargetPos, k), Quaternion.Slerp(transform.rotation, m_TargetRot, k));
        }

        /// <summary>Position visée : droit devant le regard (à l'horizontale), centrée à hauteur des yeux.</summary>
        void Target(Transform head)
        {
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(-head.up, Vector3.up);
            forward.Normalize();
            m_TargetPos = head.position + forward * m_Distance;
            m_TargetRot = Quaternion.LookRotation(forward, Vector3.up);
        }

        public void Play()
        {
            if (m_Loading) return;
            m_Loading = true;
            SceneManager.LoadSceneAsync(m_PlayScene);
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void OpenCredits() => ShowCredits(true);
        public void CloseCredits() => ShowCredits(false);

        void ShowCredits(bool open)
        {
            if (m_Credits != null) m_Credits.SetActive(open);
            foreach (var go in m_HiddenWithCredits) if (go != null) go.SetActive(!open);
        }
    }
}

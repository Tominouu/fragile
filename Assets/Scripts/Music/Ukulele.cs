using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Fragile.Music
{
    /// <summary>
    /// Ukulélé jouable : on le tient par le manche, et l'index de l'autre main gratte (ou pince) les 4 cordes au-dessus
    /// de la rosace. Chaque corde sonne quand le doigt la franchit, dans l'ordre du geste (vers le bas comme vers le haut),
    /// plus fort si le geste est rapide, avec une petite vibration par corde.
    /// Accords avec les boutons de la main qui tient le manche (doigts sur les frettes) :
    /// rien = Do, A/X = Sol, B/Y = La mineur, gâchette = Fa, gâchette + A/X = Mi mineur.
    /// Cordes pincées synthétisées (Karplus-Strong), accordage Sol-Do-Mi-La. Repère local : manche selon +Y, cordes devant (+Z).
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class Ukulele : MonoBehaviour
    {
        [Header("Cordes (repère local du modèle)")]
        [Tooltip("Hauteur des cordes au-dessus de la table (Z local).")]
        [SerializeField] float m_StringZ = 0.029f;
        [SerializeField] float m_BridgeY = 0.06f, m_NutY = 0.415f;
        [Tooltip("Écart entre deux cordes au chevalet et au sillet.")]
        [SerializeField] float m_BridgeSpacing = 0.0116f, m_NutSpacing = 0.008f;
        [Tooltip("Zone où l'on gratte (Y local) : du chevalet au début du manche.")]
        [SerializeField] float m_StrumMinY = 0.07f, m_StrumMaxY = 0.33f;
        [Tooltip("Tolérance devant / derrière les cordes (Z local) : pas de retour d'effort en VR, on est généreux.")]
        [SerializeField] float m_Reach = 0.03f;

        [Header("Son")]
        [SerializeField] Transform m_SoundPoint;
        [SerializeField, Range(0f, 1f)] float m_Volume = 0.85f;
        [Tooltip("Nom de l'accord, affiché sur la tête du manche pendant qu'on le tient.")]
        [SerializeField] TMPro.TextMeshPro m_ChordLabel;

        // Cordes à vide (MIDI), de la corde de Sol (aiguë « réentrante ») à celle de La.
        static readonly int[] Open = { 67, 60, 64, 69 };
        static readonly string[] Names = { "Do", "Sol", "La m", "Fa", "Mi m" };
        static readonly int[][] Frets =
        {
            new[] { 0, 0, 0, 3 },   // Do
            new[] { 0, 2, 3, 2 },   // Sol
            new[] { 2, 0, 0, 0 },   // La mineur
            new[] { 2, 0, 1, 0 },   // Fa
            new[] { 0, 4, 3, 2 },   // Mi mineur
        };
        static readonly Dictionary<int, AudioClip> s_Notes = new Dictionary<int, AudioClip>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Notes.Clear();

        XRGrabInteractable m_Grab;
        Rigidbody m_Body;
        readonly AudioSource[] m_Voices = new AudioSource[4];
        readonly float[] m_LastPluck = new float[4];
        readonly Dictionary<Transform, Vector3> m_LastTip = new Dictionary<Transform, Vector3>();
        readonly List<(float at, int slot)> m_Crossed = new List<(float, int)>(4);
        int m_Chord = -1;

        InputAction m_LPrimary, m_LSecondary, m_LTrigger, m_RPrimary, m_RSecondary, m_RTrigger;

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            m_Body = GetComponent<Rigidbody>();
            m_Grab.selectExited.AddListener(OnReleased);

            var point = m_SoundPoint != null ? m_SoundPoint : transform;
            for (int i = 0; i < 4; i++)
            {
                var s = point.gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 1f; s.dopplerLevel = 0f;
                s.rolloffMode = AudioRolloffMode.Logarithmic; s.minDistance = 0.6f; s.maxDistance = 15f;
                s.priority = 64;
                m_Voices[i] = s;
            }

            m_LPrimary = Button("<XRController>{LeftHand}/primaryButton");
            m_LSecondary = Button("<XRController>{LeftHand}/secondaryButton");
            m_LTrigger = Button("<XRController>{LeftHand}/triggerPressed");
            m_RPrimary = Button("<XRController>{RightHand}/primaryButton");
            m_RSecondary = Button("<XRController>{RightHand}/secondaryButton");
            m_RTrigger = Button("<XRController>{RightHand}/triggerPressed");
            SetChord(0, false);
        }

        static InputAction Button(string path) => new InputAction(type: InputActionType.Button, binding: path);

        IEnumerable<InputAction> Actions()
        {
            yield return m_LPrimary; yield return m_LSecondary; yield return m_LTrigger;
            yield return m_RPrimary; yield return m_RSecondary; yield return m_RTrigger;
        }

        void OnEnable() { foreach (var a in Actions()) a?.Enable(); }
        void OnDisable() { foreach (var a in Actions()) a?.Disable(); }
        void OnDestroy() { foreach (var a in Actions()) a?.Dispose(); }

        /// <summary>Lâché : il tombe (décor accroché au mur cinématique jusque-là, XRI remettrait cet état).</summary>
        void OnReleased(SelectExitEventArgs args)
        {
            if (m_Grab.isSelected || m_Body == null) return;
            m_Body.isKinematic = false;
            m_Body.WakeUp();
        }

        void Update()
        {
            UpdateChord();
            UpdateStrum();
        }

        // ------------------------------------------------------------------ accords

        void UpdateChord()
        {
            bool held = m_Grab.isSelected;
            int chord = 0;
            if (held)
            {
                bool left = m_Grab.interactorsSelecting[0].handedness == InteractorHandedness.Left;
                bool p = (left ? m_LPrimary : m_RPrimary).IsPressed();
                bool s = (left ? m_LSecondary : m_RSecondary).IsPressed();
                bool t = (left ? m_LTrigger : m_RTrigger).IsPressed();
                chord = t && p ? 4 : t ? 3 : s ? 2 : p ? 1 : 0;
            }
            SetChord(chord, held);
        }

        void SetChord(int chord, bool show)
        {
            if (m_ChordLabel != null)
            {
                if (m_ChordLabel.gameObject.activeSelf != show) m_ChordLabel.gameObject.SetActive(show);
                if (chord != m_Chord) m_ChordLabel.text = Names[chord];
            }
            m_Chord = chord;
        }

        // ------------------------------------------------------------------ grattage

        /// <summary>Écart entre les cordes à la hauteur y (elles s'écartent du sillet vers le chevalet).</summary>
        float Spacing(float y) => Mathf.Lerp(m_BridgeSpacing, m_NutSpacing, Mathf.InverseLerp(m_BridgeY, m_NutY, y));

        void UpdateStrum()
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            foreach (var tip in FingerTips.All)
            {
                var t = tip.point;
                if (t == null) continue;
                // La main qui tient (le manche, ou autre chose) ne gratte pas.
                if (!t.gameObject.activeInHierarchy || (tip.hand != null && tip.hand.isHolding)) { m_LastTip.Remove(t); continue; }

                var p = transform.InverseTransformPoint(t.position);
                bool inZone = p.y > m_StrumMinY && p.y < m_StrumMaxY && Mathf.Abs(p.z - m_StringZ) < m_Reach;
                if (!inZone) { m_LastTip.Remove(t); continue; }

                if (m_LastTip.TryGetValue(t, out var last))
                {
                    float spacing = Spacing(p.y);
                    m_Crossed.Clear();
                    for (int k = 0; k < 4; k++)
                    {
                        float xs = (k - 1.5f) * spacing;
                        if ((last.x - xs) * (p.x - xs) < 0f) m_Crossed.Add(((xs - last.x) / (p.x - last.x), k));
                    }
                    if (m_Crossed.Count > 0)
                    {
                        m_Crossed.Sort((a, b) => a.at.CompareTo(b.at));
                        float speed = (transform.TransformVector(p - last)).magnitude / dt;
                        float level = Mathf.Clamp01(0.25f + speed / 1.4f);
                        foreach (var (at, slot) in m_Crossed) Pluck(SlotToString(slot), level, at * dt, tip);
                    }
                }
                m_LastTip[t] = p;
            }
        }

        /// <summary>
        /// Corde (0 = Sol ... 3 = La) à une position le long de X. En position de jeu, la corde de Sol est la plus haute :
        /// on suit donc l'orientation réelle de l'instrument (droitier ou gaucher).
        /// </summary>
        int SlotToString(int slot) => Vector3.Dot(transform.right, Vector3.up) > 0f ? 3 - slot : slot;

        void Pluck(int index, float level, float delay, FingerTips.Tip tip)
        {
            if (Time.time - m_LastPluck[index] < 0.045f) return;   // un même passage ne compte qu'une fois
            m_LastPluck[index] = Time.time;
            var voice = m_Voices[index];
            voice.Stop();   // une corde regrattée coupe sa note précédente
            voice.clip = Note(Open[index] + Frets[m_Chord][index]);
            voice.volume = level * m_Volume;
            voice.PlayDelayed(delay);
            if (tip.haptics != null) tip.haptics.SendHapticImpulse(0.1f + 0.3f * level, 0.012f);
        }

        // ------------------------------------------------------------------ synthèse

        /// <summary>Corde de nylon pincée (Karplus-Strong, accord fin par filtre passe-tout), mise en cache par note.</summary>
        static AudioClip Note(int midi)
        {
            if (s_Notes.TryGetValue(midi, out var cached)) return cached;
            int rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            float freq = 440f * Mathf.Pow(2f, (midi - 69) / 12f);
            float period = rate / freq;
            int n = Mathf.Max(2, Mathf.FloorToInt(period - 0.5f));
            float frac = period - 0.5f - n;                       // retard fractionnaire restant (0..1)
            float c = (1f - frac) / (1f + frac);                  // passe-tout du premier ordre
            float decay = Mathf.Pow(10f, -3f / (1.7f * freq));    // ~1,7 s pour perdre 60 dB
            int length = Mathf.CeilToInt(rate * 2.2f);

            // Excitation : bruit adouci (doigt, corde nylon), pincée au cinquième de la corde (atténue certaines harmoniques).
            var rng = new System.Random(midi * 7919);
            var noise = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++) { lp += ((float)rng.NextDouble() * 2f - 1f - lp) * 0.55f; noise[i] = lp; }
            var line = new float[n];
            int m = Mathf.Max(1, n / 5);
            for (int i = 0; i < n; i++) line[i] = noise[i] - noise[(i + m) % n] * 0.6f;

            var data = new float[length];
            float apX = 0f, apY = 0f, body = 0f, peak = 1e-4f;
            for (int i = 0; i < length; i++)
            {
                int idx = i % n;
                float cur = line[idx], next = line[(idx + 1) % n];
                float avg = 0.5f * (cur + next) * decay;
                float ap = c * avg + apX - c * apY;
                apX = avg; apY = ap;
                line[idx] = ap;
                body += (cur - body) * 0.35f;                     // caisse : adoucit l'attaque métallique
                data[i] = body;
                peak = Mathf.Max(peak, Mathf.Abs(body));
            }
            int attack = rate / 500, release = rate / 10;         // 2 ms d'attaque, 100 ms de fin : pas de clic
            for (int i = 0; i < length; i++)
            {
                float env = Mathf.Min(1f, i / (float)attack) * Mathf.Min(1f, (length - 1 - i) / (float)release);
                data[i] = data[i] / peak * 0.8f * env;
            }
            var clip = AudioClip.Create("Ukulélé " + midi, length, 1, rate, false);
            clip.SetData(data, 0);
            s_Notes[midi] = clip;
            return clip;
        }
    }
}

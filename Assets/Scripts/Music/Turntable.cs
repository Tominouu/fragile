using UnityEngine;

namespace Fragile.Music
{
    /// <summary>
    /// Platine vinyle manipulée comme une vraie :
    /// - on pose un disque (<see cref="VinylRecord"/>) sur le plateau : le moteur démarre seul ;
    /// - on saisit le bras (<see cref="TonearmHandle"/>) et on le pose sur le disque : l'endroit où tombe l'aiguille
    ///   donne la position dans le morceau (bord = début, centre = fin).
    /// Le son ne sort qu'avec un disque, aiguille posée, plateau à pleine vitesse, toujours à la hauteur exacte du morceau.
    /// Le bouton rouge n'est qu'un voyant (moteur en marche) : on ne peut pas couper le son en l'effleurant. En fin de morceau le bras revient seul.
    /// Une molette règle le volume ; l'afficheur suit la musique.
    /// </summary>
    public class Turntable : MonoBehaviour
    {
        [Header("Son")]
        [SerializeField] AudioSource m_Music;
        [SerializeField, Range(0f, 1f)] float m_MaxVolume = 0.9f;

        [Header("Plateau")]
        [Tooltip("Plateau qui tourne (le disque posé y est accroché).")]
        [SerializeField] Transform m_Record;
        [Tooltip("Point où se cale un disque posé : centre de l'axe, à la surface du plateau.")]
        [SerializeField] Transform m_Seat;
        [SerializeField] float m_Rpm = 33.33f;
        [Tooltip("Léger voile du disque (degrés).")]
        [SerializeField] float m_Wobble = 0.25f;

        [Header("Bras (repère de la platine)")]
        [SerializeField] Transform m_Arm;
        [SerializeField] Vector3 m_ArmPivot;
        [SerializeField] Vector3 m_ArmHead;
        [SerializeField] float m_OuterAngle, m_InnerAngle;
        [SerializeField] float m_PlayLift = 0.9f;
        [SerializeField] float m_MoveLift = 4f;

        [Header("Afficheur et voyant")]
        [SerializeField] Transform[] m_Bars = new Transform[0];
        [SerializeField] Renderer m_Led;
        [SerializeField] Material m_LedOff, m_LedOn;

        enum Arm { Rest, Held, Lowering, Down, Returning }

        Arm m_State = Arm.Rest;
        bool m_On;
        float m_Speed;              // 0..1 : vitesse du plateau
        float m_Angle;              // rotation du plateau
        float m_ArmAngle, m_Lift;   // bras
        float m_Hold, m_GrabOffset; // bras tenu : angle visé par la main
        float m_Volume = 0.6f, m_VolumeShown = -10f;
        bool m_Started, m_Paused;
        float m_StartAt;            // 0..1 : où l'aiguille a été posée
        VinylRecord m_Disc;
        Quaternion m_RecordRest;
        Vector3 m_ArmRestPos; Quaternion m_ArmRestRot;
        readonly float[] m_Spectrum = new float[512];
        readonly float[] m_Levels = new float[16];
        float m_Peak = 0.01f;
        float[] m_BarHeights;

        public bool isOn => m_On;

        // ---- la télé se tait pendant la musique
        static float s_MusicStart = -100f, s_LastMusic = -100f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_MusicStart = s_LastMusic = -100f; }

        /// <summary>
        /// Volume à appliquer au son des télés (0..1) : il s'éteint en 0,4 s quand un disque joue,
        /// et revient en 1 s quand la musique s'arrête.
        /// </summary>
        public static float tvGain
        {
            get
            {
                float now = Time.time;
                if (now - s_LastMusic < 0.15f) return 1f - Mathf.Clamp01((now - s_MusicStart) / 0.4f);
                return Mathf.Clamp01((now - s_LastMusic) / 1f);
            }
        }

        /// <summary>Un disque joue en ce moment.</summary>
        public static bool musicPlaying => Time.time - s_LastMusic < 0.15f;

        static void MusicPlaying()
        {
            float now = Time.time;
            if (now - s_LastMusic > 0.15f) s_MusicStart = now - 0.4f * (1f - tvGain);   // reprend la baisse là où elle en est
            s_LastMusic = now;
        }
        public Transform seat => m_Seat;
        public VinylRecord disc => m_Disc;

        public void Setup(AudioSource music, Transform record, Transform arm, Vector3 pivot, Vector3 head,
            float outer, float inner, Transform[] bars, Renderer led, Material ledOff, Material ledOn)
        {
            m_Music = music; m_Record = record; m_Arm = arm; m_ArmPivot = pivot; m_ArmHead = head;
            m_OuterAngle = outer; m_InnerAngle = inner; m_Bars = bars; m_Led = led; m_LedOff = ledOff; m_LedOn = ledOn;
        }

        void Awake()
        {
            m_RecordRest = m_Record.localRotation;
            m_ArmRestPos = transform.InverseTransformPoint(m_Arm.position);
            m_ArmRestRot = Quaternion.Inverse(transform.rotation) * m_Arm.rotation;
            m_BarHeights = new float[m_Bars.Length];
            for (int i = 0; i < m_Bars.Length; i++) m_BarHeights[i] = m_Bars[i].localScale.y;
            m_Music.loop = false;
            m_Music.clip = null;
            SetBars();
        }

        /// <summary>Moteur : en marche tant qu'un disque est posé ; le voyant rouge passe au vert.</summary>
        void SetMotor(bool on)
        {
            m_On = on;
            if (m_Led != null) m_Led.sharedMaterial = m_On ? m_LedOn : m_LedOff;
        }

        /// <summary>Molette de volume (0..1).</summary>
        public void SetVolume(float v)
        {
            if (Time.timeSinceLevelLoad > 1f) m_VolumeShown = Time.time;
            m_Volume = v;
        }

        // ------------------------------------------------------------------ disque

        /// <summary>Un disque lâché à cet endroit se cale-t-il sur le plateau ?</summary>
        public bool CanSeat(Vector3 world)
        {
            if (m_Disc != null || m_Seat == null || !isActiveAndEnabled) return false;
            var d = world - m_Seat.position;
            float up = Vector3.Dot(d, transform.up);
            return Vector3.ProjectOnPlane(d, transform.up).magnitude < 0.09f && up > -0.03f && up < 0.15f;
        }

        public void Seat(VinylRecord record)
        {
            m_Disc = record;
            m_Music.Stop();
            m_Music.clip = record.clip;
            if (record.clip != null) record.clip.LoadAudioData();   // en arrière-plan, pendant qu'on prend le bras
            m_Started = m_Paused = false;
            m_StartAt = 0f;
            SetMotor(true);
        }

        public void Unseat(VinylRecord record)
        {
            if (m_Disc != record) return;
            m_Disc = null;
            m_Music.Stop();
            if (m_Music.clip != null) m_Music.clip.UnloadAudioData();   // un seul morceau en mémoire à la fois
            m_Music.clip = null;
            m_Started = m_Paused = false;
            SetMotor(false);
            if (m_State == Arm.Down || m_State == Arm.Lowering) m_State = Arm.Returning;
        }

        // ------------------------------------------------------------------ bras (appelé par TonearmHandle)

        float HandAngle(Vector3 world)
        {
            var local = transform.InverseTransformPoint(world);
            return Vector3.SignedAngle(Flat(m_ArmHead - m_ArmPivot), Flat(local - m_ArmPivot), Vector3.up);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        public void GrabArm(Vector3 hand)
        {
            m_GrabOffset = m_ArmAngle - HandAngle(hand);
            m_Hold = m_ArmAngle;
            m_State = Arm.Held;   // l'aiguille se lève : le son s'arrête
        }

        public void MoveArm(Vector3 hand)
        {
            float lo = Mathf.Min(0f, m_InnerAngle * 1.08f), hi = Mathf.Max(0f, m_InnerAngle * 1.08f);
            m_Hold = Mathf.Clamp(Mathf.DeltaAngle(0f, HandAngle(hand) + m_GrabOffset), lo, hi);
        }

        public void ReleaseArm()
        {
            float t = (m_ArmAngle - m_OuterAngle) / (m_InnerAngle - m_OuterAngle);
            if (m_Disc != null && t > -0.06f && t < 0.98f)
            {
                // Aiguille posée sur le sillon : le morceau reprend à cet endroit.
                m_StartAt = Mathf.Clamp01(t);
                m_Music.Stop();
                m_Started = m_Paused = false;
                m_State = Arm.Lowering;
            }
            else m_State = Arm.Returning;   // lâché hors du disque : retour sur le repose-bras
        }

        // ------------------------------------------------------------------ boucle

        void Update()
        {
            float dt = Time.deltaTime;
            // Plateau : montée en ~1,2 s, freinage en ~1 s.
            m_Speed = Mathf.MoveTowards(m_Speed, m_On ? 1f : 0f, dt / (m_On ? 1.2f : 1f));
            UpdateArm(dt);
            UpdateSound();
            if (m_Speed > 0f)
            {
                m_Angle = Mathf.Repeat(m_Angle + m_Rpm * 6f * m_Speed * dt, 360f);
                // Horaire vu de dessus ; l'axe de voile tourne avec le disque.
                m_Record.localRotation = m_RecordRest * Quaternion.AngleAxis(m_Angle, Vector3.up) * Quaternion.AngleAxis(m_Wobble, Vector3.right);
            }
            SetBars();
        }

        float GrooveAngle
        {
            get
            {
                var clip = m_Music.clip;
                float t = m_Started && clip != null && clip.length > 0f ? m_Music.time / clip.length : m_StartAt;
                return Mathf.Lerp(m_OuterAngle, m_InnerAngle, t);
            }
        }

        void UpdateArm(float dt)
        {
            float lift = m_Lift, angle = m_ArmAngle;
            switch (m_State)
            {
                case Arm.Rest: return;
                case Arm.Held:
                    angle = m_Hold; lift = m_MoveLift;
                    break;
                case Arm.Lowering:
                    angle = GrooveAngle; lift = m_PlayLift;
                    if (Mathf.Abs(m_Lift - lift) < 0.05f && Mathf.Abs(Mathf.DeltaAngle(m_ArmAngle, angle)) < 0.1f) m_State = Arm.Down;
                    break;
                case Arm.Down:
                    angle = GrooveAngle; lift = m_PlayLift;
                    break;
                case Arm.Returning:
                    // Lever, revenir, reposer.
                    if (Mathf.Abs(m_ArmAngle) > 0.05f) { lift = m_MoveLift; if (Mathf.Abs(m_Lift - lift) < 0.3f) angle = 0f; }
                    else { angle = 0f; lift = 0f; if (m_Lift <= 0.01f) m_State = Arm.Rest; }
                    break;
            }
            m_Lift = Mathf.MoveTowards(m_Lift, lift, 7f * dt);
            if (m_State == Arm.Held) m_ArmAngle = Mathf.LerpAngle(m_ArmAngle, angle, 1f - Mathf.Exp(-20f * dt));   // suit la main
            else
            {
                float gap = Mathf.Abs(Mathf.DeltaAngle(m_ArmAngle, angle));
                m_ArmAngle = Mathf.MoveTowardsAngle(m_ArmAngle, angle, Mathf.Clamp(gap * 4f, 1.5f, 26f) * dt);
            }

            // Tourne autour du pivot du bras, puis se lève autour de l'axe horizontal perpendiculaire au bras.
            var yaw = Quaternion.AngleAxis(m_ArmAngle, Vector3.up);
            var reach = Vector3.ProjectOnPlane(yaw * (m_ArmHead - m_ArmPivot), Vector3.up).normalized;
            bool playing = m_State == Arm.Down && m_Speed > 0f;
            float bob = playing ? Mathf.Sin(m_Angle * Mathf.Deg2Rad) * 0.06f : 0f; // suit le voile du disque
            var q = Quaternion.AngleAxis(m_Lift + bob, Vector3.Cross(reach, Vector3.up)) * yaw;
            m_Arm.SetPositionAndRotation(
                transform.TransformPoint(m_ArmPivot + q * (m_ArmRestPos - m_ArmPivot)),
                transform.rotation * (q * m_ArmRestRot));
        }

        void UpdateSound()
        {
            bool needleDown = m_State == Arm.Down && m_Disc != null && m_Music.clip != null
                              && m_Music.clip.loadState == AudioDataLoadState.Loaded;
            // On attend la pleine vitesse du plateau, puis le son reste à sa hauteur exacte (jamais ralenti ni accéléré).
            bool sound = needleDown && (m_Speed >= 1f || m_Music.isPlaying);

            if (sound)
            {
                if (m_Started && !m_Paused && !m_Music.isPlaying)
                {
                    // Fin du morceau : le bras revient sur son repose-bras.
                    m_Started = false; m_StartAt = 0f;
                    m_State = Arm.Returning;
                    return;
                }
                if (!m_Music.isPlaying)
                {
                    if (m_Paused) m_Music.UnPause();
                    else
                    {
                        m_Music.Play();
                        var clip = m_Music.clip;
                        m_Music.time = Mathf.Min(m_StartAt * clip.length, Mathf.Max(0f, clip.length - 0.5f));
                    }
                    m_Started = true; m_Paused = false;
                }
                m_Music.pitch = 1f;
                m_Music.volume = m_Volume * m_Volume * m_MaxVolume;   // au carré : réglage naturel à l'oreille
            }
            else if (m_Music.isPlaying) { m_Music.Pause(); m_Paused = true; }
            if (m_Music.isPlaying) MusicPlaying();
        }

        void SetBars()
        {
            int n = m_Bars.Length;
            if (n == 0) return;
            bool volume = Time.time - m_VolumeShown < 1.2f;
            bool live = m_Music.isPlaying;
            if (live && !volume)
            {
                m_Music.GetSpectrumData(m_Spectrum, 0, FFTWindow.Hanning);
                m_Peak = Mathf.Max(m_Peak * Mathf.Exp(-0.3f * Time.deltaTime), 1e-4f);
            }
            for (int i = 0; i < n; i++)
            {
                float target = 0f;
                if (volume) target = Mathf.Clamp01(m_Volume * n - i);   // jauge de volume pendant le réglage
                else if (live)
                {
                    // Bandes logarithmiques, des graves aux aigus.
                    int a = Mathf.Max(1, (int)Mathf.Pow(2f, 1f + i * 1.1f) - 1), b = Mathf.Min(511, (int)Mathf.Pow(2f, 1f + (i + 1) * 1.1f));
                    float sum = 0f;
                    for (int k = a; k <= b; k++) sum += m_Spectrum[k];
                    sum *= 1f + i * 0.5f;                                  // compense les aigus, plus faibles
                    m_Peak = Mathf.Max(m_Peak, sum);
                    target = Mathf.Pow(Mathf.Clamp01(sum / m_Peak), 0.6f);  // niveau relatif : indépendant du volume
                }
                m_Levels[i] = target > m_Levels[i] ? Mathf.Lerp(m_Levels[i], target, 1f - Mathf.Exp(-30f * Time.deltaTime))
                                                   : Mathf.MoveTowards(m_Levels[i], target, 2.2f * Time.deltaTime);
                var s = m_Bars[i].localScale;
                s.y = m_BarHeights[i] * Mathf.Max(0.001f, m_Levels[i]);
                m_Bars[i].localScale = s;
            }
        }
    }
}

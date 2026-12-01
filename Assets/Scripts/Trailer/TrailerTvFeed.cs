using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace Fragile.Trailer
{
    /// <summary>
    /// La chaîne de télé du Trailer : une vidéo (avec son) diffusée sur tous les écrans du bar, de l'intro jusqu'à
    /// l'outro. Créé par <see cref="TrailerDirector"/> sous l'objet « Télés » du VRAI Bar (rien n'est écrit dans
    /// Bar.unity) : il continue donc de tourner pendant le jeu, une fois la scène Trailer déchargée.
    /// Un écran cassé (son renderer est coupé par TvBreakable) n'affiche plus rien ; le son baisse avec chaque écran
    /// perdu et s'arrête avec le dernier. Il remplace la vidéo d'ambiance du bar (TvVideo) tant qu'il existe.
    /// </summary>
    public class TrailerTvFeed : MonoBehaviour
    {
        /// <summary>Volume de base (0..1).</summary>
        public float Volume = 1f;
        /// <summary>Atténuation momentanée (effet tunnel pendant la crise) : 1 = normal.</summary>
        public float Duck = 1f;
        /// <summary>
        /// Vrai pendant l'intro : une télé cassée garde son image sous les fissures (on continue de voir ce qui passe) et
        /// son son. Elle la garde ensuite pour tout le jeu. Faux : une télé cassée s'éteint (écran mort de TvBreakable).
        /// </summary>
        public bool KeepBroken = true;

        readonly List<Renderer> m_Screens = new List<Renderer>();
        readonly HashSet<Renderer> m_Kept = new HashSet<Renderer>();   // télés cassées qui gardent l'image
        readonly HashSet<Renderer> m_Gone = new HashSet<Renderer>();   // télés tombées : éteintes définitivement
        const string DeadName = "Écran mort";                           // dalle éteinte posée par TvBreakable
        VideoPlayer m_Player;
        AudioSource m_Audio;
        AudioLowPassFilter m_Filter;
        RenderTexture m_Texture;
        Material m_Material;
        double m_PendingStart = -1;
        float m_Fade = 1f;

        public bool Prepared => m_Player != null && m_Player.isPrepared;
        public bool Playing => m_Player != null && m_Player.isPlaying;
        /// <summary>Position de lecture (secondes).</summary>
        public double Time => m_Player != null ? m_Player.time : 0;
        /// <summary>Filtre passe-bas du son (22000 = aucun).</summary>
        public float Cutoff { set { if (m_Filter != null) m_Filter.cutoffFrequency = value; } }

        public static TrailerTvFeed Create(Transform tvRoot, IList<Renderer> screens, VideoClip clip, float volume)
        {
            if (tvRoot == null || clip == null || screens == null || screens.Count == 0) return null;

            // La vidéo d'ambiance du bar se tait : une seule chaîne à la fois.
            foreach (var other in tvRoot.GetComponentsInChildren<VideoPlayer>(true))
            {
                var src = other.audioOutputMode == VideoAudioOutputMode.AudioSource ? other.GetTargetAudioSource(0) : null;
                if (src != null) { src.Stop(); src.mute = true; }
                Destroy(other);
            }

            var go = new GameObject("Chaîne du Trailer");
            go.transform.SetParent(tvRoot, false);
            var c = screens[0].bounds.center;
            go.transform.position = new Vector3(tvRoot.position.x, c.y, tvRoot.position.z);
            var feed = go.AddComponent<TrailerTvFeed>();
            feed.Volume = volume;
            feed.Build(screens, clip);
            return feed;
        }

        void Build(IList<Renderer> screens, VideoClip clip)
        {
            foreach (var s in screens) if (s != null) m_Screens.Add(s);

            // 720p : les écrans n'affichent pas plus de détail en VR.
            m_Texture = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            { name = "Chaîne du Trailer", useMipMap = true, autoGenerateMips = true, anisoLevel = 4 };
            m_Texture.Create();

            m_Material = new Material(m_Screens[0].sharedMaterial) { name = "Écran (chaîne du Trailer)" };
            m_Material.SetTexture("_BaseMap", m_Texture);
            m_Material.SetColor("_BaseColor", Color.white);
            if (m_Material.HasProperty("_EmissionMap")) m_Material.SetTexture("_EmissionMap", m_Texture);

            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 1f; m_Audio.dopplerLevel = 0f;
            m_Audio.minDistance = 2f; m_Audio.maxDistance = 25f;
            m_Audio.volume = Volume;
            m_Filter = gameObject.AddComponent<AudioLowPassFilter>();
            m_Filter.cutoffFrequency = 22000f;

            m_Player = gameObject.AddComponent<VideoPlayer>();
            m_Player.playOnAwake = false;
            m_Player.source = VideoSource.VideoClip;
            m_Player.clip = clip;
            m_Player.isLooping = false;
            m_Player.renderMode = VideoRenderMode.RenderTexture;
            m_Player.targetTexture = m_Texture;
            m_Player.aspectRatio = VideoAspectRatio.FitOutside;
            m_Player.skipOnDrop = true;   // l'image suit toujours le son
            if (clip.audioTrackCount > 0)
            {
                m_Player.audioOutputMode = VideoAudioOutputMode.AudioSource;
                m_Player.controlledAudioTrackCount = 1;
                m_Player.EnableAudioTrack(0, true);
                m_Player.SetTargetAudioSource(0, m_Audio);
            }
            else m_Player.audioOutputMode = VideoAudioOutputMode.None;
            m_Player.errorReceived += (_, message) => Debug.LogWarning("[Fragile] Chaîne du Trailer : " + message);
            m_Player.Prepare();
        }

        /// <summary>Lance la lecture à partir de <paramref name="from"/> secondes (dès que la vidéo est prête).</summary>
        public void Play(double from = 0)
        {
            if (m_Player == null) return;
            if (!m_Player.isPrepared) { m_PendingStart = from; return; }
            m_PendingStart = -1;
            if (from > 0.05) m_Player.time = from;
            m_Player.Play();
        }

        /// <summary>Saute à un instant de la vidéo (intro passée : le jeu commence toujours au même moment de la chaîne).</summary>
        public void Seek(double time)
        {
            if (m_Player == null) return;
            if (!m_Player.isPrepared) { m_PendingStart = time; return; }
            m_Player.time = time;
            if (!m_Player.isPlaying) m_Player.Play();
        }

        /// <summary>Le son de la télé s'efface (l'outro a son propre son).</summary>
        public void FadeOut(float seconds) => StartCoroutine(FadeRoutine(seconds));

        IEnumerator FadeRoutine(float seconds)
        {
            float start = m_Fade;
            for (float t = 0f; t < 1f; t += UnityEngine.Time.deltaTime / Mathf.Max(seconds, 0.01f)) { m_Fade = Mathf.Lerp(start, 0f, t); yield return null; }
            m_Fade = 0f;
        }

        /// <summary>
        /// Pendant le jeu : la vidéo boucle de <paramref name="loopFrom"/> à <paramref name="endingFrom"/> (les pubs), puis
        /// saute à <paramref name="endingFrom"/> (la séquence de fin, jusqu'au bout de la vidéo) pour qu'elle se termine
        /// pile à <paramref name="endAt"/> (Time.time du début de l'outro).
        /// </summary>
        public void ScheduleEnding(double loopFrom, double endingFrom, float endAt)
        {
            m_LoopFrom = loopFrom; m_EndingFrom = endingFrom; m_EndAt = endAt; m_Ending = false;
        }

        double m_LoopFrom = -1, m_EndingFrom = -1;
        float m_EndAt, m_SeekUntil;
        bool m_Ending;

        void Update()
        {
            if (m_Player != null && m_PendingStart >= 0 && m_Player.isPrepared) Play(m_PendingStart);
            if (m_EndingFrom <= 0 || m_Ending || m_Player == null || !m_Player.isPlaying || m_Player.clip == null) return;
            // Un saut en arrière prend plusieurs images (décodage) : tant que la position annoncée n'est pas revenue en
            // arrière, on ne le relance pas (sinon il recommence sans fin et l'image reste figée).
            if (UnityEngine.Time.unscaledTime < m_SeekUntil && m_Player.time >= m_EndingFrom - 1.0) return;
            double endingLength = m_Player.clip.length - m_EndingFrom;
            if (UnityEngine.Time.time >= m_EndAt - endingLength)
            {
                m_Ending = true;
                JumpTo(m_EndingFrom);   // flash info : il finit quand l'outro commence
            }
            else if (m_Player.time >= m_EndingFrom - 0.1)
                JumpTo(m_LoopFrom);     // les pubs recommencent, la fin attend son heure
        }

        void JumpTo(double time)
        {
            m_SeekUntil = UnityEngine.Time.unscaledTime + 5f;   // au-delà, on retente
            m_Player.time = time;
        }

        void LateUpdate()
        {
            // Écrans encore entiers : ils montrent la chaîne (personne d'autre ne change leur matériau).
            int alive = 0;
            foreach (var r in m_Screens)
            {
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                if (m_Kept.Contains(r) && Fallen(r))
                {
                    // Fissurée pendant l'intro, puis décrochée par le joueur : cette fois elle s'éteint pour de bon.
                    m_Kept.Remove(r);
                    m_Gone.Add(r);
                    r.enabled = false;
                    var slab = r.GetComponentInParent<Fragile.TV.TvBreakable>();
                    var off = slab != null ? slab.transform.Find(DeadName) : null;
                    if (off != null) off.gameObject.SetActive(true);
                    continue;
                }
                if (m_Gone.Contains(r)) continue;
                if (!r.enabled)
                {
                    // Éteint : simple saute d'image après un choc, ou écran mort (TvBreakable a posé sa dalle noire) ?
                    var tv = r.GetComponentInParent<Fragile.TV.TvBreakable>();
                    var dead = tv != null ? tv.transform.Find(DeadName) : null;
                    if (dead == null || !(KeepBroken || m_Kept.Contains(r))) continue;
                    // Cassée pendant l'intro : l'image reste sous les fissures.
                    m_Kept.Add(r);
                    dead.gameObject.SetActive(false);
                    r.enabled = true;
                }
                alive++;
                if (r.sharedMaterial != m_Material) r.sharedMaterial = m_Material;
            }
            // La platine joue : la télé se tait (Fragile.Music.Turntable.tvGain).
            if (m_Audio != null) m_Audio.volume = Volume * Duck * m_Fade * Fragile.Music.Turntable.tvGain * alive / Mathf.Max(1, m_Screens.Count);
            if (alive == 0 && m_Player != null && m_Player.isPlaying) m_Player.Stop();   // plus aucune télé
        }

        /// <summary>La télé s'est décrochée (TvBreakable rend alors son Rigidbody dynamique).</summary>
        static bool Fallen(Renderer screen)
        {
            var body = screen.GetComponentInParent<Rigidbody>();
            return body != null && !body.isKinematic;
        }

        void OnDestroy()
        {
            if (m_Texture != null) { m_Texture.Release(); Destroy(m_Texture); }
            if (m_Material != null) Destroy(m_Material);
        }
    }
}

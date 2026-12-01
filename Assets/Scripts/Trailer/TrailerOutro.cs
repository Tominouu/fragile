using System;
using System.Collections;
using System.Collections.Generic;
using Fragile.Hands;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Video;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using TrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

namespace Fragile.Trailer
{
    /// <summary>
    /// Fin du jeu (outro). Créé par <see cref="TrailerDirector"/> quand le Bar est rendu au joueur ; il survit au
    /// déchargement de la scène Trailer et ne touche pas à Bar.unity.
    /// Après <see cref="Delay"/> secondes de jeu, le joueur ne contrôle plus ni ses déplacements ni ses mains ; sa TÊTE
    /// reste libre à tout moment (aucune vue imposée : c'est inconfortable et déroutant en VR). Les bras retombent, le
    /// téléphone vibre dans la poche, la main droite le sort et le lève devant le regard : le « corps » suit la tête, donc
    /// le téléphone reste devant le joueur où qu'il regarde. L'écran joue son animation (<see cref="Video"/> ou
    /// <see cref="Screen"/>) pendant <see cref="WatchDuration"/> secondes, puis fondu au noir et retour au menu
    /// (<see cref="EndScene"/>), qui propose REJOUER.
    ///
    /// Repère « corps » : x = droite, y = haut, z = devant, origine = les yeux du joueur ; il suit sa tête (position tout
    /// de suite, cap en douceur).
    /// </summary>
    [DefaultExecutionOrder(-300)]   // comme TrailerGhost : avant XRI
    public class TrailerOutro : MonoBehaviour
    {
        class Arm
        {
            public bool Left;
            public Transform Ctrl;
            public ControllerHandPose Hand;
            public Vector3 Pos;
            public Quaternion Rot = Quaternion.identity;
            public float Trigger, Grip, TriggerT, GripT;
            public bool Flat;               // main à plat (pose d'origine du modèle) : plus aucune courbure des doigts
            public Vector3 PalmInCtrl;      // paume dans le repère de la manette (mesuré)
        }

        /// <summary>Durée de jeu avant l'outro (secondes).</summary>
        public float Delay = 120f;
        /// <summary>Image de l'écran du téléphone (vide = écran éteint).</summary>
        public Texture Screen;
        /// <summary>Animation jouée sur le téléphone (prioritaire sur l'image).</summary>
        public VideoClip Video;
        /// <summary>Temps passé à regarder le téléphone avant le noir final (une vidéo plus longue est jouée en entier).</summary>
        public float WatchDuration = 8f;
        /// <summary>Après le noir final, retour à cette scène (le menu, avec REJOUER à la place de PLAY GAME).
        /// Vide ou absente du build : <see cref="QuitAtEnd"/> s'applique.</summary>
        public string EndScene = "Menu";
        /// <summary>Le jeu se ferme après le noir final (si <see cref="EndScene"/> n'est pas utilisée).</summary>
        public bool QuitAtEnd = true;
        /// <summary>Le joueur vient de perdre la main.</summary>
        public event Action Started;
        /// <summary>Le téléphone est levé face caméra : l'animation de l'écran commence.</summary>
        public event Action PhoneRaised;
        /// <summary>Noir final atteint : le jeu est fini.</summary>
        public event Action Finished;

        public bool Running { get; private set; }
        public Transform Phone { get; private set; }

        // Téléphone tenu en PAYSAGE : 150 × 87 × 8 mm, coins arrondis (écran 16:9, la vidéo s'affiche en entier).
        const float PhoneW = 0.150f, PhoneH = 0.0874f, PhoneD = 0.008f, PhoneR = 0.010f;

        // Gestes (repère corps, mètres). À ajuster au casque.
        static readonly Vector3 Pocket = new Vector3(0.24f, -0.78f, -0.02f);         // main droite à la poche
        static readonly Vector3 LeftDown = new Vector3(-0.24f, -0.72f, 0.05f);       // main gauche le long du corps
        static readonly Quaternion DownRot = Quaternion.Euler(70f, 0f, 0f);          // main qui pend, doigts vers le sol
        // Téléphone levé : centre de l'écran, face à la caméra (légèrement sous le regard, écran tourné vers les yeux).
        // À bout de bras (52 cm) : plus près, les yeux n'arrivent pas à faire le point dans le casque (image floue).
        static readonly Vector3 PhoneAt = new Vector3(0f, -0.06f, 0.52f);
        static readonly Quaternion PhoneRot = Quaternion.Euler(6.6f, 0f, 0f);
        // Main droite derrière le téléphone : paume vers le visage, main À L'HORIZONTALE (doigts vers la gauche, poignet à
        // droite, le long du téléphone en paysage). Elle est ouverte À PLAT (même la courbure de repos des doigts
        // traversait l'écran).
        static readonly Quaternion HoldRot = Quaternion.AngleAxis(-50f, Vector3.forward) * Quaternion.AngleAxis(-90f, Vector3.up);
        // Du centre de la paume au centre du téléphone (repère corps, téléphone levé) : posé sur la paume et les doigts
        // (décalé vers les doigts), juste devant la peau (vu de face, le petit jeu ne se voit pas).
        static readonly Vector3 PhoneFromPalm = new Vector3(-0.035f, 0f, -0.024f);

        static readonly int FadeId = Shader.PropertyToID("_Fade"), VignetteId = Shader.PropertyToID("_Vignette");

        XROrigin m_Origin;
        Arm m_L, m_R;
        Vector3 m_BodyPos;
        Quaternion m_BodyRot = Quaternion.identity;
        Material m_BodyMat, m_ScreenMat, m_Overlay;
        Shader m_ScreenShader, m_OverlayShader;
        GameObject m_OverlayGo;
        VideoPlayer m_Player;
        AudioSource m_PhoneAudio;
        RenderTexture m_VideoTexture;
        float m_Timer;
        bool m_WorldSilenced;

        // Le monde est mis en pause audio pendant le téléphone : on le rétablit à chaque lancement (Play suivant).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetAudio() { AudioListener.pause = false; AudioListener.volume = 1f; }

        // ------------------------------------------------------------------ lancement

        /// <summary>Lance le compte à rebours de l'outro (objet persistant, indépendant de la scène Trailer).</summary>
        public static TrailerOutro Schedule(float delay, Shader screenShader, Shader overlayShader)
        {
            var go = new GameObject("[Trailer] Outro");
            DontDestroyOnLoad(go);
            var o = go.AddComponent<TrailerOutro>();
            o.Delay = delay;
            o.m_ScreenShader = screenShader;
            o.m_OverlayShader = overlayShader;
            return o;
        }

        void OnEnable() => Application.onBeforeRender += BeforeRender;
        void OnDisable() => Application.onBeforeRender -= BeforeRender;
        void BeforeRender() => Drive(0f);

        void Update()
        {
            if (Running) { Drive(Time.deltaTime); return; }
            m_Timer += Time.deltaTime;
            bool now = m_Timer >= Delay;
#if UNITY_EDITOR
            // Dans l'éditeur : touche 0 (zéro, rangée du haut sans Maj sur un clavier Mac français, ou pavé numérique)
            // ou lettre O, pour ne pas attendre.
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && (kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame || kb.oKey.wasPressedThisFrame)) now = true;
#endif
            if (now) Begin();
        }

        /// <summary>Déclenche l'outro tout de suite.</summary>
        public void Begin()
        {
            if (Running) return;
            m_Origin = FindAnyObjectByType<XROrigin>();
            if (m_Origin == null || m_Origin.Camera == null || !TakeControl())
            {
                Debug.LogWarning("[Fragile] Outro : XR Origin ou mains introuvables, outro annulée.");
                Destroy(gameObject);
                return;
            }
            Running = true;
            // Les télés se taisent : on doit entendre le téléphone.
            var feed = FindAnyObjectByType<TrailerTvFeed>();
            if (feed != null) feed.FadeOut(3f);
            Debug.Log("[Fragile] Outro : le joueur n'a plus la main, le personnage sort son téléphone.");
            Started?.Invoke();
            StartCoroutine(Play());
        }

        // ------------------------------------------------------------------ prise de contrôle

        bool TakeControl()
        {
            // Plus de déplacement.
            foreach (var p in m_Origin.GetComponentsInChildren<LocomotionProvider>(true)) p.enabled = false;

            // Tout ce qui est tenu tombe, puis plus aucune prise possible.
            foreach (var i in m_Origin.GetComponentsInChildren<XRBaseInteractor>(true))
            {
                if (i is IXRSelectInteractor s && i.interactionManager != null && s.hasSelection)
                    i.interactionManager.CancelInteractorSelection(s);
                i.enabled = false;
            }

            // Mains des manettes affichées (pas celles du suivi des mains), figées sur ce script.
            foreach (var mm in m_Origin.GetComponentsInChildren<XRInputModalityManager>(true))
            {
                foreach (var go in new[] { mm.leftController, mm.rightController }) if (go != null) go.SetActive(true);
                foreach (var go in new[] { mm.leftHand, mm.rightHand }) if (go != null) go.SetActive(false);
                mm.enabled = false;
            }

            // Le corps part de là où le joueur se trouve, tourné comme lui.
            SyncBody(1f);

            foreach (var hand in m_Origin.GetComponentsInChildren<ControllerHandPose>(true))
            {
                var arm = MakeArm(hand);
                if (arm == null) continue;
                if (arm.Left) m_L = arm; else m_R = arm;
            }
            return m_L != null && m_R != null;
        }

        Arm MakeArm(ControllerHandPose hand)
        {
            Transform ctrl = null;
            for (var t = hand.transform.parent; t != null && t != m_Origin.transform; t = t.parent)
                if (t.GetComponent<TrackedPoseDriver>() != null) { ctrl = t; break; }
            if (ctrl == null) ctrl = hand.transform.parent;
            if (ctrl == null) return null;

            if (hand.isHolding) hand.EndGrab();   // sécurité : la main revient sur sa manette
            string n = (hand.name + " " + ctrl.name).ToLowerInvariant();
            var arm = new Arm { Left = n.Contains("left") || n.Contains("gauche"), Ctrl = ctrl, Hand = hand };
            foreach (var d in ctrl.GetComponents<TrackedPoseDriver>()) d.enabled = false;
            hand.enabled = false;                 // les doigts sont pilotés ici (ApplyPose)

            // Les mains partent de là où le joueur les avait : pas de saut.
            arm.Pos = Quaternion.Inverse(m_BodyRot) * (ctrl.position - m_BodyPos);
            arm.Rot = Quaternion.Inverse(m_BodyRot) * ctrl.rotation;
            var skin = hand.GetComponentInChildren<SkinnedMeshRenderer>();
            var palm = skin != null ? skin.bounds.center : ctrl.position;
            arm.PalmInCtrl = Quaternion.Inverse(ctrl.rotation) * (palm - ctrl.position);
            arm.Trigger = arm.TriggerT = 0.2f;
            arm.Grip = arm.GripT = 0.3f;
            return arm;
        }

        // ------------------------------------------------------------------ pilotage

        /// <summary>Le corps suit la tête (position tout de suite, cap en douceur) : le téléphone reste devant le regard.</summary>
        void SyncBody(float k)
        {
            var cam = m_Origin.Camera.transform;
            m_BodyPos = cam.position;
            var f = cam.forward; f.y = 0f;
            if (f.sqrMagnitude < 1e-4f || k <= 0f) return;
            m_BodyRot = Quaternion.Slerp(m_BodyRot, Quaternion.LookRotation(f.normalized, Vector3.up), k);
        }

        /// <summary>
        /// Replace les mains par rapport à la tête. Appelé dans l'image et juste avant le rendu (le casque rafraîchit la
        /// pose de la tête à ce moment-là) pour que le téléphone ne tremble pas. La vue, elle, n'est jamais touchée.
        /// </summary>
        void Drive(float dt)
        {
            if (!Running) return;
            if (m_Origin == null || m_Origin.Camera == null) { Destroy(gameObject); return; }   // le Bar a été déchargé
            SyncBody(dt > 0f ? 1f - Mathf.Exp(-dt * 4f) : 0f);
            foreach (var a in new[] { m_L, m_R })
                if (a != null && a.Ctrl != null) a.Ctrl.SetPositionAndRotation(m_BodyPos + m_BodyRot * a.Pos, m_BodyRot * a.Rot);
        }

        void LateUpdate()
        {
            if (!Running) return;
            float k = 1f - Mathf.Exp(-Time.deltaTime * 10f);
            foreach (var a in new[] { m_L, m_R })
            {
                if (a.Hand == null) continue;
                a.Trigger = Mathf.Lerp(a.Trigger, a.TriggerT, k);
                a.Grip = Mathf.Lerp(a.Grip, a.GripT, k);
                // ApplyPose garde toujours une courbure de repos : à plat, on revient à la pose d'origine du modèle.
                if (a.Flat) a.Hand.ResetPose(); else a.Hand.ApplyPose(a.Trigger, a.Grip);
            }
        }

        static void Fingers(Arm a, float trigger, float grip) { a.TriggerT = trigger; a.GripT = grip; }

        static float Smooth(float t) => t * t * (3f - 2f * t);

        IEnumerator Move(Arm a, Vector3 pos, Quaternion rot, float dur)
        {
            var p0 = a.Pos; var r0 = a.Rot;
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(dur, 1e-3f));
                float e = Smooth(t);
                a.Pos = Vector3.Lerp(p0, pos, e);
                a.Rot = Quaternion.Slerp(r0, rot, e);
                yield return null;
            }
        }

        static IEnumerator Wait(float s) { for (float t = 0f; t < s; t += Time.deltaTime) yield return null; }

        // ------------------------------------------------------------------ la scène

        IEnumerator Play()
        {
            // Les bras retombent : le joueur sent qu'il n'a plus la main.
            Fingers(m_L, 0.15f, 0.25f); Fingers(m_R, 0.15f, 0.25f);
            StartCoroutine(Move(m_L, LeftDown, DownRot, 0.9f));
            yield return Move(m_R, new Vector3(-LeftDown.x, LeftDown.y, LeftDown.z), DownRot, 0.9f);

            // Le téléphone vibre dans la poche (deux fois).
            TrailerDirector.Haptic(false, 0.6f, 0.35f);
            yield return Wait(0.7f);
            TrailerDirector.Haptic(false, 0.6f, 0.35f);
            yield return Wait(0.45f);

            // La main droite va le chercher...
            yield return Move(m_R, Pocket, DownRot, 0.45f);
            yield return Wait(0.25f);
            m_R.Flat = true;   // main ouverte bien à plat : le téléphone repose dessus, aucun doigt ne le traverse
            // Pose de la main telle que le téléphone, calé dans la paume, arrive pile face caméra.
            var raised = PhoneAt - PhoneFromPalm - HoldRot * m_R.PalmInCtrl;
            BuildPhone(raised);

            // ... et le lève devant le regard ; pendant ce temps, tous les sons du jeu s'éteignent.
            StartCoroutine(SilenceWorld(0.9f));
            yield return Move(m_R, raised, HoldRot, 1.0f);
            PhoneRaised?.Invoke();

            // L'animation de l'écran : le téléphone reste à bout de bras (le rapprocher le rendait flou).
            float watch = Mathf.Max(1f, WatchDuration);
            if (m_Player != null)
            {
                m_Player.Play();
                if (Video != null) watch = Mathf.Max(watch, (float)Video.length);
            }
            yield return Wait(watch);

            // Noir final : le jeu est fini.
            CreateOverlay();
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.2f) { SetFade(Smooth(Mathf.Clamp01(t))); yield return null; }
            SetFade(1f);
            if (m_Player != null) m_Player.Stop();   // le reste du jeu reste muet jusqu'à la fin (rétabli dans OnDestroy)
            Debug.Log("[Fragile] Outro terminée : fin du jeu.");
            Finished?.Invoke();
            yield return Wait(1f);
            if (!string.IsNullOrEmpty(EndScene) && Application.CanStreamedLevelBeLoaded(EndScene))
            {
                // Écran de fin : le menu, bouton REJOUER. Le bar (et son son en pause) est déchargé sous le noir ;
                // l'outro ne disparaît qu'ensuite (OnDestroy rétablit le son).
                Fragile.UI.MainMenu.ShowReplay = true;
                foreach (var d in FindObjectsByType<Fragile.Mice.BloodDecal>(FindObjectsInactive.Exclude))
                    d.gameObject.SetActive(false);   // taches gardées d'une scène à l'autre : pas dans le menu ni la partie suivante
                var load = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(EndScene);
                while (load != null && !load.isDone) yield return null;
                Destroy(gameObject);
                yield break;
            }
            if (!QuitAtEnd) yield break;   // reste sur le noir
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>
        /// Seul le téléphone doit s'entendre : fondu de tout le son du jeu, puis pause audio globale (musique, cœur,
        /// télés, bruitages, y compris ceux qui démarreraient ensuite). Le son du téléphone ignore cette pause.
        /// </summary>
        IEnumerator SilenceWorld(float duration)
        {
            m_WorldSilenced = true;
            for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
            {
                AudioListener.volume = 1f - Smooth(Mathf.Clamp01(t));
                yield return null;
            }
            AudioListener.pause = true;
            AudioListener.volume = 1f;   // le volume global vaut aussi pour le téléphone : on le remet
        }

        void RestoreWorld()
        {
            if (!m_WorldSilenced) return;
            m_WorldSilenced = false;
            AudioListener.pause = false;
            AudioListener.volume = 1f;
        }

        void CreateOverlay()
        {
            if (m_OverlayShader == null || m_Origin == null || m_Origin.Camera == null) return;
            m_OverlayGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            m_OverlayGo.name = "[Outro] Voile";
            Destroy(m_OverlayGo.GetComponent<Collider>());
            m_OverlayGo.transform.SetParent(m_Origin.Camera.transform, false);
            m_OverlayGo.transform.localScale = Vector3.one * 0.6f;
            m_Overlay = new Material(m_OverlayShader) { name = "Voile de l'outro" };
            m_Overlay.SetFloat(VignetteId, 0f);
            var r = m_OverlayGo.GetComponent<Renderer>();
            r.sharedMaterial = m_Overlay;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            SetFade(0f);
        }

        void SetFade(float fade)
        {
            if (m_Overlay == null) return;
            m_Overlay.SetFloat(FadeId, fade);
            m_OverlayGo.SetActive(fade > 0.001f);
            // Le téléphone est plus près que le voile : il s'éteint avec le fondu.
            if (fade >= 1f && Phone != null) Phone.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ téléphone

        /// <summary>Image affichée par le téléphone (null = écran éteint). Utilisable avant ou après sa sortie.</summary>
        public void SetScreen(Texture texture)
        {
            Screen = texture;
            if (m_ScreenMat == null) return;
            m_ScreenMat.SetTexture("_BaseMap", texture);
            m_ScreenMat.SetColor("_BaseColor", texture != null ? Color.white : new Color(0.012f, 0.012f, 0.015f));
            if (m_ScreenMat.HasProperty("_Shade")) m_ScreenMat.SetFloat("_Shade", 0f);   // un écran éclaire : pas de modelé
        }

        /// <param name="raised">Position de la manette droite (repère corps) quand le téléphone est levé.</param>
        void BuildPhone(Vector3 raised)
        {
            var go = new GameObject("Téléphone");
            Phone = go.transform;
            // Accroché à la manette droite : pose calculée pour la main levée, il suit ensuite la main.
            Phone.SetParent(m_R.Ctrl, false);
            Phone.localPosition = Quaternion.Inverse(HoldRot) * (PhoneAt - raised);
            Phone.localRotation = Quaternion.Inverse(HoldRot) * PhoneRot;
            float s = 1f / Mathf.Max(1e-4f, m_R.Ctrl.lossyScale.x);
            Phone.localScale = Vector3.one * s;

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            m_BodyMat = new Material(lit != null ? lit : m_ScreenShader) { name = "Téléphone (coque)" };
            m_BodyMat.SetColor("_BaseColor", new Color(0.035f, 0.035f, 0.04f));
            if (lit != null) { m_BodyMat.SetFloat("_Metallic", 0.4f); m_BodyMat.SetFloat("_Smoothness", 0.65f); }
            Part(go.transform, "Coque", Slab(PhoneW, PhoneH, PhoneD, PhoneR), m_BodyMat);

            var screenShader = m_ScreenShader != null ? m_ScreenShader : lit;
            m_ScreenMat = new Material(screenShader) { name = "Téléphone (écran)" };
            const float bezel = 0.0035f;
            Part(go.transform, "Écran", Face(PhoneW - bezel * 2f, PhoneH - bezel * 2f, PhoneR - bezel, -PhoneD * 0.5f - 0.0003f), m_ScreenMat);
            SetScreen(Screen);

            if (Video != null)
            {
                // L'animation est préparée dès que le téléphone sort : elle démarre sans attente quand il est levé.
                m_VideoTexture = new RenderTexture(960, 540, 0, RenderTextureFormat.ARGB32) { name = "Écran du téléphone" };
                m_VideoTexture.Create();
                m_Player = go.AddComponent<VideoPlayer>();
                m_Player.playOnAwake = false;
                m_Player.source = VideoSource.VideoClip;
                m_Player.clip = Video;
                m_Player.isLooping = false;
                m_Player.renderMode = VideoRenderMode.RenderTexture;
                m_Player.targetTexture = m_VideoTexture;
                m_Player.aspectRatio = VideoAspectRatio.FitInside;
                m_Player.skipOnDrop = true;
                // Le son de la vidéo, dans les oreilles du joueur (non spatialisé) ; il continue pendant la pause
                // audio du reste du jeu (SilenceWorld).
                if (Video.audioTrackCount > 0)
                {
                    m_PhoneAudio = go.AddComponent<AudioSource>();
                    m_PhoneAudio.playOnAwake = false;
                    m_PhoneAudio.spatialBlend = 0f;
                    m_PhoneAudio.ignoreListenerPause = true;
                    m_PhoneAudio.priority = 0;
                    m_Player.audioOutputMode = VideoAudioOutputMode.AudioSource;
                    m_Player.controlledAudioTrackCount = 1;
                    m_Player.EnableAudioTrack(0, true);
                    m_Player.SetTargetAudioSource(0, m_PhoneAudio);
                }
                else m_Player.audioOutputMode = VideoAudioOutputMode.None;
                m_Player.sendFrameReadyEvents = true;
                m_Player.frameReady += FirstFrame;
                m_Player.Prepare();
            }
        }

        void FirstFrame(VideoPlayer player, long frame)
        {
            player.frameReady -= FirstFrame;
            player.sendFrameReadyEvents = false;
            SetScreen(m_VideoTexture);   // l'écran reste éteint jusqu'à la première image
        }

        static Renderer Part(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        /// <summary>Contour d'un rectangle à coins arrondis (plan XY, sens trigonométrique).</summary>
        static List<Vector2> Outline(float w, float h, float r)
        {
            const int seg = 6;
            r = Mathf.Clamp(r, 0.0005f, Mathf.Min(w, h) * 0.5f);
            var pts = new List<Vector2>();
            var corners = new[] { new Vector2(w * 0.5f - r, h * 0.5f - r), new Vector2(-w * 0.5f + r, h * 0.5f - r),
                                  new Vector2(-w * 0.5f + r, -h * 0.5f + r), new Vector2(w * 0.5f - r, -h * 0.5f + r) };
            for (int c = 0; c < 4; c++)
                for (int i = 0; i <= seg; i++)
                {
                    float a = (c * 90f + i * 90f / seg) * Mathf.Deg2Rad;
                    pts.Add(corners[c] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }
            return pts;
        }

        /// <summary>Face plane à coins arrondis, visible depuis −Z (le côté du visage), UV 0..1 pour l'image de l'écran.</summary>
        static Mesh Face(float w, float h, float r, float z)
        {
            var o = Outline(w, h, r);
            var v = new List<Vector3> { new Vector3(0f, 0f, z) };
            var uv = new List<Vector2> { new Vector2(0.5f, 0.5f) };
            foreach (var p in o) { v.Add(new Vector3(p.x, p.y, z)); uv.Add(new Vector2(p.x / w + 0.5f, p.y / h + 0.5f)); }
            var tris = new List<int>();
            for (int i = 0; i < o.Count; i++) { tris.Add(0); tris.Add(1 + (i + 1) % o.Count); tris.Add(1 + i); }
            var m = new Mesh { name = "Écran de téléphone" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tris, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Plaque à coins arrondis (coque du téléphone), centrée, épaisseur le long de Z.</summary>
        static Mesh Slab(float w, float h, float d, float r)
        {
            var o = Outline(w, h, r);
            int n = o.Count;
            var v = new List<Vector3>();
            var tris = new List<int>();
            // Avant (−Z) puis arrière (+Z) : un centre et un anneau chacun.
            for (int side = 0; side < 2; side++)
            {
                float z = side == 0 ? -d * 0.5f : d * 0.5f;
                int c = v.Count;
                v.Add(new Vector3(0f, 0f, z));
                foreach (var p in o) v.Add(new Vector3(p.x, p.y, z));
                for (int i = 0; i < n; i++)
                {
                    int a = c + 1 + i, b = c + 1 + (i + 1) % n;
                    if (side == 0) { tris.Add(c); tris.Add(b); tris.Add(a); }
                    else { tris.Add(c); tris.Add(a); tris.Add(b); }
                }
            }
            // Tranche : sommets à part pour une arête nette avec les faces.
            int s0 = v.Count;
            foreach (var p in o) { v.Add(new Vector3(p.x, p.y, -d * 0.5f)); v.Add(new Vector3(p.x, p.y, d * 0.5f)); }
            for (int i = 0; i < n; i++)
            {
                int f0 = s0 + i * 2, b0 = f0 + 1, f1 = s0 + ((i + 1) % n) * 2, b1 = f1 + 1;
                tris.Add(f0); tris.Add(f1); tris.Add(b1);
                tris.Add(f0); tris.Add(b1); tris.Add(b0);
            }
            var m = new Mesh { name = "Coque de téléphone" };
            m.SetVertices(v); m.SetTriangles(tris, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        void OnDestroy()
        {
            RestoreWorld();
            if (m_BodyMat != null) Destroy(m_BodyMat);
            if (m_ScreenMat != null) Destroy(m_ScreenMat);
            if (m_Overlay != null) Destroy(m_Overlay);
            if (m_VideoTexture != null) { m_VideoTexture.Release(); Destroy(m_VideoTexture); }
        }
    }
}

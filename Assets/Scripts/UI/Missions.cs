using System.Collections.Generic;
using Fragile.Breakables;
using Fragile.Grab;
using Fragile.Music;
using Fragile.Trailer;
using Fragile.TV;
using Fragile.Weapons;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Fragile.UI
{
    /// <summary>
    /// Guide du joueur dans le Bar, sans polluer la vue :
    /// - un petit panneau de missions en haut à droite du regard (suit la tête avec un léger retard),
    ///   une mission à la fois : batte, casse, télé, arme, platine ;
    /// - la cible de la mission en cours pulse (surbrillance) et une flèche rouge flotte au-dessus ;
    /// - toutes les 8 s, les objets interactifs proches, devant soi et jamais touchés, scintillent brièvement.
    /// Créé automatiquement avec la scène Bar ; n'apparaît que quand le joueur a la main (pas pendant l'intro ni l'outro).
    /// </summary>
    public class Missions : MonoBehaviour
    {
        enum Step { Bat, Smash, Tv, Shoot, Vinyl, Done }

        static readonly string[] Texts =
        {
            "Prends la batte",
            "Casse 5 objets",
            "Casse une télé",
            "Trouve une arme et tire",
            "Mets un disque sur la platine",
        };
        const int SmashGoal = 5;

        // Panneau : 420 × 120 unités, 0,6 mm par unité (25 cm), à 85 cm du regard, en haut à droite.
        static readonly Vector3 HeadOffset = new Vector3(0.25f, 0.16f, 0.85f);
        const float Scale = 0.0006f;
        static readonly Color Pale = new Color32(0xE5, 0xE5, 0xE5, 0xF2), Dark = new Color32(0x1F, 0x1F, 0x1F, 0xFF),
                              Red = new Color32(0xE1, 0x07, 0x2A, 0xFF), Grey = new Color32(0x4D, 0x4C, 0x4C, 0xFF);

        Step m_Step = Step.Bat;
        int m_Smashed;
        bool m_TvBroken, m_Fired, m_Active;
        float m_DoneAt = -1f, m_NextCheck, m_NextShine, m_ShineStart = -10f, m_Shown;
        readonly List<InteractableHighlight> m_Shining = new List<InteractableHighlight>();
        InteractableHighlight m_TargetHighlight;

        Canvas m_Canvas;
        CanvasGroup m_Group;
        Image m_Tag;
        TextMeshProUGUI m_TagText, m_Text;
        Transform m_Marker, m_Thread;
        // Flèche en hauteur, au-dessus des têtes : visible de partout dans le bar ; un fil la relie à la cible.
        const float MarkerHeight = 2.35f;
        AudioSource m_Ding;

        // ------------------------------------------------------------------ création

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            TryCreate(SceneManager.GetActiveScene());
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene s, LoadSceneMode m) => TryCreate(s);

        /// <summary>Une seule fois, dans la scène du Bar (celle qui a la batte).</summary>
        static void TryCreate(Scene scene)
        {
            if (FindAnyObjectByType<Missions>() != null) return;
            bool bar = false;
            foreach (var root in scene.GetRootGameObjects())
                if (root.GetComponentInChildren<Breaker>(true) != null) { bar = true; break; }
            if (!bar) return;
            var go = new GameObject("[Fragile] Missions");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<Missions>();
        }

        void Awake()
        {
            BuildPanel();
            BuildMarker();
            m_Ding = gameObject.AddComponent<AudioSource>();
            m_Ding.playOnAwake = false; m_Ding.spatialBlend = 0f; m_Ding.volume = 0.35f;
            m_Ding.clip = Chime();
            SetVisible(false, true);
        }

        void OnEnable()
        {
            Breakable.Broken += OnBroken;
            TvBreakable.Died += OnTvDied;
            Firearm.Fired += OnFired;
        }

        void OnDisable()
        {
            Breakable.Broken -= OnBroken;
            TvBreakable.Died -= OnTvDied;
            Firearm.Fired -= OnFired;
            StopShine();
            if (m_TargetHighlight != null) m_TargetHighlight.hint = 0f;
        }

        void OnDestroy()
        {
            if (m_Canvas != null) Destroy(m_Canvas.gameObject);
            if (m_Marker != null) Destroy(m_Marker.gameObject);
        }

        // Les actions ne comptent que quand le joueur a la main (pas la casse de l'intro).
        void OnBroken(Breakable b) { if (m_Active) m_Smashed++; }
        void OnTvDied(TvBreakable t) { if (m_Active) m_TvBroken = true; }
        void OnFired(Firearm f) { if (m_Active) m_Fired = true; }

        // ------------------------------------------------------------------ boucle

        void LateUpdate()
        {
            var cam = Camera.main;
            if (Time.unscaledTime >= m_NextCheck)
            {
                m_NextCheck = Time.unscaledTime + 0.5f;
                // Le joueur a la main : plus de metteur en scène du Trailer, pas d'outro en cours.
                var outro = FindAnyObjectByType<TrailerOutro>();
                m_Active = cam != null && FindAnyObjectByType<TrailerDirector>() == null && (outro == null || !outro.Running);
            }
            if (!m_Active || cam == null || m_Step == Step.Done && Time.time - m_DoneAt > 4f)
            {
                SetVisible(false);
                if (m_TargetHighlight != null) { m_TargetHighlight.hint = 0f; m_TargetHighlight = null; }
                m_Marker.gameObject.SetActive(false);
                StopShine();
                return;
            }
            SetVisible(true);
            Follow(cam.transform);
            UpdateStep();
            UpdateTarget(cam.transform);
            UpdateShine(cam.transform);
        }

        void UpdateStep()
        {
            if (m_Step == Step.Done) return;
            // Mission réussie : « RÉUSSI ! » pendant 1,6 s, puis la suivante.
            if (m_DoneAt >= 0f)
            {
                if (Time.time - m_DoneAt < 1.6f) return;
                m_DoneAt = -1f;
                m_Step++;
                if (m_Step == Step.Done)
                {
                    m_DoneAt = Time.time;
                    ShowStep("BRAVO", "Saccage le bar !", Red);
                    return;
                }
            }
            bool done = m_Step switch
            {
                Step.Bat => BatHeld(),
                Step.Smash => m_Smashed >= SmashGoal,
                Step.Tv => m_TvBroken,
                Step.Shoot => m_Fired,
                Step.Vinyl => Turntable.musicPlaying,
                _ => false,
            };
            int i = (int)m_Step;
            string text = Texts[i] + (m_Step == Step.Smash ? $"  ({Mathf.Min(m_Smashed, SmashGoal)}/{SmashGoal})" : "");
            if (done)
            {
                m_DoneAt = Time.time;
                ShowStep("RÉUSSI !", text, Red);
                m_Ding.Play();
                TrailerDirector.Haptic(true, 0.25f, 0.08f);
                TrailerDirector.Haptic(false, 0.25f, 0.08f);
            }
            else ShowStep($"MISSION {i + 1}/{Texts.Length}", text, Dark);
        }

        void ShowStep(string tag, string text, Color tagColor)
        {
            if (m_TagText.text != tag) m_TagText.text = tag;
            if (m_Text.text != text) m_Text.text = text;
            m_Tag.color = tagColor;
        }

        static bool BatHeld()
        {
            foreach (var b in FindObjectsByType<Breaker>(FindObjectsInactive.Exclude))
            {
                if (!IsBat(b)) continue;
                var grab = b.GetComponentInParent<XRGrabInteractable>();
                if (grab != null && grab.isSelected) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ cible de la mission

        void UpdateTarget(Transform head)
        {
            Transform target = null;
            InteractableHighlight highlight = null;
            if (m_DoneAt < 0f)
            {
                switch (m_Step)
                {
                    case Step.Bat: target = Nearest<Breaker>(head.position, true, IsBat); break;
                    case Step.Tv: var tv = GameObject.Find("Télés"); target = tv != null ? tv.transform : null; break;
                    case Step.Shoot: target = Nearest<Firearm>(head.position, true, null); break;
                    case Step.Vinyl:
                        var t = FindAnyObjectByType<Turntable>();
                        target = t != null && t.disc == null ? TopRecord() : t != null ? t.transform : null;
                        break;
                }
            }
            if (target != null)
            {
                highlight = target.GetComponentInParent<InteractableHighlight>();
                if (highlight == null) highlight = target.GetComponentInChildren<InteractableHighlight>();
            }

            if (m_TargetHighlight != highlight && m_TargetHighlight != null) m_TargetHighlight.hint = 0f;
            m_TargetHighlight = highlight;
            if (highlight != null) highlight.hint = 0.45f + 0.25f * Mathf.Sin(Time.time * 3f);

            m_Marker.gameObject.SetActive(target != null);
            if (target == null) return;
            var bounds = Bounds(target);
            // Flèche en hauteur (2,35 m) au-dessus de la cible, reliée à elle par un fil ;
            // sous l'objet s'il est déjà en hauteur (télés), pointée vers le haut.
            bool below = bounds.max.y > 2.5f;
            float bob = Mathf.Sin(Time.time * 2.6f) * 0.04f;
            float top = bounds.max.y + 0.04f;
            var tip = below ? new Vector3(bounds.center.x, bounds.min.y - 0.25f + bob, bounds.center.z)
                            : new Vector3(bounds.center.x, Mathf.Max(MarkerHeight, top + 0.3f) + bob, bounds.center.z);
            m_Marker.position = tip;
            float length = tip.y - top;
            bool thread = !below && length > 0.1f;
            if (m_Thread.gameObject.activeSelf != thread) m_Thread.gameObject.SetActive(thread);
            if (thread)
            {
                m_Thread.SetPositionAndRotation(new Vector3(tip.x, top + length / 2f, tip.z), Quaternion.identity);
                m_Thread.localScale = new Vector3(0.008f, length / 2f, 0.008f);
            }
            var toHead = Vector3.ProjectOnPlane(head.position - m_Marker.position, Vector3.up);
            if (toHead.sqrMagnitude > 1e-4f) m_Marker.rotation = Quaternion.LookRotation(-toHead, Vector3.up) * Quaternion.Euler(0f, 0f, below ? 180f : 0f);
        }

        /// <summary>La batte : les armes à feu ont aussi un Breaker (on frappe avec), elles ne comptent pas.</summary>
        static bool IsBat(Breaker b) => b.GetComponentInParent<Firearm>() == null;

        static Transform Nearest<T>(Vector3 from, bool notHeld, System.Func<T, bool> filter) where T : Component
        {
            Transform best = null; float bestD = float.MaxValue;
            foreach (var c in FindObjectsByType<T>(FindObjectsInactive.Exclude))
            {
                if (filter != null && !filter(c)) continue;
                var grab = c.GetComponentInParent<XRGrabInteractable>();
                if (notHeld && grab != null && grab.isSelected) continue;
                var t = grab != null ? grab.transform : c.transform;
                float d = (t.position - from).sqrMagnitude;
                if (d < bestD) { bestD = d; best = t; }
            }
            return best;
        }

        static Transform TopRecord()
        {
            var stack = GameObject.Find("Disques");
            if (stack == null) return null;
            Transform top = null; float y = float.MinValue;
            foreach (Transform c in stack.transform)
                if (c.gameObject.activeSelf && c.GetComponent<VinylRecord>() != null && c.position.y > y) { y = c.position.y; top = c; }
            return top;
        }

        static Bounds Bounds(Transform t)
        {
            var renderers = t.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(t.position, Vector3.one * 0.1f);
            var b = renderers[0].bounds;
            foreach (var r in renderers) if (r.enabled && !(r is ParticleSystemRenderer)) b.Encapsulate(r.bounds);
            return b;
        }

        // ------------------------------------------------------------------ scintillement des objets jamais touchés

        void UpdateShine(Transform head)
        {
            const float period = 8f, duration = 1.4f, radius = 2.5f, strength = 0.35f;
            if (Time.time >= m_NextShine)
            {
                m_NextShine = Time.time + period;
                m_ShineStart = Time.time;
                StopShine();
                var candidates = new List<(float d, InteractableHighlight h)>();
                foreach (var h in InteractableHighlight.all)
                {
                    if (h == null || h.used || h == m_TargetHighlight || h.interactable == null || !h.interactable.enabled) continue;
                    var to = h.transform.position - head.position;
                    float d = to.magnitude;
                    if (d > radius || d < 0.05f || Vector3.Dot(to / d, head.forward) < 0.35f) continue;
                    candidates.Add((d, h));
                }
                candidates.Sort((a, b) => a.d.CompareTo(b.d));
                for (int i = 0; i < candidates.Count && i < 15; i++) m_Shining.Add(candidates[i].h);
            }
            float t = (Time.time - m_ShineStart) / duration;
            float level = t >= 0f && t <= 1f ? Mathf.Sin(t * Mathf.PI) * strength : 0f;
            foreach (var h in m_Shining) if (h != null && !h.used) h.hint = level;
            if (t > 1f) StopShine();
        }

        void StopShine()
        {
            foreach (var h in m_Shining) if (h != null && h != m_TargetHighlight) h.hint = 0f;
            m_Shining.Clear();
        }

        // ------------------------------------------------------------------ panneau

        void Follow(Transform head)
        {
            var target = head.TransformPoint(HeadOffset);
            var rot = Quaternion.LookRotation(target - head.position, head.up);
            var t = m_Canvas.transform;
            if (m_Shown < 0.05f) { t.SetPositionAndRotation(target, rot); return; }   // apparition : directement en place
            float k = 1f - Mathf.Exp(-9f * Time.unscaledDeltaTime);
            t.SetPositionAndRotation(Vector3.Lerp(t.position, target, k), Quaternion.Slerp(t.rotation, rot, k));
        }

        void SetVisible(bool on, bool instant = false)
        {
            float target = on ? 1f : 0f;
            m_Shown = instant ? target : Mathf.MoveTowards(m_Shown, target, Time.unscaledDeltaTime / 0.35f);
            m_Group.alpha = m_Shown;
            bool active = m_Shown > 0.001f;
            if (m_Canvas.gameObject.activeSelf != active) m_Canvas.gameObject.SetActive(active);
        }

        void BuildPanel()
        {
            var bold = Resources.Load<TMP_FontAsset>("Poppins-Bold SDF");
            var go = new GameObject("[Fragile] Panneau des missions", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            go.layer = 5;
            DontDestroyOnLoad(go);   // détruit avec les missions (OnDestroy)
            m_Canvas = go.GetComponent<Canvas>();
            m_Canvas.renderMode = RenderMode.WorldSpace;
            m_Canvas.sortingOrder = 50;
            m_Group = go.GetComponent<CanvasGroup>();
            m_Group.interactable = false; m_Group.blocksRaycasts = false;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(420f, 120f);
            rt.localScale = Vector3.one * Scale;

            var panel = Box(rt, "Fond", new Vector2(0f, -12f), new Vector2(420f, 96f), Resources.Load<Sprite>("Sprites/Bouton"), Pale);
            m_Tag = Box(rt, "Étiquette", new Vector2(-92f, 36f), new Vector2(200f, 36f), Resources.Load<Sprite>("Sprites/Etiquette"), Dark);
            m_TagText = Label((RectTransform)m_Tag.transform, bold, 21f, Pale);
            m_Text = Label((RectTransform)panel.transform, bold, 27f, Grey);
            m_Text.rectTransform.offsetMin = new Vector2(22f, 0f);
            m_Text.rectTransform.offsetMax = new Vector2(-22f, -6f);
            m_Text.alignment = TextAlignmentOptions.MidlineLeft;
            m_Text.textWrappingMode = TextWrappingModes.Normal;
            m_Text.enableAutoSizing = true; m_Text.fontSizeMin = 18f; m_Text.fontSizeMax = 27f;
            ShowStep("MISSION 1/" + Texts.Length, Texts[0], Dark);
        }

        static Image Box(RectTransform parent, string name, Vector2 pos, Vector2 size, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image)) { layer = 5 };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = sprite; img.color = color; img.raycastTarget = false;
            if (sprite != null) { img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 4f; }
            return img;
        }

        static TextMeshProUGUI Label(RectTransform parent, TMP_FontAsset font, float size, Color color)
        {
            var go = new GameObject("Texte", typeof(RectTransform)) { layer = 5 };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var t = go.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.fontSize = size; t.color = color; t.characterSpacing = -3f;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            return t;
        }

        // ------------------------------------------------------------------ flèche et son

        /// <summary>
        /// Flèche rouge pointée vers le bas (deux branches d'un chevron, ~20 cm), non éclairée, et fil fin qui descend
        /// jusqu'à la cible. Pointe de la flèche = origine.
        /// </summary>
        void BuildMarker()
        {
            var root = new GameObject("[Fragile] Flèche de mission").transform;
            DontDestroyOnLoad(root.gameObject);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader) { name = "Flèche de mission" };
            mat.SetColor("_BaseColor", Red);
            var head = new GameObject("Pointe").transform;
            head.SetParent(root, false);
            head.localScale = Vector3.one * 2.2f;
            foreach (float side in new[] { -1f, 1f })
            {
                var bar = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                Destroy(bar.GetComponent<Collider>());
                bar.SetParent(head, false);
                bar.localScale = new Vector3(0.022f, 0.075f, 0.012f);
                bar.localPosition = new Vector3(side * 0.022f, 0.025f, 0f);
                bar.localRotation = Quaternion.Euler(0f, 0f, -side * 40f);   // « V » : les deux branches se rejoignent en bas
                var r = bar.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var thread = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
            thread.name = "Fil";
            Destroy(thread.GetComponent<Collider>());
            thread.SetParent(root, false);
            var tr = thread.GetComponent<MeshRenderer>();
            tr.sharedMaterial = mat;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Thread = thread;
            m_Marker = root;
            root.gameObject.SetActive(false);
        }

        /// <summary>Petit carillon de réussite (deux notes), généré par le code.</summary>
        static AudioClip Chime()
        {
            int rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            int len = (int)(rate * 0.7f);
            var d = new float[len];
            foreach (var (f, start) in new[] { (880f, 0f), (1318.5f, 0.11f) })
            {
                int s0 = (int)(start * rate);
                for (int i = s0; i < len; i++)
                {
                    float t = (i - s0) / (float)rate;
                    float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-t * 6f);
                    d[i] += (Mathf.Sin(2f * Mathf.PI * f * t) + 0.25f * Mathf.Sin(4f * Mathf.PI * f * t)) * env * 0.35f;
                }
            }
            var clip = AudioClip.Create("Mission réussie", len, 1, rate, false);
            clip.SetData(d, 0);
            return clip;
        }
    }
}

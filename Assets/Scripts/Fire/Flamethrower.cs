using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Fragile.Fire
{
    /// <summary>
    /// Lance-flammes. Tenu en main, sa veilleuse brûle au bout de la lance ; gâchette serrée, le jet part :
    /// - flammes qui jaillissent, ralentissent et s'enroulent en boule au bout de leur course, ondulent, rebondissent et
    ///   s'étalent sur ce qu'elles touchent ; elles suivent le monde (balayer laisse une traînée) ;
    /// - fumée noire en fin de jet, lumière orangée qui vacille, rugissement, vibrations ;
    /// - le bois touché chauffe puis s'enflamme (<see cref="Flammable"/>) ; il faut ~1 s à bout portant, plus de loin ;
    /// - les autres surfaces (murs, sol, comptoir) gardent des traces de suie.
    /// Le jet part selon l'axe Z de <see cref="m_Nozzle"/>.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class Flamethrower : MonoBehaviour
    {
        [Tooltip("Bout de la lance : le jet part selon son axe Z.")]
        [SerializeField] Transform m_Nozzle;
        [Tooltip("Portée du jet (m).")]
        [SerializeField] float m_Range = 4f;
        [Tooltip("Chaleur apportée par seconde à bout portant (1 = de quoi enflammer du bois).")]
        [SerializeField] float m_HeatPerSecond = 1.4f;

        XRGrabInteractable m_Grab;
        ParticleSystem m_Jet, m_JetSmoke, m_Pilot;
        Light m_Light;
        AudioSource m_Roar, m_PilotHiss;
        bool m_Trigger;
        float m_Fire, m_NextTick, m_NextHaptic, m_NextScorch, m_Seed;

        static readonly Queue<GameObject> s_Scorches = new Queue<GameObject>();
        static Mesh s_Quad;
        const int MaxScorches = 50;

        public bool firing => m_Fire > 0.3f;

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            if (m_Nozzle == null) m_Nozzle = transform;
            m_Seed = Random.value * 50f;
            Build();
        }

        void OnEnable()
        {
            m_Grab.activated.AddListener(OnActivated);
            m_Grab.deactivated.AddListener(OnDeactivated);
            m_Grab.selectExited.AddListener(OnReleased);
        }

        void OnDisable()
        {
            m_Grab.activated.RemoveListener(OnActivated);
            m_Grab.deactivated.RemoveListener(OnDeactivated);
            m_Grab.selectExited.RemoveListener(OnReleased);
            m_Trigger = false;
        }

        void OnActivated(ActivateEventArgs a)
        {
            if (!m_Trigger && m_Fire < 0.2f) Fragile.Audio.Sfx.PlayAt(FireSounds.Whoosh, m_Nozzle.position, 0.9f, Random.Range(0.9f, 1.05f));
            m_Trigger = true;
        }
        void OnDeactivated(DeactivateEventArgs a) => m_Trigger = false;
        void OnReleased(SelectExitEventArgs a) { if (!m_Grab.isSelected) m_Trigger = false; }

        // ------------------------------------------------------------------ effets

        void Build()
        {
            var assets = FireAssets.Get();
            Material flame = assets != null ? assets.flame : null, smoke = assets != null ? assets.smoke : null;

            // Jet : rapide au départ, il perd sa vitesse et grossit en boule de feu au bout de la course.
            m_Jet = FireSpray.NewSystem(m_Nozzle, "Jet de flammes", flame, 1200);
            var main = m_Jet.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.48f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(11f, 14f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.5f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.15f;
            var shape = m_Jet.shape;
            shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 3f; shape.radius = 0.012f;
            var limit = m_Jet.limitVelocityOverLifetime;
            limit.enabled = true; limit.limit = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 14f), new Keyframe(0.45f, 7f), new Keyframe(1f, 1.2f)));
            limit.dampen = 0.12f;
            var noise = m_Jet.noise;
            noise.enabled = true; noise.frequency = 1.4f; noise.scrollSpeed = 2f; noise.quality = ParticleSystemNoiseQuality.Medium;
            noise.strength = new ParticleSystem.MinMaxCurve(1.6f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.35f, 0.25f), new Keyframe(1f, 1f)));
            var col = m_Jet.colorOverLifetime; col.enabled = true;
            col.color = FireFx.Gradient(
                new[] { (new Color(0.55f, 0.65f, 1f), 0f), (new Color(1f, 0.95f, 0.72f), 0.08f), (new Color(1f, 0.66f, 0.2f), 0.35f), (new Color(0.95f, 0.3f, 0.06f), 0.7f), (new Color(0.25f, 0.08f, 0.04f), 1f) },
                new[] { (0.5f, 0f), (1f, 0.08f), (0.9f, 0.5f), (0.55f, 0.8f), (0f, 1f) });
            var size = m_Jet.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.22f), new Keyframe(0.2f, 0.55f), new Keyframe(0.6f, 1.1f), new Keyframe(1f, 1.5f)));
            // Traînées étirées dans le sens de la vitesse : jet continu à la sortie, boules de feu quand il ralentit.
            var jr = m_Jet.GetComponent<ParticleSystemRenderer>();
            jr.renderMode = ParticleSystemRenderMode.Stretch;
            jr.velocityScale = 0.03f; jr.lengthScale = 1.3f;
            FireSpray.Collide(m_Jet, 0.75f, 0.25f);

            // Fumée noire qui s'échappe du bout du jet.
            m_JetSmoke = FireSpray.NewSystem(m_Nozzle, "Fumée du jet", smoke, 200, 2f);
            main = m_JetSmoke.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 7.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.12f, 0.1f, 0.09f, 1f);
            main.gravityModifier = -0.08f;
            shape = m_JetSmoke.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 6f; shape.radius = 0.02f;
            limit = m_JetSmoke.limitVelocityOverLifetime;
            limit.enabled = true; limit.limit = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 7f), new Keyframe(0.3f, 1.5f), new Keyframe(1f, 0.4f)));
            limit.dampen = 0.2f;
            noise = m_JetSmoke.noise; noise.enabled = true; noise.strength = 0.5f; noise.frequency = 0.6f; noise.scrollSpeed = 0.6f;
            col = m_JetSmoke.colorOverLifetime; col.enabled = true;
            col.color = FireFx.Gradient(new[] { (Color.white, 0f), (Color.white, 1f) }, new[] { (0f, 0f), (0f, 0.18f), (0.45f, 0.35f), (0f, 1f) });
            size = m_JetSmoke.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 4f)));
            FireSpray.Collide(m_JetSmoke, 0.5f, 0.3f);

            // Veilleuse : petite flamme bleue et jaune au bout de la lance, tant qu'on tient l'arme.
            m_Pilot = FireSpray.NewSystem(m_Nozzle, "Veilleuse", flame, 40);
            main = m_Pilot.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.22f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.032f);
            shape = m_Pilot.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 12f; shape.radius = 0.004f;
            col = m_Pilot.colorOverLifetime; col.enabled = true;
            col.color = FireFx.Gradient(new[] { (new Color(0.35f, 0.5f, 1f), 0f), (new Color(1f, 0.8f, 0.35f), 0.45f), (new Color(1f, 0.45f, 0.1f), 1f) }, new[] { (0.8f, 0f), (1f, 0.4f), (0f, 1f) });

            var lgo = new GameObject("Lueur du jet");
            lgo.transform.SetParent(m_Nozzle, false);
            lgo.transform.localPosition = new Vector3(0f, 0f, 1.2f);
            m_Light = lgo.AddComponent<Light>();
            m_Light.type = LightType.Point; m_Light.color = new Color(1f, 0.58f, 0.24f); m_Light.range = 5f; m_Light.intensity = 0f;
            m_Light.shadows = LightShadows.None;

            m_Roar = FireSounds.LoopSource(m_Nozzle, FireSounds.Roar, 1f, 25f);
            m_PilotHiss = FireSounds.LoopSource(m_Nozzle, FireSounds.Hiss, 0.3f, 4f);
            m_PilotHiss.pitch = 0.6f;
        }

        void Update()
        {
            bool held = m_Grab.isSelected;
            if (!held) m_Trigger = false;
            // Attaque franche, extinction un peu plus lente (le combustible finit de brûler).
            m_Fire = Mathf.MoveTowards(m_Fire, m_Trigger ? 1f : 0f, Time.deltaTime * (m_Trigger ? 10f : 4f));

            FireSpray.Rate(m_Jet, 480f * m_Fire);
            FireSpray.Rate(m_JetSmoke, 45f * m_Fire);
            FireSpray.Rate(m_Pilot, held ? 60f : 0f);
            m_Roar.volume = Mathf.Lerp(m_Roar.volume, m_Fire * 0.95f, 1f - Mathf.Exp(-Time.deltaTime * 15f));
            m_Roar.pitch = 0.9f + 0.12f * m_Fire;
            m_PilotHiss.volume = held ? 0.06f : 0f;

            float t = Time.time * 9f + m_Seed;
            float flicker = 0.7f + 0.3f * Mathf.PerlinNoise(t, m_Seed);
            m_Light.intensity = m_Fire * 5.5f * flicker + (held ? 0.15f : 0f);
            m_Light.transform.localPosition = new Vector3(0f, 0.1f * m_Fire, Mathf.Lerp(0.05f, 1.4f, m_Fire));

            if (m_Fire > 0.05f && Time.time >= m_NextHaptic)
            {
                m_NextHaptic = Time.time + 0.08f;
                FireSpray.Haptics(m_Grab, 0.18f + 0.22f * m_Fire * flicker, 0.1f);
            }
            if (m_Fire > 0.3f && Time.time >= m_NextTick)
            {
                float dt = 0.1f;
                m_NextTick = Time.time + dt;
                Burn(dt);
            }
        }

        void Burn(float dt)
        {
            var origin = m_Nozzle.position;
            var dir = m_Nozzle.forward;
            float heat = m_HeatPerSecond * dt * m_Fire;
            bool hit = FireSpray.Sweep(origin, dir, m_Range, 0.08f, 0.55f, transform,
                (f, k) => f.AddHeat(heat * Mathf.Lerp(1f, 0.35f, k)), out var obstacle);
            if (hit && Time.time >= m_NextScorch && obstacle.collider.GetComponentInParent<Flammable>() == null &&
                obstacle.collider.attachedRigidbody == null)
            {
                m_NextScorch = Time.time + 0.35f;
                Scorch(obstacle.point, obstacle.normal, Mathf.Lerp(0.35f, 0.7f, obstacle.distance / m_Range));
            }
        }

        /// <summary>Trace de suie sur une surface qui ne brûle pas (mur, sol, comptoir).</summary>
        static void Scorch(Vector3 point, Vector3 normal, float size)
        {
            var assets = FireAssets.Get();
            if (assets == null || assets.scorch == null) return;
            if (s_Quad == null)
            {
                s_Quad = new Mesh { name = "Suie" };
                s_Quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
                s_Quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
                s_Quad.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
                s_Quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                s_Quad.RecalculateBounds();
            }
            GameObject go;
            if (s_Scorches.Count >= MaxScorches) { go = s_Scorches.Dequeue(); if (go == null) go = NewScorch(assets); }
            else go = NewScorch(assets);
            go.transform.SetPositionAndRotation(point + normal * (0.003f + Random.value * 0.002f),
                Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            go.transform.localScale = Vector3.one * size * Random.Range(0.8f, 1.2f);
            go.SetActive(true);
            s_Scorches.Enqueue(go);
        }

        static GameObject NewScorch(FireAssets assets)
        {
            var go = new GameObject("Trace de suie");
            go.AddComponent<MeshFilter>().sharedMesh = s_Quad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = assets.scorch;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
    }
}

using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Fragile.Fire
{
    /// <summary>
    /// Extincteur à poudre. Tenu en main, gâchette serrée (le levier) : un jet de poudre blanche sort de la buse, dans la
    /// direction où pointe la main, et laisse un nuage qui retombe lentement.
    /// - Le feu touché baisse puis s'éteint (<see cref="Flammable.Cool"/>) ; un objet aspergé met longtemps à reprendre.
    /// - Comme un vrai : une charge limitée ; sur la fin, la pression baisse (jet plus court et plus faible), puis il crachote.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class FireExtinguisher : MonoBehaviour
    {
        [Tooltip("Sortie de la poudre (tête de l'extincteur) : le jet part juste devant, dans la direction de la main.")]
        [SerializeField] Transform m_Nozzle;
        [Tooltip("Portée du jet à pleine pression (m).")]
        [SerializeField] float m_Range = 4.2f;
        [Tooltip("Refroidissement par seconde à bout portant (1 ≈ éteint un feu embrasé en une seconde).")]
        [SerializeField] float m_CoolPerSecond = 1.1f;
        [Tooltip("Durée totale de jet (s) avant d'être vide.")]
        [SerializeField] float m_Charge = 45f;

        XRGrabInteractable m_Grab;
        ParticleSystem m_Spray, m_Cloud;
        AudioSource m_Hiss;
        bool m_Trigger;
        float m_Flow, m_Used, m_NextTick, m_NextHaptic, m_NextSputter;
        Transform m_Aim;

        /// <summary>Charge restante, 0..1.</summary>
        public float remaining => 1f - Mathf.Clamp01(m_Used / m_Charge);
        /// <summary>Pression : pleine jusqu'aux 20 derniers pourcents de la charge.</summary>
        float Pressure => Mathf.Clamp01(remaining / 0.2f);

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            if (m_Nozzle == null) m_Nozzle = transform;
            // Repère de visée à la buse : il prend la direction de la main à chaque image.
            m_Aim = new GameObject("Visée").transform;
            m_Aim.SetParent(m_Nozzle, false);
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
            m_Trigger = true;
            if (remaining <= 0f) Fragile.Audio.Sfx.PlayAt(Fragile.Audio.Sfx.DryFire, m_Nozzle.position, 0.5f, 0.7f);
        }
        void OnDeactivated(DeactivateEventArgs a) => m_Trigger = false;
        void OnReleased(SelectExitEventArgs a) { if (!m_Grab.isSelected) m_Trigger = false; }

        void Build()
        {
            var assets = FireAssets.Get();
            var powder = assets != null ? assets.powder : null;

            // Jet : poudre dense et rapide, qui s'évase et ralentit.
            m_Spray = FireSpray.NewSystem(m_Aim, "Jet de poudre", powder, 1000);
            var main = m_Spray.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 10f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.11f, 0.19f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.97f, 0.97f, 0.95f, 1f);
            main.gravityModifier = 0.1f;
            var shape = m_Spray.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 7f; shape.radius = 0.015f;
            var limit = m_Spray.limitVelocityOverLifetime;
            limit.enabled = true; limit.limit = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 10f), new Keyframe(0.5f, 4f), new Keyframe(1f, 0.8f)));
            limit.dampen = 0.15f;
            var noise = m_Spray.noise; noise.enabled = true; noise.frequency = 1.2f; noise.scrollSpeed = 1.5f;
            noise.strength = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(1f, 0.8f)));
            var col = m_Spray.colorOverLifetime; col.enabled = true;
            col.color = FireFx.Gradient(new[] { (Color.white, 0f), (new Color(0.9f, 0.9f, 0.88f), 1f) }, new[] { (0.55f, 0f), (0.5f, 0.35f), (0f, 1f) });
            var size = m_Spray.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.35f, 1.8f), new Keyframe(1f, 4f)));
            FireSpray.Collide(m_Spray, 0.7f, 0.3f);

            // Nuage : la poudre qui reste en suspension et retombe lentement.
            m_Cloud = FireSpray.NewSystem(m_Aim, "Nuage de poudre", powder, 160, 1f);
            main = m_Cloud.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.55f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.95f, 0.95f, 0.93f, 1f);
            main.gravityModifier = 0.02f;
            shape = m_Cloud.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 12f; shape.radius = 0.03f;
            limit = m_Cloud.limitVelocityOverLifetime;
            limit.enabled = true; limit.limit = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 5f), new Keyframe(0.2f, 0.6f), new Keyframe(1f, 0.15f)));
            limit.dampen = 0.3f;
            noise = m_Cloud.noise; noise.enabled = true; noise.strength = 0.3f; noise.frequency = 0.4f; noise.scrollSpeed = 0.3f;
            col = m_Cloud.colorOverLifetime; col.enabled = true;
            col.color = FireFx.Gradient(new[] { (Color.white, 0f), (Color.white, 1f) }, new[] { (0f, 0f), (0.32f, 0.15f), (0.18f, 0.6f), (0f, 1f) });
            size = m_Cloud.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 3.5f)));
            FireSpray.Collide(m_Cloud, 0.6f, 0.4f);

            m_Hiss = FireSounds.LoopSource(m_Nozzle, FireSounds.Hiss, 0.8f, 18f);
        }

        void Update()
        {
            bool held = m_Grab.isSelected;
            if (!held) m_Trigger = false;
            // La poudre sort dans la direction où pointe la main (on dirige le tuyau avec elle).
            if (held && m_Grab.interactorsSelecting.Count > 0)
            {
                var aim = m_Grab.interactorsSelecting[0].transform.forward;
                m_Aim.SetPositionAndRotation(m_Nozzle.position + aim * 0.12f, Quaternion.LookRotation(aim, Vector3.up));
            }

            float pressure = Pressure;
            bool spraying = m_Trigger && pressure > 0f;
            // Vide : il crachote par à-coups au lieu de s'arrêter net.
            if (m_Trigger && remaining < 0.06f && Time.time >= m_NextSputter)
            {
                m_NextSputter = Time.time + Random.Range(0.08f, 0.3f);
                spraying = Random.value < remaining / 0.06f;
            }
            m_Flow = Mathf.MoveTowards(m_Flow, spraying ? pressure : 0f, Time.deltaTime * (spraying ? 12f : 6f));
            if (m_Flow > 0f) m_Used += Time.deltaTime * m_Flow;

            FireSpray.Rate(m_Spray, 420f * m_Flow);
            FireSpray.Rate(m_Cloud, 30f * m_Flow);
            var main = m_Spray.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f * Mathf.Lerp(0.45f, 1f, m_Flow), 10f * Mathf.Lerp(0.45f, 1f, m_Flow));
            m_Hiss.volume = Mathf.Lerp(m_Hiss.volume, m_Flow * 0.7f, 1f - Mathf.Exp(-Time.deltaTime * 20f));
            m_Hiss.pitch = Mathf.Lerp(0.75f, 1.05f, m_Flow);

            if (m_Flow > 0.05f && Time.time >= m_NextHaptic)
            {
                m_NextHaptic = Time.time + 0.08f;
                FireSpray.Haptics(m_Grab, 0.12f + 0.15f * m_Flow, 0.1f);
            }
            if (m_Flow > 0.1f && Time.time >= m_NextTick)
            {
                float dt = 0.1f;
                m_NextTick = Time.time + dt;
                float cool = m_CoolPerSecond * dt * m_Flow;
                float range = m_Range * Mathf.Lerp(0.5f, 1f, m_Flow);
                // Le nuage de poudre est large : il couvre tout un objet à 2-3 m.
                FireSpray.Sweep(m_Aim.position, m_Aim.forward, range, 0.15f, 0.75f, transform,
                    (f, k) => f.Cool(cool * Mathf.Lerp(1f, 0.5f, k)), out _);
            }
        }
    }
}

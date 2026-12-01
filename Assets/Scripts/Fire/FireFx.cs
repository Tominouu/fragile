using UnityEngine;

namespace Fragile.Fire
{
    /// <summary>
    /// Ce qu'on voit et entend d'un objet en feu, réglé par son intensité (0..1) :
    /// flammes turbulentes qui montent (elles suivent le monde, pas l'objet), fumée sombre au-dessus, braises qui
    /// s'envolent, lumière orangée qui vacille, crépitement. À l'extinction : bouffée de vapeur blanche, la fumée
    /// s'arrête doucement, puis tout disparaît. Créé par <see cref="Flammable"/>.
    /// </summary>
    public class FireFx : MonoBehaviour
    {
        ParticleSystem m_Flames, m_Smoke, m_Embers, m_Steam;
        Light m_Light;
        AudioSource m_Audio;
        float m_Intensity, m_Size, m_Seed;
        bool m_Out;
        static int s_Lights;
        bool m_HasLight;
        const int MaxLights = 6;   // au-delà, les feux n'éclairent plus (coût sur Quest)

        /// <param name="host">Objet qui brûle (les effets le suivent).</param>
        /// <param name="localCenter">Centre de la zone qui brûle, repère de l'objet.</param>
        /// <param name="localSize">Taille de cette zone, repère de l'objet.</param>
        public static FireFx Create(Transform host, Vector3 localCenter, Vector3 localSize)
        {
            var assets = FireAssets.Get();
            var go = new GameObject("Feu");
            go.transform.SetParent(host, false);
            go.transform.localPosition = localCenter;
            var fx = go.AddComponent<FireFx>();
            var world = Vector3.Scale(localSize, host.lossyScale);
            fx.m_Size = Mathf.Clamp(Mathf.Max(world.x, Mathf.Max(world.y, world.z)), 0.15f, 2f);
            fx.m_Seed = Random.value * 100f;
            fx.Build(assets, localSize);
            return fx;
        }

        void Build(FireAssets assets, Vector3 localSize)
        {
            float s = m_Size;
            // --- Flammes : partout dans le volume de l'objet, plus denses en bas ; elles montent et ondulent.
            m_Flames = NewSystem("Flammes", assets != null ? assets.flame : null, 600);
            var main = m_Flames.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.2f * Mathf.Sqrt(s) + 0.1f, 0.42f * Mathf.Sqrt(s) + 0.14f);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);   // langues de flamme verticales
            main.gravityModifier = -0.25f;   // l'air chaud monte
            var shape = m_Flames.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = Vector3.Max(localSize * 0.85f, Vector3.one * 0.05f);
            var vel = m_Flames.velocityOverLifetime;
            vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
            vel.y = new ParticleSystem.MinMaxCurve(0.5f, 1.2f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
            Turbulence(m_Flames, 0.45f, 1.6f);
            var col = m_Flames.colorOverLifetime; col.enabled = true;
            col.color = Gradient(
                new[] { (new Color(1f, 0.95f, 0.75f), 0f), (new Color(1f, 0.72f, 0.25f), 0.2f), (new Color(1f, 0.38f, 0.07f), 0.55f), (new Color(0.55f, 0.1f, 0.03f), 1f) },
                new[] { (0f, 0f), (0.95f, 0.12f), (0.7f, 0.5f), (0f, 1f) });
            var size = m_Flames.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.25f)));
            var rot = m_Flames.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);

            // --- Fumée : naît au sommet des flammes, monte lentement en grossissant.
            m_Smoke = NewSystem("Fumée", assets != null ? assets.smoke : null, 160);
            main = m_Smoke.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.3f * Mathf.Sqrt(s) + 0.1f, 0.6f * Mathf.Sqrt(s) + 0.15f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.16f, 0.14f, 0.13f, 1f);
            shape = m_Smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.position = new Vector3(0f, localSize.y * 0.45f, 0f);
            shape.scale = new Vector3(localSize.x * 0.6f, 0.05f, localSize.z * 0.6f);
            vel = m_Smoke.velocityOverLifetime;
            vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);
            vel.y = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);
            Turbulence(m_Smoke, 0.25f, 0.5f);
            col = m_Smoke.colorOverLifetime; col.enabled = true;
            col.color = Gradient(new[] { (Color.white, 0f), (new Color(0.8f, 0.8f, 0.8f), 1f) }, new[] { (0f, 0f), (0.55f, 0.15f), (0.35f, 0.6f), (0f, 1f) });
            size = m_Smoke.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 3.2f)));
            rot = m_Smoke.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);

            // --- Braises : petites étincelles vives, emportées par l'air chaud, en zigzag.
            m_Embers = NewSystem("Braises", assets != null ? assets.ember : null, 80);
            main = m_Embers.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.022f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.3f), new Color(1f, 0.45f, 0.1f));
            main.gravityModifier = -0.12f;
            shape = m_Embers.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = Vector3.Max(localSize * 0.8f, Vector3.one * 0.05f);
            Turbulence(m_Embers, 1.2f, 2.5f);
            col = m_Embers.colorOverLifetime; col.enabled = true;
            col.color = Gradient(new[] { (Color.white, 0f), (new Color(1f, 0.3f, 0.05f), 1f) }, new[] { (1f, 0f), (1f, 0.7f), (0f, 1f) });

            // --- Vapeur de l'extinction (jouée une fois).
            m_Steam = NewSystem("Vapeur", assets != null ? assets.smoke : null, 60);
            main = m_Steam.main;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.3f * Mathf.Sqrt(s) + 0.15f, 0.7f * Mathf.Sqrt(s) + 0.2f);
            main.startColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            shape = m_Steam.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = Vector3.Max(localSize * 0.7f, Vector3.one * 0.05f);
            vel = m_Steam.velocityOverLifetime;
            vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World; vel.y = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f); vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            col = m_Steam.colorOverLifetime; col.enabled = true;
            col.color = Gradient(new[] { (Color.white, 0f), (Color.white, 1f) }, new[] { (0.5f, 0f), (0.25f, 0.4f), (0f, 1f) });
            size = m_Steam.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 2.5f)));

            // --- Lumière du foyer (nombre limité) et crépitement.
            if (s_Lights < MaxLights)
            {
                s_Lights++; m_HasLight = true;
                var lgo = new GameObject("Lueur");
                lgo.transform.SetParent(transform, false);
                lgo.transform.localPosition = new Vector3(0f, localSize.y * 0.3f, 0f);
                m_Light = lgo.AddComponent<Light>();
                m_Light.type = LightType.Point;
                m_Light.color = new Color(1f, 0.55f, 0.22f);
                m_Light.range = 2.2f + s * 2f;
                m_Light.intensity = 0f;
                m_Light.shadows = LightShadows.None;
            }
            m_Audio = FireSounds.LoopSource(transform, FireSounds.Crackle, 0.7f, 16f);
            Set(0f);
        }

        /// <summary>Force du feu : 0 = braises mourantes, 1 = embrasé.</summary>
        public void Set(float intensity)
        {
            m_Intensity = Mathf.Clamp01(intensity);
            float k = m_Out ? 0f : m_Intensity;
            float area = Mathf.Clamp(m_Size, 0.2f, 2f);
            Rate(m_Flames, Mathf.Lerp(8f, 140f, k) * area * (k > 0.01f ? 1f : 0f));
            Rate(m_Smoke, Mathf.Lerp(1.5f, 14f, k) * area * (k > 0.01f ? 1f : 0f));
            Rate(m_Embers, Mathf.Lerp(0f, 14f, k * k) * area);
            if (m_Audio != null) m_Audio.volume = Mathf.Lerp(0.15f, 0.85f, k) * (k > 0.01f ? 1f : 0f);
        }

        void Update()
        {
            if (m_Light != null)
            {
                // Vacillement : bruit de Perlin à deux vitesses.
                float t = Time.time * 7f + m_Seed;
                float flicker = 0.75f + 0.25f * Mathf.PerlinNoise(t, m_Seed) + 0.1f * Mathf.PerlinNoise(t * 3.1f, 1f);
                float k = m_Out ? 0f : m_Intensity;
                m_Light.intensity = Mathf.Lerp(m_Light.intensity, k * (1.2f + m_Size) * 2.2f * flicker, 1f - Mathf.Exp(-Time.deltaTime * 20f));
                m_Light.transform.localPosition = new Vector3(Mathf.PerlinNoise(t * 0.5f, 3f) - 0.5f, 0.3f + Mathf.PerlinNoise(t * 0.5f, 5f) * 0.2f, Mathf.PerlinNoise(t * 0.5f, 7f) - 0.5f) * 0.15f * m_Size;
            }
        }

        /// <summary>Le feu est éteint : bouffée de vapeur, plus de flammes, la fumée finit de monter, puis tout disparaît.</summary>
        public void Extinguish()
        {
            if (m_Out) return;
            m_Out = true;
            m_Steam.Emit(Mathf.RoundToInt(18 + 30 * m_Intensity * Mathf.Clamp(m_Size, 0.3f, 1.5f)));
            Fragile.Audio.Sfx.PlayAt(Fragile.Audio.Sfx.Steam, transform.position, 0.6f, Random.Range(0.85f, 1f));
            Set(0f);
            DetachAndDie(4.5f);
        }

        /// <summary>L'objet s'effondre : les effets lui survivent un instant (dernières flammes, fumée), puis disparaissent.</summary>
        public void Orphan()
        {
            if (m_Out) return;
            m_Out = true;
            Rate(m_Flames, 0f); Rate(m_Embers, 0f);
            m_Embers.Emit(Mathf.RoundToInt(30 * Mathf.Clamp(m_Size, 0.3f, 1.5f)));
            m_Flames.Emit(Mathf.RoundToInt(40 * Mathf.Clamp(m_Size, 0.3f, 1.5f)));
            if (m_Audio != null) m_Audio.volume *= 0.5f;
            DetachAndDie(5f);
        }

        void DetachAndDie(float delay)
        {
            transform.SetParent(null, true);
            foreach (var ps in GetComponentsInChildren<ParticleSystem>()) { var e = ps.emission; if (ps != m_Steam) e.enabled = false; }
            StartCoroutine(FadeOut(delay));
        }

        System.Collections.IEnumerator FadeOut(float delay)
        {
            float v0 = m_Audio != null ? m_Audio.volume : 0f;
            for (float t = 0f; t < delay; t += Time.deltaTime)
            {
                if (m_Audio != null) m_Audio.volume = Mathf.Lerp(v0, 0f, t / Mathf.Min(1.5f, delay));
                yield return null;
            }
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (m_HasLight) { s_Lights--; m_HasLight = false; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Lights = 0;

        // ------------------------------------------------------------------ briques

        ParticleSystem NewSystem(string name, Material mat, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.playOnAwake = false;
            main.loop = true;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var emission = ps.emission; emission.rateOverTime = 0f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingFudge = name == "Fumée" || name == "Vapeur" ? 2f : 0f;   // la fumée derrière les flammes
            ps.Play();
            return ps;
        }

        static void Turbulence(ParticleSystem ps, float strength, float frequency)
        {
            var n = ps.noise;
            n.enabled = true; n.strength = strength; n.frequency = frequency; n.scrollSpeed = 0.8f;
            n.quality = ParticleSystemNoiseQuality.Medium; n.damping = true;
        }

        static void Rate(ParticleSystem ps, float rate)
        {
            if (ps == null) return;
            var e = ps.emission; e.rateOverTime = rate;
        }

        public static UnityEngine.Gradient Gradient((Color c, float t)[] colors, (float a, float t)[] alphas)
        {
            var g = new UnityEngine.Gradient();
            var ck = new GradientColorKey[colors.Length];
            for (int i = 0; i < colors.Length; i++) ck[i] = new GradientColorKey(colors[i].c, colors[i].t);
            var ak = new GradientAlphaKey[alphas.Length];
            for (int i = 0; i < alphas.Length; i++) ak[i] = new GradientAlphaKey(alphas[i].a, alphas[i].t);
            g.SetKeys(ck, ak);
            return g;
        }
    }
}

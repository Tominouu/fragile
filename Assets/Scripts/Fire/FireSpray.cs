using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Fragile.Fire
{
    /// <summary>
    /// Outils communs aux jets (lance-flammes, extincteur) : ce que le jet atteint (il s'arrête au premier obstacle et
    /// s'élargit en avançant), particules du jet, vibrations des manettes.
    /// </summary>
    public static class FireSpray
    {
        static readonly RaycastHit[] s_Hits = new RaycastHit[32];
        static readonly Collider[] s_Overlap = new Collider[64];
        static readonly HashSet<Flammable> s_Seen = new HashSet<Flammable>();

        /// <summary>
        /// Parcourt le jet : s'arrête un peu après le premier obstacle (le feu lèche la surface), et appelle
        /// <paramref name="onFlammable"/> une fois par objet inflammable touché, avec sa distance relative (0 = buse, 1 = portée).
        /// </summary>
        /// <returns>Premier obstacle touché (pour les traces de suie), s'il y en a un.</returns>
        public static bool Sweep(Vector3 origin, Vector3 dir, float range, float r0, float r1, Transform self,
            System.Action<Flammable, float> onFlammable, out RaycastHit obstacle)
        {
            obstacle = default;
            bool blocked = false;
            float end = range;
            int n = Physics.RaycastNonAlloc(origin, dir, s_Hits, range, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = s_Hits[i];
                if (h.distance >= best || Ignored(h.collider, self)) continue;
                best = h.distance; obstacle = h; blocked = true;
            }
            if (blocked) end = Mathf.Min(range, best + 0.25f);

            s_Seen.Clear();
            for (float d = 0.25f; d <= end + 0.01f; d += 0.25f)
            {
                float k = d / range;
                var p = origin + dir * Mathf.Min(d, end);
                int c = Physics.OverlapSphereNonAlloc(p, Mathf.Lerp(r0, r1, k), s_Overlap, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < c; i++)
                {
                    if (Ignored(s_Overlap[i], self)) continue;
                    var f = s_Overlap[i].GetComponentInParent<Flammable>();
                    if (f != null && s_Seen.Add(f)) onFlammable(f, k);
                }
            }
            return blocked;
        }

        static bool Ignored(Collider c, Transform self) =>
            c == null || (self != null && c.transform.IsChildOf(self)) || c.GetComponentInParent<XROrigin>() != null;

        /// <summary>Vibration dans chaque manette qui tient l'objet.</summary>
        public static void Haptics(XRBaseInteractable grab, float amplitude, float duration)
        {
            if (grab == null || !grab.isSelected) return;
            foreach (var i in grab.interactorsSelecting)
            {
                var p = i.transform.GetComponentInParent<HapticImpulsePlayer>();
                if (p != null) p.SendHapticImpulse(amplitude, duration);
            }
        }

        /// <summary>Système de particules vide, en espace monde, prêt à régler.</summary>
        public static ParticleSystem NewSystem(Transform parent, string name, Material mat, int max, float sortingFudge = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max; main.playOnAwake = false; main.loop = true;
            var e = ps.emission; e.rateOverTime = 0f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingFudge = sortingFudge;
            ps.Play();
            return ps;
        }

        /// <summary>Le jet rebondit sur le décor et s'y étale (pas sur le joueur ni ses mains).</summary>
        public static void Collide(ParticleSystem ps, float dampen, float radiusScale)
        {
            var c = ps.collision;
            c.enabled = true; c.type = ParticleSystemCollisionType.World; c.mode = ParticleSystemCollisionMode.Collision3D;
            c.quality = ParticleSystemCollisionQuality.Medium;
            c.collidesWith = ~((1 << 2) | (1 << 5));   // ni « Ignore Raycast » (corps du joueur) ni l'UI
            c.dampen = dampen; c.bounce = 0.05f; c.lifetimeLoss = 0f; c.radiusScale = radiusScale;
            c.enableDynamicColliders = true;
        }

        public static void Rate(ParticleSystem ps, float rate) { if (ps != null) { var e = ps.emission; e.rateOverTime = rate; } }
    }
}

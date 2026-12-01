using System.Collections.Generic;
using Fragile.Breakables;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Fragile.Fire
{
    /// <summary>
    /// Objet en bois qui peut brûler. Ajouté tout seul à chaque objet cassable en bois (<see cref="Breakable"/>, matière
    /// bois) au chargement d'une scène : chaises, tables, tonneaux, étagères, canapé, cadres, caisses…
    ///
    /// Comme le vrai bois :
    /// - il faut le chauffer un moment (lance-flammes, objet voisin en feu) avant qu'il prenne ; sinon il refroidit ;
    /// - une fois pris, le feu grandit tout seul jusqu'à l'embrasement, en quelques secondes ;
    /// - il noircit peu à peu (carbonisation) ; un gros objet brûle plus longtemps qu'un petit ;
    /// - il communique le feu au bois qui le touche, surtout au-dessus (les flammes montent) ;
    /// - entièrement consumé, il s'effondre en morceaux calcinés qui fument encore ;
    /// - l'extincteur (<see cref="Cool"/>) fait baisser le feu jusqu'à l'éteindre ; ce qui a brûlé reste noirci.
    /// </summary>
    [DisallowMultipleComponent]
    public class Flammable : MonoBehaviour
    {
        [Tooltip("Chaleur à accumuler pour que l'objet prenne feu (1 ≈ une seconde de lance-flammes à bout portant).")]
        [SerializeField] float m_IgnitionHeat = 1f;
        [Tooltip("Temps (s) pour passer d'un départ de feu à l'embrasement, sans intervention.")]
        [SerializeField] float m_GrowTime = 7f;
        [Tooltip("Durée (s) d'embrasement complet avant que l'objet soit consumé. 0 = selon sa taille.")]
        [SerializeField] float m_BurnTime;

        public static readonly List<Flammable> burning = new List<Flammable>();
        /// <summary>Un objet vient de prendre feu / d'être éteint / d'être consumé (missions, sons).</summary>
        public static event System.Action<Flammable> Ignited, Extinguished, Consumed;

        const int MaxBurning = 14;              // au-delà, les nouveaux départs de feu attendent (performances)
        static readonly Color Charcoal = new Color(0.05f, 0.045f, 0.04f);
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), ColorId = Shader.PropertyToID("_Color");

        Breakable m_Breakable;
        FireFx m_Fx;
        float m_Heat, m_Intensity, m_Char, m_NextSpread, m_NextRefresh, m_LastHeated = -10f;
        bool m_Burning;
        Bounds m_LocalBounds;
        MaterialPropertyBlock m_Block;
        readonly List<(Renderer r, Color[] baseColors)> m_Renderers = new List<(Renderer, Color[])>();

        public bool isBurning => m_Burning;
        /// <summary>Force du feu, 0..1.</summary>
        public float intensity => m_Burning ? m_Intensity : 0f;
        /// <summary>Carbonisation, 0 = intact, 1 = consumé.</summary>
        public float charred => m_Char;
        public Bounds worldBounds => TransformBounds(m_LocalBounds);

        // ------------------------------------------------------------------ mise en place automatique

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            burning.Clear();
            AddToAll();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene s, LoadSceneMode m) => AddToAll();

        static void AddToAll()
        {
            foreach (var b in FindObjectsByType<Breakable>(FindObjectsInactive.Include))
                if (b.matter == Breakable.Matter.Wood && !b.TryGetComponent<Flammable>(out _))
                    b.gameObject.AddComponent<Flammable>();
        }

        void Awake()
        {
            m_Breakable = GetComponent<Breakable>();
            if (m_Breakable != null) m_Breakable.ShardsSpawned += OnShards;
            m_LocalBounds = LocalBounds();
            if (m_BurnTime <= 0f)
            {
                // Taille réelle : une chaise ≈ 25 s, une table ≈ 40 s, le canapé ≈ 55 s, un petit cadre ≈ 12 s.
                var s = Vector3.Scale(m_LocalBounds.size, transform.lossyScale);
                float volume = Mathf.Abs(s.x * s.y * s.z);
                m_BurnTime = Mathf.Clamp(12f + Mathf.Pow(volume, 0.6f) * 45f, 12f, 60f);
            }
        }

        void OnDestroy()
        {
            burning.Remove(this);
            if (m_Breakable != null) m_Breakable.ShardsSpawned -= OnShards;
        }

        // ------------------------------------------------------------------ chaleur et extinction

        /// <summary>Apporte de la chaleur (lance-flammes, feu voisin). Assez de chaleur : l'objet prend feu ; en feu : il flambe plus fort.</summary>
        public void AddHeat(float amount)
        {
            if (amount <= 0f || !isActiveAndEnabled || (m_Breakable != null && m_Breakable.broken)) return;
            if (m_Burning) { m_Intensity = Mathf.Min(1f, m_Intensity + amount * 0.25f); return; }
            m_Heat += amount;
            m_LastHeated = Time.time;
            if (m_Heat >= m_IgnitionHeat && burning.Count < MaxBurning) Ignite();
        }

        /// <summary>Refroidit (extincteur) : le feu baisse, puis s'éteint ; un objet pas encore en feu ne prendra plus de sitôt.</summary>
        public void Cool(float amount)
        {
            if (amount <= 0f) return;
            m_Heat = Mathf.Max(-1.5f, m_Heat - amount * 2f);   // aspergé : il faudra le réchauffer longtemps
            if (!m_Burning) return;
            m_Intensity -= amount;
            if (m_Intensity <= 0f) Extinguish();
        }

        void Ignite()
        {
            m_Burning = true;
            m_Intensity = 0.18f;
            burning.Add(this);
            if (m_Fx == null) m_Fx = FireFx.Create(transform, m_LocalBounds.center, m_LocalBounds.size);
            CollectRenderers();
            Ignited?.Invoke(this);
        }

        void Extinguish()
        {
            m_Burning = false;
            m_Intensity = 0f;
            m_Heat = Mathf.Min(m_Heat, -1f);
            burning.Remove(this);
            if (m_Fx != null) { m_Fx.Extinguish(); m_Fx = null; }
            Extinguished?.Invoke(this);
        }

        void Update()
        {
            if (!m_Burning)
            {
                // Plus chauffé depuis un moment : il refroidit doucement (ou sèche, après l'extincteur).
                if (m_Heat != 0f && Time.time - m_LastHeated > 1f) m_Heat = Mathf.MoveTowards(m_Heat, 0f, Time.deltaTime * 0.3f);
                return;
            }

            // Le feu grandit tout seul (plus vite quand il est déjà fort) et consume l'objet.
            m_Intensity = Mathf.Min(1f, m_Intensity + Time.deltaTime / m_GrowTime * (0.5f + m_Intensity));
            m_Char = Mathf.Min(1f, m_Char + Time.deltaTime * (0.25f + 0.75f * m_Intensity) / m_BurnTime);
            if (m_Fx != null) m_Fx.Set(m_Intensity * Mathf.Lerp(1f, 0.6f, Mathf.InverseLerp(0.8f, 1f, m_Char)));

            if (Time.time >= m_NextRefresh) { m_NextRefresh = Time.time + 0.5f; CollectRenderers(); }
            Tint();

            if (Time.time >= m_NextSpread) { m_NextSpread = Time.time + 0.5f; Spread(0.5f); }
            if (m_Char >= 1f) Collapse();
        }

        /// <summary>Le bois qui touche l'objet en feu chauffe (bien plus au-dessus : les flammes montent).</summary>
        void Spread(float dt)
        {
            if (m_Intensity < 0.35f) return;
            var b = worldBounds;
            var reach = b; reach.Expand(new Vector3(0.3f, 0.6f, 0.3f));
            reach.center += Vector3.up * 0.15f;
            var seen = new HashSet<Flammable>();
            foreach (var c in Physics.OverlapBox(reach.center, reach.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
            {
                var other = c.GetComponentInParent<Flammable>();
                if (other == null || other == this || other.m_Burning || !seen.Add(other)) continue;
                var ob = other.worldBounds;
                float above = ob.center.y > b.max.y - 0.1f ? 1.8f : 1f;
                float gap = Mathf.Sqrt(b.SqrDistance(ob.ClosestPoint(b.center)));
                float near = Mathf.Clamp01(1f - gap / 0.6f);
                // ≈ 3 s d'un voisin embrasé collé à lui pour qu'il prenne (moins si le feu est en dessous).
                other.AddHeat(dt * 0.32f * m_Intensity * near * above);
            }
        }

        /// <summary>Consumé : l'objet s'effondre en morceaux calcinés (son Breakable casse mollement, vers le bas).</summary>
        void Collapse()
        {
            m_Burning = false;
            burning.Remove(this);
            var fx = m_Fx; m_Fx = null;
            if (fx != null) fx.Orphan();
            Consumed?.Invoke(this);
            var b = worldBounds;
            if (m_Breakable != null && !m_Breakable.broken) m_Breakable.Break(b.center, Vector3.down, 1.5f, 0.15f);
            else gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ carbonisation

        void CollectRenderers()
        {
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r.GetComponentInParent<FireFx>() != null) continue;
                bool known = false;
                foreach (var e in m_Renderers) if (e.r == r) { known = true; break; }
                if (known) continue;
                var mats = r.sharedMaterials;
                var colors = new Color[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                    colors[i] = mats[i] == null ? Color.white : mats[i].HasProperty(BaseColorId) ? mats[i].GetColor(BaseColorId) : mats[i].HasProperty(ColorId) ? mats[i].GetColor(ColorId) : Color.white;
                m_Renderers.Add((r, colors));
            }
        }

        /// <summary>Le bois noircit : couleur de base tirée vers le charbon (une fois brûlé, il le reste).</summary>
        void Tint()
        {
            m_Block ??= new MaterialPropertyBlock();
            float k = Mathf.SmoothStep(0f, 0.92f, m_Char * 1.3f);
            foreach (var (r, colors) in m_Renderers)
            {
                if (r == null) continue;
                for (int i = 0; i < colors.Length; i++)
                {
                    r.GetPropertyBlock(m_Block, i);
                    var c = Color.Lerp(colors[i], Charcoal, k); c.a = colors[i].a;
                    m_Block.SetColor(BaseColorId, c);
                    r.SetPropertyBlock(m_Block, i);
                }
            }
        }

        /// <summary>Morceaux de l'objet (cassé par le feu ou à coups de batte) : aussi noircis que lui ; s'il brûlait, ils fument.</summary>
        void OnShards(Transform root)
        {
            if (m_Char <= 0.02f) return;
            var block = new MaterialPropertyBlock();
            float k = Mathf.Clamp01(Mathf.SmoothStep(0f, 0.92f, m_Char * 1.3f) + 0.15f);
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var baseColor = mats[i] != null && mats[i].HasProperty(BaseColorId) ? mats[i].GetColor(BaseColorId) : Color.white;
                    var c = Color.Lerp(baseColor, Charcoal, k); c.a = baseColor.a;
                    block.SetColor(BaseColorId, c);
                    r.SetPropertyBlock(block, i);
                }
            }
        }

        // ------------------------------------------------------------------ volumes

        Bounds LocalBounds()
        {
            bool first = true;
            var b = new Bounds(Vector3.zero, Vector3.one * 0.2f);
            foreach (var mf in GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                var m = transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = m.MultiplyPoint3x4(corner);
                    if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        Bounds TransformBounds(Bounds local)
        {
            var c = transform.TransformPoint(local.center);
            var e = local.extents;
            var x = transform.TransformVector(e.x, 0f, 0f); var y = transform.TransformVector(0f, e.y, 0f); var z = transform.TransformVector(0f, 0f, e.z);
            var ext = new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
            return new Bounds(c, ext * 2f);
        }
    }
}

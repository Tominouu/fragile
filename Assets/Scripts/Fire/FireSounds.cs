using UnityEngine;

namespace Fragile.Fire
{
    /// <summary>
    /// Sons du feu, générés une fois (aucun fichier) : boucles sans couture (fondu enchaîné aux bouts).
    /// - Crépitement : grondement sourd du foyer + craquements secs du bois aléatoires.
    /// - Rugissement : souffle grave et turbulent du jet du lance-flammes.
    /// - Sifflement : poudre / gaz de l'extincteur sous pression (bruit clair, aigu).
    /// - Allumage : « whoump » court quand le jet s'enflamme.
    /// </summary>
    public static class FireSounds
    {
        const int Rate = 44100;
        static AudioClip s_Crackle, s_Roar, s_Hiss, s_Whoosh;

        public static AudioClip Crackle => s_Crackle != null ? s_Crackle : s_Crackle = Loop("Feu (crépitement)", 4f, CrackleAt);
        public static AudioClip Roar => s_Roar != null ? s_Roar : s_Roar = Loop("Lance-flammes (jet)", 3f, RoarAt);
        public static AudioClip Hiss => s_Hiss != null ? s_Hiss : s_Hiss = Loop("Extincteur (jet)", 3f, HissAt);
        public static AudioClip Whoosh => s_Whoosh != null ? s_Whoosh : s_Whoosh = OneShot("Allumage", 0.7f, WhooshAt);

        delegate float Gen(float t, System.Random r, float[] s);

        static AudioClip Loop(string name, float seconds, Gen gen)
        {
            int n = (int)(Rate * seconds), fade = Rate / 4;
            var d = Render(name, n + fade, gen);
            // Fondu enchaîné : la fin se fond dans le début -> boucle sans clic.
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                d[i] = d[i] * k + d[n + i] * (1f - k);
            }
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            System.Array.Resize(ref d, n);
            clip.SetData(d, 0);
            return clip;
        }

        static AudioClip OneShot(string name, float seconds, Gen gen)
        {
            int n = (int)(Rate * seconds);
            var d = Render(name, n, gen);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(d, 0);
            return clip;
        }

        static float[] Render(string name, int n, Gen gen)
        {
            var d = new float[n];
            var rng = new System.Random(name.GetHashCode());
            var state = new float[8];
            float peak = 1e-4f;
            for (int i = 0; i < n; i++) { d[i] = gen(i / (float)Rate, rng, state); peak = Mathf.Max(peak, Mathf.Abs(d[i])); }
            float g = 0.9f / peak;
            for (int i = 0; i < n; i++) d[i] *= g;
            return d;
        }

        static float Noise(System.Random r) => (float)r.NextDouble() * 2f - 1f;

        // s[0], s[1] : filtres ; s[2] : temps du prochain craquement ; s[3] : amplitude ; s[4] : filtre du craquement.
        static float CrackleAt(float t, System.Random r, float[] s)
        {
            float w = Noise(r);
            s[0] += (w - s[0]) * 0.02f;                               // grondement : bruit très filtré
            s[1] += (w - s[1]) * 0.25f;                               // souffle des flammes
            float rumble = s[0] * 6f * (0.8f + 0.2f * Mathf.Sin(t * 2.1f) * Mathf.Sin(t * 0.7f + 1f));
            float breath = (w - s[1]) * 0.08f;
            if (t >= s[2])
            {
                s[2] = t + (float)(r.NextDouble() * r.NextDouble()) * 0.25f + 0.005f;   // rafales de craquements
                s[3] = 0.3f + (float)r.NextDouble() * 0.9f;
            }
            s[3] *= 0.992f;
            s[4] += (w - s[4]) * 0.6f;
            float crack = (w - s[4]) * s[3] * 1.4f;
            return rumble + breath + crack;
        }

        static float RoarAt(float t, System.Random r, float[] s)
        {
            float w = Noise(r);
            s[0] += (w - s[0]) * 0.035f;
            s[1] += (s[0] - s[1]) * 0.08f;
            s[2] += (w - s[2]) * 0.3f;
            float turbulence = 0.75f + 0.25f * Mathf.Sin(t * 11f + Mathf.Sin(t * 3.1f) * 2f);
            return (s[1] * 9f + (s[2] - s[0]) * 0.35f) * turbulence;
        }

        static float HissAt(float t, System.Random r, float[] s)
        {
            float w = Noise(r);
            s[0] += (w - s[0]) * 0.55f;
            float hp = w - s[0];                                      // bruit clair (passe-haut)
            s[1] += (w - s[1]) * 0.05f;
            return hp * (0.9f + 0.1f * Mathf.Sin(t * 23f)) + s[1] * 1.2f;
        }

        static float WhooshAt(float t, System.Random r, float[] s)
        {
            float w = Noise(r);
            float cut = Mathf.Lerp(0.02f, 0.2f, Mathf.Exp(-t * 6f));
            s[0] += (w - s[0]) * cut;
            float env = Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 5f);
            return s[0] * 6f * env + Mathf.Sin(2f * Mathf.PI * 55f * t) * Mathf.Exp(-t * 9f) * 0.4f;
        }

        /// <summary>Source sonore en boucle attachée à un objet (volume réglé ensuite, 0 au départ).</summary>
        public static AudioSource LoopSource(Transform parent, AudioClip clip, float minDistance = 0.8f, float maxDistance = 20f)
        {
            var src = parent.gameObject.AddComponent<AudioSource>();
            src.clip = clip; src.loop = true; src.playOnAwake = false; src.volume = 0f;
            src.spatialBlend = 1f; src.minDistance = minDistance; src.maxDistance = maxDistance; src.dopplerLevel = 0f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.Play();
            src.time = Random.Range(0f, clip.length * 0.9f);   // deux feux voisins ne crépitent pas en même temps
            return src;
        }
    }
}

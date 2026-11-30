using System.Collections.Generic;
using UnityEngine;

namespace Fragile.Music
{
    /// <summary>
    /// Pile de disques à côté de la platine : un disque par son du dossier Assets/Resources/Musique
    /// (créés au lancement, le premier par ordre alphabétique sur le dessus). Il suffit d'ajouter un son au dossier ;
    /// sa pochette est l'image du même nom dans Assets/Resources/Pochettes.
    /// </summary>
    public class RecordStack : MonoBehaviour
    {
        [Tooltip("Disque modèle (inactif), copié pour chaque morceau.")]
        [SerializeField] VinylRecord m_Template;
        [SerializeField] Turntable m_Table;
        [Tooltip("Dossier sous Resources d'où viennent les morceaux.")]
        [SerializeField] string m_Folder = "Musique";
        [Tooltip("Dossier sous Resources des pochettes (même nom que le son).")]
        [SerializeField] string m_CoverFolder = "Pochettes";
        [Tooltip("Épaisseur d'un disque dans la pile (m).")]
        [SerializeField] float m_Spacing = 0.0032f;

        readonly List<VinylRecord> m_Stored = new List<VinylRecord>();   // du bas vers le haut

        void Start()
        {
            if (m_Template == null) return;
            m_Template.gameObject.SetActive(false);
            var clips = Resources.LoadAll<AudioClip>(m_Folder);
            System.Array.Sort(clips, (a, b) => string.Compare(b.name, a.name, System.StringComparison.OrdinalIgnoreCase)); // dernier en bas
            var rng = new System.Random(7);
            for (int i = 0; i < clips.Length; i++)
            {
                var clip = clips[i];
                var record = Instantiate(m_Template, transform);
                record.name = "Disque - " + clip.name;
                record.gameObject.SetActive(true);
                record.Init(clip, m_Table, LabelColor(clip.name), Resources.Load<Texture2D>(m_CoverFolder + "/" + clip.name));
                // Pile un peu en désordre, comme posée à la main.
                var jitter = new Vector3((float)rng.NextDouble() - 0.5f, 0f, (float)rng.NextDouble() - 0.5f) * 0.012f;
                record.Store(this, new Vector3(0f, (i + 0.5f) * m_Spacing, 0f) + jitter, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
                m_Stored.Add(record);
            }
        }

        /// <summary>Un disque est pris : ceux posés dessus retombent sur la pile.</summary>
        public void Taken(VinylRecord record)
        {
            int i = m_Stored.IndexOf(record);
            if (i < 0) return;
            for (int k = m_Stored.Count - 1; k > i; k--) m_Stored[k].Release();
            m_Stored.RemoveRange(i, m_Stored.Count - i);
        }

        static Color LabelColor(string name)
        {
            uint h = 2166136261;
            foreach (char c in name) h = (h ^ c) * 16777619;
            return Color.HSVToRGB((h % 360) / 360f, 0.55f + (h >> 9) % 30 / 100f, 0.8f);
        }
    }
}

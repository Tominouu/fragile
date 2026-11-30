using UnityEditor;
using UnityEngine;

namespace Fragile.EditorTools
{
    /// <summary>
    /// Tout son glissé dans Assets/Resources/Musique est réglé pour la platine : compressé en Vorbis qualité maximale,
    /// gardé compressé en mémoire (pas de lecture disque qui hache le son), chargé seulement quand son disque est posé.
    /// Les pochettes (Assets/Resources/Pochettes) sont limitées à 1024 px.
    /// </summary>
    public class MusicImport : AssetPostprocessor
    {
        public const string Folder = "Assets/Resources/Musique";
        public const string Covers = "Assets/Resources/Pochettes";

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(Folder + "/")) return;
            var imp = (AudioImporter)assetImporter;
            var s = imp.defaultSampleSettings;
            s.loadType = AudioClipLoadType.CompressedInMemory;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 1f;                 // qualité maximale : son le plus clair possible
            s.preloadAudioData = false;
            imp.defaultSampleSettings = s;
            imp.loadInBackground = true;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Covers + "/")) return;
            var imp = (TextureImporter)assetImporter;
            imp.maxTextureSize = 1024;   // imprimée sur tout le disque : il faut du détail
            imp.mipmapEnabled = true;
            imp.sRGBTexture = true;
            imp.textureCompression = TextureImporterCompression.Compressed;
        }
    }
}

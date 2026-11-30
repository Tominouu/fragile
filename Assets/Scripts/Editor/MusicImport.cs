using UnityEditor;
using UnityEngine;

namespace Fragile.EditorTools
{
    /// <summary>
    /// Tout son glissé dans Assets/Resources/Musique est réglé pour la platine : lu en streaming,
    /// compressé en Vorbis, non préchargé. Un long morceau ne coûte ainsi presque pas de mémoire sur le casque.
    /// </summary>
    public class MusicImport : AssetPostprocessor
    {
        public const string Folder = "Assets/Resources/Musique";

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(Folder + "/")) return;
            var imp = (AudioImporter)assetImporter;
            var s = imp.defaultSampleSettings;
            s.loadType = AudioClipLoadType.Streaming;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.6f;
            s.preloadAudioData = false;
            imp.defaultSampleSettings = s;
        }
    }
}

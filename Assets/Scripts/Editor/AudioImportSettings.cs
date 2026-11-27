using UnityEditor;
using UnityEngine;

namespace FunArKiller.EditorTools
{
    /// <summary>
    /// Import-Einstellungen für Assets/Resources/Audio: Musik (music_*) wird gestreamt,
    /// Effekte werden mono und beim Laden dekomprimiert (keine Latenz beim Abspielen).
    /// </summary>
    public class AudioImportSettings : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.Contains("/Resources/Audio/"))
                return;
            var importer = (AudioImporter)assetImporter;
            var file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            var isMusic = file.StartsWith("music_");
            var isLoop = isMusic || file.EndsWith("_loop");

            importer.forceToMono = !isMusic;
            importer.loadInBackground = isMusic;
            var s = importer.defaultSampleSettings;
            s.loadType = isMusic ? AudioClipLoadType.Streaming : isLoop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = isMusic ? 0.6f : 0.75f;
            s.preloadAudioData = !isMusic;
            importer.defaultSampleSettings = s;
        }
    }
}

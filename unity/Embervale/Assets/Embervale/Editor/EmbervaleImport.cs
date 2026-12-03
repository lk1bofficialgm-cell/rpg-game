using System.IO;
using UnityEditor;
using UnityEngine;

namespace Embervale.EditorTools
{
    /// <summary>Import settings for the game's own models, textures and sounds.</summary>
    public class EmbervaleImport : AssetPostprocessor
    {
        const string Res = "/Embervale/Resources/";

        void OnPreprocessModel()
        {
            if (!assetPath.Contains(Res + "Models/")) return;
            var mi = (ModelImporter)assetImporter;
            bool still = assetPath.Contains("/Props/") || assetPath.Contains("/Trees/");
            mi.importCameras = false;
            mi.importLights = false;
            mi.useFileScale = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            if (still)
            {
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
                mi.isReadable = assetPath.Contains("/Props/");   // rocks and ruins use mesh colliders
            }
            else
            {
                // Legacy clips play straight from code (Animation component), no Animator Controller needed
                mi.animationType = ModelImporterAnimationType.Legacy;
                mi.importAnimation = true;
                mi.isReadable = Path.GetFileNameWithoutExtension(assetPath) == "Knight"; // the sword trail reads the blade's vertices
            }
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.Contains(Res + "Textures/")) return;
            var ti = (TextureImporter)assetImporter;
            string n = Path.GetFileNameWithoutExtension(assetPath);
            ti.mipmapEnabled = true;
            ti.anisoLevel = 8;
            ti.maxTextureSize = 2048;
            if (n.EndsWith("_n")) ti.textureType = TextureImporterType.NormalMap;
            if (n == "grass_blades" || n == "glow" || n == "smoke" || n == "slash" || n == "fog_wall")
            {
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = true;
            }
            if (n == "glow" || n == "smoke" || n == "slash") ti.wrapMode = TextureWrapMode.Clamp;
            if (n == "grass_blades") { ti.isReadable = true; ti.wrapMode = TextureWrapMode.Clamp; }
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.Contains(Res + "Audio/")) return;
            var ai = (AudioImporter)assetImporter;
            var s = ai.defaultSampleSettings;
            bool music = Path.GetFileNameWithoutExtension(assetPath).StartsWith("music");
            s.loadType = music ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = music ? 0.7f : 0.85f;
            ai.defaultSampleSettings = s;
        }
    }
}

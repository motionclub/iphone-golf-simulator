using UnityEditor;
using UnityEngine;
namespace GolfArcade.EditorTools {
    /// CANDY CANE (11-30): the racket / ball skin maps in Resources/CandyCane (the golf club's lives in Resources/Cosmetics, PartyCosmeticsTextureImporter).
    /// *_Normal = tangent-space normal map (Blender bake, OpenGL +Y like Unity); the rest colour. 1024 max, ASTC on the phone.
    public sealed class CandyCaneTextureImporter : AssetPostprocessor {
        void OnPreprocessTexture() {
            if (!assetPath.StartsWith("Assets/Resources/CandyCane/")) return;
            var t = (TextureImporter)assetImporter; bool normal = assetPath.EndsWith("_Normal.png");
            t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; t.sRGBTexture = !normal;
            t.mipmapEnabled = true; t.maxTextureSize = 1024; t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Trilinear;
            t.textureCompression = TextureImporterCompression.CompressedHQ; t.crunchedCompression = false;
            var ios = t.GetPlatformTextureSettings("iPhone"); ios.overridden = true; ios.maxTextureSize = 1024; ios.format = TextureImporterFormat.ASTC_5x5; t.SetPlatformTextureSettings(ios);
        }
    }
}

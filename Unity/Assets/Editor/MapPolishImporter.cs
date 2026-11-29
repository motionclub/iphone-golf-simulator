using UnityEditor;
namespace GolfArcade.EditorTools
{
    /// map-polish 11-23: Resources/MapPolish (Poly Haven CC0 scans). *_N = normal maps; the photographed sky keeps 4096 wide.
    sealed class MapPolishImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Resources/MapPolish/")) return;
            var importer = (TextureImporter)assetImporter;
            bool normal = assetPath.Contains("_N."), sky = assetPath.Contains("Sky");
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !normal;
            importer.mipmapEnabled = !sky;
            importer.wrapModeU = UnityEngine.TextureWrapMode.Repeat;
            importer.wrapModeV = sky ? UnityEngine.TextureWrapMode.Clamp : UnityEngine.TextureWrapMode.Repeat;
            importer.anisoLevel = sky ? 1 : 8;
            importer.maxTextureSize = sky ? 4096 : 2048;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Compressed;
            if (assetPath.Contains("LeafCards") || assetPath.Contains("MeadowGrass"))
            {
                // 11-24 leaf-cluster cards: alpha-tested, so the mips keep the leaves' coverage instead of thinning to nothing
                importer.alphaSource = TextureImporterAlphaSource.FromInput; importer.alphaIsTransparency = true;
                importer.mipMapsPreserveCoverage = true; importer.alphaTestReferenceValue = .45f;
                importer.wrapModeU = importer.wrapModeV = UnityEngine.TextureWrapMode.Clamp;
            }
        }
    }
}

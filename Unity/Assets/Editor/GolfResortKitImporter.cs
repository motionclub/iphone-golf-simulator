using UnityEditor;
namespace GolfArcade.EditorTools
{
    /// Runtime botanical batching needs source vertices; it never imports colliders or animation.
    sealed class GolfResortKitImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if(!assetPath.StartsWith("Assets/Resources/Course/Resort/"))return;
            var importer=(TextureImporter)assetImporter;
            bool normal=assetPath.EndsWith("_N.png")||assetPath.EndsWith("_N.exr");   // map-polish 11-23: the cliff normal .exr was imported as sRGB colour
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            importer.sRGBTexture=!normal;importer.mipmapEnabled=true;importer.wrapMode=UnityEngine.TextureWrapMode.Repeat;
            importer.anisoLevel=8;importer.maxTextureSize=assetPath.Contains("/Sky")||assetPath.Contains("/ReferenceCliff02_")||assetPath.Contains("/CoastalCliffScan_")?2048:assetPath.Contains("/CoastalTurf_")?1024:512;importer.alphaIsTransparency=false;   // map-polish 11-23: the hole-12 scans were drawn at 512
            importer.textureCompression=TextureImporterCompression.Compressed;   // (11-22 size pass: ASTC 6x6, was HQ 4x4 at every import)
        }
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/Resources/Course/Resort/")) return;
            var importer = (ModelImporter)assetImporter;
            importer.isReadable = true;
            importer.addCollider = false;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.importNormals = ModelImporterNormals.Import;
        }
    }
}

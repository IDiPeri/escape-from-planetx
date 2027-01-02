using UnityEditor;
using UnityEngine;

namespace PlanetX.Editor
{
    /// <summary>Import settings for what Tools/Blender/surface_assets.py writes, so that a new export needs no clicks.</summary>
    public sealed class SurfaceImporter : AssetPostprocessor
    {
        private const string Folder = "Assets/Resources/Surface/";
        private const int Layers = 3; // dust, gravel, rock: one above the other in each image

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var importer = (TextureImporter)assetImporter;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.textureType = TextureImporterType.Default;
            settings.textureShape = TextureImporterShape.Texture2DArray;
            settings.flipbookColumns = 1;
            settings.flipbookRows = Layers;
            settings.sRGBTexture = assetPath.Contains("Albedo"); // everything else is data, not colour
            settings.alphaSource = TextureImporterAlphaSource.FromInput;
            settings.alphaIsTransparency = false;
            settings.npotScale = TextureImporterNPOTScale.None;
            settings.mipmapEnabled = true;
            settings.wrapMode = TextureWrapMode.Repeat;
            settings.filterMode = FilterMode.Trilinear;
            settings.aniso = 8;
            importer.SetTextureSettings(settings);
            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
        }

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var importer = (ModelImporter)assetImporter;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = importer.importCameras = importer.importLights = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.isReadable = true; // vents and ore are assembled from these meshes
        }
    }
}

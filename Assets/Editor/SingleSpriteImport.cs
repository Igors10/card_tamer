using UnityEditor;

/// <summary>
/// Newly added sprites import as Sprite Mode Single instead of Multiple (only on their first import, changed settings stay)
/// </summary>
public class SingleSpriteImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        TextureImporter importer = (TextureImporter)assetImporter;
        if (!importer.importSettingsMissing || importer.textureType != TextureImporterType.Sprite) return;

        importer.spriteImportMode = SpriteImportMode.Single;
    }
}

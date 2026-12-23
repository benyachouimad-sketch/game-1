using System.Collections.Generic;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// Slices the two hero sprite sheets into individually named sprites.
/// Menu: Tools > Pixel 2D > Slice Hero Sprite Sheets
///
/// Frame layout was measured from the source images:
///   hero_idle.png    2048x512  -> 4 cells of 512x512
///   hero_actions.png 1344x756  -> 8 rows, columns of 112px, variable row heights
/// </summary>
public static class HeroSpriteSlicer
{
    const string IdlePath = "Assets/Sprites/hero_idle.png";
    const string ActionsPath = "Assets/Sprites/hero_actions.png";

    const float IdleCell = 512f;
    const float ActionCellWidth = 112f;
    const float ActionSheetHeight = 756f;

    // Row boundaries measured top-down in the file (Unity rects use bottom-left origin).
    static readonly int[] RowEdgesTopDown = { 0, 98, 190, 285, 388, 473, 567, 662, 756 };
    static readonly string[] RowNames =
        { "Walk", "Run", "Kick", "JumpKick", "Crouch", "CombatIdle", "Attack", "Death" };
    static readonly int[] RowFrameCounts = { 8, 8, 4, 4, 4, 4, 6, 6 };

    [MenuItem("Tools/Pixel 2D/Slice Hero Sprite Sheets")]
    public static void Slice()
    {
        int idleCount = SliceSheet(IdlePath, 512f, BuildIdleRects());
        int actionCount = SliceSheet(ActionsPath, 100f, BuildActionRects());
        Debug.Log(string.Format(
            "[HeroSpriteSlicer] Done: {0} idle + {1} action sprites sliced. " +
            "Find them under Assets/Sprites.", idleCount, actionCount));
    }

    static int SliceSheet(string path, float pixelsPerUnit, List<SpriteRect> rects)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            Debug.LogError("[HeroSpriteSlicer] Texture not found: " + path);
            return 0;
        }

        // Import settings: sprite, pixel-art friendly, no mipmaps/compression.
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = pixelsPerUnit;
        importer.filterMode = FilterMode.Point;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.alphaIsTransparency = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.maxTextureSize = 4096;

        // Modern sprite-rect API (TextureImporter.spritesheet is removed in Unity 6).
        var factories = new SpriteDataProviderFactories();
        factories.Init();
        ISpriteEditorDataProvider provider = factories.GetSpriteEditorDataProviderFromObject(importer);
        provider.InitSpriteEditorDataProvider();
        provider.SetSpriteRects(rects.ToArray());
        provider.Apply();

        importer.SaveAndReimport();
        return rects.Count;
    }

    static List<SpriteRect> BuildIdleRects()
    {
        var rects = new List<SpriteRect>();
        for (int i = 0; i < 4; i++)
        {
            rects.Add(new SpriteRect
            {
                name = "Idle_" + i,
                rect = new Rect(i * IdleCell, 0f, IdleCell, IdleCell),
                alignment = SpriteAlignment.Custom,
                pivot = new Vector2(0.5f, 0f)
            });
        }
        return rects;
    }

    static List<SpriteRect> BuildActionRects()
    {
        var rects = new List<SpriteRect>();
        for (int row = 0; row < RowNames.Length; row++)
        {
            float yBottom = ActionSheetHeight - RowEdgesTopDown[row + 1];
            float height = RowEdgesTopDown[row + 1] - RowEdgesTopDown[row];
            for (int col = 0; col < RowFrameCounts[row]; col++)
            {
                rects.Add(new SpriteRect
                {
                    name = RowNames[row] + "_" + col,
                    rect = new Rect(col * ActionCellWidth, yBottom, ActionCellWidth, height),
                    alignment = SpriteAlignment.Custom,
                    pivot = new Vector2(0.5f, 0f)
                });
            }
        }
        return rects;
    }
}

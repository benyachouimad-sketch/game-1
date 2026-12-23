using System.Collections.Generic;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// Slices the Casablanca Level 1 art into individually named sprites.
/// Menu: Tools > Pixel 2D > Slice Casablanca Level Art
///
/// Source sheets (all in Assets/Sprites):
///   Parallax/Casa_Parallax_Layers.png  1344x756  -> 3 full-width bands
///   Tileset/Casa_Tileset.png           1152x864  -> 85 pieces
///   Props/Casa_Props_Enemy.png         1344x756  -> 25 pieces (incl. 4 enemy frames)
///
/// Every rect below was measured from the source PNGs by alpha connected-component
/// analysis and is stored in TOP-DOWN pixel coordinates (origin = top-left),
/// converted to Unity's bottom-left origin at runtime.
/// </summary>
public static class CasablancaArtSlicer
{
    const string ParallaxPath = "Assets/Sprites/Parallax/Casa_Parallax_Layers.png";
    const string TilesetPath = "Assets/Sprites/Tileset/Casa_Tileset.png";
    const string PropsPath = "Assets/Sprites/Props/Casa_Props_Enemy.png";

    const float ParallaxSheetHeight = 756f;
    const float TilesetSheetHeight = 864f;
    const float PropsSheetHeight = 756f;

    // --- PPU choices -------------------------------------------------------
    // Parallax 100 : sheet is exactly 16:9, 1344x756 -> 13.44 x 7.56 units.
    // Tileset  122 : 61px tile = 0.5 units, so the 0.9-unit hero is ~1.8 tiles
    //                tall and building pieces (arch 119x122 = 2x2 tiles) line up.
    // Props    100 : matches hero_actions.png. The enemy frames are drawn ~2.4x
    //                larger than the hero, so the enemy prefab gets scaled 0.45.
    const float ParallaxPPU = 100f;
    const float TilesetPPU = 122f;
    const float PropsPPU = 100f;

    public struct Piece
    {
        public string name;
        public int x, y, w, h; // top-down pixels
        public Piece(string n, int X, int Y, int W, int H) { name = n; x = X; y = Y; w = W; h = H; }
    }

    [MenuItem("Tools/Pixel 2D/Slice Casablanca Level Art")]
    public static void Slice()
    {
        int parallax = SliceSheet(ParallaxPath, ParallaxSheetHeight, ParallaxPPU,
            new Vector2(0f, 0f), BuildParallax(), null);

        int tileset = SliceSheet(TilesetPath, TilesetSheetHeight, TilesetPPU,
            new Vector2(0.5f, 0f), BuildTileset(), null);

        // Pickups get a centre pivot so they can bob/rotate around their middle.
        string[] centrePivot =
            { "coin_1", "coin_2", "coin_3", "coin_4", "heart_1", "heart_2", "stars" };

        int props = SliceSheet(PropsPath, PropsSheetHeight, PropsPPU,
            new Vector2(0.5f, 0f), BuildProps(), centrePivot);

        Debug.Log(string.Format(
            "[CasablancaArtSlicer] Done: {0} parallax + {1} tileset + {2} prop sprites sliced. " +
            "Find them under Assets/Sprites.", parallax, tileset, props));
    }

    static int SliceSheet(string path, float sheetHeight, float pixelsPerUnit,
        Vector2 defaultPivot, List<Piece> pieces, string[] centrePivotNames)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            Debug.LogError("[CasablancaArtSlicer] Texture not found: " + path);
            return 0;
        }

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = pixelsPerUnit;
        importer.filterMode = FilterMode.Point;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.alphaIsTransparency = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.maxTextureSize = 4096;

        var rects = new List<SpriteRect>();
        var seen = new HashSet<string>();
        foreach (Piece p in pieces)
        {
            if (!seen.Add(p.name))
            {
                Debug.LogError("[CasablancaArtSlicer] Duplicate sprite name '" + p.name + "' in " + path);
                continue;
            }

            // top-down -> Unity bottom-left
            float unityY = sheetHeight - (p.y + p.h);

            if (p.x < 0 || p.y < 0 || p.w <= 0 || p.h <= 0 ||
                p.x + p.w > 1400 || p.y + p.h > sheetHeight + 1)
            {
                Debug.LogError(string.Format("[CasablancaArtSlicer] Rect out of bounds for '{0}': {1},{2},{3},{4}",
                    p.name, p.x, p.y, p.w, p.h));
                continue;
            }

            Vector2 pivot = defaultPivot;
            if (centrePivotNames != null && System.Array.IndexOf(centrePivotNames, p.name) >= 0)
                pivot = new Vector2(0.5f, 0.5f);

            rects.Add(new SpriteRect
            {
                name = p.name,
                rect = new Rect(p.x, unityY, p.w, p.h),
                alignment = SpriteAlignment.Custom,
                pivot = pivot
            });
        }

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

    // ---------------------------------------------------------------- parallax
    // Three bands, trimmed to their exact ink bounds so they stack edge-to-edge
    // and all share the same 1296px width for horizontal tiling.
    // Top of sheet = sky/sea, bottom = street.
    static List<Piece> BuildParallax()
    {
        return new List<Piece>
        {
            new Piece("Parallax_Sea",    24,  20, 1296, 226),
            new Piece("Parallax_City",   24, 266, 1296, 225),
            new Piece("Parallax_Street", 24, 512, 1296, 226),
        };
    }

    // ---------------------------------------------------------------- tileset
    public static List<Piece> BuildTileset()
    {
        return new List<Piece>
        {
            // --- stone / zellij trim (top band) ---
            new Piece("wall_stone_1",    28,   28,  61,  61),
            new Piece("wall_stone_2",    90,   28,  60,  61),
            new Piece("wall_stone_3",   166,   28,  61,  61),
            new Piece("wall_stone_4",   228,   28,  61,  61),
            new Piece("zellij_1",       314,   28, 123,  61),
            new Piece("zellij_2",       446,   28,  61,  61),
            new Piece("slab_1",         532,   28, 162,  61),
            new Piece("stone_light_1",  719,   28,  59,  61),
            new Piece("stone_light_2",  779,   28,  59,  61),

            // --- ground / dirt ---
            new Piece("ground_dirt_1",   28,  110,  61,  60),
            new Piece("ground_dirt_2",   90,  110,  61,  60),
            new Piece("ground_dirt_3",  166,  110,  61,  60),
            new Piece("ground_dirt_4",  228,  110,  61, 122),
            new Piece("zellij_base_1",  314,  110, 123, 122),
            new Piece("zellij_base_2",  446,  109,  61, 123),
            new Piece("stone_block_1",  532,  109, 162, 123),
            new Piece("brick_red_1",    719,  109, 119, 123),
            new Piece("ground_dirt_5",   28,  171,  61,  61),
            new Piece("ground_dirt_6",   90,  171,  60,  61),
            new Piece("ground_dirt_7",  166,  171,  61,  61),

            // --- roof / street furniture ---
            new Piece("roof_1",          28,  259, 123,  84),
            new Piece("roof_2",         166,  259, 123,  84),
            new Piece("basin_1",        314,  259, 193,  84),
            new Piece("balustrade_1",   721,  267, 194,  67),
            new Piece("satellite_1",   1006,  249,  86,  95),
            new Piece("arch_small_1",   532,  277, 118,  59),

            // --- structures: scaffolds, arcades, awnings, stairs ---
            new Piece("scaffold_1",      28,  369, 124, 188),
            new Piece("scaffold_2",     166,  368, 122, 189),
            new Piece("arcade_1",       314,  359, 193, 129),
            new Piece("railing_1",      526,  359, 173,  78),
            new Piece("cornice_1",      721,  355, 119,  25),
            new Piece("cornice_2",      863,  355, 120,  25),
            new Piece("stairs_1",      1010,  353, 112,  88),
            new Piece("shop_awning_1",  722,  390, 116, 166),
            new Piece("shop_awning_2",  864,  390, 117, 167),
            new Piece("step_1",         530,  456,  44,  46),
            new Piece("stairs_2",      1011,  459, 111,  96),
            new Piece("ledge_1",        314,  496, 192,  56),
            new Piece("steps_1",        526,  510, 109,  34),
            new Piece("step_2",         650,  486,  49,  58),

            // --- building wall grid (rows top-down: 575 / 637 / 714 / 775) ---
            new Piece("wall_01",        28,  575,  61,  61),
            new Piece("wall_02",        90,  575,  60,  61),
            new Piece("wall_03",       166,  575,  61,  61),
            new Piece("wall_04",       228,  575,  61,  61),
            new Piece("wall_05",       314,  575,  61, 123),   // window, left column
            new Piece("wall_06",       376,  575,  61,  61),
            new Piece("wall_07",       446,  575,  61, 123),   // window, left column
            new Piece("wall_08",       532,  575,  58,  61),
            new Piece("wall_09",       591,  575,  60,  61),
            new Piece("wall_10",       652,  575,  42,  61),
            new Piece("window_arch_1", 719,  575, 119, 123),
            new Piece("window_arch_2", 863,  575, 119, 123),
            new Piece("zellij_arch_1",1009,  592, 114,  95),
            new Piece("wall_11",        28,  637,  61,  60),
            new Piece("wall_12",        90,  637,  60,  61),
            new Piece("wall_13",       166,  637,  61,  61),
            new Piece("wall_14",       228,  637,  61,  61),
            new Piece("wall_15",       376,  637,  61,  60),
            new Piece("wall_16",       532,  637,  58,  61),
            new Piece("wall_17",       591,  637,  60,  61),
            new Piece("wall_18",       652,  637,  42,  61),
            new Piece("wall_19",        28,  714,  61,  60),
            new Piece("wall_20",        90,  714,  60,  60),
            new Piece("wall_21",       166,  714,  61,  60),
            new Piece("wall_22",       228,  714,  61,  60),
            new Piece("wall_23",       314,  714,  61,  60),
            new Piece("wall_24",       376,  714,  61, 122),
            new Piece("wall_25",       445,  714,  62, 122),
            new Piece("wall_26",       532,  714,  58,  60),
            new Piece("wall_27",       591,  714,  60,  60),
            new Piece("wall_28",       652,  714,  42,  60),
            new Piece("arch_ornate_1", 719,  714, 119, 122),
            new Piece("wall_29",       863,  714,  59,  60),
            new Piece("wall_30",       923,  714,  59,  60),
            new Piece("zellij_arch_2",1007,  714, 117, 122),
            new Piece("wall_31",        28,  775,  61,  61),
            new Piece("wall_32",        90,  775,  60,  61),
            new Piece("wall_33",       166,  775, 123,  61),
            new Piece("door_1",        314,  775,  61,  61),
            new Piece("wall_34",       532,  775,  58,  61),
            new Piece("wall_35",       591,  775,  60,  61),
            new Piece("wall_36",       652,  775,  42,  61),
            new Piece("wall_37",       805,  775,  33,  61),
            new Piece("wall_38",       863,  775,  33,  61),
            new Piece("wall_39",       949,  775,  33,  61),
        };
    }

    // ------------------------------------------------------------------ props
    static List<Piece> BuildProps()
    {
        return new List<Piece>
        {
            new Piece("street_lamp",   851,  37, 199, 280),
            new Piece("crate",          55,  83, 137, 124),
            new Piece("barrel",        210,  83,  96, 124),
            new Piece("tagines",       332, 101, 209, 115),
            new Piece("baskets_2",     567,  90, 147, 130),
            new Piece("lantern_big",   745,  67,  85, 181),
            new Piece("lantern_small",1085,  80,  77, 127),
            new Piece("basket",       1190,  94,  96, 114),
            new Piece("barrier",      1096, 225, 159, 105),
            new Piece("flag_morocco",  586, 251, 148, 199),
            new Piece("stars",          50, 277, 168, 147),
            new Piece("coin_1",        256, 286,  52,  53),
            new Piece("coin_2",        328, 286,  51,  53),
            new Piece("heart_1",       401, 288,  56,  51),
            new Piece("mint_tea",      478, 318,  95,  95),
            new Piece("fence",        1068, 329, 228, 120),
            new Piece("coin_3",        257, 357,  51,  54),
            new Piece("coin_4",        328, 357,  51,  54),
            new Piece("heart_2",       401, 359,  55,  51),
            new Piece("trash",         825, 341,  78, 108),
            new Piece("sign_arrow",    943, 338,  76, 113),
            // Enemy frames (drawn ~2.4x larger than the hero -> scale prefab 0.45)
            new Piece("thug_0",        313, 502, 145, 217),
            new Piece("thug_1",        508, 503, 143, 217),
            new Piece("thug_2",        703, 497, 124, 222),
            new Piece("thug_3",        888, 498, 145, 220),
        };
    }
}

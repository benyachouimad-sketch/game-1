using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Pixel 2D > Seal Tileset Seams
///
/// Fixes the blue lines that appear between painted tiles.
///
/// The tileset art has ~1px of faint / semi-transparent pixels along each
/// tile's border (and blank sheet-separator rows inside a few rects, e.g.
/// ground_dirt_4). The camera background colour bleeds through those pixels
/// as thin blue lines at every tile boundary.
///
/// This tool rewrites Casa_Tileset.png (backup kept as .bak) so that:
///   1) every full-bleed tile (ground, wall, zellij, slab ...) gets fully
///      opaque borders - the colour is pulled from the nearest solid pixel;
///   2) blank sheet-separator rows/cols inside a tile's rect are filled from
///      the neighbouring row/col;
///   3) decorative pieces (arches, windows ...) are left untouched, so their
///      intentional transparency survives.
///
/// Sprite rects / PPU / GUIDs do not change, so the Tile Palette and any
/// already-painted tiles update automatically.
/// </summary>
public static class TilesetSeamFixer
{
    const string TilesetPath = "Assets/Sprites/Tileset/Casa_Tileset.png";
    const int CellPx = 61;        // 0.5 unit at PPU 122
    const byte SolidAlpha = 200;  // a border pixel below this lets blue bleed through
    const int BlankAvg = 60;      // row/col average alpha below this = sheet separator
    const byte BlankMax = 120;    // ...unless a single pixel is more solid than this
    const int MinBorderCovered = 9; // 9/10 of the border must be covered by art

    [MenuItem("Tools/Pixel 2D/Seal Tileset Seams")]
    public static void Seal()
    {
        Selection.activeObject = null;   // never leave the texture selected

        // 1) sprite counts (auto re-slice if Unity's importer wiped them)
        Verify("Assets/Sprites/Parallax/Casa_Parallax_Layers.png", 3);
        Verify(TilesetPath, 85);
        Verify("Assets/Sprites/Props/Casa_Props_Enemy.png", 25);

        string abs = Path.Combine(Application.dataPath, "Sprites/Tileset/Casa_Tileset.png");
        if (!File.Exists(abs))
        {
            EditorUtility.DisplayDialog("Seal Tileset Seams", "Texture not found:\n" + TilesetPath, "OK");
            return;
        }

        // 2) keep the original art the first time we run
        string bak = abs + ".bak";
        if (!File.Exists(bak)) File.Copy(abs, bak);

        byte[] bytes = File.ReadAllBytes(abs);
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!tex.LoadImage(bytes))
        {
            Object.DestroyImmediate(tex);
            EditorUtility.DisplayDialog("Seal Tileset Seams", "Could not decode the PNG.", "OK");
            return;
        }

        int W = tex.width, H = tex.height;
        Color32[] px = tex.GetPixels32();

        int sealedTiles = 0, skipped = 0, filledRows = 0, filledCols = 0, borderPx = 0;

        foreach (CasablancaArtSlicer.Piece p in CasablancaArtSlicer.BuildTileset())
        {
            // Piece coords are top-down; Color32[] is bottom-up.
            int x0 = p.x, x1 = p.x + p.w - 1;
            int y0 = H - p.y - p.h, y1 = y0 + p.h - 1;
            if (x0 < 0 || y0 < 0 || x1 >= W || y1 >= H) { skipped++; continue; }

            // Only full-bleed tiles (ground, wall, zellij ...) get touched;
            // decorative pieces (arches, windows ...) keep their transparency.
            int border = 0, covered = 0;
            for (int x = x0; x <= x1; x++)
            {
                border += 2;
                if (px[y0 * W + x].a > 0) covered++;
                if (px[y1 * W + x].a > 0) covered++;
            }
            for (int y = y0; y <= y1; y++)
            {
                border += 2;
                if (px[y * W + x0].a > 0) covered++;
                if (px[y * W + x1].a > 0) covered++;
            }
            if (covered * 10 < border * MinBorderCovered) { skipped++; continue; }

            // 3a) blank sheet-separator rows/cols INSIDE the rect -> copy neighbour
            for (int y = y0 + 1; y < y1; y++)
            {
                int sum = 0, max = 0;
                for (int x = x0; x <= x1; x++)
                {
                    int a = px[y * W + x].a;
                    sum += a; if (a > max) max = a;
                }
                if (sum < p.w * BlankAvg && max < BlankMax)
                {
                    int src = (y - 1) * W, dst = y * W;
                    for (int x = x0; x <= x1; x++) px[dst + x] = px[src + x];
                    filledRows++;
                }
            }
            for (int x = x0 + 1; x < x1; x++)
            {
                int sum = 0, max = 0;
                for (int y = y0; y <= y1; y++)
                {
                    int a = px[y * W + x].a;
                    sum += a; if (a > max) max = a;
                }
                if (sum < p.h * BlankAvg && max < BlankMax)
                {
                    for (int y = y0; y <= y1; y++) px[y * W + x] = px[y * W + (x - 1)];
                    filledCols++;
                }
            }

            // 3b) faint border pixels -> pull the colour from the nearest solid pixel
            borderPx += FixBorder(px, W, x0, y0, x1, y1);
            sealedTiles++;
        }

        if (sealedTiles == 0)
        {
            Object.DestroyImmediate(tex);
            EditorUtility.DisplayDialog("Seal Tileset Seams",
                "Nothing to seal - no full-bleed tiles found.\n\nRun Tools > Pixel 2D > Slice Casablanca Level Art first.",
                "OK");
            return;
        }

        tex.SetPixels32(px);
        tex.Apply();
        File.WriteAllBytes(abs, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(TilesetPath);

        string msg = string.Format(
            "Sealed {0} tiles ({1} border pixels fixed).\n\n" +
            "Blank rows filled: {2}\nBlank cols filled: {3}\n" +
            "Decorative pieces skipped: {4}\n\n" +
            "Original art kept as Casa_Tileset.png.bak\n" +
            "(only created the first time - do not delete it).\n\n" +
            "Press Play to check the ground.",
            sealedTiles, borderPx, filledRows, filledCols, skipped);
        Debug.Log("[TilesetSeamFixer] " + msg.Replace("\n", " "));
        EditorUtility.DisplayDialog("Seal Tileset Seams", msg, "OK");
    }

    /// <summary>Makes every faint border pixel (alpha &lt; 200) opaque by
    /// copying the nearest solid pixel inward.</summary>
    static int FixBorder(Color32[] px, int W, int x0, int y0, int x1, int y1)
    {
        int fixedCount = 0;
        int maxV = y1 - y0 + 1;   // vertical walk limit (for top/bottom edges)
        int maxH = x1 - x0 + 1;   // horizontal walk limit (for left/right edges)

        for (int x = x0; x <= x1; x++)  // bottom row: walk up
            if (FixPx(px, W, x, y0, 0, +1, maxV)) fixedCount++;
        for (int x = x0; x <= x1; x++)  // top row: walk down
            if (FixPx(px, W, x, y1, 0, -1, maxV)) fixedCount++;
        for (int y = y0; y <= y1; y++)  // left column: walk right
            if (FixPx(px, W, x0, y, +1, 0, maxH)) fixedCount++;
        for (int y = y0; y <= y1; y++)  // right column: walk left
            if (FixPx(px, W, x1, y, -1, 0, maxH)) fixedCount++;

        return fixedCount;
    }

    static bool FixPx(Color32[] px, int W, int x, int y, int dx, int dy, int maxSteps)
    {
        int i = y * W + x;
        if (px[i].a >= SolidAlpha) return false;

        for (int s = 1; s < maxSteps; s++)
        {
            x += dx; y += dy;
            Color32 c = px[y * W + x];
            if (c.a >= SolidAlpha)
            {
                c.a = 255;
                px[i] = c;
                return true;
            }
        }
        return false;   // no solid pixel inside the tile - leave it alone
    }

    static void Verify(string path, int expected)
    {
        int n = 0;
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            if (o is Sprite) n++;
        if (n != expected)
        {
            Debug.LogWarning("[TilesetSeamFixer] " + path + " has " + n +
                             " sprites (expected " + expected + ") - re-slicing.");
            CasablancaArtSlicer.Slice();
        }
    }
}

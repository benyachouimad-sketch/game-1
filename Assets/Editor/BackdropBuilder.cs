using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Tools > Pixel 2D > Build Casablanca Backdrop
///
/// One-click recreation of the reference background:
///   - samples the sky colour from the parallax sheet and applies it to
///     the camera background (so no seam shows above the sea layer),
///   - stacks the 3 parallax strips (street / city / sea) behind the
///     ground, bottom-up, each with 4 side-by-side copies,
///   - adds a ParallaxLayer to each so they scroll at different speeds
///     (street 0.70, city 0.40, sea 0.15 of camera speed).
///
/// Safe to re-run: it rebuilds the copies in place.
/// </summary>
public static class BackdropBuilder
{
    const string ParallaxPath = "Assets/Sprites/Parallax/Casa_Parallax_Layers.png";
    const float Scale = 2f;            // 1296x226px strips -> 25.92 x 4.52 units
    const float StripH = 2.26f * Scale; // 4.52
    static readonly Color SkyFallback = new Color(0.66f, 0.82f, 0.93f);

    [MenuItem("Tools/Pixel 2D/Build Casablanca Backdrop")]
    public static void Build()
    {
        // ---- 1) parallax sprites ----
        Sprite seaSpr = null, citySpr = null, streetSpr = null;
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ParallaxPath))
        {
            Sprite s = o as Sprite;
            if (s == null) continue;
            if (s.name == "Parallax_Sea") seaSpr = s;
            else if (s.name == "Parallax_City") citySpr = s;
            else if (s.name == "Parallax_Street") streetSpr = s;
        }
        if (seaSpr == null || citySpr == null || streetSpr == null)
        {
            EditorUtility.DisplayDialog("Build Backdrop",
                "Parallax sprites not found.\nRun Tools > Pixel 2D > Slice Casablanca Level Art first.", "OK");
            return;
        }

        // ---- 2) camera: ortho + sky colour sampled from the sheet ----
        Camera cam = Camera.main;
        if (cam == null)
        {
            EditorUtility.DisplayDialog("Build Backdrop", "No camera tagged MainCamera.", "OK");
            return;
        }
        cam.orthographic = true;
        cam.backgroundColor = SampleSky();

        // ---- 3) top of the painted ground ----
        float groundTop = -4.5f;
        Tilemap tm = Object.FindFirstObjectByType<Tilemap>();
        if (tm != null)
        {
            BoundsInt b = tm.cellBounds;
            if (b.size.y > 0)
                groundTop = tm.CellToWorld(new Vector3Int(b.xMin, b.yMax, 0)).y;
        }

        float streetBottom = groundTop - 0.3f;   // sidewalk tucks just below the walkway
        float cityBottom = streetBottom + 2.2f;  // city peeks 2.2u above the street rooftops
        float camTop = cam.transform.position.y + cam.orthographicSize;
        float seaBottom = camTop - StripH;       // sea strip reaches exactly the top of the view

        // ---- 4) build the three layers, back to front ----
        BuildLayer("Parallax_Sea", seaSpr, -30, 0.15f, seaBottom);
        BuildLayer("Parallax_City", citySpr, -20, 0.40f, cityBottom);
        BuildLayer("Parallax_Street", streetSpr, -10, 0.70f, streetBottom);

        EditorSceneManager.MarkSceneDirty(cam.gameObject.scene);

        string msg = string.Format(
            "Backdrop built.\n\n" +
            "Sky colour: #{0}\nGround top: {1:0.##}u\n" +
            "Layers (scale {2}x, 4 copies each):\n" +
            "  Sea    - factor 0.15\n" +
            "  City   - factor 0.40\n" +
            "  Street - factor 0.70\n\n" +
            "Press Play to see it scroll.",
            ColorUtility.ToHtmlStringRGB(cam.backgroundColor), groundTop, Scale);
        Debug.Log("[BackdropBuilder] " + msg.Replace("\n", " "));
        EditorUtility.DisplayDialog("Build Backdrop", msg, "OK");
    }

    static void BuildLayer(string name, Sprite sprite, int order, float factor, float bottom)
    {
        GameObject parent = GameObject.Find(name);
        if (parent == null) parent = new GameObject(name);

        // wipe previous copies so re-running is safe
        for (int i = parent.transform.childCount - 1; i >= 0; i--)
            Object.DestroyImmediate(parent.transform.GetChild(i).gameObject);
        SpriteRenderer direct = parent.GetComponent<SpriteRenderer>();
        if (direct != null) Object.DestroyImmediate(direct);

        parent.transform.position = new Vector3(0f, bottom, 0f);
        parent.transform.localScale = Vector3.one;

        float copyW = sprite.bounds.size.x * Scale;
        for (int k = 0; k < 4; k++)
        {
            GameObject copy = new GameObject("copy" + k);
            copy.transform.SetParent(parent.transform, false);
            copy.transform.localPosition = new Vector3(k * copyW, 0f, 0f);
            copy.transform.localScale = new Vector3(Scale, Scale, 1f);
            SpriteRenderer r = copy.AddComponent<SpriteRenderer>();
            r.sprite = sprite;
            r.sortingOrder = order;
        }

        ParallaxLayer layer = parent.GetComponent<ParallaxLayer>();
        if (layer == null) layer = parent.AddComponent<ParallaxLayer>();
        layer.SetUp(factor);
        EditorUtility.SetDirty(layer);
    }

    /// <summary>Samples the sky just inside the top-left of the sea strip
    /// (the sheet has a transparent margin around the strips).</summary>
    static Color SampleSky()
    {
        try
        {
            string abs = Path.Combine(Application.dataPath, "Sprites/Parallax/Casa_Parallax_Layers.png");
            byte[] bytes = File.ReadAllBytes(abs);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(bytes)) { Object.DestroyImmediate(tex); return SkyFallback; }

            // (40, 45) from the top-left of the sheet = clear sky inside strip 1
            Color c = tex.GetPixel(40, tex.height - 45);
            Object.DestroyImmediate(tex);

            if (c.a < 0.5f) return SkyFallback;
            return new Color(c.r, c.g, c.b, 1f);
        }
        catch
        {
            return SkyFallback;
        }
    }
}

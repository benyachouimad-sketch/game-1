using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// Applies the hero animation reference sheet to the game in one click.
///
/// Source : C:\Users\user\Downloads\sswwxd.png
///          7 rows on a flat green background:
///          IDLE 7, MOVE 7, RUN 7, ATTACK punches 7,
///          ATTACK kicks 7, HURT 5, DIE 6 frames.
///
/// What it does
///   1. keys the green background out (flood fill from the borders, so the
///      dark-green logo on the hoodie is kept)
///   2. auto-measures every frame (row bands -> label column -> frames,
///      HURT + DIE are split apart automatically)
///   3. writes + slices Assets/Sprites/Hero/Casa_Hero_Anim.png
///   4. creates Hero_Idle / Hero_Move / Hero_Run / Hero_Punch /
///      Hero_Kick / Hero_Hurt / Hero_Die clips
///   5. builds Animations_player_v2.controller
///      (Idle/Move/Run states driven by "Speed" + Punch/Kick/Hurt/Die)
///   6. assigns the controller to the Player
///
/// Menu : Tools > Pixel 2D > Apply Hero Anim Sheet
/// Safe to re-run any number of times - everything is rebuilt from scratch.
/// </summary>
public static class HeroAnimApplier
{
    const string SourcePath     = @"C:\Users\user\Downloads\sswwxd.png";
    const string OutputPng      = "Assets/Sprites/Hero/Casa_Hero_Anim.png";
    const string ControllerPath = "Assets/Animations/Animations_player_v2.controller";
    const string ClipFolder     = "Assets/Animations/";

    static readonly string[] RowNames     = { "Idle", "Move", "Run", "Punch", "Kick", "Hurt", "Die" };
    static readonly int[]     FrameCounts = { 7, 7, 7, 7, 7, 5, 6 };
    static readonly float[]   ClipFps     = { 10f, 12f, 14f, 16f, 16f, 14f, 10f };
    static readonly bool[]    ClipLoops   = { true, true, true, false, false, false, false };

    // Speed thresholds for the Idle/Move/Run states - keep in sync with
    // PlayerController's walkSpeed / runSpeed fields.
    const float WalkSpeed = 3.5f;
    const float RunSpeed  = 6f;
    const float StopThreshold = 0.5f;                           // below this = standing still
    const float RunThreshold  = (WalkSpeed + RunSpeed) * 0.5f;  // 4.75, halfway walk -> run

    const float HeroHeight = 0.9f;   // full body in units (collider is 0.895)

    const int BgTol2      = 75 * 75;  // background flood fill (squared distance)
    const int FringeTol2  = 95 * 95;  // leftover anti-aliased green halo
    const int BandGapRows = 5;        // empty rows that end a row band
    const int SubRowGap   = 3;        // empty rows that split HURT / DIE
    const int ColumnGap   = 8;        // empty columns between two frames

    struct Frame { public int x0, y0, x1, y1; }   // top-down pixels, inclusive
    struct Run   { public int x0, x1; }

    [MenuItem("Tools/Pixel 2D/Apply Hero Anim Sheet")]
    public static void Apply()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Apply Hero Anim Sheet",
                "Exit Play mode first, then run the tool again.", "OK");
            return;
        }

        try { Execute(); }
        catch (System.Exception e)
        {
            Debug.LogException(e);
            EditorUtility.DisplayDialog("Apply Hero Anim Sheet",
                "Failed - see the Console for details:\n\n" + e.Message, "OK");
        }
    }

    static void Execute()
    {
        if (!File.Exists(SourcePath))
        {
            EditorUtility.DisplayDialog("Apply Hero Anim Sheet",
                "Source sheet not found:\n" + SourcePath +
                "\n\nPut the animation reference back there, or change " +
                "SourcePath in Assets/Editor/HeroAnimApplier.cs.", "OK");
            return;
        }

        // ------------------------------------------------- 1) key the bg out
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!tex.LoadImage(File.ReadAllBytes(SourcePath)))
        {
            Object.DestroyImmediate(tex);
            EditorUtility.DisplayDialog("Apply Hero Anim Sheet",
                "Could not decode " + SourcePath, "OK");
            return;
        }
        Color32[] px = tex.GetPixels32();
        int W = tex.width, H = tex.height;
        KeyOutBackground(px, W, H);
        Color32[] keyed = px;   // bottom-up + background removed: exactly what the PNG needs

        // GetPixels32 returns rows bottom-up. Flip once so every later step
        // works in normal top-down coordinates (row 0 = top of the sheet):
        // bands, the HURT/DIE split and the final sprite rects all assume it.
        Color32[] topDown = new Color32[px.Length];
        for (int y = 0; y < H; y++)
            System.Array.Copy(px, y * W, topDown, (H - 1 - y) * W, W);
        px = topDown;

        // ------------------------------------------------- 2) measure
        float ppu;
        List<List<Frame>> rows = Measure(px, W, H, out ppu);
        if (!Validate(rows)) { Object.DestroyImmediate(tex); return; }

        // ------------------------------------------------- 3) write the png
        // tex still holds the original pixels - push the keyed ones back.
        // SetPixels32 expects bottom-up rows, same as GetPixels32 returned.
        tex.SetPixels32(keyed);
        tex.Apply();
        string dir = Path.GetDirectoryName(OutputPng);
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        File.WriteAllBytes(OutputPng, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.Refresh();

        // ------------------------------------------------- 4) slice
        Slice(OutputPng, W, H, ppu, rows);

        var sprites = new Dictionary<string, Sprite>();
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(OutputPng))
        {
            var s = o as Sprite;
            if (s != null) sprites[s.name] = s;
        }

        // ------------------------------------------------- 5) clips
        var clips = new AnimationClip[RowNames.Length];
        for (int r = 0; r < RowNames.Length; r++)
        {
            string path = ClipFolder + "Hero_" + RowNames[r] + ".anim";
            if (AssetDatabase.LoadAssetAtPath<AnimationClip>(path) != null)
                AssetDatabase.DeleteAsset(path);

            var clip = new AnimationClip();
            clip.name = "Hero_" + RowNames[r];
            clip.frameRate = ClipFps[r];

            var keys = new ObjectReferenceKeyframe[FrameCounts[r]];
            for (int f = 0; f < FrameCounts[r]; f++)
            {
                Sprite sp;
                if (!sprites.TryGetValue(RowNames[r] + "_" + f, out sp))
                    throw new System.Exception("Sprite " + RowNames[r] + "_" + f +
                                               " missing after slice.");
                keys[f].time = f / ClipFps[r];
                keys[f].value = sp;
            }
            AnimationUtility.SetObjectReferenceCurve(clip,
                EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"),
                keys);

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = ClipLoops[r];
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            AssetDatabase.CreateAsset(clip, path);
            clips[r] = clip;
        }

        // ------------------------------------------------- 6) controller
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
            AssetDatabase.DeleteAsset(ControllerPath);

        AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("Punch", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Kick",  AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Hurt",  AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Die",   AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
        foreach (ChildAnimatorState stale in sm.states) sm.RemoveState(stale.state);

        // Locomotion: three states driven by the "Speed" float.
        AnimatorState idle = sm.AddState("Idle");  idle.motion = clips[0];
        AnimatorState move = sm.AddState("Move");  move.motion = clips[1];
        AnimatorState run  = sm.AddState("Run");   run.motion  = clips[2];
        sm.defaultState = idle;

        SpeedLink(idle, move, AnimatorConditionMode.Greater, StopThreshold);
        SpeedLink(move, idle, AnimatorConditionMode.Less,    StopThreshold);
        SpeedLink(move, run,  AnimatorConditionMode.Greater, RunThreshold);
        SpeedLink(run,  move, AnimatorConditionMode.Less,    RunThreshold);
        SpeedLink(idle, run,  AnimatorConditionMode.Greater, RunThreshold); // safety
        SpeedLink(run,  idle, AnimatorConditionMode.Less,    StopThreshold); // safety

        AnimatorState punch = sm.AddState("Punch"); punch.motion = clips[3];
        AnimatorState kick  = sm.AddState("Kick");  kick.motion  = clips[4];
        AnimatorState hurt  = sm.AddState("Hurt");  hurt.motion  = clips[5];
        AnimatorState die   = sm.AddState("Die");   die.motion   = clips[6];

        // Attacks start from any locomotion state ...
        AnimatorState[] locoStates = { idle, move, run };
        AnimatorState[] attacks    = { punch, kick, hurt, die };
        string[] triggers          = { "Punch", "Kick", "Hurt", "Die" };
        for (int i = 0; i < locoStates.Length; i++)
            for (int j = 0; j < attacks.Length; j++)
                AttackFrom(locoStates[i], attacks[j], triggers[j]);

        // ... and return to whichever state matches the current speed.
        // Die has no way back - the hero stays down.
        BackToLocomotion(punch, idle, move, run);
        BackToLocomotion(kick,  idle, move, run);
        BackToLocomotion(hurt,  idle, move, run);

        // ------------------------------------------------- 7) assign to Player
        string summary = string.Format(
            "Done.\n\n- {0} sprites sliced (PPU {1})\n- 7 clips created\n" +
            "- controller built: Animations_player_v2\n- Player updated",
            CountFrames(rows), ppu.ToString("0.#"));

        GameObject player = GameObject.Find("Player");
        if (player != null)
        {
            var anim = player.GetComponent<Animator>();
            if (anim != null)
            {
                Undo.RecordObject(anim, "Apply hero animator");
                anim.runtimeAnimatorController = ctrl;
                EditorUtility.SetDirty(anim);
            }

            var sr = player.GetComponent<SpriteRenderer>();
            Sprite idle0;
            if (sr != null && sprites.TryGetValue("Idle_0", out idle0))
            {
                Undo.RecordObject(sr, "Apply hero sprite");
                sr.sprite = idle0;
                EditorUtility.SetDirty(sr);
            }

            EditorSceneManager.MarkSceneDirty(player.scene);
        }
        else
        {
            summary += "\n\n(no object named 'Player' found - " +
                       "drag the controller onto its Animator manually)";
        }

        AssetDatabase.SaveAssets();
        Debug.Log("[HeroAnimApplier] " + summary.Replace("\n", " "));
        EditorUtility.DisplayDialog("Apply Hero Anim Sheet", summary, "OK");
    }

    // ------------------------------------------------------------- keying
    static void KeyOutBackground(Color32[] px, int W, int H)
    {
        // Top-right corner is always plain background (labels live on the left).
        Color32 bg = px[(H - 8) * W + (W - 8)];
        bool[] gone = new bool[W * H];
        var queue = new Queue<int>();

        System.Action<int, int> seed = (x, y) =>
        {
            int i = y * W + x;
            if (!gone[i] && Dist2(px[i], bg) <= BgTol2)
            {
                gone[i] = true;
                queue.Enqueue(i);
            }
        };

        for (int x = 0; x < W; x++) { seed(x, 0); seed(x, H - 1); }
        for (int y = 0; y < H; y++) { seed(0, y); seed(W - 1, y); }

        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            int x = i % W, y = i / W;
            if (x > 0)     seed(x - 1, y);
            if (x < W - 1) seed(x + 1, y);
            if (y > 0)     seed(x, y - 1);
            if (y < H - 1) seed(x, y + 1);
        }

        // Two passes to shave the semi-green halo off anti-aliased edges.
        // The black outline (distance ~104) survives the 95 cut-off.
        for (int pass = 0; pass < 2; pass++)
        {
            var extra = new List<int>();
            for (int i = 0; i < px.Length; i++)
            {
                if (gone[i]) continue;
                int x = i % W, y = i / W;
                bool edge =
                    (x > 0     && gone[i - 1]) ||
                    (x < W - 1 && gone[i + 1]) ||
                    (y > 0     && gone[i - W]) ||
                    (y < H - 1 && gone[i + W]);
                if (edge && Dist2(px[i], bg) < FringeTol2) extra.Add(i);
            }
            if (extra.Count == 0) break;
            foreach (int i in extra) gone[i] = true;
        }

        for (int i = 0; i < px.Length; i++)
        {
            if (gone[i]) { Color32 c = px[i]; c.a = 0; px[i] = c; }
        }
    }

    static int Dist2(Color32 a, Color32 b)
    {
        int r = a.r - b.r, g = a.g - b.g, bl = a.b - b.b;
        return r * r + g * g + bl * bl;
    }

    // ------------------------------------------------------------ measuring
    static List<List<Frame>> Measure(Color32[] px, int W, int H, out float ppu)
    {
        ppu = 100f;
        var rows = new List<List<Frame>>();

        // Row ink projection (any pixel that is still opaque).
        var rowInk = new int[H];
        for (int y = 0; y < H; y++)
        {
            int n = 0, o = y * W;
            for (int x = 0; x < W; x++) if (px[o + x].a > 0) n++;
            rowInk[y] = n;
        }

        // --- row bands (HURT + DIE can merge into one band) ---
        var bands = new List<Vector2Int>();          // x = y0, y = y1
        int start = -1, gap = 0;
        for (int y = 0; y < H; y++)
        {
            if (rowInk[y] > 0) { if (start < 0) start = y; gap = 0; }
            else if (start >= 0)
            {
                gap++;
                if (gap > BandGapRows)
                {
                    bands.Add(new Vector2Int(start, y - gap));
                    start = -1;
                    gap = 0;
                }
            }
        }
        if (start >= 0) bands.Add(new Vector2Int(start, H - 1));

        foreach (var band in bands)
        {
            // Label zone = first column run of the band (all labels start
            // at the far left, frames always follow after a wide gap).
            List<Run> bandRuns = ColumnRuns(px, W, band.x, band.y);
            if (bandRuns.Count == 0) continue;
            int labelX1 = bandRuns[0].x1;
            int frameX0 = labelX1 + 10;

            // Sub rows: HURT and DIE sit in the same band but are separated
            // by an empty scanline in the frames area.
            List<Vector2Int> subs = RowSegments(px, W, frameX0, band.x, band.y);
            foreach (var sub in subs)
            {
                var row = new List<Frame>();
                foreach (Run run in ColumnRuns(px, W, sub.x, sub.y))
                {
                    if (run.x1 <= labelX1) continue;   // that is the label

                    // Ink extent of this frame inside its sub row.
                    int y0 = -1, y1 = -1;
                    for (int y = sub.x; y <= sub.y; y++)
                    {
                        bool has = false;
                        for (int x = run.x0; x <= run.x1 && !has; x++)
                            if (px[y * W + x].a > 0) has = true;
                        if (has) { if (y0 < 0) y0 = y; y1 = y; }
                    }
                    if (y0 < 0) continue;
                    row.Add(new Frame { x0 = run.x0, y0 = y0, x1 = run.x1, y1 = y1 });
                }
                if (row.Count > 0) rows.Add(row);
            }
        }

        // PPU from the tallest standing frame so the hero ends up 0.9 units
        // tall - exactly like the old sheets and the BoxCollider2D.
        int maxH = 0;
        for (int r = 0; r < rows.Count && r < 3; r++)
            foreach (Frame f in rows[r])
            {
                int h = f.y1 - f.y0 + 1;
                if (h > maxH) maxH = h;
            }
        if (maxH > 0) ppu = maxH / HeroHeight;

        return rows;
    }

    static bool Validate(List<List<Frame>> rows)
    {
        var log = new System.Text.StringBuilder();
        log.AppendLine("[HeroAnimApplier] detected " + rows.Count + " rows:");
        for (int i = 0; i < rows.Count; i++)
            log.AppendLine("  " + (i < RowNames.Length ? RowNames[i] : "?" ) +
                           ": " + rows[i].Count + " frames");

        bool ok = rows.Count == RowNames.Length;
        if (ok)
            for (int i = 0; i < RowNames.Length; i++)
                if (rows[i].Count != FrameCounts[i]) ok = false;

        if (ok) { Debug.Log(log.ToString()); return true; }

        Debug.LogError(log.ToString());
        EditorUtility.DisplayDialog("Apply Hero Anim Sheet",
            "Frame detection did not match the expected sheet:\n\n" +
            log + "\nNothing was changed. Send me this message.", "OK");
        return false;
    }

    static int CountFrames(List<List<Frame>> rows)
    {
        int n = 0;
        foreach (var r in rows) n += r.Count;
        return n;
    }

    static List<Run> ColumnRuns(Color32[] px, int W, int y0, int y1)
    {
        var runs = new List<Run>();
        int s = -1, g = 0;
        for (int x = 0; x < W; x++)
        {
            bool has = false;
            for (int y = y0; y <= y1 && !has; y++)
                if (px[y * W + x].a > 0) has = true;

            if (has) { if (s < 0) s = x; g = 0; }
            else if (s >= 0)
            {
                g++;
                if (g > ColumnGap)
                {
                    runs.Add(new Run { x0 = s, x1 = x - g });
                    s = -1;
                    g = 0;
                }
            }
        }
        if (s >= 0) runs.Add(new Run { x0 = s, x1 = W - 1 });
        return runs;
    }

    static List<Vector2Int> RowSegments(Color32[] px, int W, int frameX0, int y0, int y1)
    {
        var segs = new List<Vector2Int>();
        int s = -1, g = 0;
        for (int y = y0; y <= y1; y++)
        {
            bool has = false;
            for (int x = frameX0; x < W && !has; x++)
                if (px[y * W + x].a > 0) has = true;

            if (has) { if (s < 0) s = y; g = 0; }
            else if (s >= 0)
            {
                g++;
                if (g > SubRowGap)
                {
                    segs.Add(new Vector2Int(s, y - g));
                    s = -1;
                    g = 0;
                }
            }
        }
        if (s >= 0) segs.Add(new Vector2Int(s, y1));
        return segs;
    }

    // -------------------------------------------------------------- slicing
    static void Slice(string path, int W, int H, float ppu, List<List<Frame>> rows)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
            throw new System.Exception("Texture importer for " + path + " not found.");

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = ppu;
        importer.filterMode = FilterMode.Point;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.alphaIsTransparency = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.maxTextureSize = 4096;

        var rects = new List<SpriteRect>();
        for (int r = 0; r < rows.Count; r++)
        {
            for (int f = 0; f < rows[r].Count; f++)
            {
                Frame fr = rows[r][f];
                int w = fr.x1 - fr.x0 + 1;
                int h = fr.y1 - fr.y0 + 1;
                rects.Add(new SpriteRect
                {
                    name = RowNames[r] + "_" + f,
                    // top-down -> Unity bottom-left origin
                    rect = new Rect(fr.x0, H - (fr.y0 + h), w, h),
                    alignment = SpriteAlignment.Custom,
                    pivot = new Vector2(0.5f, 0f)   // bottom-centre = feet
                });
            }
        }

        // Modern sprite-rect API (TextureImporter.spritesheet is gone in Unity 6).
        var factories = new SpriteDataProviderFactories();
        factories.Init();
        ISpriteEditorDataProvider provider =
            factories.GetSpriteEditorDataProviderFromObject(importer);
        provider.InitSpriteEditorDataProvider();
        provider.SetSpriteRects(rects.ToArray());
        provider.Apply();

        importer.SaveAndReimport();
    }

    // ----------------------------------------------------------- animator
    /// <summary>Idle &lt;-&gt; Move &lt;-&gt; Run links driven by the Speed float.</summary>
    static void SpeedLink(AnimatorState from, AnimatorState to, AnimatorConditionMode mode, float threshold)
    {
        AnimatorStateTransition t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration = 0.15f;                 // short crossfade keeps the poses smooth
        t.AddCondition(mode, threshold, "Speed");
    }

    /// <summary>Pressing a trigger key jumps out of locomotion into an attack.</summary>
    static void AttackFrom(AnimatorState from, AnimatorState to, string trigger)
    {
        AnimatorStateTransition t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration = 0.05f;
        t.AddCondition(AnimatorConditionMode.If, 0f, trigger);
    }

    /// <summary>
    /// After the clip ends, go to whichever locomotion state matches the
    /// current speed. Mecanim checks a state's transitions in order, so the
    /// condition-less walking transition is added last as the fallback.
    /// </summary>
    static void BackToLocomotion(AnimatorState from, AnimatorState idle, AnimatorState move, AnimatorState run)
    {
        AnimatorStateTransition t = from.AddTransition(idle);
        t.hasExitTime = true; t.exitTime = 1f; t.duration = 0.1f;
        t.AddCondition(AnimatorConditionMode.Less, StopThreshold, "Speed");

        t = from.AddTransition(run);
        t.hasExitTime = true; t.exitTime = 1f; t.duration = 0.1f;
        t.AddCondition(AnimatorConditionMode.Greater, RunThreshold, "Speed");

        t = from.AddTransition(move);       // fallback: walking
        t.hasExitTime = true; t.exitTime = 1f; t.duration = 0.1f;
    }
}

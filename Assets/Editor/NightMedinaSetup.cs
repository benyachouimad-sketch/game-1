using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// One-click "Night Medina" lighting for the scene.
// Safe to re-run: it updates existing objects instead of duplicating them.
public static class NightMedinaSetup
{
    const string ProfilePath = "Assets/Settings/NightVolumeProfile.asset";

    static readonly Color NightBlue      = new Color(0.215f, 0.280f, 0.430f); // #37486E global light (a touch brighter)
    static readonly Color SkyBlue        = new Color(0.078f, 0.106f, 0.200f); // #141B33 camera sky
    static readonly Color HeroWarm       = new Color(1.000f, 0.890f, 0.760f); // #FFE3C2 soft candle tone
    static readonly Color LanternOrange  = new Color(1.000f, 0.780f, 0.560f); // #FFC78F muted amber, not pure orange

    [MenuItem("Tools/Pixel 2D/Apply Night Medina Lighting")]
    public static void Apply()
    {
        int[] allLayers = SortingLayer.layers.Select(l => l.id).ToArray();

        // --- 1. Global light -> night blue ----------------------------------
        Light2D global = Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(l => l.lightType == Light2D.LightType.Global);
        if (global == null)
        {
            global = new GameObject("Global Light 2D").AddComponent<Light2D>();
            global.lightType = Light2D.LightType.Global;
        }
        global.color = NightBlue;
        global.intensity = 1f;
        global.targetSortingLayers = allLayers;

        // --- 2. Hero glow (child of Player, follows automatically) ----------
        var player = GameObject.Find("Player");
        if (player == null)
        {
            Debug.LogWarning("[NightMedina] No object named 'Player' found - hero glow skipped.");
        }
        else
        {
            Transform existing = player.transform.Find("Hero Glow");
            GameObject glowGo = existing != null
                ? existing.gameObject
                : new GameObject("Hero Glow");
            if (existing == null) glowGo.transform.SetParent(player.transform, false);
            glowGo.transform.localPosition = Vector3.zero;

            var l = glowGo.GetComponent<Light2D>() ?? glowGo.AddComponent<Light2D>();
            ConfigurePoint(l, HeroWarm, 0.15f, 0.1f, 4.5f, allLayers);
        }

        // --- 3. Lanterns (drag them into place afterwards) ------------------
        Transform lanternRootT = GameObject.Find("Lanterns")?.transform;
        GameObject lanternRoot = lanternRootT != null
            ? lanternRootT.gameObject
            : new GameObject("Lanterns");

        Vector3[] spots =
        {
            new Vector3(5f, 2.5f, 0f),
            new Vector3(15f, 3.5f, 0f),
            new Vector3(25f, 2.5f, 0f),
        };
        for (int i = 0; i < spots.Length; i++)
        {
            string name = "Lantern " + (i + 1);
            Transform t = lanternRoot.transform.Find(name);
            GameObject go = t != null ? t.gameObject : new GameObject(name);
            if (t == null) go.transform.SetParent(lanternRoot.transform, false);
            go.transform.position = spots[i];

            var l = go.GetComponent<Light2D>() ?? go.AddComponent<Light2D>();
            ConfigurePoint(l, LanternOrange, 0.3f, 0.2f, 6f, allLayers);
        }

        // --- 4. Camera: night sky + enable post-processing ------------------
        var cam = Camera.main;
        if (cam != null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = SkyBlue;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        }
        else
        {
            Debug.LogWarning("[NightMedina] No MainCamera found - sky/post skipped.");
        }

        // --- 5. Global Volume: Bloom + Vignette ------------------------------
        Transform volT = GameObject.Find("Night Volume")?.transform;
        GameObject volGo = volT != null ? volT.gameObject : new GameObject("Night Volume");
        var volume = volGo.GetComponent<Volume>() ?? volGo.AddComponent<Volume>();
        volume.isGlobal = true;

        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ProfilePath);
        }

        if (!profile.TryGet<Bloom>(out var bloom)) bloom = profile.Add<Bloom>();
        bloom.intensity.Override(0.35f);
        bloom.threshold.Override(0.9f);
        bloom.scatter.Override(0.55f);

        if (!profile.TryGet<Vignette>(out var vignette)) vignette = profile.Add<Vignette>();
        vignette.intensity.Override(0.25f);
        vignette.smoothness.Override(0.4f);

        EditorUtility.SetDirty(profile);
        volume.sharedProfile = profile;

        // --- Save ------------------------------------------------------------
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();

        Debug.Log("[NightMedina] Night lighting applied: night-blue global light, hero glow, " +
                  "3 lanterns, night sky, bloom + vignette. Save the scene (Ctrl+S) and press Play.");
    }

    // "Spot" in the inspector = the circular Point light (LightType.Point).
    static void ConfigurePoint(Light2D l, Color color, float intensity,
        float innerRadius, float outerRadius, int[] layers)
    {
        l.lightType = Light2D.LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.blendStyleIndex = 1;   // 0 = Multiply, 1 = Additive (Renderer2D order)
        l.pointLightInnerAngle = 360f;  // full circle, not a cone
        l.pointLightOuterAngle = 360f;
        l.pointLightInnerRadius = innerRadius;
        l.pointLightOuterRadius = outerRadius;
        l.targetSortingLayers = layers; // default is empty = light affects nothing
    }
}

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click player setup:  Tools > Pixel 2D > Create Player
///
/// Builds the Player GameObject with the sprite, collider and physics settings
/// already correct, so nothing has to be typed into the Inspector by hand.
/// Safe to run repeatedly - it reuses an existing "Player" object.
/// </summary>
public static class PlayerCreator
{
    const string MenuPath = "Tools/Pixel 2D/Create Player";
    const string IdleTexturePath = "Assets/Sprites/hero_idle.png";

    // ---- measured from hero_idle.png --------------------------------------
    // Cells are 512px at PPU 512 -> 1 Unity unit per cell, pivot bottom-centre.
    // Opaque art inside cell 0: columns 151..344, rows 35..492 (top-down).
    //   width  = 194/512 = 0.379 units
    //   height = 458/512 = 0.895 units
    //   centre x = ((151+345)/2 - 255.5)/512 = -8/512
    //   centre y = ((512-35) + (512-493)) / 2 / 512 = 248/512
    // Collider bottom therefore lands exactly on the drawn feet.
    // ----------------------------------------------------------------------
    const float ColliderWidth = 194f / 512f;
    const float ColliderHeight = 458f / 512f;
    const float ColliderOffsetX = -8f / 512f;
    const float ColliderOffsetY = 248f / 512f;

    const float StartX = 0f;
    const float StartY = -2.5f;   // top surface of the existing "Ground" object

    [MenuItem(MenuPath)]
    public static void CreatePlayer()
    {
        Sprite idle0 = FindSprite(IdleTexturePath, "Idle_0");
        if (idle0 == null)
        {
            EditorUtility.DisplayDialog("Create Player",
                "Could not find the sprite 'Idle_0' in:\n" + IdleTexturePath +
                "\n\nRun Tools > Pixel 2D > Slice Hero Sprite Sheets first, then try again.",
                "OK");
            return;
        }

        GameObject player = GameObject.Find("Player");
        if (player == null)
        {
            player = new GameObject("Player");
            Undo.RegisterCreatedObjectUndo(player, "Create Player");
        }

        player.transform.position = new Vector3(StartX, StartY, 0f);
        player.transform.localScale = Vector3.one;
        player.transform.rotation = Quaternion.identity;

        // --- SpriteRenderer -------------------------------------------------
        SpriteRenderer sr = player.GetComponent<SpriteRenderer>();
        if (sr == null) sr = Undo.AddComponent<SpriteRenderer>(player);
        sr.sprite = idle0;
        sr.sortingLayerName = "Default";
        sr.sortingOrder = 10;              // draws in front of ground/props
        sr.flipX = false;

        // --- Rigidbody2D ----------------------------------------------------
        Rigidbody2D rb = player.GetComponent<Rigidbody2D>();
        if (rb == null) rb = Undo.AddComponent<Rigidbody2D>(player);
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.freezeRotation = true;
        rb.constraints = RigidbodyConstraints2D.FreezeRotation;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        float baseGravity = Mathf.Abs(Physics2D.gravity.y);
        rb.gravityScale = baseGravity > 0.0001f ? 30f / baseGravity : 3f;

        // --- BoxCollider2D --------------------------------------------------
        BoxCollider2D col = player.GetComponent<BoxCollider2D>();
        if (col == null) col = Undo.AddComponent<BoxCollider2D>(player);
        col.size = new Vector2(ColliderWidth, ColliderHeight);
        col.offset = new Vector2(ColliderOffsetX, ColliderOffsetY);
        col.isTrigger = false;

        // --- Controller -----------------------------------------------------
        PlayerController controller = player.GetComponent<PlayerController>();
        if (controller == null) controller = Undo.AddComponent<PlayerController>(player);

        Selection.activeGameObject = player;
        if (!Application.isPlaying)
            EditorSceneManager.MarkSceneDirty(player.scene);

        Debug.Log("[PlayerCreator] Player ready at (" + StartX + ", " + StartY + "). " +
                  "Collider " + ColliderWidth.ToString("0.000") + " x " +
                  ColliderHeight.ToString("0.000") + " units, fitted to the drawn feet. " +
                  "Press Play, then use A/D to walk, Shift to run, Space to jump.");

        EditorUtility.DisplayDialog("Player created",
            "Player added at (0, -2.5), standing on the Ground.\n\n" +
            "Press the Play button (top centre) and try:\n\n" +
            "  A / D or Left / Right   walk\n" +
            "  Left Shift              run\n" +
            "  Space / W               jump",
            "OK");
    }

    static Sprite FindSprite(string texturePath, string spriteName)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(texturePath);
        if (assets == null) return null;

        for (int i = 0; i < assets.Length; i++)
        {
            Sprite s = assets[i] as Sprite;
            if (s != null && s.name == spriteName) return s;
        }
        return null;
    }
}

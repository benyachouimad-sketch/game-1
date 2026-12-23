using UnityEngine;

/// <summary>
/// Infinite horizontal parallax for one background strip.
///
/// Built by Tools > Pixel 2D > Build Casablanca Backdrop: the parent object
/// holds 4 side-by-side copies of the strip. This script slides the whole
/// row at "factor" times the camera speed and re-wraps the copies around
/// the camera, so the background is never exhausted no matter how far the
/// level extends. factor 0 = frozen, 1 = moves with the world.
/// </summary>
public class ParallaxLayer : MonoBehaviour
{
    [SerializeField] private float factor = 0.5f;

    private Transform[] copies;
    private float width;
    private Camera cam;

    public void SetUp(float layerFactor)
    {
        factor = layerFactor;
        copies = null;
    }

    private void LateUpdate()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        if (copies == null && !Cache()) return;

        float camX = cam.transform.position.x;
        float half = cam.orthographicSize * cam.aspect + 1f;   // visible half width + margin
        float parentX = camX * factor;

        // Slide the parent at parallax speed...
        Vector3 pos = transform.position;
        pos.x = parentX;
        transform.position = pos;

        // ...then wrap the copies so one always covers the visible area.
        float first = Mathf.Floor((camX - half - parentX) / width);
        for (int i = 0; i < copies.Length; i++)
        {
            Vector3 p = copies[i].localPosition;
            p.x = (first + i) * width;
            copies[i].localPosition = p;
        }
    }

    private bool Cache()
    {
        var list = new System.Collections.Generic.List<Transform>();
        width = 0f;
        foreach (Transform c in transform)
        {
            SpriteRenderer r = c.GetComponent<SpriteRenderer>();
            if (r == null || r.sprite == null) continue;
            list.Add(c);
            if (width <= 0f) width = r.sprite.bounds.size.x * c.lossyScale.x;
        }
        if (list.Count == 0 || width <= 0f) return false;
        copies = list.ToArray();
        return true;
    }
}

using UnityEngine;

/// <summary>
/// Keeps the camera locked on the player.
///
/// - Smooth follow with a small damping (no jitter on single-frame moves)
/// - Keeps the camera's Z and orthographic size untouched
/// - Optional Y follow: level is flat, so by default the camera only
///   tracks horizontally and keeps its height (background stays aligned)
/// </summary>
public class CameraFollow : MonoBehaviour
{
    [Header("Target")]
    public Transform target;              // assign the Player; auto-finds it if empty

    [Header("Follow")]
    public bool followY = false;          // flat level: only track sideways
    public float smoothTime = 0.15f;      // seconds to catch up (0 = snap)

    [Header("Optional X limits")]
    public bool clampX = false;           // turn on once you set the level bounds
    public float minX = -10f;
    public float maxX = 40f;

    private Vector3 velocity = Vector3.zero;

    private void Start()
    {
        if (target == null)
        {
            GameObject player = GameObject.Find("Player");
            if (player != null) target = player.transform;
        }
        // snap to the target immediately so there is no opening swoop
        if (target != null)
        {
            Vector3 p = transform.position;
            p.x = target.position.x;
            if (followY) p.y = target.position.y;
            transform.position = p;
        }
    }

    private void LateUpdate()
    {
        if (target == null) return;

        Vector3 desired = transform.position;
        desired.x = target.position.x;
        if (followY) desired.y = target.position.y;
        desired.z = transform.position.z;   // never touch Z (stays at -10)

        if (clampX) desired.x = Mathf.Clamp(desired.x, minX, maxX);

        if (smoothTime <= 0f)
        {
            transform.position = desired;
        }
        else
        {
            transform.position = Vector3.SmoothDamp(
                transform.position, desired, ref velocity, smoothTime);
        }
    }
}

using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Displays an arrow in the VR passthrough view that always points toward the drone.
///
/// When the drone is inside the field of view the arrow is placed at the drone's
/// projected canvas position.  When the drone is outside the FOV the arrow is
/// clamped to the edge of the canvas so the user can still see where to look.
///
/// ── Unity Setup ──────────────────────────────────────────────────────────────
///  1. Create a Canvas (GameObject → UI → Canvas).
///     • Render Mode  : World Space
///     • Width/Height : e.g. 1.6 × 0.9  (metres, not pixels – scale to taste)
///     • Event Camera : your VR camera (CenterEyeAnchor)
///  2. Make the Canvas a child of the VR camera (CenterEyeAnchor) so it tracks
///     the headset.  Set its local position to (0, 0, 2) so it sits 2 m in front.
///     Reset local rotation and set local scale to (1, 1, 1).
///  3. Inside the Canvas create an Image (the arrow):
///     • Assign an arrow sprite (a simple triangle / chevron works well).
///     • Set Anchor to Middle-Center and Pivot to (0.5, 0.5).
///     • Size: e.g. 0.08 × 0.08 (metres).
///  4. Add this script to the Canvas GameObject.
///  5. In the Inspector wire up:
///     • Drone Transform : the drone's droneRoot transform
///     • Vr Camera       : Camera.main / CenterEyeAnchor camera
///     • Arrow Rect      : the arrow Image's RectTransform
///     • Canvas Rect     : this Canvas's RectTransform
/// ─────────────────────────────────────────────────────────────────────────────
/// </summary>
public class SC_DroneIndicator : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The drone's root Transform (droneRoot in AS_DroneMovements)")]
    public Transform droneTransform;

    [Tooltip("The VR camera (usually Camera.main / CenterEyeAnchor)")]
    public Camera vrCamera;

    [Tooltip("RectTransform of the arrow Image inside the canvas")]
    public RectTransform arrowRect;

    [Tooltip("RectTransform of this canvas")]
    public RectTransform canvasRect;

    [Header("Settings")]
    [Tooltip("Distance (in canvas units) to keep the arrow from the canvas edge when off-screen")]
    public float edgePadding = 0.06f;

    [Tooltip("When enabled the indicator is only visible while the drone is in the air")]
    public bool onlyWhileInAir = true;

    // ── cached references ────────────────────────────────────────────────────
    private SC_DroneState droneState;

    // ── Unity lifecycle ──────────────────────────────────────────────────────
    void Start()
    {
        if (droneTransform != null)
            droneState = droneTransform.GetComponentInChildren<SC_DroneState>();

        if (vrCamera == null)
            vrCamera = Camera.main;
    }

    void LateUpdate()
    {
        if (droneTransform == null || vrCamera == null || arrowRect == null || canvasRect == null)
            return;

        // ── Visibility gating ────────────────────────────────────────────────
        bool shouldShow = true;
        if (onlyWhileInAir && droneState != null && !droneState.inAir)
            shouldShow = false;

        arrowRect.gameObject.SetActive(shouldShow);
        if (!shouldShow) return;

        // ── World-space direction camera → drone ─────────────────────────────
        Vector3 worldDir = droneTransform.position - vrCamera.transform.position;

        // Project onto camera's local axes
        float right   = Vector3.Dot(worldDir, vrCamera.transform.right);
        float up      = Vector3.Dot(worldDir, vrCamera.transform.up);
        float forward = Vector3.Dot(worldDir, vrCamera.transform.forward);

        // ── Rotate arrow to point toward drone ───────────────────────────────
        // Atan2(right, up) gives 0° pointing up and rotates clockwise for right
        float angle = Mathf.Atan2(right, up) * Mathf.Rad2Deg;
        arrowRect.localRotation = Quaternion.Euler(0f, 0f, -angle);

        // ── Position arrow ───────────────────────────────────────────────────
        Vector3 viewportPos = vrCamera.WorldToViewportPoint(droneTransform.position);
        bool inFront = forward > 0f;
        bool inFOV   = inFront
                       && viewportPos.x >= 0f && viewportPos.x <= 1f
                       && viewportPos.y >= 0f && viewportPos.y <= 1f;

        Vector2 canvasSize = canvasRect.sizeDelta;
        Vector2 halfCanvas = canvasSize * 0.5f;

        if (inFOV)
        {
            // Place arrow directly at the drone's projected screen position
            arrowRect.anchoredPosition = new Vector2(
                (viewportPos.x - 0.5f) * canvasSize.x,
                (viewportPos.y - 0.5f) * canvasSize.y
            );
        }
        else
        {
            // Clamp to the canvas edge
            Vector2 dir2D = new Vector2(right, up);
            if (!inFront) dir2D = -dir2D;   // Flip direction when drone is behind

            if (dir2D.sqrMagnitude < 0.0001f) dir2D = Vector2.up;
            dir2D.Normalize();

            // Find the scale that places the point exactly on the nearest edge
            Vector2 bounded = halfCanvas - Vector2.one * edgePadding;
            float sx = bounded.x / Mathf.Abs(dir2D.x);
            float sy = bounded.y / Mathf.Abs(dir2D.y);
            float s  = Mathf.Min(sx, sy);

            arrowRect.anchoredPosition = dir2D * s;
        }
    }
}

// ---- SC_DistanceIndicator ----
// Displays a colour-coded distance bar (+ numeric label) beside the drone,
// billboarded so it always faces the headset camera.
//
// Unity setup:
//   1. Create an empty GameObject "DistanceIndicator" anywhere in the scene hierarchy.
//   2. Attach this script to it.
//   3. Add a child Canvas → set Render Mode to "World Space".
//      Suggested Canvas size: W=0.5, H=0.12, Scale=0.002 on all axes.
//   4. Inside the Canvas add a Slider:
//        - Delete the Handle Slide Area child (we only want the fill).
//        - Assign it to the distanceSlider field below.
//        - The fill colour is driven by this script (green → red).
//   5. Optionally add a UI Text (or TextMeshPro) child for the numeric readout.
//      Assign it to distanceText.
//   6. Drag droneMovements.droneRoot to the droneRoot field.
//   7. Set maxDistance to match SC_RouteController.startDistance (default 5).

using UnityEngine;
using UnityEngine.UI;

public class SC_DistanceIndicator : MonoBehaviour
{
    [Header("References")]
    public Transform droneRoot;   // droneMovements.droneRoot
    public Slider    distanceSlider;
    public Text      distanceText; // optional — leave empty to skip

    [Header("Layout")]
    [Tooltip("Metres to the right of the drone (drone-local space)")]
    public float sideOffset = 0.4f;
    [Tooltip("Metres above the drone centre")]
    public float upOffset   = 0.1f;

    [Header("Range")]
    [Tooltip("Distance at which the bar is full — match SC_RouteController.startDistance")]
    public float maxDistance = 5f;

    // ---- internals ----
    private Camera headset;
    private Image  fillImage;

    static readonly Color colorFar   = Color.green;
    static readonly Color colorClose = Color.red;

    void Start()
    {
        headset = Camera.main;

        // Cache the fill Image so we can recolour it every frame
        if (distanceSlider != null && distanceSlider.fillRect != null)
            fillImage = distanceSlider.fillRect.GetComponent<Image>();
    }

    void Update()
    {
        if (droneRoot == null || headset == null) return;

        // -- Position: follow the drone, offset to its right --
        transform.position = droneRoot.position
                           + droneRoot.right  * sideOffset
                           + Vector3.up       * upOffset;

        // -- Rotation: billboard toward the headset --
        // LookRotation with (indicator → headset) makes the canvas face the user
        Vector3 toHeadset = headset.transform.position - transform.position;
        if (toHeadset != Vector3.zero)
            transform.rotation = Quaternion.LookRotation(toHeadset);

        // -- Distance --
        float dist       = Vector3.Distance(droneRoot.position, headset.transform.position);
        float normalised = Mathf.Clamp01(dist / maxDistance);

        // -- Bar value + colour (green when far, red when close) --
        if (distanceSlider != null)
        {
            distanceSlider.value = normalised;
            if (fillImage != null)
                fillImage.color = Color.Lerp(colorClose, colorFar, normalised);
        }

        // -- Numeric label --
        if (distanceText != null)
            distanceText.text = dist.ToString("F1") + " m";
    }
}

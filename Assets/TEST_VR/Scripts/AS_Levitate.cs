using UnityEngine;

/// <summary>
/// Makes a GameObject levitate with smooth sinusoidal motion.
/// </summary>
public class AS_Levitate : MonoBehaviour
{
    [Tooltip("Height of the up/down floating motion")]
    public float amplitude = 0.25f;     

    [Tooltip("Speed of the floating oscillation (higher = faster)")]
    public float speed = 2f;        

    // Store the object's original position to oscillate around it
    private Vector3 initialPosition;

    // Time.time captured when levitation was enabled; used to phase the
    // oscillation so it always starts at zero offset, preventing the
    // position-teleport glitch that occurred when Sin(Time.time) was non-zero.
    private float phaseOffset;

    /// <summary>
    /// Called when the script/component is enabled.
    /// Captures the GameObject's starting local position as reference point.
    /// </summary>
    void OnEnable()
    {
        initialPosition = transform.localPosition;
        phaseOffset     = Time.time;   // oscillation starts at zero offset this frame
        Debug.Log($"Levitate initialized at position: {initialPosition}");
    }

    private void OnDisable()
    {
         initialPosition = transform.localPosition;
    }

    /// <summary>
    /// Called every frame. Updates the levitation position using sine waves.
    /// Both axes use Sin so the offset is exactly zero on the first frame
    /// after enabling, preventing any visible position jump.
    /// </summary>
    void Update()
    {
        float t = Time.time - phaseOffset;

        // Vertical movement: sine wave starts at 0 → no jump on enable
        float yOffset = Mathf.Sin(t * speed) * amplitude;

        // Horizontal movement: slower sine wave (0.5× speed), 20% amplitude
        // Also starts at 0 to avoid any lateral jump on enable
        float xOffset = Mathf.Sin(t * speed * 0.5f) * (amplitude * 0.2f);

        // Apply offsets only to X and Y axes, keep Z unchanged
        // Uses localPosition to respect parent transforms properly
        transform.localPosition = new Vector3(
            initialPosition.x + xOffset,
            initialPosition.y + yOffset,
            initialPosition.z
        );
    }
}
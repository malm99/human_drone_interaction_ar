using UnityEngine;
using System.Collections;

/// <summary>
/// Controls drone movement behaviors, including takeoff, landing, and propeller animation.
/// Additionally manages sound effects and levitation state based on drone status.
/// </summary>
public class AS_DroneMovements : MonoBehaviour
{
    // Animator controlling drone animations
    private Animator animator;

    // Movement speed of the drone (in meters per second)
    public float speed = 5f * 0.089f;

    // Drone and its parts
    public GameObject drone;
    public GameObject[] propellers;
    public GameObject droneRoot;

    // Drone state and levitation control
    private SC_DroneState droneState;
    private AS_Levitate levitate;
    [HideInInspector] public bool levitateAllowed = true;
    [HideInInspector] public bool endAnimTriggered = false;

    // Audio management
    public AudioSource audioSource;
    public AudioSource backgroundSource;
    public AudioClip[] audioClips;

    /// <summary>
    /// Initializes components and references.
    /// </summary>
    void Start()
    {
        animator = drone.GetComponent<Animator>();
        droneState = drone.GetComponent<SC_DroneState>();
        levitate = drone.GetComponentInParent<AS_Levitate>();
    }

    /// <summary>
    /// Handles keyboard input for controlling the drone and updates levitation state.
    /// </summary>
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.T))
        {
            TakeOff();
        }
        if (Input.GetKeyDown(KeyCode.L))
        {
            StartCoroutine(LandToSurface());
        }

        if (Input.GetKeyDown(KeyCode.W))
        {
            StartCoroutine(MoveForward(1));
        }
        if (Input.GetKeyDown(KeyCode.S))
        {
            StartCoroutine(MoveBackward(1));
        }
        if (Input.GetKeyDown(KeyCode.A))
        {
            StartCoroutine(MoveLeft(1));
        }
        if (Input.GetKeyDown(KeyCode.D))
        {
            StartCoroutine(MoveRight(1));
        }        

        if (Input.GetKeyDown(KeyCode.Q))
        {
            StartCoroutine(RotateSmoothly(-90,1));
        }
        if (Input.GetKeyDown(KeyCode.E))
        {
            StartCoroutine(RotateSmoothly(90, 1));
        }
        if (Input.GetKeyDown(KeyCode.Z))
        {
            StartCoroutine(MoveUp(1));
        }
        if (Input.GetKeyDown(KeyCode.X))
        {
            StartCoroutine(MoveDown(1));
        }

        // Levitate only when airborne, idle, and not paused after a B-stop
        levitate.enabled = levitateAllowed && droneState.inAir && !droneState.inMovement;

        // Keep background audio running whenever the drone is airborne (moving or hovering).
        // This covers levitation after B is pressed, and acts as a safety net if audio
        // stopped for any other reason while the drone is still in the air.
        if (droneState.inAir && backgroundSource != null && !backgroundSource.isPlaying)
            backgroundSource.Play();
    }

    /// <summary>
    /// Enforces a perfectly level drone body (no pitch or roll) during hover.
    /// Runs after Unity's Animator update each frame, so it overrides any
    /// residual animation pitch that would make the nose point at a user below.
    /// Only active while the drone is in air and not actively moving.
    /// </summary>
    void LateUpdate()
    {
        // Level the body only while actively hovering at a start position
        // (levitateAllowed = true).  After a B-press PauseRoute sets
        // levitateAllowed = false, so this block is skipped and the
        // AT_EndMove backward-tilt animation plays through unobstructed.
        if (droneState != null && droneState.inAir && !droneState.inMovement && levitateAllowed)
        {
            Vector3 le = drone.transform.localEulerAngles;
            drone.transform.localEulerAngles = new Vector3(0f, le.y, 0f);
        }
    }

    private void Forward(float distance)
    {
        StartCoroutine(MoveForward(distance));
    }
    /// <summary>
    /// Public method to initiate backward movement.
    /// </summary>
    private void Backward(float distance)
    {
        StartCoroutine(MoveBackward(distance));
    }
    private void Left(float distance)
    {
        StartCoroutine(MoveLeft(distance));
    }
    private void Right(float distance)
    {
        StartCoroutine(MoveRight(distance));
    }
    /// <summary>
    /// Public method to initiate smooth rotation.
    /// </summary>
    private void Rotate(float angleDegrees, float durationSeconds)
    {
        StartCoroutine(RotateSmoothly(angleDegrees, durationSeconds));
    }

    /// <summary>
    /// Triggers takeoff animation and plays takeoff sound.
    /// </summary>
    public void TakeOff()
    {
        if (!droneState.inAir)
        {
            animator.SetTrigger("AT_TakeOff");

            if (audioClips != null && audioSource != null)
            {
                audioSource.clip = audioClips[0];
                audioSource.loop = false;
                audioSource.Play();
            }
        }
    }
    private void ActivateBackGroundSound()
    {
        if (audioClips.Length > 1 && audioClips[1] != null && backgroundSource != null)
        {
            backgroundSource.clip = audioClips[1];
            backgroundSource.loop = true;
            backgroundSource.Play();
        }
    }
    /// <summary>
    /// Activates the propeller spinning animation.
    /// </summary>
    public void ActivatePropellers()
    {
        foreach (GameObject propeller in propellers)
        {
            propeller.GetComponent<Animator>().SetTrigger("AT_TurnOn");
        }
    }
    /// <summary>
    /// Deactivates the propeller spinning animation.
    /// </summary>
    public void DeactivatePropellers()
    {
        foreach (GameObject propeller in propellers)
        {
            propeller.GetComponent<Animator>().SetTrigger("AT_TurnOff");
        }
    }

    // Instantly stops propeller animations without playing the wind-down.
    // Use this on teleport/reset; use DeactivatePropellers() only for physical landings.
    public void ResetPropellers()
    {
        foreach (GameObject propeller in propellers)
        {
            propeller.GetComponent<Animator>().Rebind();
        }
    }

    /// <summary>
    /// Triggers the start movement animation on the drone.
    /// </summary>
    private void StartMovement(string direction)
    {
        if (direction.Equals("Forward")) { drone.GetComponent<Animator>().SetTrigger("AT_StartMove_FORWARD"); }
        if (direction.Equals("Back")) { drone.GetComponent<Animator>().SetTrigger("AT_StartMove_BACK"); }
        if (direction.Equals("Left")) { drone.GetComponent<Animator>().SetTrigger("AT_StartMove_LEFT"); }
        if (direction.Equals("Right")) { drone.GetComponent<Animator>().SetTrigger("AT_StartMove_RIGHT"); }
    }

    /// <summary>
    /// Moves the drone forward with smooth easing and intelligent end animation timing.
    /// Automatically triggers end animation based on distance traveled.
    /// </summary>
    /// <param name="distance">Distance to move forward in meters</param>
    public IEnumerator MoveForward(float distance)
    {
        if (droneState.inAir)
        {
            yield return new WaitForSeconds(Random.Range(1f, 2f));
            droneState.checkInMovement();

            Vector3 startPos = droneRoot.transform.position;
            Vector3 endPos = startPos + droneRoot.transform.forward * distance;
            float travelTime = distance / speed;
            float t = 0f;

            StartMovement("Forward");

            bool triggerEndAnim = false;
            float endAnimSpeed = 1f;

            while (t < travelTime)
            {
                t += Time.deltaTime;
                float progress = t / travelTime;
                float easedProgress = Mathf.SmoothStep(0, 1, progress);

                // Trigger end animation at 80% progress for long distances
                if (!triggerEndAnim && progress >= 0.8f)
                {
                    animator.speed = endAnimSpeed;
                    animator.SetTrigger("AT_EndMove");
                    triggerEndAnim = true;
                    endAnimTriggered = true;
                }
                // For short distances (< 8 * 0.089m), trigger at 20% progress
                if (!triggerEndAnim && progress >= 0.2f && distance < 8 * 0.089f)
                {
                    animator.speed = endAnimSpeed;
                    animator.SetTrigger("AT_EndMove");
                    triggerEndAnim = true;
                    endAnimTriggered = true;
                }
                // For medium distances (8-12 * 0.089m), trigger at 60% progress
                if (!triggerEndAnim && progress >= 0.6f && distance < 12 * 0.089f && distance > 8 * 0.089f)
                {
                    animator.speed = endAnimSpeed;
                    animator.SetTrigger("AT_EndMove");
                    triggerEndAnim = true;
                    endAnimTriggered = true;
                }

                droneRoot.transform.position = Vector3.Lerp(startPos, endPos, easedProgress);
                yield return null;
            }
            droneState.uncheckInMovement();
            yield return new WaitForSeconds(Random.Range(2f, 3f));
        }
    }
    public IEnumerator MoveBackward(float distance)
    {
        if (droneState.inAir)
        {
            yield return new WaitForSeconds(Random.Range(1f, 2f));
            droneState.checkInMovement();

            Vector3 startPos = droneRoot.transform.position;
            Vector3 endPos = startPos - droneRoot.transform.forward * distance;  // Cambio clave: - en lugar de +
            float travelTime = distance / speed;
            float t = 0f;

            StartMovement("Back");

            bool triggerEndAnim = false;
            float endAnimSpeed = 1f;

            while (t < travelTime)
            {
                t += Time.deltaTime;
                float progress = t / travelTime;
                float easedProgress = Mathf.SmoothStep(0, 1, progress);

                // Trigger end animation at 80% progress for long distances
                if (!triggerEndAnim && progress >= 0.8f)
                {
                    animator.speed = endAnimSpeed;
                    animator.SetTrigger("AT_EndMove");
                    triggerEndAnim = true;
                }
                // For short distances (< 8 * 0.089m), trigger at 20% progress
                if (!triggerEndAnim && progress >= 0.2f && distance < 8 * 0.089f)
                {
                    animator.speed = endAnimSpeed;
                    animator.SetTrigger("AT_EndMove");
                    triggerEndAnim = true;
                }
                // For medium distances (8-12 * 0.089m), trigger at 60% progress
                if (!triggerEndAnim && progress >= 0.6f && distance < 12 * 0.089f && distance > 8 * 0.089f)
                {
                    animator.speed = endAnimSpeed;
                    animator.SetTrigger("AT_EndMove");
                    triggerEndAnim = true;
                }

                droneRoot.transform.position = Vector3.Lerp(startPos, endPos, easedProgress);
                yield return null;
            }
            droneState.uncheckInMovement();
            yield return new WaitForSeconds(Random.Range(2f, 3f));
            
        }
    }
    public IEnumerator MoveLeft(float distance)
    {
        if (droneState.inAir)
        {
            yield return new WaitForSeconds(Random.Range(1f, 2f));
            droneState.checkInMovement();

            Vector3 startPos = droneRoot.transform.position;
            Vector3 endPos = startPos - droneRoot.transform.right * distance;  // -right = izquierda
            float travelTime = distance / speed;
            float t = 0f;

            StartMovement("Left");

            bool triggerEndAnim = false;
            float endAnimSpeed = 1f;

            while (t < travelTime)
            {
                t += Time.deltaTime;
                float progress = t / travelTime;
                float easedProgress = Mathf.SmoothStep(0, 1, progress);

                if (!triggerEndAnim && progress >= 0.8f)
                {
                    animator.speed = endAnimSpeed;
                    animator.SetTrigger("AT_EndMove");
                    triggerEndAnim = true;
                }
                if (!triggerEndAnim && progress >= 0.2f && distance < 8 * 0.089f)
                {
                    animator.speed = endAnimSpeed;
                    animator.SetTrigger("AT_EndMove");
                    triggerEndAnim = true;
                }
                if (!triggerEndAnim && progress >= 0.6f && distance < 12 * 0.089f && distance > 8 * 0.089f)
                {
                    animator.speed = endAnimSpeed;
                    animator.SetTrigger("AT_EndMove");
                    triggerEndAnim = true;
                }

                droneRoot.transform.position = Vector3.Lerp(startPos, endPos, easedProgress);
                yield return null;
            }
            droneState.uncheckInMovement();
            yield return new WaitForSeconds(Random.Range(2f, 3f));
            
        }
    }
    public IEnumerator MoveRight(float distance)
    {
        if (droneState.inAir)
        {
            yield return new WaitForSeconds(Random.Range(1f, 2f));
            droneState.checkInMovement();

            Vector3 startPos = droneRoot.transform.position;
            Vector3 endPos = startPos + droneRoot.transform.right * distance;  // +right = derecha
            float travelTime = distance / speed;
            float t = 0f;

            StartMovement("Right");

            bool triggerEndAnim = false;
            float endAnimSpeed = 1f;

            while (t < travelTime)
            {
                t += Time.deltaTime;
                float progress = t / travelTime;
                float easedProgress = Mathf.SmoothStep(0, 1, progress);

                if (!triggerEndAnim && progress >= 0.8f)
                {
                    animator.speed = endAnimSpeed;
                    animator.SetTrigger("AT_EndMove");
                    triggerEndAnim = true;
                }
                if (!triggerEndAnim && progress >= 0.2f && distance < 8 * 0.089f)
                {
                    animator.speed = endAnimSpeed;
                    animator.SetTrigger("AT_EndMove");
                    triggerEndAnim = true;
                }
                if (!triggerEndAnim && progress >= 0.6f && distance < 12 * 0.089f && distance > 8 * 0.089f)
                {
                    animator.speed = endAnimSpeed;
                    animator.SetTrigger("AT_EndMove");
                    triggerEndAnim = true;
                }

                droneRoot.transform.position = Vector3.Lerp(startPos, endPos, easedProgress);
                yield return null;
            }
            droneState.uncheckInMovement();
            yield return new WaitForSeconds(Random.Range(2f, 3f));
            
        }
    }
    public IEnumerator MoveUp(float distance)
    {
        if (droneState.inAir)
        {
            yield return new WaitForSeconds(Random.Range(1f, 2f));
            droneState.checkInMovement();

            Vector3 startPos = droneRoot.transform.position;
            Vector3 endPos = startPos + Vector3.up * distance;
            float travelTime = distance / speed;
            float t = 0f;

            StartMovement("Up");

            bool triggerEndAnim = false;
            float endAnimSpeed = 1f;

            while (t < travelTime)
            {
                t += Time.deltaTime;
                float progress = t / travelTime;
                float easedProgress = Mathf.SmoothStep(0, 1, progress);

                droneRoot.transform.position = Vector3.Lerp(startPos, endPos, easedProgress);
                yield return null;
            }

            droneRoot.transform.position = endPos;
            droneState.uncheckInMovement();
            yield return new WaitForSeconds(Random.Range(0.5f, 1f));
        }
    }
    public IEnumerator MoveDown(float distance)
    {
        if (droneState.inAir)
        {
            yield return new WaitForSeconds(Random.Range(1f, 2f));
            droneState.checkInMovement();

            Vector3 startPos = droneRoot.transform.position;
            Vector3 endPos = startPos - Vector3.up * distance;
            float travelTime = distance / speed;
            float t = 0f;


            while (t < travelTime)
            {
                t += Time.deltaTime;
                float progress = t / travelTime;
                float easedProgress = Mathf.SmoothStep(0, 1, progress);

                droneRoot.transform.position = Vector3.Lerp(startPos, endPos, easedProgress);
                yield return null;
            }

            droneRoot.transform.position = endPos;
            droneState.uncheckInMovement();
            yield return new WaitForSeconds(Random.Range(0.5f, 1f));
        }
    }
    /// <summary>
    /// Rotates the drone smoothly around Y-axis with audio feedback.
    /// Plays rotation sound during movement and hover sound after completion.
    /// </summary>
    /// <param name="angle">Rotation angle in degrees (positive = clockwise)</param>
    /// <param name="duration">Total rotation duration in seconds</param>
    public IEnumerator RotateSmoothly(float angle, float duration)
    {
        if (droneState.inAir)
        {
            droneState.checkInMovement();
            Quaternion initialRotation = droneRoot.transform.rotation;
            Quaternion finalRotation = initialRotation * Quaternion.Euler(0, angle, 0);

            float t = 0f;

            //Play rotation sound
            audioSource.clip = audioClips[2];
            audioSource.loop = false;
            audioSource.Play();

            while (t < duration)
            {
                t += Time.deltaTime;
                float progress = t / duration;
                droneRoot.transform.rotation = Quaternion.Lerp(initialRotation, finalRotation, Mathf.SmoothStep(0, 1, progress));
                yield return null;
            }

            //Switch to hover sound after rotation
            audioSource.clip = audioClips[1];
            audioSource.loop = true;
            audioSource.Play();

            droneRoot.transform.rotation = finalRotation; // Ensure exact final rotation
            droneState.uncheckInMovement();
            yield return new WaitForSeconds(Random.Range(2f, 3f));
        }
    }

    /// <summary>
    /// Improved landing via script
    /// </summary>
    [Header("Landing Physics")]
    [SerializeField] private float landSpeed = 4f; // Aumenta para bajar rápido
    [SerializeField] private float decelDistance = 0.4f; // Desde cuándo decelerar (m)
    public IEnumerator LandToSurface()
    {
        Vector3 groundPos = GetGroundPosition();
        groundPos.y -= 0.17f;

        Debug.Log($"Aterrizando a: {groundPos}, distancia inicial: {Vector3.Distance(transform.position, groundPos):F2}m");

        // Sonidos (tu código)
        if (audioClips.Length > 3 && audioClips[3] != null && audioSource != null)
        {
            audioSource.clip = audioClips[3];
            audioSource.loop = false;
            audioSource.Play();
        }
        if (backgroundSource != null && backgroundSource.isPlaying)
        {
            backgroundSource.Stop();
        }

        // 2. DESCENSO VELOCIDAD CONSTANTE hasta decelDistance
        Vector3 currentPos = transform.position;
        float totalDistance = Mathf.Abs(currentPos.y - groundPos.y); // Solo Y
        float constantDist = Mathf.Max(0f, totalDistance - decelDistance);

        while (constantDist > 0f)
        {
            currentPos.y -= landSpeed * Time.deltaTime;
            constantDist -= landSpeed * Time.deltaTime;
            transform.position = currentPos;
            yield return null;
        }

        // 3. DECELERACIÓN CORREGIDA (frena suave)
        float decelElapsed = 0f;
        float decelDuration = decelDistance / landSpeed;
        Vector3 decelStart = transform.position;
        while (decelElapsed < decelDuration)
        {
            decelElapsed += Time.deltaTime;
            float t = decelElapsed / decelDuration;
            // CORREGIDO: t^2 (lento→rápido NO; ahora cuadrático suave FRENO)
            float smoothT = t * t; // 0→lento, 1→completo (decel natural)
            transform.position = Vector3.Lerp(decelStart, groundPos, smoothT);
            yield return null;
        }

        transform.position = groundPos;

        DeactivatePropellers();
        droneState.uncheckInAir();
        droneState.uncheckInMovement();

        Debug.Log("¡Aterrizado exacto!");
    }

    [Header("Raycast Debug")]
    [SerializeField] private LayerMask groundLayer = 0; // TODO: Cambia a tu Layer "Ground" (ej: 1<<Layer)
    [SerializeField] private float rayDistance = 50f;
    [SerializeField] private Transform rayOrigin; // Arrastra punto bajo el dron (child empty GameObject)
    private Vector3 GetGroundPosition()
    {
        Vector3 origin = (rayOrigin != null ? rayOrigin.position : transform.position);
        Vector3 direction = Vector3.down;

        Debug.Log($"Raycast desde: {origin}, distancia: {rayDistance}, layers: {groundLayer.value}");

        if (Physics.Raycast(origin, direction, out RaycastHit hit, rayDistance, groundLayer))
        {
            Debug.Log($"¡HIT! Suelo en {hit.point}, objeto: {hit.collider.name}, distancia: {hit.distance}m");
            Debug.DrawRay(origin, direction * hit.distance, Color.green, 2f); // Verde = éxito
            return hit.point + Vector3.up * 0.2f; // Offset pies del dron
        }
        else
        {
            Debug.LogWarning("¡NO HIT! Revisa collider, layer o distancia.");
            Debug.DrawRay(origin, direction * rayDistance, Color.red, 2f); // Rojo = fallo
            return transform.position; // Fallback
        }
    }

    /// <summary>
    /// DEPRECATED: Triggers landing animation, stops propellers, and manages landing sound.
    /// </summary>
    private void Land()
    {
        if (droneState.inAir)
        {
            animator.SetTrigger("AT_Landing");
            // Play landing sound if available
            if (audioClips.Length > 3 && audioClips[3] != null && audioSource != null)
            {
                audioSource.clip = audioClips[3];
                audioSource.loop = false;
                audioSource.Play();
            }

            // Stop background audio if active
            if (backgroundSource != null && backgroundSource.isPlaying)
            {
                backgroundSource.Stop();
            }
        }
    }
}

// ------ Sequential trajectory list: 30°–150° horizontal (30° steps), 0°/15°/30° vertical ----

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SC_RouteController : MonoBehaviour
{
    [Header("Drone References")]
    public AS_DroneMovements droneMovements;
    public SC_DroneState droneState;

    [Header("Data Logging")]
    public SC_DataLogger dataLogger;

    [Header("Flight Settings")]
    public float startDistance = 2.65f;

    [Header("Takeoff Settings")]
    [Tooltip("User's height in centimetres. The drone spawns at floor level: (userHeightCm − 11.5 cm eye-offset) below the camera.")]
    public float userHeightCm = 180f;
    [Tooltip("Horizontal distance in metres in front of the user where the drone spawns for takeoff.")]
    public float takeoffHorizontalDistance = 1f;

    [Header("Trajectory Sequence")]
    [Tooltip("Horizontal approach angles in degrees (0° = left, 90° = forward, 180° = right).")]
    public float[] hAngles = new float[] { 45f, 60f, 75f, 90f, 105f, 120f, 135f };
    [Tooltip("Vertical angle levels in degrees (0° = eye level).")]
    public float[] vAngles = new float[] { -15f, 0f, 15f };

    private struct Trial { public float h; public float v; }
    private List<Trial> trialList = new List<Trial>();
    private int trialIndex = 0;

    private float currentHAngle = 30f;
    private float currentVAngle = 0f;
    private int trajectoryIndex = 0;
    private Coroutine activeRoute;
    private Coroutine moveFwdCoroutine;
    private Coroutine repositionCoroutine;
    private bool trialComplete = false;
    private bool isRepositioning = false;
    private bool takeoffDone = false;
    private bool warmupDone = false;
    private Coroutine takeoffCoroutine;
    private float savedFloorY;
    private Coroutine beepCoroutine;

    [Header("Warmup / Beep")]
    [Tooltip("Assign the beep.wav AudioClip here.")]
    public AudioClip beepClip;

    IEnumerator Start()
    {
        // Build all 21 main-run trials (7 hAngles × 3 vAngles) and shuffle them.
        List<Trial> mainTrials = new List<Trial>();
        foreach (float v in vAngles)
            foreach (float h in hAngles)
                mainTrials.Add(new Trial { h = h, v = v });

        // Fisher-Yates shuffle of the main run.
        for (int i = mainTrials.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            Trial tmp       = mainTrials[i];
            mainTrials[i]   = mainTrials[j];
            mainTrials[j]   = tmp;
        }

        trialList.AddRange(mainTrials);

        // Wait until OVR head tracking is active.
        float elapsed = 0f;
        while (Camera.main.transform.position.y < 0.5f && elapsed < 5f)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }
        yield return new WaitForSeconds(0.3f);

        currentHAngle = trialList[trialIndex].h;
        currentVAngle = trialList[trialIndex].v;

        // Place drone on the floor in front of the user.
        // Propellers and airborne state are NOT activated yet — the user must
        // press the right grip button (middle finger) to trigger takeoff.
        PlaceDroneAtFloor();

        Debug.Log("[RouteController] Drone placed at floor. Press the right grip button to take off.");
    }

    void Update()
    {
        // Grip button (right middle finger):
        //   First press  → takeoff + warm-up flights + land  (warmupDone becomes true)
        //   Second press → takeoff + fly to first route       (takeoffDone becomes true)
        // After takeoffDone is set, this block is never reached again.
        if (!takeoffDone && takeoffCoroutine == null &&
            OVRInput.GetDown(OVRInput.Button.PrimaryHandTrigger, OVRInput.Controller.RTouch))
        {
            takeoffCoroutine = StartCoroutine(
                warmupDone ? PerformExperimentTakeoff() : PerformTakeoffAndWarmup());
        }

        // All experiment controls are locked until takeoff is complete.
        if (!takeoffDone) return;

        // Trigger: stop current flight and fly drone to next trial's start position.
        // Blocked while the drone is already repositioning.
        if (OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.RTouch)
            && !isRepositioning && trialComplete)
        {
            StopRoute();
            AdvanceTrial();
        }

        // A: fly straight to headset. Blocked while repositioning.
        if (OVRInput.GetDown(OVRInput.Button.One, OVRInput.Controller.RTouch)
            && !isRepositioning)
        {
            ExecuteRoute();
        }

        // B: stop + log current distance. Blocked while repositioning.
        if (OVRInput.GetDown(OVRInput.Button.Two, OVRInput.Controller.RTouch)
            && !isRepositioning && activeRoute != null)
        {
            if (droneState.inMovement && dataLogger != null)
            {
                float dist = Vector3.Distance(
                    droneMovements.droneRoot.transform.position,
                    Camera.main.transform.position);
                dataLogger.LogTrial(trajectoryIndex, currentHAngle, currentVAngle, dist);
            }
            PauseRoute();
        }

        // Force-stop: if the drone reaches within 0.1 m of the user without B being pressed,
        // behave exactly as a B-press — log the distance, play the stop animation, and
        // set trialComplete so the trigger can advance to the next route.
        if (activeRoute != null && droneState.inMovement)
        {
            float forceDist = Vector3.Distance(
                droneMovements.droneRoot.transform.position,
                Camera.main.transform.position);
            if (forceDist <= 0.3f)
            {
                if (dataLogger != null)
                    dataLogger.LogTrial(trajectoryIndex, currentHAngle, currentVAngle, forceDist);
                PauseRoute();
            }
        }
    }

    void AdvanceTrial()
    {
        if (trialList.Count == 0) return;
        trialIndex = (trialIndex + 1) % trialList.Count;
        trajectoryIndex++;
        trialComplete = false;
        currentHAngle = trialList[trialIndex].h;
        currentVAngle = trialList[trialIndex].v;
        Debug.Log($"[RouteController] Trial {trialIndex + 1}/{trialList.Count}: H={currentHAngle:F0}° V={currentVAngle:F0}°");
        repositionCoroutine = StartCoroutine(FlyToNextStartPosition());
    }

    // Rotates droneRoot by angleDelta degrees around Y, playing the rotation sound clip.
    // Duration scales with angle (1 s per 90°, clamped 0.3–3 s).
    private IEnumerator RepositionRotate(float angleDelta, float duration, bool withAudio = true)
    {
        if (Mathf.Abs(angleDelta) < 1f) yield break;

        Quaternion startRot = droneMovements.droneRoot.transform.rotation;
        Quaternion endRot   = startRot * Quaternion.Euler(0f, angleDelta, 0f);

        if (withAudio && droneMovements.audioSource != null &&
            droneMovements.audioClips  != null && droneMovements.audioClips.Length > 2 &&
            droneMovements.audioClips[2] != null)
        {
            // Ensure the rotation sound is audible across the whole test space.
            // The first rotation happens near the user (drone close after B-press),
            // but all subsequent ones happen at start-position distance. Without an
            // explicit rolloff we rely on whatever the Inspector default is, which
            // is often too aggressive to hear at 2–5 m.
            AudioSource rotAudio = droneMovements.audioSource;
            rotAudio.spatialBlend = 1f;                          // keep fully 3D
            rotAudio.rolloffMode  = AudioRolloffMode.Custom;
            rotAudio.minDistance  = 0.5f;
            rotAudio.maxDistance  = 15f;
            rotAudio.SetCustomCurve(AudioSourceCurveType.CustomRolloff,
                AnimationCurve.Linear(0f, 1f, 1f, 0.15f));       // same curve as propeller hum
            rotAudio.PlayOneShot(droneMovements.audioClips[2]);
        }

        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            droneMovements.droneRoot.transform.rotation = Quaternion.Lerp(
                startRot, endRot, Mathf.SmoothStep(0f, 1f, t / duration));
            yield return null;
        }
        droneMovements.droneRoot.transform.rotation = endRot;
    }

    // Flies the drone from its current position to the next trial's starting position:
    //   1. Rotate (Y only) to face the target.
    //   2. Pitch toward target and fly there with the normal forward animation.
    //   3. Rotate (Y only) back to face the user.
    //   4. Final LookAt to correct any residual pitch.
    private IEnumerator FlyToNextStartPosition(bool fromTakeoff = false)
    {
        isRepositioning = true;

        // --- Bug fix: backward-tilt before ascent ---
        // After a B-press stop the body is left in AT_StartMove_FORWARD pose.
        // Rebind() + Update(0f) forces it to Initial State immediately so Step 1's
        // rotation always sees a level body.
        // Skipped when called from the takeoff sequence: the Animator has already
        // auto-transitioned to Initial State when AT_TakeOff finished, so Rebind()
        // here would cause a visible snap/glitch in the drone body.
        if (!fromTakeoff)
        {
            Animator bodyAnim = droneMovements.drone.GetComponent<Animator>();
            if (bodyAnim != null)
            {
                bodyAnim.Rebind();
                bodyAnim.Play("Initial State", 0, 0f);
                bodyAnim.Update(0f);
            }
        }

        // Spin up: propellers on, inAir flag set — do this BEFORE the yield so
        // propellers are already spinning when the repositioning turn begins.
        droneMovements.levitateAllowed = false;
        droneState.checkInAir();
        // Use Play() directly — AT_TurnOn requires ~1.5 s to fire through the null-clip
        // InitialState→Inactive chain after Rebind(), so rotors wouldn't spin during
        // the first rotation step if we used SetTrigger.
        foreach (GameObject propeller in droneMovements.propellers)
            propeller.GetComponent<Animator>().Play("AA_SpinAnimation", 0, 0f);

        // Wait one frame: confirms the body Animator has fully settled at Initial State
        // and propellers are visibly spinning before the repositioning rotation begins.
        yield return null;

        if (droneMovements.audioClips != null && droneMovements.audioClips.Length > 1
            && droneMovements.audioClips[1] != null && droneMovements.backgroundSource != null
            && !droneMovements.backgroundSource.isPlaying)
        {
            AudioSource src = droneMovements.backgroundSource;
            src.spatialBlend = 1f;
            src.rolloffMode  = AudioRolloffMode.Custom;
            src.maxDistance  = startDistance * 1.5f;
            src.minDistance  = 0.5f;
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff,
                AnimationCurve.Linear(0f, 1f, 1f, 0.15f));
            src.clip = droneMovements.audioClips[1];
            src.loop = true;
            src.Play();
        }

        Vector3 targetPos = CalculateStartPosition(currentHAngle, currentVAngle);

        // Level droneRoot before horizontal rotation. After B-press during flight,
        // droneRoot has pitch from FlyToHeadset's Slerp. RepositionRotate uses
        // startRot * Euler(0,delta,0), which rotates around LOCAL Y of startRot.
        // On a pitched quaternion local Y ≠ world Y, causing the drone to sweep
        // through a backward-tilting arc during the horizontal turn. Zeroing the
        // pitch first makes local Y = world Y so the rotation is purely horizontal.
        float preRotY = droneMovements.droneRoot.transform.eulerAngles.y;
        droneMovements.droneRoot.transform.rotation = Quaternion.Euler(0f, preRotY, 0f);

        // ── Step 1: rotate to face the target (horizontal component only) ──────
        Vector3 toTarget  = targetPos - droneMovements.droneRoot.transform.position;
        Vector3 toTargetH = new Vector3(toTarget.x, 0f, toTarget.z);
        if (toTargetH.magnitude > 0.05f)
        {
            float tgtY   = Mathf.Atan2(toTargetH.x, toTargetH.z) * Mathf.Rad2Deg;
            float curY   = droneMovements.droneRoot.transform.eulerAngles.y;
            float delta  = Mathf.DeltaAngle(curY, tgtY);
            float dur    = Mathf.Clamp(Mathf.Abs(delta) / 90f, 0.3f, 3f);
            yield return StartCoroutine(RepositionRotate(delta, dur));
        }

        // ── Step 2: fly to target via direct 3D position interpolation ──────────
        // Pitching droneRoot toward an elevated target makes the drone appear to
        // lean backward (nose-up). Keep droneRoot horizontal and move in 3D —
        // the body animator provides the visual forward-flight lean.
        float dist = Vector3.Distance(droneMovements.droneRoot.transform.position, targetPos);
        if (dist > 0.05f)
        {
            droneState.checkInMovement();
            droneMovements.endAnimTriggered = false;

            Animator bodyAnimFlight = droneMovements.drone.GetComponent<Animator>();
            if (bodyAnimFlight != null)
                bodyAnimFlight.SetTrigger("AT_StartMove_FORWARD");

            Vector3 flightStart = droneMovements.droneRoot.transform.position;
            float flyTime = dist / droneMovements.speed;
            float elapsed = 0f;

            while (elapsed < flyTime)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / flyTime);
                droneMovements.droneRoot.transform.position = Vector3.Lerp(
                    flightStart, targetPos, Mathf.SmoothStep(0f, 1f, progress));

                if (!droneMovements.endAnimTriggered && progress >= 0.8f)
                {
                    if (bodyAnimFlight != null)
                        bodyAnimFlight.SetTrigger("AT_EndMove");
                    droneMovements.endAnimTriggered = true;
                }
                yield return null;
            }

            droneMovements.droneRoot.transform.position = targetPos;
            droneState.uncheckInMovement();
        }

        // ── Step 3: rotate to face the user (horizontal component only) ────────
        Vector3 userPos = Camera.main.transform.position;
        Vector3 toUser  = userPos - targetPos;
        Vector3 toUserH = new Vector3(toUser.x, 0f, toUser.z);
        if (toUserH.magnitude > 0.05f)
        {
            float tgtY  = Mathf.Atan2(toUserH.x, toUserH.z) * Mathf.Rad2Deg;
            float curY  = droneMovements.droneRoot.transform.eulerAngles.y;
            float delta = Mathf.DeltaAngle(curY, tgtY);
            float dur   = Mathf.Clamp(Mathf.Abs(delta) / 90f, 0.3f, 3f);
            yield return StartCoroutine(RepositionRotate(delta, dur));
        }

        // Beep immediately after facing the user — signals the drone is in position.
        // Suppressed on the very first route arrival (fromTakeoff = true) because
        // the participant hasn't started any route yet and no stop has occurred.
        if (!fromTakeoff) PlayBeep();

        // ── Final: reset body animation, then level droneRoot for levitation ────
        // Rebind() + Update(0f) applies Initial State *synchronously* this frame,
        // clearing any residual flight-animation pitch before levitation starts.
        // This prevents the nose-at-user tilt seen when hovering above eye level.
        Animator bodyAnimFinal = droneMovements.drone.GetComponent<Animator>();
        if (bodyAnimFinal != null)
        {
            bodyAnimFinal.Rebind();                  // full reset — clears pitch from flight anim
            bodyAnimFinal.Play("Initial State", 0, 0f);
            bodyAnimFinal.Update(0f);               // apply immediately, no yield needed
        }

        Vector3 toUserFlat = userPos - droneMovements.droneRoot.transform.position;
        float finalY = Mathf.Atan2(toUserFlat.x, toUserFlat.z) * Mathf.Rad2Deg;
        droneMovements.droneRoot.transform.rotation = Quaternion.Euler(0f, finalY, 0f);

        droneMovements.levitateAllowed = true;
        isRepositioning = false;
        repositionCoroutine = null;
        Debug.Log($"[RouteController] Positioned for Trial {trialIndex + 1}/{trialList.Count}: H={currentHAngle:F0}° V={currentVAngle:F0}°, ready.");
    }

    public void ExecuteRoute()
    {
        if (trialComplete || droneState.inMovement || activeRoute != null) return;
        activeRoute = StartCoroutine(FlyToHeadset());
    }

    private IEnumerator FlyToHeadset()
    {
        // Re-enable levitate (may have been suppressed by a previous B-stop).
        droneMovements.levitateAllowed = true;
        droneMovements.endAnimTriggered = false;
        droneState.checkInAir();

        // Background hum audio.
        if (droneMovements.audioClips != null && droneMovements.audioClips.Length > 1
            && droneMovements.audioClips[1] != null && droneMovements.backgroundSource != null)
        {
            AudioSource src = droneMovements.backgroundSource;
            src.spatialBlend = 1f;
            src.rolloffMode  = AudioRolloffMode.Custom;
            src.maxDistance  = startDistance * 1.5f;
            src.minDistance  = 0.5f;
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff,
                AnimationCurve.Linear(0f, 1f, 1f, 0.15f));
            src.clip = droneMovements.audioClips[1];
            src.loop = true;
            src.Play();
        }

        // Rotate droneRoot to face the user in the HORIZONTAL plane only — no pitch.
        // Any downward pitch toward the user (for V>0°) appeared as an instant
        // 'teleport snap' in VR and left the drone tilted after stopping.
        // Direct 3D position interpolation below handles the diagonal approach.
        Vector3 toUserXZ = Camera.main.transform.position - droneMovements.droneRoot.transform.position;
        toUserXZ.y = 0f;
        if (toUserXZ.magnitude > 0.05f)
        {
            float targetYaw = Mathf.Atan2(toUserXZ.x, toUserXZ.z) * Mathf.Rad2Deg;
            Quaternion fromRot = droneMovements.droneRoot.transform.rotation;
            Quaternion toRot   = Quaternion.Euler(0f, targetYaw, 0f);
            float yawAngle = Quaternion.Angle(fromRot, toRot);
            float yawDur   = Mathf.Clamp(yawAngle / 90f, 0.05f, 0.5f);
            for (float rt = 0f; rt < yawDur; rt += Time.deltaTime)
            {
                droneMovements.droneRoot.transform.rotation = Quaternion.Slerp(
                    fromRot, toRot, Mathf.SmoothStep(0f, 1f, rt / yawDur));
                yield return null;
            }
            droneMovements.droneRoot.transform.rotation = toRot;
        }

        // Random delay before the drone begins approaching.
        yield return new WaitForSeconds(Random.Range(1f, 2f));
        droneState.checkInMovement();

        // Body forward-tilt animation — same timing as MoveForward's StartMovement().
        Animator bodyAnimFlight = droneMovements.drone.GetComponent<Animator>();
        if (bodyAnimFlight != null)
            bodyAnimFlight.SetTrigger("AT_StartMove_FORWARD");

        // Fly toward user via direct 3D position interpolation.
        // droneRoot stays horizontal; no pitch is ever added, so the drone
        // always hovers level when stopped at any vertical angle.
        Vector3 flightStart = droneMovements.droneRoot.transform.position;
        Vector3 flightEnd   = Camera.main.transform.position;
        float totalDist = Vector3.Distance(flightStart, flightEnd);
        float flyTime   = totalDist / droneMovements.speed;
        float elapsed   = 0f;

        while (elapsed < flyTime)
        {
            elapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(elapsed / flyTime);
            droneMovements.droneRoot.transform.position = Vector3.Lerp(
                flightStart, flightEnd, Mathf.SmoothStep(0f, 1f, progress));

            if (!droneMovements.endAnimTriggered && progress >= 0.8f)
            {
                if (bodyAnimFlight != null)
                    bodyAnimFlight.SetTrigger("AT_EndMove");
                droneMovements.endAnimTriggered = true;
            }
            yield return null;
        }

        droneState.uncheckInMovement();
        activeRoute = null;
    }

    // Returns the world-space starting position for a given angle pair.
    private Vector3 CalculateStartPosition(float hAngle, float vAngle)
    {
        Transform user = Camera.main.transform;
        float hRad = (hAngle - 90f) * Mathf.Deg2Rad;
        float vRad = vAngle * Mathf.Deg2Rad;
        Vector3 offset = new Vector3(
            Mathf.Sin(hRad) * Mathf.Cos(vRad),
            Mathf.Sin(vRad),
            Mathf.Cos(hRad) * Mathf.Cos(vRad)
        ) * startDistance;
        return user.position + offset;
    }

    // Teleports the drone to the starting position for the given angles (startup only).
    private void PositionDroneRelativetoUser(float hAngle, float vAngle)
    {
        droneMovements.droneRoot.transform.position = CalculateStartPosition(hAngle, vAngle);
        droneMovements.droneRoot.transform.LookAt(Camera.main.transform.position);
    }

    // Places the drone on the floor in front of the user, ready for takeoff.
    // Floor Y = camera Y − (userHeightCm/100 − 0.115 m eye-offset).
    // Horizontal distance from the user is takeoffHorizontalDistance metres.
    private void PlaceDroneAtFloor()
    {
        Transform cam = Camera.main.transform;
        float floorY = cam.position.y - (userHeightCm / 100f - 0.115f);

        Vector3 forward = new Vector3(cam.forward.x, 0f, cam.forward.z);
        if (forward.magnitude < 0.01f) forward = Vector3.forward;
        forward.Normalize();

        Vector3 spawnPos = new Vector3(
            cam.position.x + forward.x * takeoffHorizontalDistance,
            floorY,
            cam.position.z + forward.z * takeoffHorizontalDistance);

        droneMovements.droneRoot.transform.position = spawnPos;
        savedFloorY = floorY;

        // Ensure the levitate bob is completely off while the drone sits on the floor.
        droneMovements.levitateAllowed = false;
        AS_Levitate levitate = droneMovements.drone.GetComponentInParent<AS_Levitate>();
        if (levitate != null) levitate.enabled = false;

        // Face the drone toward the user (horizontal only).
        Vector3 toUser = cam.position - spawnPos;
        toUser.y = 0f;
        if (toUser.magnitude > 0.01f)
            droneMovements.droneRoot.transform.rotation = Quaternion.LookRotation(toUser);
    }

    // ── Shared takeoff sequence ────────────────────────────────────────────────
    // Plays the takeoff animation, waits for it to finish, then performs the
    // hierarchy adjustment that maps the animated world-Y onto droneRoot so that
    // drone.localPosition is (approximately) zero going forward.
    // Called by both the warm-up path and the experiment-start path.
    private IEnumerator DoTakeoffSequence()
    {
        isRepositioning = true;

        droneMovements.TakeOff();
        foreach (GameObject propeller in droneMovements.propellers)
            propeller.GetComponent<Animator>().Play("AA_SpinAnimation", 0, 0f);

        yield return new WaitForSeconds(6.4f);

        // Must run after LateUpdate so the Animator's final position is stable.
        yield return new WaitForEndOfFrame();

        Animator bodyAnim = droneMovements.drone.GetComponent<Animator>();
        if (bodyAnim != null) bodyAnim.enabled = false;

        float animatedWorldY = droneMovements.drone.transform.position.y;
        Vector3 rootPos = droneMovements.droneRoot.transform.position;
        droneMovements.droneRoot.transform.position = new Vector3(rootPos.x, animatedWorldY, rootPos.z);
        droneMovements.drone.transform.localPosition = Vector3.zero;

        if (bodyAnim != null)
        {
            bodyAnim.enabled = true;
            bodyAnim.Play("Initial State", 0, 0f);
            bodyAnim.Update(0f);

            float postWriteWorldY = droneMovements.drone.transform.position.y;
            float yDelta = animatedWorldY - postWriteWorldY;
            if (Mathf.Abs(yDelta) > 0.0001f)
            {
                Vector3 rp = droneMovements.droneRoot.transform.position;
                droneMovements.droneRoot.transform.position =
                    new Vector3(rp.x, rp.y + yDelta, rp.z);
            }
        }

        droneState.checkInAir();

        // Stop the hum started by the animation event — callers restart it with
        // correct spatial settings.
        if (droneMovements.backgroundSource != null && droneMovements.backgroundSource.isPlaying)
            droneMovements.backgroundSource.Stop();
    }

    // ── First grip press: takeoff → warm-up flights → land ────────────────────
    // After WarmupLand() the drone is on the floor and takeoffCoroutine is null,
    // so the grip button is live again for the second press.
    private IEnumerator PerformTakeoffAndWarmup()
    {
        yield return StartCoroutine(DoTakeoffSequence());
        yield return StartCoroutine(PerformWarmupFlights());
        warmupDone = true;
        isRepositioning = false;
        takeoffCoroutine = null;
        Debug.Log("[RouteController] Warm-up complete. Press the right grip button to take off for the experiment.");
    }

    // ── Second grip press: takeoff → fly to first route ────────────────────────
    // After this coroutine completes takeoffDone is true and the grip button
    // has no further effect.
    private IEnumerator PerformExperimentTakeoff()
    {
        yield return StartCoroutine(DoTakeoffSequence());
        yield return StartCoroutine(FlyToNextStartPosition(fromTakeoff: true));
        takeoffDone = true;
        takeoffCoroutine = null;
        Debug.Log($"[RouteController] Ready — {trialList.Count} trials. Trial 1/{trialList.Count}: H={currentHAngle:F0}° V={currentVAngle:F0}°");
    }

    // ── Warm-up phase ──────────────────────────────────────────────────────────
    // Called immediately after the takeoff hierarchy adjustment settles.
    // The drone flies left 1.8 m, then right 1.8 m (both measured from the
    // hover position P0), returns to P0, then lands — all at constant hover height.
    private IEnumerator PerformWarmupFlights()
    {
        // P0 = hover position established right after the takeoff animation.
        Vector3 p0 = droneMovements.droneRoot.transform.position;
        float   hY = p0.y;

        // Right direction in the horizontal plane (drone faces user, so this is
        // the drone's own right = user's left when looking at the drone).
        Vector3 right = droneMovements.droneRoot.transform.right;
        right.y = 0f;
        if (right.magnitude < 0.01f) right = Vector3.right;
        right.Normalize();

        Vector3 pLeft  = new Vector3(p0.x - right.x * 1.8f, hY, p0.z - right.z * 1.8f);
        Vector3 pRight = new Vector3(p0.x + right.x * 1.8f, hY, p0.z + right.z * 1.8f);

        // Set up background hum with proper spatial settings for the warmup.
        if (droneMovements.audioClips != null && droneMovements.audioClips.Length > 1
            && droneMovements.audioClips[1] != null && droneMovements.backgroundSource != null
            && !droneMovements.backgroundSource.isPlaying)
        {
            AudioSource src = droneMovements.backgroundSource;
            src.spatialBlend = 1f;
            src.rolloffMode  = AudioRolloffMode.Custom;
            src.maxDistance  = startDistance * 1.5f;
            src.minDistance  = 0.5f;
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff,
                AnimationCurve.Linear(0f, 1f, 1f, 0.15f));
            src.clip = droneMovements.audioClips[1];
            src.loop = true;
            src.Play();
        }

        // P0 → left 1.8 m  (rotate to face target, then fly forward)
        yield return StartCoroutine(WarmupFlyTo(p0, pLeft));
        yield return new WaitForSeconds(0.8f);

        // Left → right 1.8 m relative to P0 (3.6 m total from pLeft)
        yield return StartCoroutine(WarmupFlyTo(pLeft, pRight));
        yield return new WaitForSeconds(0.8f);

        // Right → back to P0
        yield return StartCoroutine(WarmupFlyTo(pRight, p0));
        yield return new WaitForSeconds(0.8f);

        // Land at P0
        yield return StartCoroutine(WarmupLand(hY));
    }

    // Rotates droneRoot to face `to`, then flies forward to `to` — identical
    // pattern to FlyToNextStartPosition Steps 1 + 2 so the drone behaves
    // consistently with normal repositioning.
    private IEnumerator WarmupFlyTo(Vector3 from, Vector3 to)
    {
        Animator bodyAnim = droneMovements.drone.GetComponent<Animator>();

        // ── Rotate to face target ──────────────────────────────────────────────
        Vector3 toTargetH = new Vector3(to.x - from.x, 0f, to.z - from.z);
        if (toTargetH.magnitude > 0.05f)
        {
            float preRotY = droneMovements.droneRoot.transform.eulerAngles.y;
            droneMovements.droneRoot.transform.rotation = Quaternion.Euler(0f, preRotY, 0f);

            float tgtY  = Mathf.Atan2(toTargetH.x, toTargetH.z) * Mathf.Rad2Deg;
            float curY  = droneMovements.droneRoot.transform.eulerAngles.y;
            float delta = Mathf.DeltaAngle(curY, tgtY);
            float dur   = Mathf.Clamp(Mathf.Abs(delta) / 90f, 0.3f, 3f);
            yield return StartCoroutine(RepositionRotate(delta, dur));
        }

        // ── Fly forward to target ──────────────────────────────────────────────
        float dist    = Vector3.Distance(from, to);
        float flyTime = dist / droneMovements.speed;

        droneState.checkInMovement();
        droneMovements.endAnimTriggered = false;
        if (bodyAnim != null) bodyAnim.SetTrigger("AT_StartMove_FORWARD");

        float elapsed = 0f;
        while (elapsed < flyTime)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / flyTime);
            droneMovements.droneRoot.transform.position =
                Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));

            if (!droneMovements.endAnimTriggered && t >= 0.8f)
            {
                if (bodyAnim != null) bodyAnim.SetTrigger("AT_EndMove");
                droneMovements.endAnimTriggered = true;
            }
            yield return null;
        }

        droneMovements.droneRoot.transform.position = to;
        droneState.uncheckInMovement();
    }

    // Plays the landing sound, stops background audio, descends droneRoot smoothly
    // to savedFloorY, then deactivates propellers and clears airborne state.
    // Duration (~4 s) matches the land animation clip length.
    private IEnumerator WarmupLand(float hoverY)
    {
        // Landing sound (audioClips[3] = LAND.wav).
        if (droneMovements.audioClips != null && droneMovements.audioClips.Length > 3
            && droneMovements.audioClips[3] != null && droneMovements.audioSource != null)
        {
            droneMovements.audioSource.PlayOneShot(droneMovements.audioClips[3]);
        }

        if (droneMovements.backgroundSource != null && droneMovements.backgroundSource.isPlaying)
            droneMovements.backgroundSource.Stop();

        // checkInMovement prevents levitation during descent.
        droneState.checkInMovement();

        const float landDuration = 4f;
        float elapsed = 0f;
        while (elapsed < landDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / landDuration);
            Vector3 rp = droneMovements.droneRoot.transform.position;
            droneMovements.droneRoot.transform.position =
                new Vector3(rp.x, Mathf.Lerp(hoverY, savedFloorY, t), rp.z);
            yield return null;
        }

        // Snap exactly to floor.
        Vector3 fp = droneMovements.droneRoot.transform.position;
        droneMovements.droneRoot.transform.position = new Vector3(fp.x, savedFloorY, fp.z);

        droneMovements.DeactivatePropellers();
        droneState.uncheckInAir();
        droneState.uncheckInMovement();
        droneMovements.levitateAllowed = false;
    }

    // Full reset — stops all motion, propellers, and audio.
    public void StopRoute()
    {
        // Intentionally do NOT cancel beepCoroutine here: the beep should fire
        // 2 s after PauseRoute even if the user advances the trial immediately.

        if (repositionCoroutine != null)
        {
            StopCoroutine(repositionCoroutine);
            repositionCoroutine = null;
            isRepositioning = false;
        }
        if (activeRoute != null)
        {
            StopCoroutine(activeRoute);
            activeRoute = null;
        }
        if (moveFwdCoroutine != null)
        {
            StopCoroutine(moveFwdCoroutine);
            moveFwdCoroutine = null;
        }
        droneMovements.levitateAllowed = false;
        droneMovements.ResetPropellers();
        droneState.uncheckInMovement();
        droneState.uncheckInAir();
        droneMovements.StopAllCoroutines();

        if (droneMovements.backgroundSource != null && droneMovements.backgroundSource.isPlaying)
            droneMovements.backgroundSource.Stop();
    }

    // Plays beepClip once from the drone's audio source (3D spatial).
    private void PlayBeep()
    {
        if (beepClip == null || droneMovements.audioSource == null) return;
        droneMovements.audioSource.PlayOneShot(beepClip);
    }

    private IEnumerator PlayBeepDelayed(float delay)
    {
        yield return new WaitForSeconds(delay);
        PlayBeep();
        beepCoroutine = null;
    }

    // Soft stop — halts movement but leaves drone airborne (rotors spinning, audio playing).
    void PauseRoute()
    {
        if (activeRoute != null)
        {
            StopCoroutine(activeRoute);
            activeRoute = null;
        }
        if (moveFwdCoroutine != null)
        {
            StopCoroutine(moveFwdCoroutine);
            moveFwdCoroutine = null;
        }
        droneMovements.levitateAllowed = false;
        droneState.uncheckInMovement();
        droneMovements.StopAllCoroutines();
        trialComplete = true;

        // Clear any forward tilt. Skip if MoveForward already sent AT_EndMove to
        // avoid double-queuing and a second backward snap.
        Animator droneAnim = droneMovements.drone.GetComponent<Animator>();
        if (droneAnim != null && !droneMovements.endAnimTriggered)
            droneAnim.SetTrigger("AT_EndMove");

        // Beep 2 s after the B-press stop so the participant has a clear audio cue.
        if (beepCoroutine != null) StopCoroutine(beepCoroutine);
        beepCoroutine = StartCoroutine(PlayBeepDelayed(2f));
    }
}

To cite this work:
Vilmer Malm, Hugo Raimer, Javier Jiménez Ruescas, Fanta Camara, and Mohammad Obaid. 2026. A Modular Open-Source Augmented Reality Drone Environment for Human–Drone Interaction Research. In Companion of the
INTERNATIONAL CONFERENCE ON MULTIMODAL INTERACTION (ICMI Companion ’26), October 05–09, 2026, Napoli, Italy. 

---------------------------------------------------------------------------------------------------------------------

The following steps are to setup and deploy the application: 

The Unity_project folder contains the files required to open and modify the AR application.

To set up the Unity project, follow the steps below:

1. Download Unity_project.

2. In Unity Hub select Add and then Add project from disk. Choose the Unity_project folder.

3. If Unity version 6000.3.5f2 is not installed, Unity Hub will warn about a version mismatch and prompt the user to install it. The project should preferably be opened using version 6000.3.5f2, as this was the version used during development. Using a different version may result in broken scripts, missing APIs, or package incompatibilities.

4. Click Open. The initial loading process may take several minutes.

5. Follow Meta's Unity setup guide for Meta Quest development (https://developers.meta.com/horizon/documentation/unity/unity-tutorial-hello-vr/) to ensure that the required packages and build settings are installed and used.

6. Open the TESTVR.unity scene from the Unity_project folder.

---------------------------------------------------------------------------------------------------------------------

Running the Application on the Headset:

To build and run the application on a Meta Quest headset, the Meta Quest build platform must first be selected in Unity's Build Profiles. This process is described in Meta's guide for selecting the Meta Quest build platform (https://developers.meta.com/horizon/documentation/unity/unity-tutorial-hello-vr/#add-and-select-the-meta-quest-build-platform).

After the correct build platform has been selected, the headset should be connected to the development computer using a USB-C data cable. Developer mode must also be enabled on the headset, and USB debugging must be allowed from within the headset when prompted. Meta's guide describes this process in detail in the section on enabling developer mode (https://developers.meta.com/horizon/documentation/unity/unity-tutorial-hello-vr/#enable-developer-mode).

Once the headset is connected and detected by Unity, the application can be deployed by selecting Build and Run.

Data Logging and Extraction:

On application launch, SC_DataLogger creates a timestamped CSV file using the following naming convention: DroneSession\_YYYY-MM-DD\_HH-mm-ss.csv

A header row is written immediately. Each route then appends one row containing the timestamp, route index, horizontal angle (in degrees), vertical angle (in degrees), and stopping distance (in meters). The logged stopping distance is measured from the drone’s pivot point to the headset. The drone model is 22 cm long, meaning that its outermost part (the edge of the rotor guards) is 11 cm from the anchor point. Therefore, to get the distance between the drone’s outer edge and the participant, one should subtract 0.11 m from the logged stopping distance.

Android Debug Bridge (ADB) (https://developer.android.com/tools/adb) is used to extract the logged data from the headset after a session. ADB must first be downloaded and installed on the development computer. After installation, the data can be retrieved as follows:
    
1. Connect the headset to the computer using a USB-C data cable and allow USB debugging from within the headset.

2. Open File Explorer and navigate to the folder where ADB was extracted (e.g., \path{C:\platform-tools}).

3. Click the address bar in File Explorer, type \verb|cmd|, and press Enter. This opens a terminal window in the ADB directory.

4. Copy, paste, and run the following command in the terminal, replacing <destination> with the local folder where the extracted data should be saved: adb pull /sdcard/Android/data/com.UnityTechnologies.com.unity.template.urpblank/files/Data/<destination>

This command copies the Data folder from the application's storage directory on the headset to the selected computer destination.

---------------------------------------------------------------------------------------------------------------------

Controls and Guardrails:

The controller uses four OVR right-hand controller bindings: 

1. Grip (PrimaryHandTrigger) initiates the warm-up sequence on the first press and begins the experiment after warm-up completion on the second press 

2. The A button (Button.One) executes the current trial, i.e. makes the drone fly toward the participant 

3. The B button (Button.Two) stops the drone, logs the stopping distance, and advances the trial state

4. Index trigger (PrimaryIndexTrigger) repositions the drone to the next route’s start position.

Input is gated by a set of boolean flags (warmupDone, takeoffDone, isRepositioning, trialComplete) to prevent conflicting commands during transitions. For example, it is not possible to stop a route during repositioning or before the route has been initiated.

---------------------------------------------------------------------------------------------------------------------

Drone Movement:

When the A button is pressed, FlyToHeadset() flies the drone from the current route’s start position (flightStart) directly toward the participant's headset position (flightEnd), which is sampled at the moment the command is issued.

Between routes, FlyToNextStartPosition() executes a three-phase repositioning sequence: the drone first rotates on its Y-axis to face the target position, then moves directly to the new position, and finally rotates on its Y-axis again to face the headset.

---------------------------------------------------------------------------------------------------------------------

Animation and Audio:

Physical movement and animation are handled by AS_DroneMovements, which operates through Unity's Animator component. The drone model uses a two-tier hierarchy: a droneRoot object handles position and yaw rotation, while a child object carries the Animator, whose states (lean forward, lean back, idle) represent flight pose. 

The AS_Levitate component applies a continuous sinusoidal offset to the drone while hovering, primarily along the Y-axis, to replicate the natural swaying of a hovering drone. Levitation is disabled during takeoff, landing, and repositioning, and re-enabled once the drone reaches its next trial position.

Audio is fully spatialized to enhance realism. Drone sounds were reconstructed from recordings captured with a 3Dio binaural microphone using the real-world DJI Tello drone that served as the basis for the 3D model. A looping propeller hum (FLY.wav) plays while the drone is hovering or flying, which is implemented through an AudioSource component attached to the drone model in Unity and using a custom audio 3D rolloff curve (linear from 1.0 at 0.5 m to 0.15 at 15 m) to simulate distance-based perception. Discrete events such as takeoff, rotation, and landing are triggered using one-shot audio clips via a separate AudioSource component, enabling a layered mix between the continuous propeller hum and movement-specific sound effects.

---------------------------------------------------------------------------------------------------------------------

Application Architecture:

The application consists of two primary scripts and three supporting components. The primary scripts manage the experiment logic and drone movement, while the supporting components independently handle state management, data logging, and levitation.

SC_RouteController is the session orchestrator. It manages the full experiment lifecycle: placing the drone on the floor at startup, running the warm-up sequence, generating and randomizing the trial list, issuing repositioning and approach commands, gating all controller input through boolean state flags, triggering data logging on stop events, and enforcing the safety distance threshold. All controller input is handled by this script. It communicates with \verb|AS_DroneMovements| by calling its public movement methods and by accessing its references to the drone transform and Unity Animator where sequencing requires it.

AS_DroneMovements is the movement engine. It is responsible for all physical drone behavior: takeoff, landing, rotation, lateral repositioning, and flight. SC_RouteController calls into this script to trigger each movement at the appropriate point in the trial sequence. Movement state is written to SC_DroneState as a pair of boolean flags (inAir, inMovement), which other components can read without coupling to either primary script.
 
The three supporting components each have a single concern: 

1. SC_DroneState is a state container that tracks the inAir and inMovement flags and exposes methods to set and query them, allowing other components to read this information from SC_DroneState rather than querying the movement engine directly

2. SC_DataLogger handles all data saving by creating a timestamped CSV file at session start and exposes a single LogTrial() method, with no dependency on other scripts, allowing it to be replaced or extended without affecting experiment logic

3. AS_Levitate applies a sinusoidal position offset to simulate the natural sway of a hovering drone, is enabled and disabled by AS_DroneMovements at appropriate points in the flight sequence, and has no other runtime dependencies.


The drone uses a two-tier GameObject hierarchy. An outer droneRoot object handles position and yaw rotation. A child object carries the Unity Animator, which drives lean poses associated with direction of flight. This separation allows AS_DroneMovements to update heading and position independently of animation state.

Key experimental parameters are exposed as fields in the Unity Inspector, so the experiment can be reconfigured without modifying any script. More substantial changes, such as adding adaptive drone behaviors or changing the rolloff curve, can be implemented by extending the underlying scripts directly.

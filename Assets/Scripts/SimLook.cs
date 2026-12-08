using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.ARFoundation;

// Without AR (in the editor, an emulator or a phone without ARCore) the camera does not
// move by itself. On a phone it follows the gyroscope, so you look around by turning the
// phone; dragging a finger or the mouse turns it as well. Instead of the camera image it
// shows a sky as light or dark as it is outside and a grid on the ground.
// Runs before the game, so the ghost and the arrow use this frame's camera rotation
[DefaultExecutionOrder(-100)]
public class SimLook : MonoBehaviour
{
    public float degreesPerPixel = 0.2f;
    public DarknessMeter darkness;
    public GameObject ground;
    public Color daySky = new Color(0.55f, 0.72f, 0.9f);
    public Color nightSky = new Color(0.05f, 0.04f, 0.12f);

    // Everything but a running AR session, also while Unity tries to install ARCore on a phone that has none
    public static bool Active => Application.isEditor
        || !(ARSession.state == ARSessionState.Ready
            || ARSession.state == ARSessionState.SessionInitializing
            || ARSession.state == ARSessionState.SessionTracking);

    // The emulator's virtual gyroscope stays still, dragging is easier there
    public static bool UseGyro => !Application.isEditor && SystemInfo.supportsGyroscope
        && !SystemInfo.deviceModel.ToLower().Contains("sdk_gphone");

    Camera cam;
    float yaw, pitch;
    Vector3 lastPointer;
    bool dragging;

    void Awake() => cam = GetComponent<Camera>();

    void Update()
    {
        bool active = Active;
        // The AR template's pose driver sets the camera rotation right before drawing,
        // which would undo the gyroscope rotation set here
        foreach (var behaviour in GetComponents<Behaviour>())
            if (behaviour != this && behaviour.GetType().Name.Contains("PoseDriver") && behaviour.enabled == active)
                behaviour.enabled = !active;

        // The grid only stands in for the camera image where there is none
        bool showGround = active && (CameraFeed.Instance == null || !CameraFeed.Instance.Running);
        if (ground.activeSelf != showGround)
            ground.SetActive(showGround);
        if (!active)
            return;

        cam.backgroundColor = Color.Lerp(daySky, nightSky, darkness.Value);
        Drag();

        if (UseGyro)
        {
            Input.gyro.enabled = true;
            // Read the sensor as often as possible, a slow gyro makes the ghost lag behind when turning
            Input.gyro.updateInterval = 0.01f;
            // Gyroscope attitude is right-handed with the screen facing up, Unity is left-handed looking forward
            // The attitude is relative to the real north (scene +Z = north, +X = east),
            // so ghosts placed by GPS bearing appear in their real direction
            var q = Input.gyro.attitude;
            transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * new Quaternion(q.x, q.y, -q.z, -q.w);
        }
        else
        {
            transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
        }
    }

    void Drag()
    {
        bool down = Input.GetMouseButton(0);
        if (down && !dragging)
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return;
            dragging = true;
            lastPointer = Input.mousePosition;
        }
        else if (!down)
        {
            dragging = false;
        }

        if (dragging)
        {
            var delta = Input.mousePosition - lastPointer;
            lastPointer = Input.mousePosition;
            yaw -= delta.x * degreesPerPixel;
            pitch = Mathf.Clamp(pitch + delta.y * degreesPerPixel, -60f, 60f);
        }
    }
}

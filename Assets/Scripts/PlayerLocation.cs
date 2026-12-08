using System.Collections;
using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

// Where the player is and which way they look. Uses the real GPS and compass,
// or a simulated position in the editor, when GPS is not available, or after the
// debug buttons moved the player.
public class PlayerLocation : MonoBehaviour
{
    public Camera arCamera;
    // The precise mode; when chosen and localized it replaces GPS and the gyroscope north
    public GeoPrecise precise;
    // Used when there is no GPS at all (Bratislava)
    public double defaultLatitude = 48.1486;
    public double defaultLongitude = 17.1077;
    // Metres per second when walking with WASD in the editor
    public float walkSpeed = 5f;

    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public float Accuracy { get; private set; }
    public bool HasFix { get; private set; }
    public bool Simulated { get; private set; }
    public string Status { get; private set; } = "Spúšťam GPS…";

    // Set by the window demo: stays in the room, GPS indoors would move it around
    bool fixedPosition;

    // Difference between the compass and the camera's yaw, so the heading follows the camera smoothly
    float northOffset;
    bool hasNorthOffset;

    // Direction the camera looks, 0 = north
    public float Heading => Mathf.Repeat(CameraYaw + NorthOffset, 360f);
    // How much the scene is turned against the real north. Without AR the camera follows the
    // gyroscope attitude, which already points the scene north, so there is nothing to correct.
    public float NorthOffset => Simulated || (SimLook.Active && SimLook.UseGyro) ? 0f : northOffset;    float CameraYaw
    {
        get
        {
            // Measured the same way as NorthYaw, so the two agree when the camera follows the gyroscope
            var forward = arCamera.transform.forward;
            var up = arCamera.transform.up;
            var heading = Vector3.Lerp(forward, forward.y < 0f ? up : -up, Mathf.InverseLerp(0.5f, 0.9f, Mathf.Abs(forward.y)));
            return Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
        }
    }

    IEnumerator Start()
    {
        if (Application.isEditor)
        {
            StartSimulation("Editor: chôdza WASD");
            yield break;
        }

#if UNITY_ANDROID
        if (!Permission.HasUserAuthorizedPermission(Permission.FineLocation))
        {
            Permission.RequestUserPermission(Permission.FineLocation);
            float waited = 0f;
            while (!Permission.HasUserAuthorizedPermission(Permission.FineLocation) && waited < 30f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
        }
#endif
        Input.compass.enabled = true;
        // Keeps waiting for GPS: indoors, or without a SIM card to help, the first fix can take minutes
        while (true)
        {
            if (!Input.location.isEnabledByUser)
            {
                Status = "Poloha je v telefóne vypnutá. Zapni ju v nastaveniach.";
            }
            else if (Input.location.status == LocationServiceStatus.Stopped || Input.location.status == LocationServiceStatus.Failed)
            {
                Input.location.Start(1f, 0.5f);
            }
            else if (Input.location.status == LocationServiceStatus.Initializing)
            {
                Status = "Hľadám GPS… choď von na otvorené miesto";
            }
            else
            {
                Status = "GPS";
                yield break;
            }
            yield return new WaitForSeconds(1f);
        }
    }

    void Update()
    {
        if (Simulated)
        {
            if (Application.isEditor)
                WalkWithKeyboard();
            return;
        }

        if (Input.location.status == LocationServiceStatus.Running && !fixedPosition)
        {
            var data = Input.location.lastData;
            Latitude = data.latitude;
            Longitude = data.longitude;
            Accuracy = data.horizontalAccuracy;
            HasFix = true;
            Status = "GPS";
        }

        // Precise mode: position and north straight from Google Geospatial
        if (precise != null && precise.Localized)
        {
            var pose = precise.Pose;
            Latitude = pose.Latitude;
            Longitude = pose.Longitude;
            Accuracy = (float)pose.HorizontalAccuracy;
            HasFix = true;
            Status = "Presne (Google)";
            northOffset = Mathf.DeltaAngle(CameraYaw, precise.CameraHeading());
            hasNorthOffset = true;
            return;
        }

        // Walking: the way AR tracking moved the camera and the way GPS moved the player are the same
        // real direction, which gives north far better than the compass near buildings
        CalibrateByWalking();

    // Android's compass heading is only right with the phone lying flat. The gyroscope attitude
        // is relative to north however the phone is held, so north is taken from it.
        if (walkCalibrated)
            return;
        if (SystemInfo.supportsGyroscope)
        {
            Input.gyro.enabled = true;
            float offset = Mathf.DeltaAngle(CameraYaw, NorthYaw(Input.gyro.attitude));
            northOffset = hasNorthOffset ? Mathf.LerpAngle(northOffset, offset, 0.5f * Time.deltaTime) : offset;
            hasNorthOffset = true;
        }
        else if (Input.compass.enabled && Input.compass.timestamp > 0)
        {
            float offset = Mathf.DeltaAngle(0f, Input.compass.trueHeading - CameraYaw);
            northOffset = hasNorthOffset ? Mathf.LerpAngle(northOffset, offset, 0.5f * Time.deltaTime) : offset;
            hasNorthOffset = true;
        }
    }

    // Start of the current walk: GPS position and where the AR camera was then
    double walkLat, walkLon;
    Vector3 walkCam;
    bool walkStarted, walkCalibrated;

    void CalibrateByWalking()
    {
        if (!HasFix || Accuracy > 20f)
            return;
        var cam = arCamera.transform.position;
        if (!walkStarted)
        {
            walkLat = Latitude; walkLon = Longitude; walkCam = cam; walkStarted = true;
            return;
        }
        double gps = GeoMath.Distance(walkLat, walkLon, Latitude, Longitude);
        var moved = new Vector3(cam.x - walkCam.x, 0f, cam.z - walkCam.z);
        if (gps < 15.0 && moved.magnitude < 15f)
            return;
        // Both must agree on how far it went, otherwise GPS jumped or tracking was lost
        float ratio = moved.magnitude / Mathf.Max(1f, (float)gps);
        if (moved.magnitude > 10f && gps > 10.0 && ratio > 0.6f && ratio < 1.6f)
        {
            float gpsCourse = (float)GeoMath.Bearing(walkLat, walkLon, Latitude, Longitude);
            float sceneCourse = Mathf.Atan2(moved.x, moved.z) * Mathf.Rad2Deg;
            float offset = Mathf.DeltaAngle(0f, gpsCourse - sceneCourse);
            northOffset = walkCalibrated ? Mathf.LerpAngle(northOffset, offset, 0.5f) : offset;
            walkCalibrated = true;
            hasNorthOffset = true;
        }
        walkLat = Latitude; walkLon = Longitude; walkCam = cam;
    }

    // Which way the phone's camera faces relative to north, from the gyroscope attitude
    static float NorthYaw(Quaternion q)
    {
        var rotation = Quaternion.Euler(90f, 0f, 0f) * new Quaternion(q.x, q.y, -q.z, -q.w);
        var forward = rotation * Vector3.forward;
        var up = rotation * Vector3.up;
        // Looking steeply down or up, the top of the phone tells the direction better than the camera
        var heading = Vector3.Lerp(forward, forward.y < 0f ? up : -up, Mathf.InverseLerp(0.5f, 0.9f, Mathf.Abs(forward.y)));
        return Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
    }

    void WalkWithKeyboard()
    {
        float forward = Input.GetAxisRaw("Vertical"), right = Input.GetAxisRaw("Horizontal");
        if (forward == 0f && right == 0f)
            return;
        float yaw = CameraYaw * Mathf.Deg2Rad, step = walkSpeed * Time.deltaTime;
        float north = (Mathf.Cos(yaw) * forward - Mathf.Sin(yaw) * right) * step;
        float east = (Mathf.Sin(yaw) * forward + Mathf.Cos(yaw) * right) * step;
        Move(north, east);
    }

    // A known position without GPS, e.g. in a room; the direction still comes from the gyroscope
    public void UseFixedPosition(double lat, double lon)
    {
        Latitude = lat;
        Longitude = lon;
        Accuracy = 0f;
        HasFix = true;
        fixedPosition = true;
        Status = "Pevná poloha (izba)";
    }

    public void StartSimulation(string status)
    {
        if (!Simulated && !HasFix)
        {
            Latitude = defaultLatitude;
            Longitude = defaultLongitude;
        }
        Simulated = true;
        HasFix = true;
        Accuracy = 0f;
        Status = status;
    }

    // Moves the simulated player, switching to simulation if it was not on
    public void Move(float north, float east)
    {
        if (!Simulated)
            StartSimulation("Simulácia (debug)");
        GeoMath.Offset(Latitude, Longitude, north, east, out var lat, out var lon);
        Latitude = lat;
        Longitude = lon;
    }
}

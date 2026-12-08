using Google.XR.ARCoreExtensions;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

// The precise mode: Google Geospatial (VPS) compares the camera image with Street View and
// tells where the phone is and which way it looks, to centimetres. Ghosts are then anchored
// to the terrain right at their saved place. Turned on only when chosen on the start screen.
[DefaultExecutionOrder(-200)]
public class GeoPrecise : MonoBehaviour
{
    public ARCoreExtensions extensions;
    public AREarthManager earth;
    public ARAnchorManager anchors;
    // Good enough to trust: position and heading accuracy
    public float maxHorizontalAccuracy = 10f;
    public float maxYawAccuracy = 15f;
    // How high above the ground the ghost floats
    public float ghostHeight = 1.5f;

    ARCoreExtensionsConfig config;
    float enabledAt;

    public bool Enabled { get; private set; }
    public bool Failed { get; private set; }
    public bool Localized { get; private set; }
    public GeospatialPose Pose { get; private set; }
    public string Status { get; private set; } = "vypnutý";

    public class AnchorRequest
    {
        public ResolveAnchorOnTerrainPromise promise;
        public ARGeospatialAnchor anchor;
        public bool failed;
    }

    void Awake()
    {
        // A copy, so turning the mode on does not change the asset; it starts off
        if (extensions != null && extensions.ARCoreExtensionsConfig != null)
        {
            config = Instantiate(extensions.ARCoreExtensionsConfig);
            config.GeospatialMode = GeospatialMode.Disabled;
            extensions.ARCoreExtensionsConfig = config;
        }
    }

    public void Enable()
    {
        if (config == null || ARSession.state == ARSessionState.Unsupported || ARSession.state == ARSessionState.NeedsInstall)
        {
            Fail("ARCore tu nie je");
            return;
        }
        config.GeospatialMode = GeospatialMode.Enabled;
        Enabled = true;
        enabledAt = Time.time;
        Status = "spúšťam…";
    }

    void Fail(string why)
    {
        if (config != null)
            config.GeospatialMode = GeospatialMode.Disabled;
        Enabled = false;
        Failed = true;
        Localized = false;
        Status = "nefunguje: " + why;
    }

    void Update()
    {
        if (!Enabled)
            return;
        if (ARSession.state != ARSessionState.SessionTracking)
        {
            Localized = false;
            Status = "čakám na AR…";
            return;
        }

        var supported = earth.IsGeospatialModeSupported(GeospatialMode.Enabled);
        if (supported == FeatureSupported.Unsupported)
        {
            Fail("telefón to nepodporuje");
            return;
        }

        var state = earth.EarthState;
        if (state == EarthState.ErrorNotAuthorized)
        {
            Fail("zlý API kľúč");
            return;
        }
        if (state != EarthState.Enabled)
        {
            Localized = false;
            Status = state == EarthState.ErrorEarthNotReady || state == EarthState.ErrorSessionNotReady
                ? "pripravujem…" : "chyba " + state;
            // A minute without the Earth starting means something is wrong, e.g. no internet
            if (Time.time - enabledAt > 60f && state != EarthState.ErrorEarthNotReady && state != EarthState.ErrorSessionNotReady)
                Fail(state.ToString());
            return;
        }

        if (earth.EarthTrackingState != TrackingState.Tracking)
        {
            Localized = false;
            Status = "hľadám sa v Street View… pozri sa na budovy okolo";
            return;
        }

        var pose = earth.CameraGeospatialPose;
        Pose = pose;
        // Once localized, a slightly worse moment does not throw it away
        float limit = Localized ? maxHorizontalAccuracy * 1.5f : maxHorizontalAccuracy;
        Localized = pose.HorizontalAccuracy <= limit && pose.OrientationYawAccuracy <= maxYawAccuracy * (Localized ? 1.5f : 1f);
        Status = Localized
            ? $"presne ±{pose.HorizontalAccuracy:F1} m, smer ±{pose.OrientationYawAccuracy:F0}°"
            : $"spresňujem… ±{pose.HorizontalAccuracy:F0} m, smer ±{pose.OrientationYawAccuracy:F0}° (pomaly sa obzri okolo)";
    }

    // Which way the camera looks, 0 = north, measured the same way as the camera yaw in the scene
    public float CameraHeading()
    {
        // The rotation is in east-up-north axes: x east, y up, z north
        var rotation = Pose.EunRotation;
        var forward = rotation * Vector3.forward;
        var up = rotation * Vector3.up;
        var heading = Vector3.Lerp(forward, forward.y < 0f ? up : -up, Mathf.InverseLerp(0.5f, 0.9f, Mathf.Abs(forward.y)));
        return Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
    }

    // Asks Google for an anchor on the ground at the place; the answer comes a moment later
    public AnchorRequest Resolve(double lat, double lon)
    {
        if (!Localized)
            return null;
        var request = new AnchorRequest();
        request.promise = anchors.ResolveAnchorOnTerrainAsync(lat, lon, ghostHeight, Quaternion.identity);
        return request;
    }

    // Checks whether the anchor is ready; true once it is
    public static bool Poll(AnchorRequest request)
    {
        if (request == null || request.failed)
            return false;
        if (request.anchor != null)
            return true;
        var promise = request.promise;
        if (promise.State == PromiseState.Pending)
            return false;
        var result = promise.State == PromiseState.Done ? promise.Result : null;
        if (result != null && result.TerrainAnchorState == TerrainAnchorState.Success && result.Anchor != null)
        {
            request.anchor = result.Anchor;
            return true;
        }
        request.failed = true;
        return false;
    }

    public static void Release(AnchorRequest request)
    {
        if (request == null)
            return;
        if (request.anchor != null)
            Destroy(request.anchor.gameObject);
        else if (request.promise != null && request.promise.State == PromiseState.Pending)
            request.promise.Cancel();
    }
}

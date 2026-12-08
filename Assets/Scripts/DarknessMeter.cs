using System;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

// How dark it is around the player, 0 = bright day, 1 = night.
// Measured by the camera when AR runs, otherwise estimated from the time of day.
public class DarknessMeter : MonoBehaviour
{
    public ARCameraManager cameraManager;
    // ARCore brightness at which it counts as fully light / fully dark
    public float brightAt = 0.45f;
    public float darkAt = 0.08f;

    public float Value { get; private set; }
    public string Source { get; private set; } = "";

    float cameraBrightness;
    float lastCameraTime = -100f;

    void OnEnable()
    {
        cameraManager.requestedLightEstimation = UnityEngine.XR.ARFoundation.LightEstimation.AmbientIntensity;
        cameraManager.frameReceived += OnFrame;
    }

    void OnDisable() => cameraManager.frameReceived -= OnFrame;

    void OnFrame(ARCameraFrameEventArgs args)
    {
        if (args.lightEstimation.averageBrightness.HasValue)
        {
            cameraBrightness = args.lightEstimation.averageBrightness.Value;
            lastCameraTime = Time.time;
        }
    }

    void Update()
    {
        if (Time.time - lastCameraTime < 2f)
        {
            Value = Mathf.InverseLerp(brightAt, darkAt, cameraBrightness);
            Source = "kamera";
        }
        else if (CameraFeed.Instance != null && CameraFeed.Instance.Running && CameraFeed.Instance.Brightness.HasValue)
        {
            // The plain camera image adjusts its exposure, so it needs a darker scene to count as night,
            // and changes as the phone turns, so the value follows it slowly
            float target = Mathf.InverseLerp(0.4f, 0.12f, CameraFeed.Instance.Brightness.Value);
            Value = Source == "kamera" ? Mathf.Lerp(Value, target, 0.3f * Time.deltaTime) : target;
            Source = "kamera";
        }
        else
        {
            Value = FromTimeOfDay(DateTime.Now);
            Source = "čas";
        }
    }

    // Dark at night, light during the day, gradual at dusk and dawn
    static float FromTimeOfDay(DateTime now)
    {
        float h = now.Hour + now.Minute / 60f;
        if (h < 6f || h >= 18f) return 1f;
        if (h < 8f) return 1f - (h - 6f) / 2f;
        if (h >= 16f) return (h - 16f) / 2f;
        return 0f;
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

// On phones without ARCore the back camera image is shown behind the ghosts, so the game
// still looks like AR. The image also tells how dark it is around the player.
public class CameraFeed : MonoBehaviour
{
    public static CameraFeed Instance { get; private set; }

    public Camera arCamera;
    // How far behind the ghosts the image is drawn, within the camera's far clipping plane
    public float distance = 15f;

    public bool Running => texture != null && texture.isPlaying && texture.width > 16;
    // Average brightness of the image, 0..1
    public float? Brightness { get; private set; }

    WebCamTexture texture;
    RectTransform canvasRect, imageRect;
    RawImage image;
    Color32[] pixels;
    float nextSample;

    IEnumerator Start()
    {
        Instance = this;
        if (Application.isEditor)
            yield break;

        // Wait until it is known whether ARCore runs, it shows the camera itself then
        float waited = 0f;
        while ((ARSession.state == ARSessionState.None || ARSession.state == ARSessionState.CheckingAvailability
                || ARSession.state == ARSessionState.Installing) && waited < 10f)
        {
            waited += Time.deltaTime;
            yield return null;
        }
        if (!SimLook.Active)
            yield break;

#if UNITY_ANDROID
        if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
        {
            Permission.RequestUserPermission(Permission.Camera);
            waited = 0f;
            while (!Permission.HasUserAuthorizedPermission(Permission.Camera) && waited < 30f)
            {
                waited += Time.deltaTime;
                yield return null;
            }
        }
#endif
        string deviceName = null;
        foreach (var device in WebCamTexture.devices)
            if (!device.isFrontFacing)
                deviceName = device.name;
        if (deviceName == null && WebCamTexture.devices.Length > 0)
            deviceName = WebCamTexture.devices[0].name;
        if (deviceName == null)
            yield break;

        texture = new WebCamTexture(deviceName, 1280, 720, 30);
        texture.Play();
        BuildBackground();
    }

    // A canvas far in front of the camera, so the ghosts are drawn over the image
    void BuildBackground()
    {
        var canvasGo = new GameObject("Camera Image", typeof(Canvas));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = arCamera;
        canvas.planeDistance = distance;
        canvas.sortingOrder = -100;
        canvasRect = (RectTransform)canvasGo.transform;

        var imageGo = new GameObject("Image", typeof(RectTransform), typeof(RawImage));
        imageRect = (RectTransform)imageGo.transform;
        imageRect.SetParent(canvasGo.transform, false);
        imageRect.anchorMin = imageRect.anchorMax = new Vector2(0.5f, 0.5f);
        image = imageGo.GetComponent<RawImage>();
        image.texture = texture;
        image.raycastTarget = false;
    }

    void Update()
    {
        if (!Running || imageRect == null)
            return;

        // The camera image comes rotated and sometimes mirrored, turn it upright and fill the screen
        int angle = texture.videoRotationAngle;
        bool sideways = angle == 90 || angle == 270;
        imageRect.localEulerAngles = new Vector3(0f, 0f, -angle);
        image.uvRect = texture.videoVerticallyMirrored ? new Rect(0f, 1f, 1f, -1f) : new Rect(0f, 0f, 1f, 1f);

        var screen = canvasRect.rect.size;
        var box = sideways ? new Vector2(screen.y, screen.x) : screen;
        float aspect = (float)texture.width / texture.height;
        imageRect.sizeDelta = box.x / box.y > aspect
            ? new Vector2(box.x, box.x / aspect)
            : new Vector2(box.y * aspect, box.y);

        if (Time.time >= nextSample)
        {
            nextSample = Time.time + 1f;
            SampleBrightness();
        }
    }

    void SampleBrightness()
    {
        int count = texture.width * texture.height;
        if (pixels == null || pixels.Length != count)
            pixels = new Color32[count];
        texture.GetPixels32(pixels);
        long sum = 0;
        int samples = 0;
        for (int i = 0; i < count; i += 37)
        {
            var c = pixels[i];
            sum += (299 * c.r + 587 * c.g + 114 * c.b) / 1000;
            samples++;
        }
        Brightness = sum / (255f * samples);
    }

    void OnDestroy()
    {
        if (texture != null)
            texture.Stop();
    }
}

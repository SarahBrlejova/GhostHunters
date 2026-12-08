using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using Random = UnityEngine.Random;

// The ghost hunt: ghosts wait at GPS spots, appear when you come close and are caught
// by holding the vacuum button. The darker it is, the rarer the ghosts.
public class GhostHuntGame : MonoBehaviour
{
    [Serializable]
    public class Spot
    {
        public double lat;
        public double lon;
        public bool caught;
        // GPS accuracy when the place was saved, in metres
        public float accuracy;
        // The ghost behind the window: shown at its real distance on the ground and seen from further away
        public bool real;
    }

    [Serializable]
    class SaveData
    {
        public List<Spot> spots = new List<Spot>();
        public int score;
        // Ghosts only wait on the places once the hunt is started, so saving places does not wake them
        public bool started;
        // Rarity of every ghost caught, for the inventory
        public List<int> inventory = new List<int>();
    }

    public Camera arCamera;
    public PlayerLocation location;
    public DarknessMeter darkness;
    public Ghost ghostPrefab;
    // The optional precise mode with Google Geospatial
    public GeoPrecise precise;

    // A ghost appears closer than this and disappears again further than hideRadius
    public float revealRadius = 20f;
    public float hideRadius = 30f;
    // Closer than this to the spot GPS is too rough to aim with, so the ghost stops moving
    public float lockRadius = 8f;
    // Seconds between vibration pulses while vacuuming
    public float vibrateInterval = 0.4f;

    static readonly string[] RarityNames = { "Bežný duch", "Vzácny duch", "Legendárny duch" };
    static readonly int[] RarityPoints = { 1, 3, 10 };
    // How long each ghost has to be vacuumed
    static readonly float[] CatchSeconds = { 1.2f, 1.8f, 2.5f };
    static readonly Color[] RarityColors =
    {
        new Color(0.9f, 0.95f, 1f),
        new Color(0.4f, 0.75f, 1f),
        new Color(0.8f, 0.45f, 1f),
    };
    const string SaveKey = "ghost_hunt_save";
    // The ghost outside the window and the room it is watched from
    const float WindowRadius = 60f;
    // The ground is about where the phone is held above it, without any floor of a building
    const float WindowGroundBelow = 1.4f;

    SaveData save;
    Ghost ghost;
    Spot ghostSpot;
    bool summoned;
    bool homeLocked;
    bool vacuuming;
    bool ghostOnScreen;
    float progress;
    float nextVibrate;
    string message;
    float messageUntil;

    Font font;
    Text menuText, huntButtonText, messageText;
    Image vacuumIcon;
    GameObject messageBubble;
    RectTransform arrow;
    Image arrowImage, vacuumFill;
    Text arrowDistance;
    HoldButton vacuumButton;
    MiniGame miniGame;
    HuntPanels panels;
    // Which duel game the current ghost got, -1 before its first duel
    int ghostDuel = -1;
    LineRenderer beam;
    GameObject debugPanel;
    GameObject startPanel;
    // The ghost's anchor at its real place, in the precise mode
    GeoPrecise.AnchorRequest ghostAnchor;
    bool preciseFailNotified;

    void Awake()
    {
        // The AR camera only drew up to 20 m; ghosts outside the window are further
        arCamera.farClipPlane = 300f;
        mapTiles = gameObject.AddComponent<MapTiles>();
        save = JsonUtility.FromJson<SaveData>(PlayerPrefs.GetString(SaveKey, "{}")) ?? new SaveData();
        BuildUI();
    }

    void Save()
    {
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(save));
        PlayerPrefs.Save();
    }

    void Update()
    {
        Spot target = null;
        double distance = double.MaxValue, bearing = 0;
        if (location.HasFix)
            foreach (var spot in save.spots)
            {
                if (spot.caught)
                    continue;
                double d = GeoMath.Distance(location.Latitude, location.Longitude, spot.lat, spot.lon);
                if (d < distance)
                {
                    distance = d;
                    target = spot;
                    bearing = GeoMath.Bearing(location.Latitude, location.Longitude, spot.lat, spot.lon);
                }
            }

        // The ghost chosen on the map comes out first when it is close enough
        if (ghost == null && save.started && selectedSpot >= 0 && selectedSpot < save.spots.Count && location.HasFix
            && !save.spots[selectedSpot].caught)
        {
            var chosen = save.spots[selectedSpot];
            double d = GeoMath.Distance(location.Latitude, location.Longitude, chosen.lat, chosen.lon);
            if (d < (chosen.real ? WindowRadius : revealRadius))
                Spawn(chosen, false);
        }
        if (ghost == null && save.started && target != null && distance < (target.real ? WindowRadius : revealRadius))
            Spawn(target, false);
        if (ghost != null && !ghost.Caught && !summoned && ghostSpot != null)
        {
            // Precise mode: the ghost floats right at its real place, anchored to the ground
            if (ghostAnchor == null && precise != null && precise.Localized)
                ghostAnchor = precise.Resolve(ghostSpot.lat, ghostSpot.lon);
            if (GeoPrecise.Poll(ghostAnchor))
                ghost.Home = ghostAnchor.anchor.transform.position;
            // Otherwise it waits in the direction of its spot; close to it GPS is too rough, so it stays put
            else if (!homeLocked)
            {
                ghost.Home = HomeForSpot(ghostSpot, out double toSpot);
                // The ghost outside is placed once and then stays there, held by AR tracking
                homeLocked = toSpot < lockRadius || ghostSpot.real;
            }
        }
        if (precise != null && precise.Failed && !preciseFailNotified)
        {
            preciseFailNotified = true;
            Notify("Presný režim nefunguje (" + precise.Status.Replace("nefunguje: ", "") + "), hľadáš cez GPS");
        }
        if (ghost != null && !ghost.Caught && !summoned && ghostSpot != null && location.HasFix && !miniGame.Running
            && GeoMath.Distance(location.Latitude, location.Longitude, ghostSpot.lat, ghostSpot.lon) > (ghostSpot.real ? WindowRadius + 10f : hideRadius))
        {
            Destroy(ghost.gameObject);
            DropAnchor();
            ghost = null;
            message = "Duch ti utiekol, vráť sa bližšie!";
            messageUntil = Time.time + 3f;
        }

        UpdateCatching();
        // The arrow points to the ghost chosen on the map, if there is one still waiting
        if (selectedSpot >= save.spots.Count || (selectedSpot >= 0 && save.spots[selectedSpot].caught))
            selectedSpot = -1;
        if (selectedSpot >= 0 && location.HasFix)
        {
            target = save.spots[selectedSpot];
            distance = GeoMath.Distance(location.Latitude, location.Longitude, target.lat, target.lon);
            bearing = GeoMath.Bearing(location.Latitude, location.Longitude, target.lat, target.lon);
        }
        UpdateUI(target, distance, bearing);
    }

    // inFront: the debug summon puts the ghost right in front of the player instead of towards its spot
    void Spawn(Spot spot, bool inFront)
    {
        ghostDuel = -1;
        DropAnchor();
        ghostSpot = spot;
        summoned = inFront;
        homeLocked = inFront;
        ghost = Instantiate(ghostPrefab);
        var cam = arCamera.transform;
        var home = inFront || spot == null
            ? cam.position + Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized * 2.5f + Vector3.down * 0.2f
            : HomeForSpot(spot, out _);
        // The ghost outside is far away, so it is much bigger to be seen from the window
        ghost.Init(RollRarity(darkness.Value), cam, home, spot != null && spot.real && !inFront ? 4f : 1f);
        progress = 0f;
        Handheld.Vibrate();
    }

    // A point in the scene in the real-world direction of the spot: north from GPS and the gyroscope.
    // The closer the player gets, the closer and bigger the ghost.
    Vector3 HomeForSpot(Spot spot, out double distance)
    {
        distance = GeoMath.Distance(location.Latitude, location.Longitude, spot.lat, spot.lon);
        double bearing = GeoMath.Bearing(location.Latitude, location.Longitude, spot.lat, spot.lon);
        var cam = arCamera.transform;
        // How the scene is turned against the real north
        float northOffset = location.NorthOffset;
        float sceneYaw = (float)bearing - northOffset;
        float shown = Mathf.Lerp(2.5f, 6f, Mathf.InverseLerp(lockRadius, revealRadius, (float)distance));
        var flat = new Vector3(cam.position.x, 0f, cam.position.z);
        if (spot.real)
            return flat + Quaternion.Euler(0f, sceneYaw, 0f) * Vector3.forward * (float)distance + Vector3.up * (cam.position.y - WindowGroundBelow);
        return flat + Quaternion.Euler(0f, sceneYaw, 0f) * Vector3.forward * shown + Vector3.up * (cam.position.y - 0.25f);
    }

    // In the dark the rare and legendary ghosts come out
    static GhostRarity RollRarity(float darkness)
    {
        float legendary = Mathf.Lerp(0f, 0.35f, darkness);
        float rare = Mathf.Lerp(0.2f, 0.45f, darkness);
        float roll = Random.value;
        if (roll < legendary) return GhostRarity.Legendary;
        if (roll < legendary + rare) return GhostRarity.Rare;
        return GhostRarity.Common;
    }

    void UpdateCatching()
    {
        if (ghost == null || ghost.Caught)
        {
            progress = 0f;
            vacuuming = false;
            beam.enabled = false;
            return;
        }

        // During the duel the ghost hangs in the beam, struggling
        if (miniGame.Running)
        {
            ghost.SetPull(1f, true);
            vacuuming = true;
            UpdateBeam();
            vacuuming = false;
            return;
        }

        // The vacuum works while the button is held and the ghost is on screen
        var vp = arCamera.WorldToViewportPoint(ghost.VisualCenter);
        ghostOnScreen = vp.z > 0f && vp.x > 0f && vp.x < 1f && vp.y > 0f && vp.y < 1f;
        vacuuming = vacuumButton.Held && ghostOnScreen;
        float catchTime = CatchSeconds[(int)ghost.Rarity];
        // Letting go gives the ghost time to recover, but not all at once
        progress = Mathf.Clamp01(progress + (vacuuming ? Time.deltaTime / catchTime : -Time.deltaTime / (catchTime * 1.5f)));
        ghost.SetPull(progress, vacuuming);
        UpdateBeam();

        if (vacuuming && Time.time >= nextVibrate)
        {
            Handheld.Vibrate();
            nextVibrate = Time.time + vibrateInterval;
        }

        // Fully vacuumed, the ghost fights back: winning the duel catches it
        if (progress >= 1f)
        {
            Handheld.Vibrate();
            // A ghost that broke free is fought with the same game again
            miniGame.Begin(ghost.Rarity, ghostDuel, OnDuelFinished);
            ghostDuel = miniGame.LastKind;
        }
    }

    void OnDuelFinished(bool won)
    {
        if (ghost == null)
            return;
        if (won)
        {
            int points = RarityPoints[(int)ghost.Rarity];
            save.score += points;
            save.inventory.Add((int)ghost.Rarity);
            if (ghostSpot != null)
                ghostSpot.caught = true;
            Save();
            ghost.Catch();
            DropAnchor();
            ghost = null;
            ghostSpot = null;
        }
        else
        {
            ghost.SetPull(0f, false);
        }
        progress = 0f;
        vacuuming = false;
        beam.enabled = false;
    }

    // A wavy beam of light from the bottom of the phone into the ghost
    void UpdateBeam()
    {
        beam.enabled = vacuuming;
        if (!vacuuming)
            return;
        var cam = arCamera.transform;
        var from = cam.position + cam.forward * 0.3f - cam.up * 0.18f;
        var to = ghost.VisualCenter;
        var side = cam.right;
        for (int i = 0; i < beam.positionCount; i++)
        {
            float t = i / (beam.positionCount - 1f);
            float wave = Mathf.Sin(t * 12f - Time.time * 25f) * 0.04f * Mathf.Sin(t * Mathf.PI);
            beam.SetPosition(i, Vector3.Lerp(from, to, t) + side * wave);
        }
        var color = RarityColors[(int)ghost.Rarity];
        color.a = 0.6f + 0.3f * Mathf.Sin(Time.time * 40f);
        beam.startColor = beam.endColor = color;
    }

    // ---------- Debug actions ----------

    // Ten ghosts scattered up to 500 m around the player, never inside a building, and the hunt starts
    void CreateTestRoute()
    {
        if (!location.HasFix)
        {
            Notify("Najprv počkaj na GPS signál");
            return;
        }
        if (routeBusy)
            return;
        StartCoroutine(CreateRoute(location.Latitude, location.Longitude));
    }

    bool routeBusy, routeWaiting;
    MapTiles mapTiles;
    // The ghost chosen on the map, -1 for the nearest one
    int selectedSpot = -1;

    IEnumerator CreateRoute(double lat0, double lon0)
    {
        routeBusy = true;
        const int count = 10;
        const float maxDistance = 500f;

        // The map around, to see where the buildings, water and busy roads are
        routeWaiting = true;
        yield return mapTiles.LoadAround(lat0, lon0, maxDistance + 20f, 15f);
        routeWaiting = false;

        save.spots.Clear();
        selectedSpot = -1;
        for (int i = 0; i < count; i++)
        {
            // Spread all around and from near to far, so there is always a ghost close by
            for (int attempt = 0; attempt < 60; attempt++)
            {
                float angle = (i * 360f / count + Random.Range(-15f, 15f)) * Mathf.Deg2Rad;
                float distance = Mathf.Lerp(40f, maxDistance, (i % 5) / 4f) * Random.Range(0.75f, 1f);
                GeoMath.Offset(lat0, lon0, Mathf.Cos(angle) * distance, Mathf.Sin(angle) * distance, out var lat, out var lon);
                bool blocked = mapTiles.IsBlocked(lat, lon, 5f);
                if (blocked && attempt < 59)
                    continue;
                save.spots.Add(new Spot { lat = lat, lon = lon });
                break;
            }
        }
        save.started = true;
        Save();
        Notify($"Lov spustený: {count} duchov do 500 m");
        debugPanel.SetActive(false);
        routeBusy = false;
    }

    void AddSpotHere()
    {
        if (!location.HasFix)
        {
            Notify("Najprv počkaj na GPS signál");
            return;
        }
        save.spots.Add(new Spot { lat = location.Latitude, lon = location.Longitude, accuracy = location.Accuracy });
        Save();
        Notify($"Miesto {save.spots.Count} uložené (presnosť ±{location.Accuracy:F0} m)");
    }

    void SummonGhost()
    {
        miniGame.Cancel();
        if (ghost != null)
            Destroy(ghost.gameObject);
            DropAnchor();
        Spot nearest = null;
        double best = double.MaxValue;
        foreach (var spot in save.spots)
        {
            if (spot.caught)
                continue;
            double d = GeoMath.Distance(location.Latitude, location.Longitude, spot.lat, spot.lon);
            if (d < best)
            {
                best = d;
                nearest = spot;
            }
        }
        // A summoned ghost stays until caught, wherever the player is
        Spawn(nearest, true);
        // The panel would cover the ghost
        debugPanel.SetActive(false);
    }

    void ToggleHunt()
    {
        save.started = !save.started;
        Save();
        if (!save.started && ghost != null && !summoned)
        {
            miniGame.Cancel();
            Destroy(ghost.gameObject);
            DropAnchor();
            ghost = null;
            ghostSpot = null;
        }
        Notify(save.started ? $"Lov spustený! Duchovia čakajú na {save.spots.Count} miestach." : "Lov zastavený, môžeš ukladať miesta.");
        if (save.started)
            debugPanel.SetActive(false);
    }

    // Starts over: no ghost, no saved places, no points
    void ResetAll()
    {
        miniGame.Cancel();
        if (ghost != null)
            Destroy(ghost.gameObject);
            DropAnchor();
        ghost = null;
        ghostSpot = null;
        summoned = false;
        homeLocked = false;
        progress = 0f;
        save = new SaveData();
        selectedSpot = -1;
        Save();
        Notify("Všetko vynulované");
    }

    void DropAnchor()
    {
        GeoPrecise.Release(ghostAnchor);
        ghostAnchor = null;
    }

    void Notify(string text, float seconds = 3f)
    {
        message = text;
        messageUntil = Time.time + seconds;
    }

    // ---------- UI ----------

    static readonly Color PanelColor = new Color(0.1f, 0.06f, 0.2f, 0.96f);
    static readonly Color ButtonColor = new Color(0.33f, 0.24f, 0.62f, 1f);

    void UpdateUI(Spot target, double distance, double bearing)
    {
        // The arrow points to the nearest waiting ghost while the hunt is on
        bool showArrow = false;
        if (location.HasFix && save.started && ghost == null && target != null)
        {
            showArrow = true;
            float relative = (float)bearing - location.Heading;
            arrow.localRotation = Quaternion.Euler(0f, 0f, -relative);
        }
        arrowDistance.text = showArrow ? Mathf.RoundToInt((float)distance) + " m" : "";

        bool ghostVisible = ghost != null && !ghost.Caught;
        if (ghostVisible)
        {
            // The icon throbs while vacuuming
            float pulse = vacuuming ? 1f + 0.08f * Mathf.Sin(Time.time * 30f) : 1f;
            vacuumIcon.rectTransform.localScale = Vector3.one * pulse;

            // A big arrow at the edge of the screen on the side where the ghost is, until it is on screen
            var cam = arCamera.transform;
            var toGhost = Vector3.ProjectOnPlane(ghost.transform.position - cam.position, Vector3.up);
            float relative = Vector3.SignedAngle(Vector3.ProjectOnPlane(cam.forward, Vector3.up), toGhost, Vector3.up);
            if (!ghostOnScreen)
            {
                showArrow = true;
                PlaceArrowAtEdge(relative > 0f);
            }
        }
        if (!ghostVisible || !showArrow)
            PlaceArrowAtTop();
        arrow.gameObject.SetActive(showArrow && !startPanel.activeSelf);
        arrowDistance.gameObject.SetActive(showArrow && !startPanel.activeSelf && !ghostVisible);
        arrowImage.color = ghostVisible ? RarityColors[(int)ghost.Rarity] : new Color(0.6f, 0.9f, 1f);
        vacuumButton.gameObject.SetActive(ghostVisible && !debugPanel.activeSelf && !miniGame.Running && !panels.AnyOpen);
        panels.Refresh(save.spots, save.inventory, save.score, location.Latitude, location.Longitude, location.HasFix, selectedSpot);
        vacuumFill.fillAmount = progress;
        vacuumFill.color = vacuuming ? new Color(0.4f, 1f, 0.6f, 0.9f) : new Color(0.4f, 1f, 0.6f, 0.5f);

        // Short messages in a bubble that disappears again
        bool showMessage = (routeWaiting || Time.time < messageUntil) && !startPanel.activeSelf && !miniGame.Running;
        messageBubble.SetActive(showMessage);
        if (showMessage)
            messageText.text = routeWaiting ? "Pripravujem trasu…" : message;

        if (debugPanel.activeSelf)
        {
            bool google = precise != null && (precise.Enabled || precise.Failed);
            string where = google ? "Google Street View: " + precise.Status
                : location.HasFix ? $"GPS: presnosť ±{location.Accuracy:F0} m"
                : "GPS: " + location.Status;
            int waiting = save.spots.FindAll(s => !s.caught).Count;
            menuText.text = $"{where}\nDuchovia čakajú na {waiting} miestach";
            huntButtonText.text = save.started ? "Zastav lov" : "Spusti lov";
        }
    }

    // At the top, pointing towards the next ghost on the map
    void PlaceArrowAtTop()
    {
        Place(arrow, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-70, -200), new Vector2(70, -60));
    }

    void PlaceArrowAtEdge(bool right)
    {
        if (right)
            Place(arrow, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-230, -100), new Vector2(-30, 100));
        else
            Place(arrow, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(30, -100), new Vector2(230, 100));
        arrow.localRotation = Quaternion.Euler(0f, 0f, right ? -90f : 90f);
    }

    void BuildUI()
    {
        if (FindObjectOfType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        rounded = RoundedSprite();

        var canvasGo = new GameObject("UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1920);
        scaler.matchWidthOrHeight = 0.5f;
        var root = canvasGo.transform;

        // Arrow pointing to the nearest ghost
        arrow = Rect("Arrow", root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, Vector2.zero);
        PlaceArrowAtTop();
        arrowImage = arrow.gameObject.AddComponent<Image>();
        // An arrow: a shaft with a head pointing up
        arrowImage.sprite = MakeSprite(128, (x, y) =>
            (y > 0.05f && y < 0.55f && Mathf.Abs(x - 0.5f) < 0.1f)
            || (y >= 0.5f && y < 0.95f && Mathf.Abs(x - 0.5f) < (0.95f - y) * 1f));
        arrowImage.color = new Color(0.6f, 0.9f, 1f);
        // Dark edge, so the arrow is visible on a light sky too
        var outline = arrow.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        outline.effectDistance = new Vector2(4f, -4f);
        // How far the ghost is, under the arrow
        var distRect = Rect("ArrowDistance", root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-160, -275), new Vector2(160, -205));
        arrowDistance = Label(distRect, "", 52, Color.white, Vector2.zero, Vector2.zero);
        var distOutline = arrowDistance.gameObject.AddComponent<Outline>();
        distOutline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        distOutline.effectDistance = new Vector2(3f, -3f);

        // Round vacuum button at the bottom; the ring around it fills while the ghost is sucked in
        var vacuum = Rect("Vacuum", root, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-140, 30), new Vector2(140, 310));
        var vacuumBack = vacuum.gameObject.AddComponent<Image>();
        vacuumBack.sprite = CircleSprite(0f);
        vacuumBack.color = new Color(0.12f, 0.08f, 0.26f, 0.92f);
        vacuumButton = vacuum.gameObject.AddComponent<HoldButton>();
        var track = Rect("Track", vacuum, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
        track.sprite = CircleSprite(0.84f);
        track.color = new Color(1f, 1f, 1f, 0.18f);
        track.raycastTarget = false;
        vacuumFill = Rect("Fill", vacuum, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
        vacuumFill.sprite = track.sprite;
        vacuumFill.type = Image.Type.Filled;
        vacuumFill.fillMethod = Image.FillMethod.Radial360;
        vacuumFill.fillOrigin = (int)Image.Origin360.Top;
        vacuumFill.fillClockwise = true;
        vacuumFill.fillAmount = 0f;
        vacuumFill.raycastTarget = false;
        vacuumIcon = Rect("Icon", vacuum, Vector2.zero, Vector2.one, new Vector2(50, 50), new Vector2(-50, -50)).gameObject.AddComponent<Image>();
        vacuumIcon.sprite = HandArt.Vacuum();
        vacuumIcon.preserveAspect = true;
        vacuumIcon.raycastTarget = false;
        vacuum.gameObject.SetActive(false);

        // The vacuum beam, drawn with the same glowing material as the ghost's aura
        beam = new GameObject("Vacuum Beam").AddComponent<LineRenderer>();
        beam.sharedMaterial = ghostPrefab.aura.GetComponent<ParticleSystemRenderer>().sharedMaterial;
        beam.positionCount = 24;
        beam.widthCurve = AnimationCurve.Linear(0f, 0.04f, 1f, 0.35f);
        beam.textureMode = LineTextureMode.Stretch;
        beam.enabled = false;

        // The map and the inventory
        panels = gameObject.AddComponent<HuntPanels>();
        panels.Build(root, font, rounded, mapTiles);
        panels.onSelect = i => selectedSpot = i;

        // The duel with a vacuumed ghost
        miniGame = gameObject.AddComponent<MiniGame>();
        miniGame.Build(root, font);

        BuildMenu(root);

        // A bubble for short messages, at the top
        var bubble = Rect("Message", root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-470, -360), new Vector2(470, -220));
        var bubbleImage = bubble.gameObject.AddComponent<Image>();
        bubbleImage.sprite = rounded;
        bubbleImage.type = Image.Type.Sliced;
        bubbleImage.color = new Color(0.1f, 0.06f, 0.2f, 0.88f);
        bubbleImage.raycastTarget = false;
        messageText = Label(bubble, "", 38, Color.white, new Vector2(30, 10), new Vector2(-30, -10));
        messageBubble = bubble.gameObject;
        messageBubble.SetActive(false);

        BuildStartScreen(root);
    }

    // The ŠTART menu: everything to set up the hunt
    void BuildMenu(Transform root)
    {
        var toggle = Button(root, "ŠTART", () => debugPanel.SetActive(!debugPanel.activeSelf));
        Place(toggle, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-250, 40), new Vector2(-30, 190));
        toggle.GetComponentInChildren<Text>().fontStyle = FontStyle.Bold;

        var panel = Rect("Menu", root, new Vector2(0, 0), new Vector2(1, 0), new Vector2(30, 210), new Vector2(-30, 1110));
        var panelImage = panel.gameObject.AddComponent<Image>();
        panelImage.sprite = rounded;
        panelImage.type = Image.Type.Sliced;
        panelImage.color = PanelColor;
        debugPanel = panel.gameObject;

        var title = Label(panel, "Štart", 60, Color.white, Vector2.zero, Vector2.zero);
        Place(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -110), new Vector2(-40, -20));
        title.fontStyle = FontStyle.Bold;
        menuText = Label(panel, "", 32, new Color(0.78f, 0.75f, 1f), Vector2.zero, Vector2.zero);
        Place(menuText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -220), new Vector2(-40, -110));

        var list = Rect("Buttons", panel, Vector2.zero, Vector2.one, new Vector2(40, 40), new Vector2(-40, -240));
        var layout = list.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 22;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = true;
        Button(list, "Trasa okolo mňa", CreateTestRoute);
        Button(list, "Ulož miesto tu", AddSpotHere);
        Button(list, "Privolaj ducha", SummonGhost);
        huntButtonText = Button(list, "Spusti lov", ToggleHunt).GetComponentInChildren<Text>();
        Button(list, "Reset všetkého", ResetAll).GetComponent<Image>().color = new Color(0.55f, 0.2f, 0.32f, 1f);
        foreach (var text in list.GetComponentsInChildren<Text>())
            text.fontSize = 40;
        debugPanel.SetActive(false);
    }

    // At the start: hunt with GPS only, or precisely with Google Street View
    void BuildStartScreen(Transform root)
    {
        var panel = Rect("Start", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var background = panel.gameObject.AddComponent<Image>();
        background.sprite = GradientSprite(new Color(0.2f, 0.09f, 0.38f), new Color(0.03f, 0.02f, 0.08f));
        startPanel = panel.gameObject;

        // A glowing ghost above the title
        var glow = Rect("Glow", panel, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-300, -880), new Vector2(300, -280)).gameObject.AddComponent<Image>();
        glow.sprite = GlowSprite();
        glow.color = new Color(0.65f, 0.45f, 1f, 0.55f);
        glow.raycastTarget = false;
        var icon = Rect("Ghost", panel, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-170, -760), new Vector2(170, -400)).gameObject.AddComponent<Image>();
        icon.sprite = HandArt.Ghost();
        icon.preserveAspect = true;
        icon.raycastTarget = false;

        var title = Label(panel, "GHOST HUNTERS", 100, Color.white, Vector2.zero, Vector2.zero);
        Place(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -1010), new Vector2(-20, -860));
        title.fontStyle = FontStyle.Bold;
        var shadow = title.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0.6f, 0.3f, 1f, 0.8f);
        shadow.effectDistance = new Vector2(0f, -8f);

        var gps = Button(panel, "GPS", () => ChooseMode(false));
        Place(gps, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-400, 560), new Vector2(400, 760));
        gps.GetComponent<Image>().color = new Color(0.16f, 0.55f, 0.6f, 1f);

        var exact = Button(panel, "GOOGLE STREET VIEW", () => ChooseMode(true));
        Place(exact, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-400, 300), new Vector2(400, 500));
        exact.GetComponent<Image>().color = new Color(0.45f, 0.28f, 0.85f, 1f);

        foreach (var button in new[] { gps, exact })
        {
            var label = button.GetComponentInChildren<Text>();
            label.fontSize = 54;
            label.fontStyle = FontStyle.Bold;
        }
    }

    Sprite rounded;

    // A white rounded rectangle that stretches without bending its corners
    static Sprite RoundedSprite()
    {
        const int size = 96;
        const float radius = 36f;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(radius - (x + 0.5f), (x + 0.5f) - (size - radius), 0f);
                float dy = Mathf.Max(radius - (y + 0.5f), (y + 0.5f) - (size - radius), 0f);
                float alpha = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
    }

    static Sprite GradientSprite(Color top, Color bottom)
    {
        var tex = new Texture2D(1, 256, TextureFormat.RGBA32, false);
        for (int y = 0; y < 256; y++)
            tex.SetPixel(0, y, Color.Lerp(bottom, top, y / 255f));
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, 1, 256), new Vector2(0.5f, 0.5f));
    }

    // A white disc, or a ring when inner > 0 (as a part of the radius)
    static Sprite CircleSprite(float inner)
    {
        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f));
                float outer = size / 2f - 1f;
                float alpha = Mathf.Clamp01(outer - r + 0.5f);
                if (inner > 0f)
                    alpha = Mathf.Min(alpha, Mathf.Clamp01(r - outer * inner + 0.5f));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    static Sprite GlowSprite()
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01(1f - d), 2f)));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    void ChooseMode(bool exact)
    {
        startPanel.SetActive(false);
        if (exact && precise != null)
            precise.Enable();
    }

    RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        Place(rect, anchorMin, anchorMax, offsetMin, offsetMax);
        return rect;
    }

    static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    Text Label(Transform parent, string text, int size, Color color, Vector2 offsetMin, Vector2 offsetMax)
    {
        var rect = Rect("Text", parent, Vector2.zero, Vector2.one, offsetMin, offsetMax);
        var t = rect.gameObject.AddComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.raycastTarget = false;
        return t;
    }

    RectTransform Button(Transform parent, string label, UnityEngine.Events.UnityAction onClick)
    {
        var rect = Rect(label, parent, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = rounded;
        image.type = Image.Type.Sliced;
        image.color = ButtonColor;
        rect.gameObject.AddComponent<Button>().onClick.AddListener(onClick);
        Label(rect, label, 34, Color.white, Vector2.zero, Vector2.zero);
        return rect;
    }

    static Sprite MakeSprite(int size, Func<float, float, bool> inside)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                tex.SetPixel(x, y, inside((x + 0.5f) / size, (y + 0.5f) / size) ? Color.white : Color.clear);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
}

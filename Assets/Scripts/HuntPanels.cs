using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The MAPA and INVENTÁR buttons with their panels: a street map from OpenStreetMap with the
// player as a dot and the ghosts where they wait (tap one to choose it), and a list of the
// ghosts caught so far.
public class HuntPanels : MonoBehaviour
{
    static readonly string[] RarityNames = { "Bežný duch", "Vzácny duch", "Legendárny duch" };
    static readonly int[] RarityPoints = { 1, 3, 10 };
    static readonly Color[] RarityColors =
    {
        new Color(0.92f, 0.94f, 1f),
        new Color(0.4f, 0.75f, 1f),
        new Color(0.8f, 0.45f, 1f),
    };
    static readonly Color Waiting = new Color(0.75f, 0.45f, 1f);
    static readonly Color Chosen = new Color(1f, 0.82f, 0.2f);
    static readonly Color CaughtColor = new Color(0.55f, 0.55f, 0.6f);
    // How big one map tile is drawn on screen
    const float TileUnits = 410f;

    Font font;
    GameObject mapPanel, inventoryPanel;
    RectTransform mapView, mapContent, playerDot;
    Text mapMessage;
    MapTiles tiles;
    readonly Dictionary<long, RawImage> shownTiles = new Dictionary<long, RawImage>();
    readonly List<Image> markers = new List<Image>();
    Sprite ghostSprite;
    Text[] rarityCounts;
    Text inventoryTotal;

    // Called with the index of the ghost tapped on the map
    public System.Action<int> onSelect;

    public bool AnyOpen => mapPanel.activeSelf || inventoryPanel.activeSelf;

    Sprite rounded;

    public void Build(Transform canvas, Font font, Sprite rounded, MapTiles tiles)
    {
        this.font = font;
        this.rounded = rounded;
        this.tiles = tiles;
        ghostSprite = HandArt.Ghost();

        // Picture buttons: a map and a jar with a caught ghost
        var mapButton = IconButton(canvas, HandArt.Map(), () => Toggle(mapPanel));
        Place(mapButton, new Vector2(0, 0), new Vector2(0, 0), new Vector2(30, 40), new Vector2(180, 190));
        var inventoryButton = IconButton(canvas, HandArt.Jar(), () => Toggle(inventoryPanel));
        Place(inventoryButton, new Vector2(0, 0), new Vector2(0, 0), new Vector2(200, 40), new Vector2(350, 190));

        BuildMap(canvas);
        BuildInventory(canvas);
    }

    void Toggle(GameObject panel)
    {
        bool open = !panel.activeSelf;
        mapPanel.SetActive(false);
        inventoryPanel.SetActive(false);
        panel.SetActive(open);
    }

    void BuildMap(Transform canvas)
    {
        var panel = Rect("Map", canvas, Vector2.zero, Vector2.one, new Vector2(30, 210), new Vector2(-30, -60));
        RoundedPanel(panel);
        mapPanel = panel.gameObject;

        // The map, cut to the panel
        mapView = Rect("View", panel, Vector2.zero, Vector2.one, new Vector2(16, 16), new Vector2(-16, -16));
        mapView.gameObject.AddComponent<Image>().color = new Color(0.93f, 0.92f, 0.89f);
        mapView.gameObject.AddComponent<RectMask2D>();
        mapContent = Rect("Content", mapView, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

        // The player: a blue dot with a white edge
        playerDot = Rect("Me", mapView, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-24, -24), new Vector2(24, 24));
        var edge = playerDot.gameObject.AddComponent<Image>();
        edge.sprite = HandArt.Disc();
        edge.raycastTarget = false;
        var dot = Rect("Dot", playerDot, Vector2.zero, Vector2.one, new Vector2(7, 7), new Vector2(-7, -7)).gameObject.AddComponent<Image>();
        dot.sprite = edge.sprite;
        dot.color = new Color(0.15f, 0.5f, 1f);
        dot.raycastTarget = false;

        // The map's licence asks to name OpenStreetMap
        var credit = Label(mapView, "© OpenStreetMap", 22, new Color(0.25f, 0.25f, 0.3f), Vector2.zero, Vector2.zero);
        Place(credit.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-230, 4), new Vector2(-8, 36));
        credit.alignment = TextAnchor.LowerRight;

        // Why the map is empty, if it is
        mapMessage = Label(mapView, "", 40, new Color(0.2f, 0.15f, 0.35f), Vector2.zero, Vector2.zero);
        Place(mapMessage.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -110), new Vector2(0, -20));

        mapPanel.SetActive(false);
    }

    void BuildInventory(Transform canvas)
    {
        var panel = Rect("Inventory", canvas, Vector2.zero, Vector2.one, new Vector2(30, 210), new Vector2(-30, -60));
        RoundedPanel(panel);
        inventoryPanel = panel.gameObject;

        var title = Label(panel, "Chytení duchovia", 50, Color.white, Vector2.zero, Vector2.zero);
        Place(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -130), new Vector2(0, -30));
        title.fontStyle = FontStyle.Bold;

        rarityCounts = new Text[3];
        for (int i = 0; i < 3; i++)
        {
            float top = -180 - i * 200;
            var icon = Rect("Icon", panel, new Vector2(0, 1), new Vector2(0, 1), new Vector2(60, top - 170), new Vector2(230, top)).gameObject.AddComponent<Image>();
            icon.sprite = ghostSprite;
            icon.color = RarityColors[i];
            icon.preserveAspect = true;
            rarityCounts[i] = Label(panel, "", 44, Color.white, Vector2.zero, Vector2.zero);
            Place(rarityCounts[i].rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(260, top - 170), new Vector2(-40, top));
            rarityCounts[i].alignment = TextAnchor.MiddleLeft;
        }
        inventoryTotal = Label(panel, "", 46, new Color(1f, 0.9f, 0.5f), Vector2.zero, Vector2.zero);
        Place(inventoryTotal.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -900), new Vector2(-40, -790));
        inventoryTotal.fontStyle = FontStyle.Bold;

        inventoryPanel.SetActive(false);
    }

    // Called every frame by the game with the current state
    public void Refresh(List<GhostHuntGame.Spot> spots, List<int> inventory, int score, double lat, double lon, bool hasFix, int selected)
    {
        if (mapPanel.activeSelf)
            RefreshMap(spots, lat, lon, hasFix, selected);
        if (inventoryPanel.activeSelf)
            RefreshInventory(inventory, score);
    }

    void RefreshMap(List<GhostHuntGame.Spot> spots, double lat, double lon, bool hasFix, int selected)
    {
        mapMessage.text = !hasFix ? "Čakám na GPS…" : spots.Count == 0 ? "Žiadni duchovia" : "";
        playerDot.gameObject.SetActive(hasFix);
        if (!hasFix)
        {
            foreach (var m in markers)
                m.gameObject.SetActive(false);
            return;
        }

        // The player stays in the middle, the map moves under them, north up
        MapTiles.ToPixel(lat, lon, out var cx, out var cy);
        float scale = TileUnits / MapTiles.TileSize;
        var half = mapView.rect.size / 2f / scale;
        int x0 = Mathf.FloorToInt((float)((cx - half.x) / MapTiles.TileSize)), x1 = Mathf.FloorToInt((float)((cx + half.x) / MapTiles.TileSize));
        int y0 = Mathf.FloorToInt((float)((cy - half.y) / MapTiles.TileSize)), y1 = Mathf.FloorToInt((float)((cy + half.y) / MapTiles.TileSize));

        var needed = new HashSet<long>();
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
            {
                long key = MapTiles.Key(x, y);
                needed.Add(key);
                if (!shownTiles.TryGetValue(key, out var image))
                {
                    var rect = Rect("Tile", mapContent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                    rect.pivot = new Vector2(0f, 1f);
                    rect.sizeDelta = new Vector2(TileUnits, TileUnits);
                    image = rect.gameObject.AddComponent<RawImage>();
                    image.raycastTarget = false;
                    image.enabled = false;
                    shownTiles[key] = image;
                }
                var tex = tiles.Get(x, y);
                image.texture = tex;
                image.enabled = tex != null;
                image.rectTransform.anchoredPosition = new Vector2((float)((x * MapTiles.TileSize - cx) * scale), (float)(-(y * MapTiles.TileSize - cy) * scale));
            }
        // Tiles that left the view
        var gone = new List<long>();
        foreach (var pair in shownTiles)
            if (!needed.Contains(pair.Key))
                gone.Add(pair.Key);
        foreach (var key in gone)
        {
            Destroy(shownTiles[key].gameObject);
            shownTiles.Remove(key);
        }

        // The ghosts where they wait; tapping one chooses it
        while (markers.Count < spots.Count)
        {
            int index = markers.Count;
            var marker = Rect("Ghost", mapContent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-38, -38), new Vector2(38, 38)).gameObject.AddComponent<Image>();
            marker.sprite = ghostSprite;
            marker.preserveAspect = true;
            marker.gameObject.AddComponent<Button>().onClick.AddListener(() => onSelect?.Invoke(index));
            markers.Add(marker);
        }
        for (int i = 0; i < markers.Count; i++)
        {
            bool shown = i < spots.Count;
            markers[i].gameObject.SetActive(shown);
            if (!shown)
                continue;
            var spot = spots[i];
            MapTiles.ToPixel(spot.lat, spot.lon, out var gx, out var gy);
            markers[i].rectTransform.anchoredPosition = new Vector2((float)((gx - cx) * scale), (float)(-(gy - cy) * scale));
            bool chosen = i == selected && !spot.caught;
            markers[i].color = spot.caught ? CaughtColor : chosen ? Chosen : Waiting;
            markers[i].rectTransform.localScale = Vector3.one * (chosen ? 1.5f : 1f);
            markers[i].GetComponent<Button>().interactable = !spot.caught;
            markers[i].transform.SetAsLastSibling();
        }
        // The chosen ghost on top of the others
        if (selected >= 0 && selected < markers.Count)
            markers[selected].transform.SetAsLastSibling();
    }

    void RefreshInventory(List<int> inventory, int score)
    {
        var counts = new int[3];
        foreach (var rarity in inventory)
            counts[Mathf.Clamp(rarity, 0, 2)]++;
        for (int i = 0; i < 3; i++)
            rarityCounts[i].text = $"{RarityNames[i]}   × {counts[i]}   ({counts[i] * RarityPoints[i]} b.)";
        inventoryTotal.text = $"Spolu: {inventory.Count} duchov   ·   {score} bodov";
    }

    // ---------- UI helpers ----------

    static Sprite Circle(float inner) => MakeSprite(256, (x, y) =>
    {
        float d = Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) * 2f;
        return d <= 1f && d >= inner;
    });

    static Sprite MakeSprite(int size, System.Func<float, float, bool> inside)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                tex.SetPixel(x, y, inside((x + 0.5f) / size, (y + 0.5f) / size) ? Color.white : Color.clear);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    void RoundedPanel(RectTransform panel)
    {
        var image = panel.gameObject.AddComponent<Image>();
        image.sprite = rounded;
        image.type = Image.Type.Sliced;
        image.color = new Color(0.1f, 0.06f, 0.2f, 0.96f);
    }

    RectTransform IconButton(Transform parent, Sprite icon, UnityEngine.Events.UnityAction onClick)
    {
        var rect = Rect("IconButton", parent, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        var back = rect.gameObject.AddComponent<Image>();
        back.sprite = rounded;
        back.type = Image.Type.Sliced;
        // Invisible, only catches the tap; the picture is the button
        back.color = Color.clear;
        rect.gameObject.AddComponent<Button>().onClick.AddListener(onClick);
        var image = Rect("Icon", rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
        image.sprite = icon;
        image.preserveAspect = true;
        image.raycastTarget = false;
        return rect;
    }

    RectTransform MakeButton(Transform parent, string label, UnityEngine.Events.UnityAction onClick)
    {
        var rect = Rect(label, parent, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        rect.gameObject.AddComponent<Image>().color = new Color(0.25f, 0.2f, 0.4f, 0.95f);
        rect.gameObject.AddComponent<Button>().onClick.AddListener(onClick);
        Label(rect, label, 32, Color.white, Vector2.zero, Vector2.zero);
        return rect;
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

    static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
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
}

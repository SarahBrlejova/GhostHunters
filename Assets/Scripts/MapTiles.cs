using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

// Map pictures (tiles) from OpenStreetMap, shared by the map panel and the route: the map
// shows them, and the route reads their colours to keep ghosts out of buildings and water.
public class MapTiles : MonoBehaviour
{
    public const int Zoom = 16;
    public const int TileSize = 256;
    const string Url = "https://tile.openstreetmap.org/{0}/{1}/{2}.png";

    readonly Dictionary<long, Texture2D> cache = new Dictionary<long, Texture2D>();
    readonly HashSet<long> loading = new HashSet<long>();
    readonly Dictionary<long, float> failedAt = new Dictionary<long, float>();

    // Colours of things a ghost should not stand in, as drawn on the standard OpenStreetMap map
    static readonly Color32[] Blocked =
    {
        new Color32(217, 208, 201, 255), // building
        new Color32(196, 182, 171, 255), // building edge
        new Color32(170, 211, 223, 255), // water
        new Color32(252, 214, 164, 255), // main road
        new Color32(247, 250, 191, 255), // secondary road
        new Color32(249, 178, 156, 255), // trunk road
        new Color32(232, 146, 162, 255), // motorway
    };

    public static long Key(int x, int y) => ((long)x << 32) | (uint)y;

    // Position on the whole world map at Zoom, in map pixels (x to the east, y to the south)
    public static void ToPixel(double lat, double lon, out double x, out double y)
    {
        double n = TileSize * (double)(1 << Zoom);
        x = (lon + 180.0) / 360.0 * n;
        double r = lat * Math.PI / 180.0;
        y = (1.0 - Math.Log(Math.Tan(r) + 1.0 / Math.Cos(r)) / Math.PI) / 2.0 * n;
    }

    public static double MetresPerPixel(double lat) =>
        156543.03392 * Math.Cos(lat * Math.PI / 180.0) / (1 << Zoom);

    // The tile if it is downloaded already; otherwise null, and it starts downloading
    public Texture2D Get(int x, int y)
    {
        long key = Key(x, y);
        if (cache.TryGetValue(key, out var tex))
            return tex;
        if (!loading.Contains(key) && (!failedAt.TryGetValue(key, out var t) || Time.time - t > 10f))
            StartCoroutine(Load(x, y));
        return null;
    }

    public bool IsLoading(int x, int y) => loading.Contains(Key(x, y));

    IEnumerator Load(int x, int y)
    {
        long key = Key(x, y);
        loading.Add(key);
        using (var request = new UnityWebRequest(string.Format(Url, Zoom, x, y)))
        {
            // Readable, so the route can look at the colours
            request.downloadHandler = new DownloadHandlerTexture(true);
            request.timeout = 15;
            request.SetRequestHeader("User-Agent", "GhostHunters-school-project/1.0");
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
            {
                var tex = DownloadHandlerTexture.GetContent(request);
                tex.wrapMode = TextureWrapMode.Clamp;
                cache[key] = tex;
            }
            else
                failedAt[key] = Time.time;
        }
        loading.Remove(key);
    }

    // Downloads all tiles within the distance around a place, waiting at most the given time
    public IEnumerator LoadAround(double lat, double lon, float metres, float maxSeconds)
    {
        ToPixel(lat, lon, out var cx, out var cy);
        double r = metres / MetresPerPixel(lat);
        int x0 = (int)Math.Floor((cx - r) / TileSize), x1 = (int)Math.Floor((cx + r) / TileSize);
        int y0 = (int)Math.Floor((cy - r) / TileSize), y1 = (int)Math.Floor((cy + r) / TileSize);
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
                Get(x, y);
        float until = Time.time + maxSeconds;
        while (Time.time < until)
        {
            bool busy = false;
            for (int x = x0; x <= x1 && !busy; x++)
                for (int y = y0; y <= y1 && !busy; y++)
                    busy = IsLoading(x, y);
            if (!busy)
                yield break;
            yield return null;
        }
    }

    // Whether the place on the map is a building, water or a busy road, or close to one.
    // Unknown (tile not downloaded) counts as free.
    public bool IsBlocked(double lat, double lon, float marginMetres)
    {
        ToPixel(lat, lon, out var px, out var py);
        int margin = Mathf.CeilToInt(marginMetres / (float)MetresPerPixel(lat));
        for (int dy = -margin; dy <= margin; dy++)
            for (int dx = -margin; dx <= margin; dx++)
            {
                if (dx * dx + dy * dy > margin * margin)
                    continue;
                long gx = (long)Math.Floor(px) + dx, gy = (long)Math.Floor(py) + dy;
                int tx = (int)Math.Floor(gx / (double)TileSize), ty = (int)Math.Floor(gy / (double)TileSize);
                if (!cache.TryGetValue(Key(tx, ty), out var tex))
                    continue;
                int ix = (int)(gx - (long)tx * TileSize), iy = (int)(gy - (long)ty * TileSize);
                // Texture rows start at the bottom
                var c = (Color32)tex.GetPixel(ix, TileSize - 1 - iy);
                foreach (var b in Blocked)
                    if (Mathf.Abs(c.r - b.r) <= 6 && Mathf.Abs(c.g - b.g) <= 6 && Mathf.Abs(c.b - b.b) <= 6)
                        return true;
            }
        return false;
    }
}

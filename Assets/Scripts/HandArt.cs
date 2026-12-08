using System.Collections.Generic;
using UnityEngine;

// Draws the cartoon pictures of the duels: hands for rock, paper, scissors, a heart,
// a little ghost and a cage. Shapes are white (or coloured) with a dark outline and
// are painted on top of each other.
public static class HandArt
{
    const int Size = 256;
    const float Outline = 0.022f;

    static readonly Color32 White = new Color32(255, 255, 255, 255);
    static readonly Color32 Ink = new Color32(20, 20, 25, 255);

    abstract class Shape
    {
        // Signed distance: negative inside, positive outside
        public abstract float Distance(Vector2 p);
    }

    class Capsule : Shape
    {
        readonly Vector2 a, b;
        readonly float r;
        public Capsule(float ax, float ay, float bx, float by, float r) { a = new Vector2(ax, ay); b = new Vector2(bx, by); this.r = r; }
        public override float Distance(Vector2 p)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t) - r;
        }
    }

    class RoundBox : Shape
    {
        readonly Vector2 c, half;
        readonly float r;
        public RoundBox(float cx, float cy, float hx, float hy, float r) { c = new Vector2(cx, cy); half = new Vector2(hx, hy); this.r = r; }
        public override float Distance(Vector2 p)
        {
            var q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + new Vector2(r, r);
            return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
        }
    }

    class Triangle : Shape
    {
        readonly Vector2 a, b, c;
        public Triangle(float ax, float ay, float bx, float by, float cx, float cy) { a = new Vector2(ax, ay); b = new Vector2(bx, by); c = new Vector2(cx, cy); }
        public override float Distance(Vector2 p)
        {
            float d = Mathf.Min(Edge(p, a, b), Mathf.Min(Edge(p, b, c), Edge(p, c, a)));
            return Inside(p) ? -d : d;
        }
        static float Edge(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }
        bool Inside(Vector2 p)
        {
            float s1 = Cross(b - a, p - a), s2 = Cross(c - b, p - b), s3 = Cross(a - c, p - c);
            return (s1 >= 0 && s2 >= 0 && s3 >= 0) || (s1 <= 0 && s2 <= 0 && s3 <= 0);
        }
        static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;
    }

    // Several shapes melted into one, with a single outline around all of them
    class Union : Shape
    {
        readonly Shape[] parts;
        public Union(params Shape[] parts) { this.parts = parts; }
        public override float Distance(Vector2 p)
        {
            float d = float.MaxValue;
            foreach (var s in parts)
                d = Mathf.Min(d, s.Distance(p));
            return d;
        }
    }

    // Only the outline of a shape, nothing inside
    class Ring : Shape
    {
        readonly Shape shape;
        readonly float width;
        public Ring(Shape shape, float width) { this.shape = shape; this.width = width; }
        public override float Distance(Vector2 p) => Mathf.Abs(shape.Distance(p)) - width;
    }

    struct Layer
    {
        public Shape shape;
        public Color32 fill;
    }

    // 0 = rock, 1 = paper, 2 = scissors; the hand points up
    public static Sprite Make(int hand)
    {
        var layers = new List<Layer>();
        switch (hand)
        {
            case 0: // Rock: a fist with four knuckles and the thumb across it
                Add(layers, new RoundBox(0.5f, 0.42f, 0.24f, 0.2f, 0.1f));
                foreach (var x in new[] { 0.34f, 0.45f, 0.56f, 0.67f })
                    Add(layers, new Capsule(x, 0.56f, x, 0.62f, 0.065f));
                Add(layers, new Capsule(0.3f, 0.4f, 0.56f, 0.47f, 0.06f));
                break;
            case 1: // Paper: an open hand
                Add(layers, new Capsule(0.36f, 0.5f, 0.36f, 0.83f, 0.05f));
                Add(layers, new Capsule(0.46f, 0.5f, 0.46f, 0.9f, 0.05f));
                Add(layers, new Capsule(0.56f, 0.5f, 0.56f, 0.87f, 0.05f));
                Add(layers, new Capsule(0.65f, 0.5f, 0.66f, 0.77f, 0.047f));
                Add(layers, new Capsule(0.34f, 0.32f, 0.18f, 0.55f, 0.055f));
                Add(layers, new RoundBox(0.5f, 0.33f, 0.2f, 0.18f, 0.09f));
                break;
            case 2: // Scissors: two fingers in a V, the others folded
                Add(layers, new Capsule(0.44f, 0.45f, 0.33f, 0.88f, 0.05f));
                Add(layers, new Capsule(0.54f, 0.45f, 0.67f, 0.86f, 0.05f));
                Add(layers, new RoundBox(0.5f, 0.33f, 0.2f, 0.17f, 0.09f));
                Add(layers, new Capsule(0.56f, 0.45f, 0.66f, 0.45f, 0.055f));
                Add(layers, new Capsule(0.58f, 0.36f, 0.68f, 0.36f, 0.055f));
                Add(layers, new Capsule(0.3f, 0.3f, 0.52f, 0.36f, 0.055f));
                break;
        }
        return Paint(layers);
    }

    // A heart, drawn white so it can be tinted red or grey
    public static Sprite Heart()
    {
        var layers = new List<Layer>();
        Add(layers, new Union(
            new RoundBox(0.34f, 0.62f, 0.17f, 0.17f, 0.17f),
            new RoundBox(0.66f, 0.62f, 0.17f, 0.17f, 0.17f),
            new Triangle(0.19f, 0.6f, 0.81f, 0.6f, 0.5f, 0.15f),
            new RoundBox(0.5f, 0.55f, 0.2f, 0.08f, 0.02f)));
        return Paint(layers);
    }

    // A little ghost with two eyes and a wavy bottom
    public static Sprite Ghost()
    {
        var layers = new List<Layer>();
        Add(layers, new Union(
            new RoundBox(0.5f, 0.58f, 0.28f, 0.3f, 0.28f),
            new RoundBox(0.5f, 0.42f, 0.28f, 0.22f, 0.02f),
            new RoundBox(0.31f, 0.2f, 0.09f, 0.09f, 0.09f),
            new RoundBox(0.5f, 0.2f, 0.09f, 0.09f, 0.09f),
            new RoundBox(0.69f, 0.2f, 0.09f, 0.09f, 0.09f)));
        Add(layers, new RoundBox(0.41f, 0.6f, 0.045f, 0.065f, 0.045f), Ink);
        Add(layers, new RoundBox(0.59f, 0.6f, 0.045f, 0.065f, 0.045f), Ink);
        return Paint(layers);
    }

    // A cage: a frame with bars, empty inside
    public static Sprite Cage()
    {
        var layers = new List<Layer>();
        Add(layers, new Ring(new RoundBox(0.5f, 0.5f, 0.42f, 0.42f, 0.08f), 0.025f));
        foreach (var x in new[] { 0.3f, 0.5f, 0.7f })
            Add(layers, new Capsule(x, 0.1f, x, 0.9f, 0.018f));
        return Paint(layers);
    }

    // A folded paper map with a path and a red pin, for the MAPA button
    public static Sprite Map()
    {
        var layers = new List<Layer>();
        var paper = new Color32(250, 241, 212, 255);
        var fold = new Color32(226, 214, 180, 255);
        Add(layers, new RoundBox(0.24f, 0.46f, 0.13f, 0.3f, 0.03f), paper);
        Add(layers, new RoundBox(0.5f, 0.5f, 0.13f, 0.3f, 0.03f), fold);
        Add(layers, new RoundBox(0.76f, 0.46f, 0.13f, 0.3f, 0.03f), paper);
        var path = new Color32(90, 175, 95, 255);
        Add(layers, new Union(new Capsule(0.18f, 0.28f, 0.36f, 0.42f, 0.022f), new Capsule(0.36f, 0.42f, 0.5f, 0.32f, 0.022f),
            new Capsule(0.5f, 0.32f, 0.64f, 0.5f, 0.022f)), path);
        Add(layers, new Union(new RoundBox(0.66f, 0.7f, 0.11f, 0.11f, 0.11f), new Triangle(0.56f, 0.67f, 0.76f, 0.67f, 0.66f, 0.47f)),
            new Color32(232, 64, 76, 255));
        Add(layers, new RoundBox(0.66f, 0.71f, 0.04f, 0.04f, 0.04f));
        return Paint(layers);
    }

    // A glass jar with a caught ghost inside, for the INVENTÁR button
    public static Sprite Jar()
    {
        var layers = new List<Layer>();
        Add(layers, new RoundBox(0.5f, 0.42f, 0.27f, 0.32f, 0.1f), new Color32(196, 228, 255, 255));
        Add(layers, new RoundBox(0.5f, 0.8f, 0.23f, 0.065f, 0.03f), new Color32(124, 84, 210, 255));
        Add(layers, new Union(
            new RoundBox(0.5f, 0.47f, 0.14f, 0.15f, 0.14f),
            new RoundBox(0.5f, 0.38f, 0.14f, 0.1f, 0.01f),
            new RoundBox(0.4f, 0.27f, 0.047f, 0.047f, 0.047f),
            new RoundBox(0.5f, 0.27f, 0.047f, 0.047f, 0.047f),
            new RoundBox(0.6f, 0.27f, 0.047f, 0.047f, 0.047f)));
        Add(layers, new RoundBox(0.45f, 0.48f, 0.024f, 0.034f, 0.024f), Ink);
        Add(layers, new RoundBox(0.55f, 0.48f, 0.024f, 0.034f, 0.024f), Ink);
        return Paint(layers);
    }

    // A ghost vacuum: a tank with a tube and a wide nozzle, for the vacuum button
    public static Sprite Vacuum()
    {
        var layers = new List<Layer>();
        var metal = new Color32(200, 202, 218, 255);
        // Air rushing into the nozzle
        foreach (var o in new[] { -0.09f, 0f, 0.09f })
            Add(layers, new Capsule(0.83f - o, 0.81f + o, 0.89f - o, 0.87f + o, 0.02f), new Color32(150, 255, 200, 255));
        Add(layers, new Capsule(0.32f, 0.3f, 0.6f, 0.58f, 0.055f), metal);
        Add(layers, new Triangle(0.55f, 0.53f, 0.6f, 0.86f, 0.88f, 0.58f), metal);
        Add(layers, new RoundBox(0.27f, 0.26f, 0.2f, 0.15f, 0.08f), new Color32(132, 92, 224, 255));
        Add(layers, new Capsule(0.15f, 0.46f, 0.37f, 0.46f, 0.035f), new Color32(80, 60, 140, 255));
        Add(layers, new RoundBox(0.27f, 0.25f, 0.07f, 0.06f, 0.06f), new Color32(120, 255, 170, 255));
        return Paint(layers);
    }

    // A finger tapping, with rings around the fingertip, for the tap button of the duel
    public static Sprite Tap()
    {
        var layers = new List<Layer>();
        var ripple = new Color32(150, 255, 200, 255);
        Add(layers, new Ring(new RoundBox(0.44f, 0.8f, 0.17f, 0.17f, 0.17f), 0.014f), ripple);
        Add(layers, new Ring(new RoundBox(0.44f, 0.8f, 0.09f, 0.09f, 0.09f), 0.014f), ripple);
        Add(layers, new Union(
            new RoundBox(0.53f, 0.3f, 0.2f, 0.18f, 0.09f),
            new Capsule(0.44f, 0.38f, 0.44f, 0.8f, 0.06f),
            new Capsule(0.36f, 0.3f, 0.3f, 0.44f, 0.055f)));
        foreach (var x in new[] { 0.56f, 0.66f })
            Add(layers, new Capsule(x, 0.44f, x, 0.48f, 0.05f));
        return Paint(layers);
    }

    // Starry night sky, dark purple at the top fading to nearly black
    public static Sprite NightSky()
    {
        const int w = 128, h = 256;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var top = new Color(0.2f, 0.09f, 0.38f);
        var bottom = new Color(0.03f, 0.02f, 0.08f);
        var random = new System.Random(7);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                tex.SetPixel(x, y, Color.Lerp(bottom, top, y / (h - 1f)));
        for (int i = 0; i < 70; i++)
        {
            int x = random.Next(w), y = random.Next(h);
            float bright = 0.35f + (float)random.NextDouble() * 0.5f;
            tex.SetPixel(x, y, Color.Lerp(tex.GetPixel(x, y), Color.white, bright));
        }
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
    }

    // A white rounded rectangle that stretches without bending its corners (use Image.Type.Sliced)
    public static Sprite Rounded()
    {
        const int size = 96;
        const float radius = 36f;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(radius - (x + 0.5f), (x + 0.5f) - (size - radius), 0f);
                float dy = Mathf.Max(radius - (y + 0.5f), (y + 0.5f) - (size - radius), 0f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f)));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
    }

    // A white disc
    public static Sprite Disc()
    {
        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(size / 2f - 1f - r + 0.5f)));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    static void Add(List<Layer> layers, Shape shape) => Add(layers, shape, White);
    static void Add(List<Layer> layers, Shape shape, Color32 fill) => layers.Add(new Layer { shape = shape, fill = fill });

    static Sprite Paint(List<Layer> layers)
    {
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        var pixels = new Color32[Size * Size];
        float aa = 1.5f / Size;
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var p = new Vector2((x + 0.5f) / Size, (y + 0.5f) / Size);
                Color32 c = new Color32(0, 0, 0, 0);
                // Later layers are drawn over earlier ones, each with its own outline
                foreach (var layer in layers)
                {
                    float d = layer.shape.Distance(p);
                    if (d > Outline + aa)
                        continue;
                    if (d < -aa)
                        c = layer.fill;
                    else if (d > Outline - aa)
                    {
                        // Soft outer edge of the outline
                        byte alpha = (byte)(255 * Mathf.Clamp01((Outline + aa - d) / (2 * aa)));
                        if (c.a == 0)
                            c = new Color32(Ink.r, Ink.g, Ink.b, alpha);
                    }
                    else
                        c = Ink;
                }
                pixels[y * Size + x] = c;
            }
        tex.SetPixels32(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f));
    }
}

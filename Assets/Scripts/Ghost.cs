using System.Collections;
using UnityEngine;

public enum GhostRarity { Common, Rare, Legendary }

// A ghost waiting on a spot in the world. While it is being vacuumed
// it shakes, shrinks and is pulled towards the player.
public class Ghost : MonoBehaviour
{
    public Renderer[] renderers;
    public ParticleSystem aura;

    public GhostRarity Rarity { get; private set; }
    public bool Caught { get; private set; }
    // Where in the world the ghost waits; it glides there when this changes
    public Vector3 Home { get; set; }

    // Where the ghost's body is actually drawn
    public Vector3 VisualCenter => renderers[0].bounds.center;

    Transform viewer;
    Vector3 shownHome;
    float time;
    float pull;
    bool pulling;
    Vector3 baseScale;
    // The animation moves the body away from the ghost's position, this keeps the body on the spot
    Vector3 visualOffset;

    static readonly Color[] AuraColors =
    {
        new Color(0.9f, 0.95f, 1f),
        new Color(0.3f, 0.7f, 1f),
        new Color(0.75f, 0.3f, 1f),
    };

    public void Init(GhostRarity rarity, Transform viewer, Vector3 home, float size = 1f)
    {
        Rarity = rarity;
        this.viewer = viewer;
        var main = aura.main;
        main.startColor = AuraColors[(int)rarity];
        var emission = aura.emission;
        emission.rateOverTime = 10f + 12f * (int)rarity;

        // The glow grows with the ghost
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        Tint(rarity);
        transform.localScale = Vector3.one * 1.6f * size;
        baseScale = transform.localScale;
        Home = shownHome = home;
        transform.position = home;
        StartCoroutine(PopIn());
    }

    // Rare ghosts glow blue and legendary ones purple: a coloured layer drawn over the white body
    static readonly Color[] BodyTints =
    {
        Color.clear,
        new Color(0.05f, 0.4f, 1f),
        new Color(0.75f, 0.1f, 1f),
    };
    static Material[] tintMaterials;

    void Tint(GhostRarity rarity)
    {
        if (rarity == GhostRarity.Common)
            return;
        if (tintMaterials == null)
        {
            tintMaterials = new Material[BodyTints.Length];
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            for (int i = 1; i < BodyTints.Length; i++)
            {
                var m = new Material(shader);
                m.SetColor("_BaseColor", BodyTints[i]);
                // Added on top of the body, so it lights it up in the colour
                m.SetFloat("_Surface", 1);
                m.SetFloat("_Blend", 2);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 1;
                tintMaterials[i] = m;
            }
        }
        foreach (var r in renderers)
        {
            var materials = r.sharedMaterials;
            var tinted = new Material[materials.Length + 1];
            materials.CopyTo(tinted, 0);
            tinted[materials.Length] = tintMaterials[(int)rarity];
            r.sharedMaterials = tinted;
        }
    }

    // Grows from nothing, as if it just appeared out of thin air
    IEnumerator PopIn()
    {
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.5f)
        {
            float overshoot = 1f + Mathf.Sin(t * Mathf.PI) * 0.25f;
            transform.localScale = baseScale * (t * overshoot);
            yield return null;
        }
        transform.localScale = baseScale;
    }

    // amount 0..1: how far the vacuuming got; active: whether the player is vacuuming right now
    public void SetPull(float amount, bool active)
    {
        pull = amount;
        pulling = active;
    }

    void Update()
    {
        if (Caught || viewer == null)
            return;
        time += Time.deltaTime;

        // GPS jumps a little, so the ghost glides to its new spot instead of jumping
        shownHome = Vector3.Lerp(shownHome, Home, 1.5f * Time.deltaTime);

        // Stays still on its spot
        var position = shownHome;

        // Pulled towards the player and shaking harder the more it resists
        position += (viewer.position - shownHome) * (pull * 0.45f);
        if (pulling)
        {
            float shake = 0.02f + 0.02f * (int)Rarity + 0.03f * pull;
            position += new Vector3(Random.Range(-shake, shake), Random.Range(-shake, shake), Random.Range(-shake, shake));
        }

        transform.position = position - visualOffset;
        if (transform.localScale.x >= baseScale.x * 0.99f || pull > 0f)
            transform.localScale = baseScale * (1f - 0.45f * pull);

        var flat = Vector3.ProjectOnPlane(viewer.position - transform.position, Vector3.up);
        if (flat.sqrMagnitude > 1e-4f)
            transform.rotation = Quaternion.LookRotation(flat, Vector3.up)
                * Quaternion.Euler(0f, 0f, pulling ? Mathf.Sin(time * 30f) * 8f : 0f);
    }

    void LateUpdate()
    {
        // Measured once the ghost has appeared, then kept, so the animation does not make it wander
        if (!Caught && time > 0.6f && time < 1.2f)
            visualOffset = Vector3.Lerp(visualOffset, VisualCenter - transform.position, 10f * Time.deltaTime);
    }

    public void Catch() => StartCoroutine(SuckIn());

    // Spins and shrinks into the vacuum
    IEnumerator SuckIn()
    {
        Caught = true;
        var start = transform.position;
        var startScale = transform.localScale;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.6f)
        {
            var target = viewer.position + viewer.forward * 0.4f - viewer.up * 0.2f;
            transform.position = Vector3.Lerp(start, target, t * t);
            transform.localScale = startScale * (1f - t);
            transform.Rotate(0f, 900f * Time.deltaTime, 0f);
            yield return null;
        }
        Destroy(gameObject);
    }
}

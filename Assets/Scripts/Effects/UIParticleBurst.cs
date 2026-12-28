using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Particle burst made out of UI images, so it can render on a Screen Space - Overlay canvas (particle systems can't).
/// Bursts on child objects play together with it (e.g. stars + lines)
/// </summary>
public class UIParticleBurst : MonoBehaviour
{
    [Header("sparks")]
    [SerializeField] Sprite[] sparkSprites;
    [SerializeField] int sparkCount = 6;
    [SerializeField] Vector2 sparkSizeRange = new Vector2(18f, 34f);
    [SerializeField] Color[] sparkColors = { Color.white }; // each spark gets a random one (the ring takes the first)
    [SerializeField] Color[] accentColors; // some sparks get one of these instead
    [SerializeField, Range(0f, 1f)] float accentChance = 0f; // how many of them (0.3 = about a third)
    [SerializeField] bool randomColors; // each spark gets a random color from Colors instead
    [SerializeField, Range(0f, 1f)] float whitePart = 0f; // sparks start white and reach their color after this part of their life, 0 = own color right away
    [SerializeField] Material sparkMaterial; // empty: default UI material

    [SerializeField] float stretch = 1f; // length of a spark compared to its width (lines)
    [SerializeField] bool faceMovement; // sparks point where they fly instead of a random rotation (sprite has to point right)

    [Header("movement")]
    [SerializeField] Vector2 startArea; // sparks start at random points of this area, 0 = all from the middle
    [SerializeField] float direction = 0f; // degrees, 0 = right, 90 = up
    [SerializeField] float spread = 360f; // sparks only fly within spread / 2 of the direction
    [SerializeField] Vector2 speedRange = new Vector2(300f, 750f);
    [SerializeField] float upwardBias = 150f; // extra upwards speed so the burst pops up before falling
    [SerializeField] Vector2 lifetimeRange = new Vector2(0.45f, 0.8f);
    [SerializeField] Vector2 spinRange = new Vector2(-720f, 720f);
    [SerializeField] float gravity = 1600f;
    [SerializeField] float drag = 3f;
    [SerializeField] float growPart = 0f; // sparks grow in during this part of their life (smoke), 0 = full size right away

    [Header("ring")]
    [SerializeField] Sprite ringSprite;
    [SerializeField] float ringStartSize = 40f;
    [SerializeField] float ringEndSize = 240f;
    [SerializeField] float ringTime = 0.3f;

    class Particle
    {
        public RectTransform rt;
        public Image image;
        public Vector2 velocity;
        public float spin;
        public float life;
        public float maxLife;
        public Color color;
    }

    Color FirstColor => (sparkColors != null && sparkColors.Length > 0) ? sparkColors[0] : Color.white;

    /// <summary>
    /// Spawns a burst at given position. Intensity multiplies the amount of particles
    /// </summary>
    public static UIParticleBurst Spawn(UIParticleBurst prefab, Vector3 position, Transform parent, float intensity = 1f)
    {
        UIParticleBurst burst = Instantiate(prefab, parent);
        burst.transform.position = position;
        burst.transform.SetAsLastSibling(); // rendering above the rest of the UI
        burst.Play(intensity);
        return burst;
    }

    /// <summary>
    /// Spawns a burst on a UI object, drawn over its whole canvas. Sized in the target's own units times scale
    /// (UI in pixels: 1, world space UI needs a small scale), so it grows and shrinks with the target.
    /// direction (degrees, 0 = right, 90 = up) and spread: sparks only fly within spread / 2 of it (spread 360 = all around).
    /// count above 0: exactly this many sparks (ignores intensity)
    /// </summary>
    public static UIParticleBurst SpawnOn(UIParticleBurst prefab, Transform target, float intensity = 1f, float scale = 1f, float direction = 0f, float spread = 360f, int count = 0)
    {
        if (count > 0) intensity = (float)count / prefab.sparkCount;

        Canvas canvas = target.GetComponentInParent<Canvas>();
        Transform parent = (canvas != null) ? canvas.rootCanvas.transform : target.parent;
        UIParticleBurst burst = Instantiate(prefab, parent);
        burst.transform.position = target.position;
        burst.transform.localScale = Vector3.one * (target.lossyScale.x / parent.lossyScale.x * scale);
        burst.transform.SetAsLastSibling(); // rendering above the rest of the UI
        burst.direction = direction;
        burst.spread = spread;
        burst.Play(intensity);
        return burst;
    }

    void Play(float intensity)
    {
        foreach (UIParticleBurst burst in GetComponentsInChildren<UIParticleBurst>()) burst.StartCoroutine(burst.Burst(intensity));
    }

    IEnumerator Burst(float intensity)
    {
        // creating particles
        List<Particle> particles = new List<Particle>();
        int sparks = Mathf.RoundToInt(sparkCount * intensity);
        for (int i = 0; i < sparks; i++) particles.Add(CreateParticle());

        Image ring = (ringSprite != null) ? CreateImage(ringSprite, FirstColor, ringStartSize) : null;

        // lives until its child bursts are done too
        float duration = 0;
        foreach (UIParticleBurst burst in GetComponentsInChildren<UIParticleBurst>()) duration = Mathf.Max(duration, burst.lifetimeRange.y, burst.ringTime);

        float t = 0;
        while (t < duration)
        {
            float deltaTime = Time.deltaTime;
            t += deltaTime;

            // moving particles
            foreach (Particle p in particles)
            {
                if (p.image == null || p.life >= p.maxLife) continue;

                p.life += deltaTime;
                float lifeT = Mathf.Clamp01(p.life / p.maxLife);

                p.velocity *= Mathf.Exp(-drag * deltaTime);
                p.velocity.y -= gravity * deltaTime;
                p.rt.localPosition += (Vector3)(p.velocity * deltaTime);
                p.rt.Rotate(0f, 0f, p.spin * deltaTime);

                // shrinking and fading out towards the end of life
                float grow = (growPart > 0f) ? Mathf.SmoothStep(0f, 1f, lifeT / growPart) : 1f;
                p.rt.localScale = Vector3.one * ((1 - lifeT * lifeT) * grow);
                float alpha = 1 - Mathf.Clamp01((lifeT - 0.6f) / 0.4f);
                Color color = (whitePart > 0f) ? Color.Lerp(Color.white, p.color, lifeT / whitePart) : p.color;
                p.image.color = new Color(color.r, color.g, color.b, p.color.a * alpha);

                if (lifeT >= 1) p.image.enabled = false;
            }

            // expanding ring
            if (ring != null)
            {
                float ringT = Mathf.Clamp01(t / ringTime);
                float coolT = 1 - (1 - ringT) * (1 - ringT);
                float size = Mathf.Lerp(ringStartSize, ringEndSize, coolT);
                ring.rectTransform.sizeDelta = new Vector2(size, size);
                Color ringColor = FirstColor;
                ring.color = new Color(ringColor.r, ringColor.g, ringColor.b, ringColor.a * (1 - ringT));
            }

            yield return null;
        }

        Destroy(gameObject);
    }

    Particle CreateParticle()
    {
        Sprite sprite = (sparkSprites != null && sparkSprites.Length > 0) ? sparkSprites[Random.Range(0, sparkSprites.Length)] : null;
        bool accent = accentColors != null && accentColors.Length > 0 && Random.value < accentChance;
        Color[] colors = accent ? accentColors : sparkColors;
        Color color = randomColors ? Colors.instance.GetRandomColor()
            : (colors != null && colors.Length > 0) ? colors[Random.Range(0, colors.Length)] : Color.white;
        Image image = CreateImage(sprite, color, Random.Range(sparkSizeRange.x, sparkSizeRange.y));
        if (sparkMaterial != null) image.material = sparkMaterial;
        image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        if (growPart > 0f) image.rectTransform.localScale = Vector3.zero; // no full size flash on the first frame

        float angle = (direction + Random.Range(-spread, spread) / 2f) * Mathf.Deg2Rad;
        Vector2 velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(speedRange.x, speedRange.y);
        velocity.y += upwardBias;

        RectTransform rt = image.rectTransform;
        rt.localPosition = new Vector3(Random.Range(-startArea.x, startArea.x) / 2f, Random.Range(-startArea.y, startArea.y) / 2f, 0f);
        if (stretch != 1f)
        {
            image.preserveAspect = false;
            rt.sizeDelta = new Vector2(rt.sizeDelta.x * stretch, rt.sizeDelta.y);
        }
        if (faceMovement) rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg);

        return new Particle
        {
            rt = image.rectTransform,
            image = image,
            velocity = velocity,
            spin = faceMovement ? 0f : Random.Range(spinRange.x, spinRange.y),
            maxLife = Random.Range(lifetimeRange.x, lifetimeRange.y),
            color = color
        };
    }

    Image CreateImage(Sprite sprite, Color color, float size)
    {
        GameObject obj = new GameObject("particle", typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(transform, false);

        Image image = obj.GetComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        image.preserveAspect = true;
        image.rectTransform.sizeDelta = new Vector2(size, size);
        return image;
    }
}

using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Endless light specks made of UI Images, so they show on the overlay canvas (particles can't).
/// Specks appear at random spots inside this RectTransform, float up swaying, fade in and out, then start again somewhere else
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class UISparkles : MonoBehaviour
{
    [Header("specks")]
    [SerializeField] Sprite[] sprites;
    [SerializeField] int count = 10; // always this many, each at its own point of its life
    [SerializeField] Vector2 sizeRange = new Vector2(14f, 34f);
    [SerializeField] Color[] colors = { Color.white };

    [Header("motion")]
    [SerializeField] Vector2 lifetimeRange = new Vector2(1.2f, 2.4f);
    [SerializeField] Vector2 riseSpeedRange = new Vector2(20f, 60f);
    [SerializeField] float sway = 10f; // sideways swaying, up to this far either way
    [SerializeField] float swayFrequency = 2f;
    [SerializeField] float maxSpin = 90f; // degrees per second

    class Speck
    {
        public RectTransform rect;
        public Image image;
        public Vector2 start;
        public float riseSpeed, spin, size, life, maxLife, swayPhase;
        public Color color;
    }

    Speck[] specks;

    void Awake()
    {
        specks = new Speck[count];
        for (int i = 0; i < count; i++)
        {
            GameObject speckObj = new GameObject("speck", typeof(RectTransform), typeof(Image));
            speckObj.transform.SetParent(transform, false);
            Image image = speckObj.GetComponent<Image>();
            image.raycastTarget = false;
            image.preserveAspect = true;
            specks[i] = new Speck { rect = (RectTransform)speckObj.transform, image = image };
        }
    }

    void OnEnable()
    {
        // every speck starts somewhere in its life, so they don't all appear at once
        foreach (Speck speck in specks)
        {
            Restart(speck);
            speck.life = Random.Range(0f, speck.maxLife);
        }
    }

    void Restart(Speck speck)
    {
        Rect area = ((RectTransform)transform).rect;
        speck.start = new Vector2(Random.Range(area.xMin, area.xMax), Random.Range(area.yMin, area.yMax));
        speck.riseSpeed = Random.Range(riseSpeedRange.x, riseSpeedRange.y);
        speck.spin = Random.Range(-maxSpin, maxSpin);
        speck.size = Random.Range(sizeRange.x, sizeRange.y);
        speck.maxLife = Random.Range(lifetimeRange.x, lifetimeRange.y);
        speck.swayPhase = Random.Range(0f, Mathf.PI * 2f);
        speck.life = 0f;
        speck.color = (colors != null && colors.Length > 0) ? colors[Random.Range(0, colors.Length)] : Color.white;
        speck.image.sprite = (sprites != null && sprites.Length > 0) ? sprites[Random.Range(0, sprites.Length)] : null;
        speck.rect.sizeDelta = new Vector2(speck.size, speck.size);
        speck.rect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
    }

    void Update()
    {
        float deltaTime = Time.deltaTime;
        foreach (Speck speck in specks)
        {
            speck.life += deltaTime;
            if (speck.life >= speck.maxLife) Restart(speck);

            float lifeT = speck.life / speck.maxLife;
            float x = Mathf.Sin(speck.swayPhase + speck.life * swayFrequency) * sway;
            speck.rect.anchoredPosition = speck.start + new Vector2(x, speck.riseSpeed * speck.life);
            speck.rect.Rotate(0f, 0f, speck.spin * deltaTime);

            // fades and grows in, then fades and shrinks out
            float fade = Mathf.Sin(lifeT * Mathf.PI);
            speck.rect.localScale = Vector3.one * Mathf.Lerp(0.4f, 1f, fade);
            speck.image.color = new Color(speck.color.r, speck.color.g, speck.color.b, speck.color.a * fade);
        }
    }
}

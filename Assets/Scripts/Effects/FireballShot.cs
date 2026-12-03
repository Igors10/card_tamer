using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Fireball made out of UI images (Dragon): flies from one point to another in a slight arc, leaves a trail of embers
/// and bursts on hit. UI images, so it renders on a Screen Space - Overlay canvas (particle systems can't)
/// </summary>
public class FireballShot : MonoBehaviour
{
    [Header("refs")]
    [SerializeField] Image fireball; // child image, its sprite points up
    [SerializeField] UIParticleBurst hitBurst; // played where the fireball hits

    [Header("flight")]
    [SerializeField] float flyTime = 0.45f;
    [SerializeField] float arcHeight = 90f; // how far the path bends to the side
    [SerializeField] float startScale = 0.3f; // the fireball grows to full size right after launch
    [SerializeField] float growTime = 0.12f;
    [SerializeField] float wobbleAngle = 8f; // flame flickers around its flight direction
    [SerializeField] float wobbleSpeed = 40f;

    [Header("embers")]
    [SerializeField] Sprite emberSprite;
    [SerializeField] Color[] emberColors = { new Color(1f, 0.85f, 0.3f), new Color(1f, 0.5f, 0.1f), new Color(0.9f, 0.2f, 0.05f) };
    [SerializeField] float emberInterval = 0.015f;
    [SerializeField] Vector2 emberSizeRange = new Vector2(12f, 26f);
    [SerializeField] Vector2 emberLifeRange = new Vector2(0.25f, 0.45f);
    [SerializeField] float emberSpread = 14f; // random offset from the fireball's center
    [SerializeField] float emberRise = 60f; // embers float up a bit while fading

    /// <summary>
    /// Shoots a fireball between two world positions, done when it hits. Parent should be above both cards (e.g. the canvas)
    /// </summary>
    public static IEnumerator Shoot(FireballShot prefab, Vector3 from, Vector3 to, Transform parent)
    {
        FireballShot shot = Instantiate(prefab, parent);
        shot.transform.localPosition = Vector3.zero;
        shot.transform.SetAsLastSibling(); // rendering above the cards
        yield return shot.StartCoroutine(shot.Fly(from, to));
    }

    IEnumerator Fly(Vector3 fromWorld, Vector3 toWorld)
    {
        // working in this object's local space, so distances follow the canvas scale
        Vector2 from = transform.InverseTransformPoint(fromWorld);
        Vector2 to = transform.InverseTransformPoint(toWorld);
        Vector2 direction = (to - from).normalized;
        Vector2 side = new Vector2(-direction.y, direction.x) * ((Random.value < 0.5f) ? 1f : -1f);
        Vector2 control = (from + to) / 2f + side * arcHeight;

        RectTransform ball = fireball.rectTransform;
        AudioManager.instance.PlaySFX("UseAbilitySFX");

        float t = 0;
        float nextEmber = 0;
        while (t < flyTime)
        {
            t += Time.deltaTime;
            float flyT = Mathf.Clamp01(t / flyTime);
            float easedT = flyT * flyT; // speeds up towards the target

            // quadratic curve from start through the side point to the target
            Vector2 position = Vector2.Lerp(Vector2.Lerp(from, control, easedT), Vector2.Lerp(control, to, easedT), easedT);
            Vector2 tangent = Vector2.Lerp(control - from, to - control, easedT);
            float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg - 90f; // sprite points up
            angle += Mathf.Sin(t * wobbleSpeed) * wobbleAngle;

            ball.localPosition = position;
            ball.localRotation = Quaternion.Euler(0f, 0f, angle);
            ball.localScale = Vector3.one * Mathf.Lerp(startScale, 1f, Mathf.Clamp01(t / growTime));

            // trail
            while (nextEmber <= t)
            {
                StartCoroutine(Ember(position));
                nextEmber += emberInterval;
            }
            ball.SetAsLastSibling(); // the fireball stays above its embers

            yield return null;
        }

        fireball.enabled = false;
        if (hitBurst != null) UIParticleBurst.Spawn(hitBurst, transform.TransformPoint(to), transform.parent);

        // waiting for the last embers before removing everything
        yield return new WaitForSeconds(emberLifeRange.y);
        Destroy(gameObject);
    }

    IEnumerator Ember(Vector2 position)
    {
        GameObject obj = new GameObject("ember", typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(transform, false);
        Image image = obj.GetComponent<Image>();
        image.sprite = emberSprite;
        image.raycastTarget = false;
        image.preserveAspect = true;
        Color color = emberColors[Random.Range(0, emberColors.Length)];

        RectTransform rt = image.rectTransform;
        float size = Random.Range(emberSizeRange.x, emberSizeRange.y);
        rt.sizeDelta = new Vector2(size, size);
        rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        Vector2 start = position + Random.insideUnitCircle * emberSpread;

        float life = Random.Range(emberLifeRange.x, emberLifeRange.y);
        float t = 0;
        while (t < life && obj != null)
        {
            t += Time.deltaTime;
            float lifeT = Mathf.Clamp01(t / life);
            rt.localPosition = start + Vector2.up * emberRise * lifeT;
            rt.localScale = Vector3.one * (1 - lifeT);
            image.color = new Color(color.r, color.g, color.b, 1 - lifeT * lifeT);
            yield return null;
        }
        if (obj != null) Destroy(obj);
    }
}

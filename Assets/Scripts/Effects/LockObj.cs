using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Lock over a locked card: it fades in open and its two parts snap together with a click.
/// Unlocking plays it backwards: the parts come apart, then it fades away and turns itself off (AutoFade)
/// </summary>
[RequireComponent(typeof(AutoFade))]
public class LockObj : MonoBehaviour
{
    [Header("refs")]
    [SerializeField] Image topPart;
    [SerializeField] Image bottomPart;

    [Header("animation")]
    [SerializeField] float slideTime = 0.35f;
    [SerializeField] Vector3 topOpenOffset = new Vector3(0, 35f, 0); // from where the parts meet
    [SerializeField] Vector3 bottomOpenOffset = new Vector3(0, -12f, 0);
    [SerializeField] float topOpenAngle = 14f;
    [SerializeField] float snapSquash = 0.3f;
    [SerializeField] float snapSquashTime = 0.45f;

    // closed look, the way the prefab is set up
    Vector3 topRest, bottomRest, restScale;
    Material outline;

    void Awake()
    {
        topRest = topPart.transform.localPosition;
        bottomRest = bottomPart.transform.localPosition;
        restScale = transform.localScale;
        outline = topPart.material;
    }

    // an animation cut short (card hidden) ends closed
    void OnDisable() => SetClosed();

    /// <summary>
    /// Animated = the parts snap together, otherwise it's just there
    /// </summary>
    public void Lock(bool animated)
    {
        gameObject.SetActive(false); // could still be fading away
        gameObject.SetActive(true);
        if (animated && gameObject.activeInHierarchy) StartCoroutine(Close());
    }

    public void Unlock()
    {
        if (!gameObject.activeInHierarchy) { gameObject.SetActive(false); return; }
        StopAllCoroutines();
        StartCoroutine(Open());
    }

    IEnumerator Close()
    {
        ShowOutline(false);
        yield return Slide(true);

        ShowOutline(true);
        AudioManager.instance.PlaySFX("LockSFX", 1f, 1.6f);
        yield return Animations.instance.SquashStretch(transform, restScale, snapSquash, snapSquashTime);
    }

    IEnumerator Open()
    {
        SetClosed();
        ShowOutline(false);
        AudioManager.instance.PlaySFX("LockSFX", 0.5f, 1.9f);
        yield return Slide(false);
        GetComponent<AutoFade>().FadeOut();
    }

    /// <summary>
    /// Closing pulls the parts a bit further apart first and then slams them together, opening is the same backwards
    /// </summary>
    IEnumerator Slide(bool closing)
    {
        float t = 0;
        while (t < slideTime)
        {
            SetOpen(closing ? t / slideTime : 1 - t / slideTime);
            t += Time.deltaTime;
            yield return null;
        }
        SetOpen(closing ? 1 : 0);
    }

    // 0 = open, 1 = closed
    void SetOpen(float closedT)
    {
        float open = 1 - closedT * closedT * (2.7f * closedT - 1.7f);
        topPart.transform.localPosition = topRest + topOpenOffset * open;
        topPart.transform.localRotation = Quaternion.Euler(0, 0, topOpenAngle * open);
        bottomPart.transform.localPosition = bottomRest + bottomOpenOffset * open;
    }

    void SetClosed()
    {
        SetOpen(1);
        ShowOutline(true);
        transform.localScale = restScale;
    }

    void ShowOutline(bool show) => topPart.material = bottomPart.material = show ? outline : null;
}

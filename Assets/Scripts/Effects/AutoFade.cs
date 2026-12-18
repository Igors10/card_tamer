using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections;

public class AutoFade : MonoBehaviour
{
    [Header("refs")]
    SpriteRenderer[] sprites;
    Image[] images;
    TextMeshProUGUI[] texts;
    Coroutine currentFade;

    float[] spriteAlphas;
    float[] imageAlphas;
    float[] textAlphas;

    [Header("fade settings")]
    public float fadeInTime;
    [SerializeField] float stayTime;
    [SerializeField] float fadeOutTime;
    [SerializeField] bool allowSkipToFadeOut;
    [SerializeField] bool stayUntilFadeOut; // after the fade in it stays shown until FadeOut is called
    [SerializeField] bool flyInInstead; // the LettersFlyOff fly in plays instead of the fade in
    [SerializeField] bool flyOffInstead; // the LettersFlyOff animation plays instead of the fade out
    public bool FlyOffInstead => flyOffInstead;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Awake()
    {
        GetAllComponents();
    }

    void GetAllComponents()
    {
        sprites = GetComponentsInChildren<SpriteRenderer>(true);
        float[] spritesA = new float[sprites.Length];
        for (int i = 0; i < sprites.Length; i++)
        {
            spritesA[i] = sprites[i].color.a;
        }
        spriteAlphas = spritesA;

        images = GetComponentsInChildren<Image>(true);
        float[] imagesA = new float[images.Length];
        for (int i = 0; i < images.Length; i++)
        {
            imagesA[i] = images[i].color.a;
        }
        imageAlphas = imagesA;

        texts = GetComponentsInChildren<TextMeshProUGUI>(true);
        float[] textsA = new float[texts.Length];
        for (int i = 0; i < texts.Length; i++)
        {
            textsA[i] = texts[i].color.a;
        }
        textAlphas = textsA;
    }

    private void OnEnable()
    {
        currentFade = StartCoroutine(FadeEffect());
    }

    public IEnumerator FadeEffect(float newFadeInTime = 0f, float newFadeOutTime = 0f)
    {
        // stopping prev fade
        if (currentFade != null) StopCoroutine(currentFade);

        // choosing between base and new fade times
        float currentFadeInTime = (newFadeInTime == 0) ? fadeInTime : newFadeInTime;
        float currentFadeOutTine = (newFadeOutTime == 0) ? fadeOutTime : newFadeOutTime; 

        float t = 0;

        // letters fly in instead of the fade in
        if (flyInInstead && TryGetComponent(out LettersFlyOff flyIn))
        {
            DefaultObjectAlphas();
            flyIn.PlayIn();
            while (flyIn.Playing) yield return null;
        }
        // fade in
        else if (fadeInTime > 0)
        {
            while (t < fadeInTime)
            {
                t += Time.deltaTime;
                float clampedT = t / fadeInTime;
                SetObjectsAlpha(clampedT);
                yield return null;
            }

            t = 0;
        }

        // stay
        DefaultObjectAlphas();
        if (stayUntilFadeOut) yield break;
        if (allowSkipToFadeOut) yield return Animations.instance.SkippablePause(stayTime);
        else yield return new WaitForSeconds(stayTime);

        // fade out
        FadeOut(fadeOutTime);
    }

    /// <summary>
    /// Call to fade out the object
    /// </summary>
    /// <param name="fadeOutTime"></param>
    /// <summary>
    /// Shows the object fully right away and keeps it shown (no fade out) until FadeOut or it gets disabled. Needs to be active
    /// </summary>
    public void ShowInstantly()
    {
        StopAllCoroutines();
        DefaultObjectAlphas();
    }

    public void FadeOut() => FadeOut(fadeOutTime);

    public void FadeOut(float fadeOutT)
    {
        StopAllCoroutines(); // a fade in still running would fight the fade out
        if (flyOffInstead && TryGetComponent(out LettersFlyOff flyOff))
        {
            DefaultObjectAlphas(); // fully shown while the letters fly
            flyOff.Play();
            return;
        }
        StartCoroutine(OnlyFadeOut(fadeOutT));
    }

    IEnumerator OnlyFadeOut(float fadeOutT)
    {
        float t = 0;

        if (fadeOutT > 0)
        {
            while (t < fadeOutT)
            {
                t += Time.deltaTime;
                float clampedT = t / fadeOutT;
                SetObjectsAlpha(1 - clampedT);
                yield return null;
            }

            gameObject.SetActive(false);
        }
    }

    void DefaultObjectAlphas()
    {
        // changing alpha in Sprite Renderers
        for (int i = 0; i < sprites.Length; i++)
        {
            Color newColor = sprites[i].color;
            newColor.a = spriteAlphas[i];
            sprites[i].color = newColor;
        }

        // changing alpha in Images
        for (int i = 0; i < images.Length; i++)
        {
            Color newColor = images[i].color;
            newColor.a = imageAlphas[i];
            images[i].color = newColor;
        }

        // changing alpha in Texts
        for (int i = 0; i < texts.Length; i++)
        {
            Color newColor = texts[i].color;
            newColor.a = textAlphas[i];
            texts[i].color = newColor;
        }
    }

    void SetObjectsAlpha(float alpha)
    {
        // changing alpha in Sprite Renderers
        for (int i = 0; i < sprites.Length; i++)
        {
            Color newColor = sprites[i].color;
            if (alpha <= spriteAlphas[i]) newColor.a = alpha;
            sprites[i].color = newColor;
        }

        // changing alpha in Images
        for (int i = 0; i < images.Length; i++)
        {
            Color newColor = images[i].color;
            if (alpha <= imageAlphas[i]) newColor.a = alpha;
            images[i].color = newColor;
        }

        // changing alpha in Texts
        for (int i = 0; i < texts.Length; i++)
        {
            Color newColor = texts[i].color;
            if (alpha <= textAlphas[i]) newColor.a = alpha;
            texts[i].color = newColor;
        }
    }
}

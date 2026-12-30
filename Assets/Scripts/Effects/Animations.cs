using System.Collections;
using System.Collections.Generic;
using Unity.Burst.CompilerServices;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class Animations : MonoBehaviour
{
    public static Animations instance;
    public bool skipPause = false; // when true skips all current animations

    // For overlay click check
    [SerializeField] private GraphicRaycaster overlayRaycaster; // Drag your Overlay Canvas's GraphicRaycaster here
    private PointerEventData pointerEventData;
    private List<RaycastResult> raycastResults = new List<RaycastResult>();

    private void Awake()
    {
        instance = this;
    }

    [Header("appearing")]
    [SerializeField] UIParticleBurst appearStars;
    [SerializeField] float appearInterval = 0.25f; // between two objects

    /// <summary>
    /// Turns hidden UI objects on one after another, each pops up with a few stars and a quiet modifier sound
    /// </summary>
    public IEnumerator AppearOneByOne(IEnumerable<GameObject> objects)
    {
        foreach (GameObject obj in objects)
        {
            Appear(obj);
            yield return new WaitForSeconds(appearInterval);
        }
    }

    /// <summary>
    /// Turns a UI object on, it pops up with a few stars and a quiet modifier sound
    /// </summary>
    public void Appear(GameObject obj, float starsScale = 1f)
    {
        obj.SetActive(true);
        AppearStars(obj.transform, starsScale);
        PopAnim(obj, 0.3f, 0.4f);
        AudioManager.instance.PlaySFX("BuffSFX", 0.2f, 1.2f);
    }

    /// <summary>
    /// The same effect for leaving: it pops and shrinks to nothing with a few stars and the debuff sound
    /// </summary>
    public void Disappear(GameObject obj, float starsScale = 1f)
    {
        AppearStars(obj.transform, starsScale);
        StartCoroutine(Pop(obj, 0.3f, 0.4f, true));
        AudioManager.instance.PlaySFX("DebuffSFX", 0.9f, 0.8f);
    }

    /// <summary>
    /// A few stars burst out of a UI object (world space UI needs a small scale)
    /// </summary>
    public void AppearStars(Transform target, float scale = 1f) => UIParticleBurst.SpawnOn(appearStars, target, scale: scale, count: 4);

    public void PopAnim(GameObject obj, float time, float intensity)
    {
        StartCoroutine(Pop(obj, time, intensity));
    }

    // vanish: shrinks to nothing after growing instead of going back to its size
    IEnumerator Pop(GameObject obj, float time, float intensity, bool vanish = false)
    {
        Vector3 startingScale = obj.transform.localScale;
        Vector3 endScale = vanish ? Vector3.zero : startingScale;
        Vector3 targetScale = startingScale + new Vector3(intensity, intensity, 0f);
        float t = 0;
        float phaseTime = time / 2;

        // growing phase
        while (t < phaseTime)
        {
            // checking if object still exists
            if (obj == null) yield break;

            t += Time.deltaTime;
            float clampedT = t / phaseTime;
            float coolT = 1 - (1 - clampedT) * (1 - clampedT);

            Vector3 newScale = Vector3.Lerp(startingScale, targetScale, coolT);
            obj.transform.localScale = Vector3.Max(Vector3.zero, newScale);
            yield return null;
        }

        t = 0;
        // shrinking phase
        while (t < phaseTime)
        {
            // checking if object still exists
            if (obj == null) yield break;

            t += Time.deltaTime;
            float clampedT = t / phaseTime;
            float coolT = clampedT * clampedT;

            Vector3 newScale = Vector3.Lerp(targetScale, endScale, coolT);
            obj.transform.localScale = Vector3.Max(Vector3.zero, newScale);
            yield return null;
        }

        obj.transform.localScale = endScale;
    }

    public void ShakeAnim(GameObject obj, float shakeIntensity, float shakeLength)
    {
        StartCoroutine(Shake(obj, shakeLength, shakeIntensity));
    }

    IEnumerator Shake(GameObject obj, float shakeLength, float shakeIntensity)
    {
        // shaking the healthbar for extra juice
        float t = 0;
        float maxIntensity = shakeIntensity;
        Vector3 startingPosition = obj.transform.localPosition;

        while (t < shakeLength)
        {
            // checking if object still exists
            if (obj == null) yield break;

            // Gradually decreasing the intensity
            t += Time.deltaTime;
            float actualT = t / shakeLength;
            float currentIntensity = Mathf.Lerp(maxIntensity, 0f, actualT);

            // Random position offset
            float xOffset = UnityEngine.Random.Range(-1f, 1f) * currentIntensity;
            float yOffset = UnityEngine.Random.Range(-1f, 1f) * currentIntensity;

            obj.transform.localPosition += new Vector3(xOffset, yOffset, 0);

            yield return null;

            // Reverting the offset (the object can be destroyed meanwhile, e.g. a skipped knock out)
            if (obj == null) yield break;
            obj.transform.localPosition = startingPosition;
        }
    }

    /// <summary>
    /// Squashes (amount > 0) or stretches (amount < 0) the object, then springs it back to restScale with a little wobble
    /// </summary>
    public IEnumerator SquashStretch(Transform target, Vector3 restScale, float amount, float time)
    {
        float t = 0;
        while (t < time)
        {
            // checking if object still exists
            if (target == null) yield break;

            t += Time.deltaTime;
            float clampedT = Mathf.Clamp01(t / time);

            // damped wobble that starts at full squash
            float damping = (1 - clampedT) * (1 - clampedT);
            float squash = amount * Mathf.Cos(clampedT * Mathf.PI * 2.5f) * damping;
            SetSquash(target, restScale, squash);
            yield return null;
        }

        if (target != null) target.localScale = restScale;
    }

    public IEnumerator SquashStretch(Transform target, float amount, float time)
    {
        return SquashStretch(target, target.localScale, amount, time);
    }

    /// <summary>
    /// Launches the object with a velocity, pulls it back with gravity and spins it, like a knocked out unit flying off the board
    /// </summary>
    public IEnumerator KnockOutFly(Transform target, Vector3 velocity, Vector3 gravity, float rotationSpeed, float time)
    {
        float t = 0f;
        while (t < time)
        {
            // checking if object still exists
            if (target == null) yield break;

            velocity -= gravity * Time.deltaTime;
            target.position += velocity * Time.deltaTime;

            // Spin the object on the Z-axis for that classic look
            target.Rotate(Vector3.forward, rotationSpeed * Time.deltaTime);

            t += Time.deltaTime;
            yield return null;
        }
    }
    /// <summary>
    /// Sets a squashed (amount > 0) or stretched (amount < 0) scale, keeping the volume roughly the same
    /// </summary>
    public void SetSquash(Transform target, Vector3 restScale, float amount)
    {
        target.localScale = new Vector3(restScale.x * (1 + amount), restScale.y * (1 - amount), restScale.z);
    }

    // ===========================
    //  **** COROUTINE STUFF ****
    // ===========================


    /// <summary>
    /// Can be used instead of yield return new WaitForSeconds() if you want to make the pause skipped when player clicks
    /// </summary>
    /// <param name="time"></param>
    /// <returns></returns>
    public IEnumerator SkippablePause(float time)
    {
        if (Skipping) yield break;

        float t = 0;
        while (t < time)
        {
            // immediately skipping the pause (when clicked)
            if (Skipping && t > time * 0.05f) yield break;

            t += Time.deltaTime;
            yield return null;
        }
    }
    
    /// <summary>
    /// Like SkippablePause, but holding the click doesn't skip the next ones: only a new click ends it.
    /// Inside a step (one sticker effect) a click ends the rest of the step's pauses too
    /// </summary>
    public IEnumerator StepPause(float time)
    {
        int startClicks = clicks;
        float t = 0;
        while (t < time)
        {
            if (clicks > startClicks) stepSkipped = inStep;
            if (clicks > startClicks || (inStep && stepSkipped)) yield break;

            t += Time.deltaTime;
            yield return null;
        }
    }

    public void BeginStep() { inStep = true; stepSkipped = false; }
    public void EndStep() { inStep = false; stepSkipped = false; }

    /// <summary>
    /// Animations check this to skip: normally while the click is held, in a skip phase only after a click made in that phase
    /// </summary>
    public bool Skipping => inPhase ? clicks > phaseStartClicks : skipPause;

    /// <summary>
    /// Every click skips to the end of the current phase only (holding the click doesn't skip the next phases)
    /// </summary>
    public void BeginSkipPhase() { inPhase = true; phaseStartClicks = clicks; }
    public void EndSkipPhase() { inPhase = false; }

    [HideInInspector] public bool uiClicksSkip; // a full screen UI is open (discard): clicks on it skip too, only buttons don't
    int clicks; // clicks that can skip (not on UI)
    bool inStep;
    bool stepSkipped;
    bool inPhase;
    int phaseStartClicks;

    private bool IsPointerOverOverlayUI()
    {
        if (EventSystem.current == null) return false;
        if (uiClicksSkip) return PointerOverControl();

        // Set up the pointer event at the current mouse position
        pointerEventData = new PointerEventData(EventSystem.current)
        {
            position = Input.mousePosition
        };

        // If any raycast result hit a target on this canvas, it's over Overlay UI
        raycastResults.Clear();
        if (overlayRaycaster != null) overlayRaycaster.Raycast(pointerEventData, raycastResults);
        if (raycastResults.Count > 0) return true;

        // buttons and other UI controls on any canvas don't skip either
        return PointerOverControl();
    }

    /// <summary>
    /// The pointer is over a button or another UI control (on any canvas)
    /// </summary>
    public bool PointerOverControl()
    {
        if (EventSystem.current == null) return false;
        pointerEventData = new PointerEventData(EventSystem.current) { position = Input.mousePosition };
        raycastResults.Clear();
        EventSystem.current.RaycastAll(pointerEventData, raycastResults);
        return raycastResults.Count > 0 && raycastResults[0].gameObject.GetComponentInParent<Selectable>() != null;
    }

    private void Update()
    {
        // registering clicks
        if (Input.GetButtonDown("Fire1"))
        {
            skipPause = true;
            if (IsPointerOverOverlayUI()) skipPause = false; // not letting it trigger if the pointer is over a UI object
            if (skipPause) clicks++;
        }
        if (Input.GetButtonUp("Fire1")) skipPause = false;
    }
}

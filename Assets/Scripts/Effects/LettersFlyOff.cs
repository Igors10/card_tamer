using UnityEngine;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// Ransom note letters (children with RansomeNoteLetter, or all direct children with flyChildren) fly off towards the bottom of the screen one by one,
/// each one winds up first (rises and tilts a bit) and fades away on the way down. Then the object turns off and the letters are put back.
/// PlayIn is the same backwards: the letters appear out of thin air below their place, fly up fading in and settle into place.
/// AutoFade plays these instead of its fades when flyInInstead / flyOffInstead are on
/// </summary>
public class LettersFlyOff : MonoBehaviour
{
    [SerializeField] float letterInterval = 0.07f; // next letter starts this much later
    [SerializeField] float windupTime = 0.15f;
    [SerializeField] float windupHeight = 20f; // in the letter's parent units, rises this much before dropping
    [SerializeField] float windupTilt = 12f;
    [SerializeField] float windupSquash = 0.15f;
    [SerializeField] bool squash = true; // off: letters keep their scale (no squash and stretch), like the arranged cards
    [SerializeField] float startSpeed = 400f; // drop speed right after the wind up
    [SerializeField] float fallAcceleration = 7000f;
    [SerializeField] float spinSpeed = 180f; // degrees per second, the other way than the wind up tilt
    [SerializeField] float maxFallTime = 2f; // safety stop if a letter never fades away
    // part of the way to the bottom of the screen where the letter starts fading out / is gone (flying in it appears there)
    [Range(0f, 1f)] [SerializeField] float fadeStart = 0.1f;
    [Range(0f, 1f)] [SerializeField] float fadeEnd = 0.5f;

    [SerializeField] bool flyChildren = false; // every direct child flies instead of only the ransom note letters (like the arranged cards)
    [SerializeField] bool clickToFlyOff = true; // after flying in, a click makes it fly off (off: clicks only skip the fly in)

    [Header("sound (plays while the letters fly)")]
    [SerializeField] string flySound = "PaperCrumblingSFX"; // empty = silent (color select pencils)
    [SerializeField] float flySoundVolume = 0.3f;
    AudioSource flySoundSource;

    public bool Playing { get; private set; }
    public System.Action<int> letterAppears; // flying in: a letter starts showing up (0 = first one), not called for skipped ones

    readonly List<(RectTransform letter, Vector3 position, Quaternion rotation, Vector3 scale)> restStates = new List<(RectTransform, Vector3, Quaternion, Vector3)>();

    public void Play()
    {
        if (flyingOff || !gameObject.activeInHierarchy) return;

        // a fly in still going: letters back in place first
        StopAllCoroutines();
        RestoreLetters();
        StartCoroutine(FlyAll(false));
    }

    bool flyingOff;

    public void PlayIn()
    {
        if (Playing || !gameObject.activeInHierarchy) return;
        flownIn = true;
        StartCoroutine(FlyAll(true));
    }

    bool flownIn; // only words that flew in can be clicked through
    bool skipIn;

    void Update()
    {
        // clicks skip: flying in -> in place, staying -> flies off (if it flies off at all), flying off -> gone (not on buttons)
        if (!flownIn || !Input.GetMouseButtonDown(0) || Animations.instance.PointerOverControl()) return;

        if (flyingOff) gameObject.SetActive(false);
        else if (Playing) skipIn = true;
        else if (!clickToFlyOff) return;
        else if (!TryGetComponent(out AutoFade fade)) Play();
        else if (fade.FlyOffInstead) fade.FadeOut();
    }

    IEnumerator FlyAll(bool flyingIn)
    {
        Playing = true;
        flyingOff = !flyingIn;
        skipIn = false;
        Canvas canvas = GetComponentInParent<Canvas>().rootCanvas;
        Camera cam = (canvas.renderMode == RenderMode.ScreenSpaceOverlay) ? null : canvas.worldCamera;

        List<RectTransform> letters = GetLetters();

        // flying in: all letters are hidden until their turn, starting next frame
        // (when the object just turned on, the letters' own OnEnable hasn't run yet)
        if (flyingIn)
        {
            foreach (RectTransform letter in letters) Group(letter).alpha = 0f;
            yield return null;
        }

        // saving where every letter rests (put back when the object turns off)
        restStates.Clear();
        foreach (RectTransform letter in letters)
        {
            if (letter.TryGetComponent(out RansomeNoteLetter ransomLetter)) ransomLetter.StopAllCoroutines(); // the letter's shake would fight the flight
            restStates.Add((letter, letter.localPosition, letter.localRotation, letter.localScale));
        }

        // left to right on screen, whatever the order in the hierarchy
        restStates.Sort((a, b) => a.letter.position.x.CompareTo(b.letter.position.x));

        // letters start one by one (the sound plays until the last one is done,
        // after flying in it's paused and the fly off continues it)
        if (!flyingIn && flySoundSource != null) flySoundSource.UnPause();
        else
        {
            StopFlySound();
            if (flySound != "") flySoundSource = AudioManager.instance.PlayLoopingSFX(flySound, flySoundVolume);
        }
        List<Coroutine> flights = new List<Coroutine>();
        foreach (var rest in restStates)
        {
            if (flyingIn && !skipIn) letterAppears?.Invoke(flights.Count);
            flights.Add(StartCoroutine(flyingIn ? FlyLetterIn(rest.letter, cam) : FlyLetterOff(rest.letter, cam)));
            for (float wait = 0; wait < letterInterval && !skipIn; wait += Time.deltaTime) yield return null;
        }
        foreach (Coroutine flight in flights) yield return flight;
        if (flyingIn && flySoundSource != null) flySoundSource.Pause();
        else StopFlySound();

        if (!flyingIn)
        {
            // the object turns off when the last one is gone (OnDisable puts the letters back)
            gameObject.SetActive(false);
            yield break;
        }

        restStates.Clear();
        Playing = false;
    }

    IEnumerator FlyLetterOff(RectTransform letter, Camera cam)
    {
        Pose rest = new Pose(letter);
        float side = RandomSide();
        CanvasGroup group = Group(letter);

        // WIND UP: rises a bit, tilts and squashes like it's about to jump
        float t = 0;
        while (t < windupTime)
        {
            t += Time.deltaTime;
            SetWindup(letter, rest, side, 1 - Mathf.Pow(1 - Mathf.Clamp01(t / windupTime), 2));
            yield return null;
        }

        // FLY OFF: drops faster and faster, stretched and spinning, until it has faded away
        // (fades out between fadeStart and fadeEnd of the way to the bottom of the screen)
        float fallTime = FallTimeToVanish(letter, rest, side, cam, out float startTop);
        t = 0;
        while (t < fallTime)
        {
            t += Time.deltaTime;
            SetFall(letter, rest, side, Mathf.Min(t, fallTime), group, startTop, cam);
            yield return null;
        }
        letter.gameObject.SetActive(false);
    }

    /// <summary>
    /// The fly off backwards: appears below its place, comes up slowing down and fading in, then settles from the wind up pose into place
    /// </summary>
    IEnumerator FlyLetterIn(RectTransform letter, Camera cam)
    {
        Pose rest = new Pose(letter);
        float side = RandomSide();
        CanvasGroup group = Group(letter);

        // (a click snaps it into place)
        float fallTime = FallTimeToVanish(letter, rest, side, cam, out float startTop);
        float t = fallTime;
        SetFall(letter, rest, side, t, group, startTop, cam);
        while (t > 0 && !skipIn)
        {
            t -= Time.deltaTime;
            SetFall(letter, rest, side, Mathf.Max(t, 0f), group, startTop, cam);
            yield return null;
        }
        group.alpha = 1f;

        t = windupTime;
        while (t > 0 && !skipIn)
        {
            t -= Time.deltaTime;
            SetWindup(letter, rest, side, 1 - Mathf.Pow(1 - Mathf.Clamp01(t / windupTime), 2));
            yield return null;
        }
        letter.localPosition = rest.position;
        letter.localRotation = rest.rotation;
        letter.localScale = rest.scale;

        // in place: the letter shakes again right away (if it does), not waiting for the others
        if (letter.TryGetComponent(out RansomeNoteLetter ransomLetter)) ransomLetter.ResumeShake();
    }

    /// <summary>
    /// Ransom note letters, or every active direct child when flyChildren is on
    /// </summary>
    List<RectTransform> GetLetters()
    {
        List<RectTransform> letters = new List<RectTransform>();
        if (flyChildren)
        {
            foreach (Transform child in transform) if (child.gameObject.activeSelf) letters.Add((RectTransform)child);
        }
        else foreach (RansomeNoteLetter letter in GetComponentsInChildren<RansomeNoteLetter>()) letters.Add((RectTransform)letter.transform);
        return letters;
    }

    struct Pose
    {
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 scale;
        public Pose(Transform t) { position = t.localPosition; rotation = t.localRotation; scale = t.localScale; }
    }

    float RandomSide() => (Random.value < 0.5f) ? -1f : 1f;

    static CanvasGroup Group(RectTransform letter)
    {
        if (!letter.TryGetComponent(out CanvasGroup group)) group = letter.gameObject.AddComponent<CanvasGroup>();
        return group;
    }

    // windupT 0 = resting, 1 = fully wound up (risen, tilted, squashed)
    void SetWindup(RectTransform letter, Pose rest, float side, float windupT)
    {
        letter.localPosition = rest.position + Vector3.up * windupHeight * windupT;
        letter.localRotation = rest.rotation * Quaternion.Euler(0f, 0f, windupTilt * side * windupT);
        if (squash) Animations.instance.SetSquash(letter, rest.scale, windupSquash * windupT);
    }

    // pose fallT seconds after letting go (stretched, spinning, faster and faster), fading out over the last part of the way down
    void SetFall(RectTransform letter, Pose rest, float side, float fallT, CanvasGroup group, float startTop, Camera cam)
    {
        float drop = startSpeed * fallT + 0.5f * fallAcceleration * fallT * fallT;
        letter.localPosition = rest.position + Vector3.up * (windupHeight - drop);
        letter.localRotation = rest.rotation * Quaternion.Euler(0f, 0f, side * (windupTilt - spinSpeed * fallT));
        if (squash) Animations.instance.SetSquash(letter, rest.scale, -windupSquash);

        if (group == null) return;
        group.alpha = 1 - Mathf.InverseLerp(fadeStart, fadeEnd, WayDown(letter, cam, startTop));
    }

    // 0 = where the letter lets go, 1 = at the bottom of the screen
    static float WayDown(RectTransform letter, Camera cam, float startTop) => 1 - TopOnScreen(letter, cam) / Mathf.Max(1f, startTop);

    /// <summary>
    /// How long the fall takes until the letter has faded away (tried out on the letter, it's put back in the wind up pose).
    /// startTop: screen height of the letter's top when it lets go
    /// </summary>
    float FallTimeToVanish(RectTransform letter, Pose rest, float side, Camera cam, out float startTop)
    {
        SetFall(letter, rest, side, 0f, null, 0f, cam);
        startTop = TopOnScreen(letter, cam);

        float fallT = 0f;
        while (fallT < maxFallTime)
        {
            fallT += 1f / 120f;
            SetFall(letter, rest, side, fallT, null, 0f, cam);
            if (WayDown(letter, cam, startTop) >= fadeEnd) break;
        }
        SetWindup(letter, rest, side, 1f);
        return Mathf.Min(fallT, maxFallTime);
    }

    static readonly Vector3[] corners = new Vector3[4];

    // screen height of the letter's highest corner (below 0 = it left the screen)
    static float TopOnScreen(RectTransform letter, Camera cam)
    {
        letter.GetWorldCorners(corners);
        float top = float.MinValue;
        foreach (Vector3 corner in corners) top = Mathf.Max(top, RectTransformUtility.WorldToScreenPoint(cam, corner).y);
        return top;
    }

    void OnDisable()
    {
        // letters back in place for the next time it shows
        StopAllCoroutines();
        StopFlySound();
        RestoreLetters();
        flownIn = false;
    }

    void StopFlySound()
    {
        if (AudioManager.instance != null) AudioManager.instance.StopLoopingSFX(flySoundSource);
        flySoundSource = null;
    }

    void RestoreLetters()
    {
        foreach (var rest in restStates)
        {
            if (rest.letter == null) continue;
            rest.letter.localPosition = rest.position;
            rest.letter.localRotation = rest.rotation;
            rest.letter.localScale = rest.scale;
            if (rest.letter.TryGetComponent(out CanvasGroup group)) group.alpha = 1f;
            rest.letter.gameObject.SetActive(true);
        }
        restStates.Clear();
        Playing = false;
        flyingOff = false;
    }
}

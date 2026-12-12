using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Rat Smart on the side of the screen during the first game: talks while the game goes on (no dim, clicking the bubble skips a line).
/// Hint = stays on its last line until ClearHint (the player did the action), comment = goes away by itself.
/// Every line set plays once, {card} in a line is replaced with the card's name.
/// A line can have a target: the pointer points at it from the rat's side (off when the line has none or the target is hidden)
/// </summary>
public class RatBuddy : MonoBehaviour
{
    public static RatBuddy instance;

    [Header("refs")]
    [SerializeField] GameObject bubble; // avatar + text box, clicking them skips the current line
    [SerializeField] Button skipButton; // on the bubble
    [SerializeField] Image ratAvatar;
    [SerializeField] TextMeshProUGUI ratText;
    [SerializeField] RectTransform pointer; // arrow pointing right, pivot on its tip
    [SerializeField] RatAdvice drawingIdeas; // {drawing idea} in a line is a random one from here

    [Header("pointer")]
    [SerializeField] float pointerOverlap = 15f; // tip goes this far into the target
    [SerializeField] float pointerBob = 18f; // moves back and forth along its direction
    [SerializeField] float pointerBobSpeed = 3.5f;
    [SerializeField] float bubbleClearance = 30f; // the bubble moves up until it's this far above what it covered

    [Header("settings")]
    [SerializeField] float fadeTime = 0.3f;
    [SerializeField] float lineTime = 1.8f; // every line stays at least this long
    [SerializeField] float lineTimePerChar = 0.04f; // plus this for every letter
    [SerializeField] Vector2 rsPitch = new Vector2(1.1f, 1.4f);
    [SerializeField] float ratSFXvolume = 0.6f;

    [Header("lines (asset name = key)")]
    [SerializeField] RSDialogueObj[] buddyLines;

    class Entry
    {
        public string key;
        public RSDialogueObj dialogue;
        public string cardName;
        public bool isHint;
        public bool cleared;
        public Transform[] targets; // one per line, the last one goes on for the rest of the lines (none = no pointer)
        public Vector2 pointDirection; // set = the pointer always points this way and the bubble doesn't move (zero = picked for each line)
        public string drawingIdea = "";

        public Transform TargetOfLine(int line) => (targets == null || targets.Length == 0) ? null : targets[Mathf.Min(line, targets.Length - 1)];
        public string Say(string line) => line.Replace("{card}", cardName).Replace("{drawing idea}", drawingIdea);
    }

    Queue<Entry> queue = new Queue<Entry>();
    List<Entry> activeHints = new List<Entry>(); // hints that started and wait for their action
    HashSet<string> shown = new HashSet<string>();
    Entry playingEntry;
    string currentLine;
    Transform pointerTarget;
    Vector3 bubbleRestPos; // local
    Rect bubbleLocalArea; // around the bubble's graphics, in the parent's space, from the rest position
    float bubbleRaise; // screen pixels, while the bubble would cover what it points at
    bool pointerLocked; // bubble spot and pointer direction are picked for this line
    Vector2 pointerDir;
    Vector2 pointerFixedDir; // the line set's own direction (zero = picked)

    const string commentsPref = "RatComments";
    const string oncePrefPrefix = "RatOnce_";
    public bool CommentsOn => PlayerPrefs.GetInt(commentsPref, 1) == 1;

    void Awake()
    {
        instance = this;
        bubbleRestPos = bubble.transform.localPosition;
        if (TargetArea(bubble.transform, out Rect area))
        {
            Transform parent = bubble.transform.parent;
            Vector3 restWorld = parent.TransformPoint(bubbleRestPos);
            Vector2 min = parent.InverseTransformVector((Vector3)area.min - restWorld);
            Vector2 max = parent.InverseTransformVector((Vector3)area.max - restWorld);
            bubbleLocalArea = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
        bubble.SetActive(false);
        pointer.gameObject.SetActive(false);
        pointer.GetComponent<Image>().raycastTarget = false;
        skipButton.onClick.AddListener(SkipLine);
    }

    /// <summary>
    /// Clicked the bubble: the next line comes right away. A hint's last line stays, it waits for the player's action
    /// </summary>
    void SkipLine()
    {
        if (playing && !onHintLastLine) skipLine = true;
    }

    void Start()
    {
        StartCoroutine(TalkLoop());
    }

    /// <summary>
    /// Shows the hint (once) until ClearHint is called with the same key
    /// </summary>
    public void Hint(string key, Card card = null) => Add(key, card, true);

    /// <summary>
    /// Hint with the pointer on a target for each line (the last one stays for the rest)
    /// </summary>
    public void HintAt(string key, params Transform[] targets) => Add(key, null, true, targets);

    /// <summary>
    /// Hint with the pointer always pointing this way (the bubble stays where it is, even over the target)
    /// </summary>
    public void HintFrom(string key, Vector2 pointDirection, params Transform[] targets) => Add(key, null, true, targets, false, pointDirection);

    /// <summary>
    /// Shows the hint again even if it was shown before (the player went back a step)
    /// </summary>
    public void Rehint(string key, params Transform[] targets)
    {
        shown.Remove(key);
        HintAt(key, targets);
    }

    /// <summary>
    /// Hint that shows once ever, not only in the first match (saved in PlayerPrefs)
    /// </summary>
    public void HintOnceEver(string key, params Transform[] targets)
    {
        if (PlayerPrefs.GetInt(oncePrefPrefix + key, 0) == 1) return;
        if (Add(key, null, true, targets, true))
        {
            PlayerPrefs.SetInt(oncePrefPrefix + key, 1);
            PlayerPrefs.Save();
        }
    }

    /// <summary>
    /// Plays the comment (once), it goes away by itself. Muted when the comments are off
    /// </summary>
    public void Comment(string key, Card card = null)
    {
        if (CommentsOn) Add(key, card, false);
    }

    /// <summary>
    /// Comment with the pointer on a target for each line (the last one stays for the rest)
    /// </summary>
    public void CommentAt(string key, params Transform[] targets)
    {
        if (CommentsOn) Add(key, null, false, targets);
    }

    /// <summary>
    /// The player did what the hint asked, it goes away (or never shows if it's still waiting its turn).
    /// Also stops comments that don't fit anymore
    /// </summary>
    public void ClearHint(params string[] keys)
    {
        foreach (Entry entry in queue) if (Array.IndexOf(keys, entry.key) >= 0) entry.cleared = true;
        foreach (Entry entry in activeHints) if (Array.IndexOf(keys, entry.key) >= 0) entry.cleared = true;
        if (playingEntry != null && Array.IndexOf(keys, playingEntry.key) >= 0) playingEntry.cleared = true;
        activeHints.RemoveAll(entry => entry.cleared);
    }

    public bool WasShown(string key) => shown.Contains(key);

    /// <summary>
    /// True while lines are still playing or waiting. A hint's last line doesn't count, it's the "do this" line,
    /// so the game goes on together with it (the line stays until the player does it)
    /// </summary>
    public bool IsTalking => (playing && !onHintLastLine) || queue.Count > 0;
    bool playing;
    bool onHintLastLine;
    bool skipLine;

    /// <summary>
    /// The game waits here until the rat is done talking, so the player can read it before the next thing happens
    /// </summary>
    public IEnumerator WaitUntilQuiet()
    {
        while (IsTalking) yield return null;
    }

    /// <summary>
    /// For a settings button: turns the comments on/off (hints always show)
    /// </summary>
    public void ToggleComments()
    {
        PlayerPrefs.SetInt(commentsPref, CommentsOn ? 0 : 1);
    }

    /// <summary>
    /// False = it won't play (already shown, the rat is off or the lines are missing)
    /// </summary>
    bool Add(string key, Card card, bool isHint, Transform[] targets = null, bool outsideFirstMatch = false, Vector2 pointDirection = default)
    {
        // debug start in placing/shop turns the rat off too
        if (shown.Contains(key)) return false;
        if (!outsideFirstMatch && (!GameData.FirstTimePlaying || RatSmart.instance.dialoguesOff)) return false;

        RSDialogueObj dialogue = Array.Find(buddyLines, x => x.name == key);
        if (dialogue == null || dialogue.line.Count == 0) { Debug.Log("RatBuddy: lines not found for " + key); return false; }

        shown.Add(key);
        queue.Enqueue(new Entry { key = key, dialogue = dialogue, cardName = (card != null) ? card.cardName : "", isHint = isHint, targets = targets,
            pointDirection = pointDirection, drawingIdea = drawingIdeas.RandomIdea() });
        return true;
    }

    /// <summary>
    /// Plays queued lines one after another. When nothing is queued, the newest waiting hint stays on its last line
    /// </summary>
    IEnumerator TalkLoop()
    {
        while (true)
        {
            if (queue.Count > 0)
            {
                Entry entry = queue.Dequeue();
                if (entry.cleared) continue;
                if (entry.isHint) activeHints.Add(entry);
                playing = true;
                playingEntry = entry;

                List<string> lines = entry.dialogue.line;
                for (int i = 0; i < lines.Count; i++)
                {
                    string line = entry.Say(lines[i]);
                    onHintLastLine = entry.isHint && i == lines.Count - 1;
                    ShowLine(line);
                    SetPointerTarget(entry.TargetOfLine(i), entry.pointDirection);

                    float t = 0;
                    float time = lineTime + line.Length * lineTimePerChar;
                    skipLine = false;
                    while (t < time && !entry.cleared && !skipLine)
                    {
                        // reading time, the game speed button doesn't change it (capped, a hitch would skip the line)
                        t += Mathf.Min(Time.unscaledDeltaTime, Time.maximumDeltaTime);
                        yield return null;
                    }
                    if (entry.cleared) break;
                }
                playing = false;
                playingEntry = null;
                onHintLastLine = false;
            }
            else if (activeHints.Count > 0)
            {
                Entry hint = activeHints[activeHints.Count - 1];
                List<string> lines = hint.dialogue.line;
                ShowLine(hint.Say(lines[lines.Count - 1]));
                SetPointerTarget(hint.TargetOfLine(lines.Count - 1), hint.pointDirection);
                yield return null;
            }
            else
            {
                SetPointerTarget(null, Vector2.zero);
                if (currentLine != null) yield return HideBubble();
                else yield return null;
            }
        }
    }

    // tried in order when the pointer coming from the rat would lie over the bubble (the way the arrow points)
    static readonly Vector2[] otherDirections = { Vector2.down, Vector2.left, Vector2.right, Vector2.up,
        new Vector2(1, -1), new Vector2(-1, -1), new Vector2(1, 1), new Vector2(-1, 1) };

    /// <summary>
    /// The next line or target: bubble spot and pointer direction get picked again
    /// </summary>
    void SetPointerTarget(Transform target, Vector2 fixedDirection)
    {
        if (target == pointerTarget && fixedDirection == pointerFixedDir) return;
        pointerTarget = target;
        pointerFixedDir = fixedDirection;
        pointerLocked = false;
    }

    /// <summary>
    /// Pointer comes from the rat's side (or the target's RatPointerTarget side), its tip on the edge of the target, bobbing back and forth.
    /// When the bubble covers the target, it jumps up out of the way. When the pointer would lie over the bubble, it comes from another side.
    /// Both are picked when the line starts and stay for the whole line (the pointer still follows the target)
    /// </summary>
    void LateUpdate()
    {
        Rect area = default;
        bool show = bubble.activeSelf && currentLine != null && pointerTarget != null && pointerTarget.gameObject.activeInHierarchy && TargetArea(pointerTarget, out area);
        if (pointer.gameObject.activeSelf != show) pointer.gameObject.SetActive(show);
        if (!show)
        {
            pointerLocked = false;
            SetBubbleRaise(0);
            return;
        }

        RatPointerTarget setSide = pointerTarget.GetComponent<RatPointerTarget>();
        float gap = (setSide != null) ? setSide.gap : -pointerOverlap;
        if (!pointerLocked)
        {
            pointerLocked = true;
            bool fixedSide = pointerFixedDir != Vector2.zero;
            SetBubbleRaise(fixedSide ? 0 : RaiseToUncover(area));
            pointerDir = fixedSide ? pointerFixedDir.normalized : PickDirection(area, gap, setSide);
        }

        Vector2 dir = pointerDir;
        Vector2 center = area.center;
        float scale = pointer.parent.lossyScale.x;
        float toEdge = DistanceToEdge(dir, area);
        // back and forth with ease in-out cubic: slow at both ends, fast in the middle
        float cycle = Time.unscaledTime * pointerBobSpeed / Mathf.PI;
        float t = Mathf.PingPong(cycle, 1f);
        float eased = (t < 0.5f) ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;
        float bob = eased * pointerBob;

        pointer.position = center - dir * (toEdge + (gap + bob) * scale);
        pointer.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
    }

    /// <summary>
    /// Distance from the center of the area to its edge along the direction
    /// </summary>
    static float DistanceToEdge(Vector2 dir, Rect area)
    {
        dir.Normalize();
        Vector2 extents = area.size / 2f;
        return Mathf.Min(dir.x != 0 ? Mathf.Abs(extents.x / dir.x) : float.MaxValue, dir.y != 0 ? Mathf.Abs(extents.y / dir.y) : float.MaxValue);
    }

    /// <summary>
    /// The arrow pointing this way at the target (at its farthest bob) stays off the bubble and on the screen
    /// </summary>
    bool PointerFits(Vector2 dir, Rect target, float gap, Rect bubbleArea)
    {
        if (dir.sqrMagnitude < 0.01f) return false;
        dir.Normalize();
        float scale = pointer.parent.lossyScale.x;
        float length = pointer.rect.width * pointer.pivot.x * pointer.localScale.x * scale;
        float halfWidth = pointer.rect.height / 2f * pointer.localScale.y * scale;

        Vector2 tip = target.center - dir * (DistanceToEdge(dir, target) + gap * scale);
        Vector2 tail = tip - dir * (length + pointerBob * scale);
        Rect blocked = new Rect(bubbleArea.x - halfWidth, bubbleArea.y - halfWidth, bubbleArea.width + halfWidth * 2, bubbleArea.height + halfWidth * 2);
        Rect screen = new Rect(halfWidth, halfWidth, Screen.width - halfWidth * 2, Screen.height - halfWidth * 2);

        for (int i = 0; i <= 8; i++)
        {
            Vector2 point = Vector2.Lerp(tip, tail, i / 8f);
            if (blocked.Contains(point) || !screen.Contains(point)) return false;
        }
        return true;
    }

    /// <summary>
    /// From the rat, or from another side when that would lie over the bubble (a RatPointerTarget sets its own)
    /// </summary>
    Vector2 PickDirection(Rect target, float gap, RatPointerTarget setSide)
    {
        Vector2 dir;
        if (setSide != null) dir = setSide.pointDirection;
        else
        {
            Rect bubbleArea = BubbleArea(bubbleRaise);
            dir = target.center - bubbleArea.center;
            if (!PointerFits(dir, target, gap, bubbleArea))
            {
                Vector2 free = System.Array.Find(otherDirections, other => PointerFits(other, target, gap, bubbleArea));
                if (free != Vector2.zero) dir = free;
            }
        }
        if (dir.sqrMagnitude < 0.01f) dir = Vector2.right;
        return dir.normalized;
    }

    /// <summary>
    /// How far the bubble has to go up to be above the target (as far as the screen lets it), 0 when it covers nothing
    /// </summary>
    float RaiseToUncover(Rect target)
    {
        Rect restArea = BubbleArea(0);
        if (!restArea.Overlaps(target)) return 0;
        return Mathf.Clamp(target.yMax - restArea.yMin + bubbleClearance * pointer.parent.lossyScale.y, 0, Screen.height - restArea.yMax);
    }

    void SetBubbleRaise(float raise)
    {
        bubbleRaise = raise;
        bubble.transform.position = bubble.transform.parent.TransformPoint(bubbleRestPos) + Vector3.up * bubbleRaise;
    }

    /// <summary>
    /// Screen area of the bubble at this raise. Measured once at rest, so the rat's squash and shake don't change it
    /// </summary>
    Rect BubbleArea(float raise)
    {
        Transform parent = bubble.transform.parent;
        Vector2 offset = parent.TransformPoint(bubbleRestPos) + Vector3.up * raise;
        Vector2 min = (Vector2)parent.TransformVector(bubbleLocalArea.min) + offset;
        Vector2 max = (Vector2)parent.TransformVector(bubbleLocalArea.max) + offset;
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    /// <summary>
    /// Screen area of the target. A target without its own graphic is a group (a hand, a row): the area around its shown children.
    /// False = nothing to point at
    /// </summary>
    static bool TargetArea(Transform target, out Rect area)
    {
        area = default;
        bool group = target.GetComponent<Graphic>() == null && target.childCount > 0;
        bool found = false;
        Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
        Vector3[] corners = new Vector3[4];

        for (int i = group ? 0 : -1; i < (group ? target.childCount : 0); i++)
        {
            Transform part = (i < 0) ? target : target.GetChild(i);
            if (!part.gameObject.activeSelf || !(part is RectTransform rect)) continue;
            rect.GetWorldCorners(corners);
            foreach (Vector3 corner in corners) { min = Vector2.Min(min, corner); max = Vector2.Max(max, corner); }
            found = true;
        }

        if (found) area = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        return found;
    }

    void ShowLine(string line)
    {
        if (line == currentLine) return;
        currentLine = line;
        pointerLocked = false; // new line, the pointer and bubble get placed again

        bubble.SetActive(true);
        ratText.GetComponent<AutoFade>().fadeInTime = fadeTime;
        ratText.gameObject.SetActive(false);
        ratText.gameObject.SetActive(true); // triggering fading in effect
        ratText.text = line;

        StartCoroutine(Animations.instance.SquashStretch(ratAvatar.transform, Vector3.one, 0.15f, 0.25f));
        AudioManager.instance.PlaySFX("Rat" + UnityEngine.Random.Range(1, 4) + "SFX", ratSFXvolume, UnityEngine.Random.Range(rsPitch.x, rsPitch.y));
    }

    IEnumerator HideBubble()
    {
        currentLine = null;
        ratText.GetComponent<AutoFade>().FadeOut(fadeTime);
        yield return new WaitForSecondsRealtime(fadeTime);
        if (currentLine == null) bubble.SetActive(false);
    }
}

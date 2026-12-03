using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Rat Smart on the side of the screen during the first game: talks while the game goes on (no dim, clicking the bubble skips a line).
/// Hint = stays on its last line until ClearHint (the player did the action), comment = goes away by itself.
/// Every line set plays once, {card} in a line is replaced with the card's name
/// </summary>
public class RatBuddy : MonoBehaviour
{
    public static RatBuddy instance;

    [Header("refs")]
    [SerializeField] GameObject bubble; // avatar + text box, clicking them skips the current line
    [SerializeField] Button skipButton; // on the bubble
    [SerializeField] Image ratAvatar;
    [SerializeField] TextMeshProUGUI ratText;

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
    }

    Queue<Entry> queue = new Queue<Entry>();
    List<Entry> activeHints = new List<Entry>(); // hints that started and wait for their action
    HashSet<string> shown = new HashSet<string>();
    string currentLine;

    const string commentsPref = "RatComments";
    public bool CommentsOn => PlayerPrefs.GetInt(commentsPref, 1) == 1;

    void Awake()
    {
        instance = this;
        bubble.SetActive(false);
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
    /// Plays the comment (once), it goes away by itself. Muted when the comments are off
    /// </summary>
    public void Comment(string key, Card card = null)
    {
        if (CommentsOn) Add(key, card, false);
    }

    /// <summary>
    /// The player did what the hint asked, it goes away (or never shows if it's still waiting its turn)
    /// </summary>
    public void ClearHint(params string[] keys)
    {
        foreach (Entry entry in queue) if (Array.IndexOf(keys, entry.key) >= 0) entry.cleared = true;
        foreach (Entry entry in activeHints) if (Array.IndexOf(keys, entry.key) >= 0) entry.cleared = true;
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

    void Add(string key, Card card, bool isHint)
    {
        // debug start in placing/shop turns the rat off too
        if (!GameData.FirstTimePlaying || RatSmart.instance.dialoguesOff || shown.Contains(key)) return;

        RSDialogueObj dialogue = Array.Find(buddyLines, x => x.name == key);
        if (dialogue == null || dialogue.line.Count == 0) { Debug.Log("RatBuddy: lines not found for " + key); return; }

        shown.Add(key);
        queue.Enqueue(new Entry { key = key, dialogue = dialogue, cardName = (card != null) ? card.cardName : "", isHint = isHint });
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

                List<string> lines = entry.dialogue.line;
                for (int i = 0; i < lines.Count; i++)
                {
                    string line = lines[i];
                    onHintLastLine = entry.isHint && i == lines.Count - 1;
                    ShowLine(line.Replace("{card}", entry.cardName));

                    float t = 0;
                    float time = lineTime + line.Length * lineTimePerChar;
                    skipLine = false;
                    while (t < time && !entry.cleared && !skipLine)
                    {
                        t += Time.deltaTime;
                        yield return null;
                    }
                    if (entry.cleared) break;
                }
                playing = false;
                onHintLastLine = false;
            }
            else if (activeHints.Count > 0)
            {
                Entry hint = activeHints[activeHints.Count - 1];
                List<string> lines = hint.dialogue.line;
                ShowLine(lines[lines.Count - 1].Replace("{card}", hint.cardName));
                yield return null;
            }
            else
            {
                if (currentLine != null) yield return HideBubble();
                else yield return null;
            }
        }
    }

    void ShowLine(string line)
    {
        if (line == currentLine) return;
        currentLine = line;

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
        yield return new WaitForSeconds(fadeTime);
        if (currentLine == null) bubble.SetActive(false);
    }
}

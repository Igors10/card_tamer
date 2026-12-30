using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Hand drawn notes instead of a chat (online matches only). The note button in the corner slides a note in, it's a tiny
/// drawing canvas in the player's color (right click erases). Sent notes show up on the other player's screen until closed
/// </summary>
public class NotesUI : MonoBehaviour
{
    public static NotesUI instance;

    [Header("note button")]
    [SerializeField] GameObject noteButton; // half transparent, full opacity while hovered
    public Transform NoteButton => noteButton.transform; // rat pointer target
    [SerializeField] Image[] noteButtonImages;
    [SerializeField] float buttonIdleAlpha = 0.5f;
    [SerializeField] TextMeshProUGUI sendHint; // "{player's name}" is replaced with the opponent's name

    [Header("sending")]
    [SerializeField] RectTransform sendNote; // waits outside the screen on the right, slides in when opened
    [SerializeField] TextMeshProUGUI sendLabel;
    [SerializeField] DrawingTool noteCanvas; // inactive until the note is opened the first time
    [SerializeField] Button sendButton;
    [SerializeField] Button clearButton;
    [SerializeField] AutoFade sentText; // "Sent", fades in and out by itself
    [SerializeField] float openOffsetX = -520f; // how far the note slides in from its hidden spot
    [SerializeField] float slideTime = 0.3f;
    [SerializeField] float sendSlideTime = 0.25f;

    [Header("receiving")]
    [SerializeField] GameObject getNote;
    [SerializeField] RawImage receivedDrawing;
    [SerializeField] TextMeshProUGUI getLabel;
    [SerializeField] Button closeButton;

    Vector2 hiddenPos;
    Vector2 openPos;
    bool isOpen;
    bool sending;
    Coroutine slide;
    string sendHintFormat, sendLabelFormat, getLabelFormat;

    void Awake()
    {
        instance = this;

        hiddenPos = sendNote.anchoredPosition;
        openPos = hiddenPos + new Vector2(openOffsetX, 0f);
        sendHintFormat = sendHint.text;
        sendLabelFormat = sendLabel.text;
        getLabelFormat = getLabel.text;

        sendButton.onClick.AddListener(Send);
        clearButton.onClick.AddListener(noteCanvas.ClearButton);
        closeButton.onClick.AddListener(() => getNote.SetActive(false));

        // hover and click on the note button (built in EventTrigger, the button is made of several images)
        EventTrigger trigger = noteButton.AddComponent<EventTrigger>();
        AddTrigger(trigger, EventTriggerType.PointerEnter, () => HoverButton(true));
        AddTrigger(trigger, EventTriggerType.PointerExit, () => HoverButton(false));
        AddTrigger(trigger, EventTriggerType.PointerClick, Open);
    }

    void Start()
    {
        // nobody to send notes to in bot matches
        if (GameManager.instance.playerConfig.offlineMatch)
        {
            gameObject.SetActive(false);
            return;
        }

        getNote.SetActive(false);
        sendHint.gameObject.SetActive(false);
        sentText.gameObject.SetActive(false);
        HoverButton(false);
    }

    void AddTrigger(EventTrigger trigger, EventTriggerType type, System.Action action)
    {
        EventTrigger.Entry entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(_ => action());
        trigger.triggers.Add(entry);
    }

    string OpponentName => GameManager.instance.opponent.playerName;

    // names in the texts written in the editor
    string WithName(string format) => format.Replace("{player's name}", OpponentName).Replace("{player name}", OpponentName);

    void HoverButton(bool hovered)
    {
        foreach (Image image in noteButtonImages)
        {
            Color color = image.color;
            color.a = hovered ? 1f : buttonIdleAlpha;
            image.color = color;
        }

        sendHint.text = WithName(sendHintFormat);
        sendHint.gameObject.SetActive(hovered && !isOpen);
    }

    void Update()
    {
        // the button hides while the note is out
        bool showButton = !isOpen && !sending;
        if (noteButton.activeSelf != showButton)
        {
            noteButton.SetActive(showButton);
            HoverButton(false);
        }

        // clicking anywhere else closes the note
        if (isOpen && !sending && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)) && !PointerOver(sendNote)) Close();
    }

    /// <summary>
    /// True if the top UI element under the mouse is root or one of its children
    /// </summary>
    bool PointerOver(Transform root)
    {
        PointerEventData data = new PointerEventData(EventSystem.current) { position = Input.mousePosition };
        List<RaycastResult> results = new List<RaycastResult>();
        EventSystem.current.RaycastAll(data, results);
        return results.Count > 0 && results[0].gameObject.transform.IsChildOf(root);
    }

    // ===============
    // SENDING
    // ===============

    void Open()
    {
        if (sending) return;
        isOpen = true;
        sendHint.gameObject.SetActive(false);
        sendLabel.text = WithName(sendLabelFormat);

        // the canvas sets itself up when it's enabled the first time (the game manager is ready by then), drawing in the player's color
        noteCanvas.gameObject.SetActive(true);
        Color playerColor = GameManager.instance.player.playerColor;
        noteCanvas.SetCanvasColors(playerColor, playerColor);

        AudioManager.instance.PlaySFX("PaperSFX");
        SlideTo(openPos, slideTime);
    }

    void Close()
    {
        isOpen = false;
        SlideTo(hiddenPos, slideTime);
    }

    void Send()
    {
        if (sending || noteCanvas.IsCanvasEmpty()) return;

        MatchNetwork.instance.SendNote(noteCanvas.drawingTexture.EncodeToPNG());
        StartCoroutine(SendSequence());
    }

    /// <summary>
    /// The note flies off to the right, "Sent" shows, the canvas is clean for the next note
    /// </summary>
    IEnumerator SendSequence()
    {
        sending = true;
        isOpen = false;
        AudioManager.instance.PlaySFX("PaperSFX");

        SlideTo(hiddenPos, sendSlideTime);
        yield return slide;

        sentText.gameObject.SetActive(false);
        sentText.gameObject.SetActive(true); // restarts its fade
        noteCanvas.ClearCanvas();
        sending = false;
    }

    void SlideTo(Vector2 target, float time)
    {
        if (slide != null) StopCoroutine(slide);
        slide = StartCoroutine(Slide(target, time));
    }

    IEnumerator Slide(Vector2 target, float time)
    {
        Vector2 start = sendNote.anchoredPosition;
        float t = 0;
        while (t < time)
        {
            t += Time.deltaTime;
            float easedT = 1 - Mathf.Pow(1 - Mathf.Clamp01(t / time), 3);
            sendNote.anchoredPosition = Vector2.LerpUnclamped(start, target, easedT);
            yield return null;
        }
        sendNote.anchoredPosition = target;
        slide = null;
    }

    // ===============
    // RECEIVING
    // ===============

    public bool Muted { get; private set; }

    /// <summary>
    /// Muted: notes from the other player don't show up (also not later), the one on the screen closes (OpponentMenu)
    /// </summary>
    public void SetMuted(bool muted)
    {
        Muted = muted;
        if (muted) getNote.SetActive(false);
    }

    /// <summary>
    /// A note from the other player (MatchNetwork), it stays until closed. A new one replaces the old one
    /// </summary>
    public void ReceiveNote(byte[] png)
    {
        if (Muted) return;

        Texture2D texture = new Texture2D(2, 2);
        if (!texture.LoadImage(png)) { Destroy(texture); return; }

        if (receivedDrawing.texture != null) Destroy(receivedDrawing.texture);
        receivedDrawing.texture = texture;
        getLabel.text = WithName(getLabelFormat);

        getNote.SetActive(true);
        Animations.instance.PopAnim(getNote, 0.3f, 0.2f);
        AudioManager.instance.PlaySFX("PaperSFX");
    }
}

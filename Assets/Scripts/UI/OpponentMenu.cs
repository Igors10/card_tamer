using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Online matches only: hovering the opponent's name shows buttons below it (block drawings, mute notes, report), they hide when
/// the mouse leaves the name and the buttons. Everything only changes this player's own game, the opponent isn't told
/// </summary>
public class OpponentMenu : MonoBehaviour
{
    public static OpponentMenu instance; // null until the opponent's UI is shown the first time

    [Header("refs")]
    [SerializeField] RectTransform nameBackground;
    [SerializeField] GameObject buttons;
    [SerializeField] ReadyButton blockButton;
    [SerializeField] ReadyButton muteButton;
    [SerializeField] ReadyButton reportButton;
    [SerializeField] CanvasGroup turnHint; // in the same spot, hidden while the buttons are there

    [Header("Texts")] // after the click, before it they're the ones on the buttons
    [SerializeField] string unblockText = "Unblock drawings";
    [SerializeField] string unmuteText = "Unmute notes";
    [SerializeField] string reportedText = "Player reported";
    string blockText, muteText;

    public bool DrawingsBlocked { get; private set; }

    void Awake()
    {
        instance = this;
        Show(false);

        blockText = blockButton.buttonText.text;
        muteText = muteButton.buttonText.text;
        blockButton.button.onClick.AddListener(ToggleDrawings);
        muteButton.button.onClick.AddListener(ToggleNotes);
        reportButton.button.onClick.AddListener(Report);

        // the name already has an EventTrigger (hovering it shows the hearts)
        EventTrigger.Entry enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => NameHovered());
        nameBackground.GetComponent<EventTrigger>().triggers.Add(enter);
    }

    void OnDisable() => Show(false);

    void NameHovered()
    {
        // not while a card is dragged over it
        if (!GameManager.instance.playerConfig.offlineMatch && !Input.GetMouseButton(0)) Show(true);
    }

    void Update()
    {
        if (buttons.activeSelf && !HoverArea().Contains(Input.mousePosition)) Show(false);
    }

    void Show(bool show)
    {
        buttons.SetActive(show);
        turnHint.alpha = show ? 0f : 1f;
        turnHint.blocksRaycasts = !show;
    }

    /// <summary>
    /// Screen area around the name and all the buttons, so the gaps between them don't close it
    /// </summary>
    Rect HoverArea()
    {
        Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
        Vector3[] corners = new Vector3[4];
        foreach (Component part in new Component[] { nameBackground, blockButton.button, muteButton.button, reportButton.button })
        {
            ((RectTransform)part.transform).GetWorldCorners(corners);
            foreach (Vector3 corner in corners) { min = Vector2.Min(min, corner); max = Vector2.Max(max, corner); }
        }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    // ===============
    // BUTTONS
    // ===============

    void ToggleNotes()
    {
        AudioManager.instance.PlaySFX("ButtonSFX");
        NotesUI.instance.SetMuted(!NotesUI.instance.Muted);
        muteButton.buttonText.text = NotesUI.instance.Muted ? unmuteText : muteText;
    }

    // only the text for now
    void Report()
    {
        AudioManager.instance.PlaySFX("ButtonSFX");
        reportButton.buttonText.text = reportedText;
        reportButton.button.interactable = false;
    }

    void ToggleDrawings()
    {
        AudioManager.instance.PlaySFX("ButtonSFX");
        DrawingsBlocked = !DrawingsBlocked;
        blockButton.buttonText.text = DrawingsBlocked ? unblockText : blockText;

        if (!DrawingsBlocked) RestoreDrawings();

        // every opponent card and unit, also copies (discard row, previews). Copies share their card data, so they get the same drawing
        Player opponent = GameManager.instance.opponent;
        foreach (Card card in FindObjectsByType<Card>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (card.player != opponent || card.cardData == null) continue;
            if (DrawingsBlocked) ReplaceDrawing(card.cardData);
            card.RefreshArt();
        }
        foreach (Unit unit in FindObjectsByType<Unit>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (unit.card != null && unit.card.player == opponent) unit.RefreshArt();
        }
    }

    // ===============
    // DRAWINGS
    // ===============

    readonly Dictionary<CreatureObj, (Sprite[] art, Color color)> originals = new Dictionary<CreatureObj, (Sprite[], Color)>(); // blocked drawings
    readonly HashSet<UnitPreset> usedPresets = new HashSet<UnitPreset>(); // so the cards don't look the same

    /// <summary>
    /// Random preset drawing instead of the opponent's. Also called for the cards they make while it's on (MatchNetwork.ApplyCreateCard).
    /// Only visual, so it uses the normal Random (the drawing isn't part of the desync check)
    /// </summary>
    public void ReplaceDrawing(CreatureObj cardData)
    {
        if (originals.ContainsKey(cardData)) return;
        originals[cardData] = (cardData.unitSprite, cardData.secondaryColor);

        CardDatabase database = GameManager.instance.cardDatabase;
        UnitPreset preset = null;
        for (int tries = 0; tries < 30 && (preset == null || usedPresets.Contains(preset)); tries++)
            preset = cardData.IsSpecial ? database.GetRandomSpecialPreset() : database.GetRandomBasicPreset();
        usedPresets.Add(preset);

        cardData.unitSprite = preset.sprite;
        cardData.secondaryColor = Colors.instance.GetDarkenColor(GameManager.instance.opponent.playerColor); // presets are made with the darker second color in mind
    }

    void RestoreDrawings()
    {
        foreach (var original in originals)
        {
            original.Key.unitSprite = original.Value.art;
            original.Key.secondaryColor = original.Value.color;
        }
        originals.Clear();
        usedPresets.Clear();
    }
}

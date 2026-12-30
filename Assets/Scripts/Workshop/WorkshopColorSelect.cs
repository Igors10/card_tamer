using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Color select at the match start (offline and online). Every pickable color comes with a guaranteed sticker,
/// shown when its pencil is clicked. Online both players pick at the same time (PickColor commands) and can have the same color
/// </summary>
public class WorkshopColorSelect : MonoBehaviour
{
    [Header("Pencils")]
    [SerializeField] GameObject firstPencil; // the others are copies of it, placed in a slanted row
    [SerializeField] Vector2 pencilOffset = new Vector2(107f, -35f); // from one pencil to the next
    [SerializeField] List<PencilButton> pencils;
    [SerializeField] GameObject pencilObj; // row with only the pencils in it, its LettersFlyOff flies them in

    [Header("Guaranteed sticker")]
    [SerializeField] GameObject guaranteedStickerObj; // shows up once a pencil is clicked
    [SerializeField] GameObject presenter; // fades in again on every new pick
    [SerializeField] Image presenterImage;
    [SerializeField] StickerIcon stickerIcon;
    [SerializeField] TextMeshProUGUI stickerDescription;

    [Header("Rat tutorial")]
    [SerializeField] int redPencilIndex = 1; // order of CardDatabase.allPlayerColors, the rat has something to say about red

    [Header("Refs")]
    public GameObject selectButton;
    [HideInInspector] public PencilButton selectedPencil;

    CardDatabase database => GameManager.instance.cardDatabase;
    bool waitingForPick; // online: our pick was sent, waiting for it to come back from the server

    private void Start()
    {
        guaranteedStickerObj.SetActive(false);
        InitPencils();
        ShowRow(false); // hidden until FlyPencilsIn
    }

    // hidden pencils can't be hovered or clicked
    void ShowRow(bool show)
    {
        CanvasGroup row = pencilObj.GetComponent<CanvasGroup>();
        row.alpha = show ? 1f : 0f;
        row.blocksRaycasts = show;
    }

    /// <summary>
    /// The pencils fly in one by one like the cards for arranging (after the workshop title is gone), a click skips it.
    /// They can be picked once they are all in
    /// </summary>
    public IEnumerator FlyPencilsIn()
    {
        LettersFlyOff flyIn = pencilObj.GetComponent<LettersFlyOff>();
        // every pencil plays the hover sound, each one a bit higher than the last
        flyIn.letterAppears = index => AudioManager.instance.PlaySFX("OnHoverSFX", 0.25f, 1f + index * 0.06f);
        flyIn.PlayIn(); // hides the pencils right away, so the row can be shown
        pencilObj.GetComponent<CanvasGroup>().alpha = 1f;
        GameManager.instance.managerUI.workshop.ShowColorHint();
        while (flyIn.Playing) yield return null;

        ShowRow(true);

        // first match: the rat says hi, then asks for a color (the timer could have picked one meanwhile)
        yield return RatSmart.instance.PlayDialogue("WelcomeDial");
        if (Picking && selectedPencil == null) RatBuddy.instance.HintOnRight("ColorSelectHint", pencilObj.transform);
    }

    void InitPencils()
    {
        int pencilAmount = database.PickableColorCount;
        RectTransform first = (RectTransform)firstPencil.transform;

        for (int i = 1; i < pencilAmount; i++)
        {
            GameObject newPencil = Instantiate(firstPencil, pencilObj.transform);
            ((RectTransform)newPencil.transform).anchoredPosition = first.anchoredPosition + pencilOffset * i;
            pencils.Add(newPencil.GetComponentInChildren<PencilButton>());
        }

        // Assigning colors
        for (int i = 0; i < pencilAmount; i++)
        {
            pencils[i].SetColor(database.allPlayerColors[i]);
            pencils[i].workshopColorSelect = this;
        }
    }

    /// <summary>
    /// Triggers when a pencil is getting hovered over
    /// </summary>
    /// <param name="pencil"></param>
    public void HighlightPencil(GameObject pencil)
    {

    }

    public void ChoosePencil(PencilButton chosenPencil)
    {
        // nothing happens if selecting same pencil, or while our pick is on its way
        if (waitingForPick || (selectedPencil != null && selectedPencil == chosenPencil)) return;

        // deselected previous pencil
        if (selectedPencil != null) selectedPencil.SelectPencil(false);

        // selecting new pencil
        chosenPencil.SelectPencil(true);
        ShowGuaranteedSticker(database.GetColorSticker(chosenPencil.pencilColorImage.color));

        // enabling select button
        selectButton.SetActive(true);

        RatBuddy.instance.ClearHint("ColorSelectHint");
        if (pencils.IndexOf(chosenPencil) == redPencilIndex) RatBuddy.instance.CommentOff("RedColorComment", chosenPencil.transform); // the bubble moves off the pencils
    }

    /// <summary>
    /// Sticker that comes with the color: its icon and description on a presenter in the sticker's color
    /// </summary>
    void ShowGuaranteedSticker(AbilityObj sticker)
    {
        guaranteedStickerObj.SetActive(sticker != null);
        if (sticker == null) return;

        stickerIcon.Show(sticker);
        stickerDescription.text = sticker.GetAbilityDesc();
        Color presenterColor = sticker.stickerColor;
        presenterColor.a = presenterImage.color.a;
        presenterImage.color = presenterColor;

        // fading the presenter in again
        presenter.SetActive(false);
        presenter.SetActive(true);
    }

    /// <summary>
    /// Highlights the selected pencil by moving the rest away a bit (wip)
    /// </summary>
    void OffsetPencils()
    {
        bool offsetToLeft = true;
        for (int i = 0; i < pencils.Count; i++)
        {
            // do not move the selected pencil and tell the rest of the pencils to offset in a different direction from now on
            if (pencils[i] == selectedPencil)
            {
                pencils[i].OffsetPencil(0);
                offsetToLeft = false;
                continue;
            }

            // calculate offset
            float newOffsetX = (offsetToLeft) ? -pencilOffset.x : pencilOffset.x;

            pencils[i].OffsetPencil(newOffsetX);
        }
    }

    /// <summary>
    /// The pencils are there and the local player has no color yet
    /// </summary>
    public bool Picking => gameObject.activeInHierarchy && pencilObj.GetComponent<CanvasGroup>().blocksRaycasts;
    public bool WaitingForPick => waitingForPick;

    /// <summary>
    /// The timer ran out: takes the pencil the player has clicked, or a random one
    /// </summary>
    public void PickForPlayer()
    {
        if (selectedPencil == null) ChoosePencil(pencils[Random.Range(0, pencils.Count)]);
        LockPencilChoice();
    }

    public void LockPencilChoice()
    {
        if (waitingForPick || selectedPencil == null) return;

        // playing SFX
        AudioManager.instance.PlaySFX("ButtonSFX");
        Color color = selectedPencil.pencilColorImage.color;

        // online the color is only ours once the server sends the pick back (see ApplyPick)
        if (!GameManager.instance.playerConfig.offlineMatch)
        {
            waitingForPick = true;
            selectButton.SetActive(false);
            MatchNetwork.instance.SendPickColor(color);
            return;
        }

        LockColor(GameManager.instance.player, color);

        // the bot never has the same color
        Player opponent = GameManager.instance.opponent;
        if (opponent.isAI && opponent.playerColor == color) opponent.AIplayer.PickColor();

        GameManager.instance.managerUI.workshop.LaunchStartingSequence();
    }

    /// <summary>
    /// Online: a PickColor command came back, applied on both games. Both players can have the same color
    /// </summary>
    public void ApplyPick(Player p, Color color)
    {
        LockColor(p, color);
        if (p.isRemote) return;

        // our own pick
        waitingForPick = false;
        GameManager.instance.managerUI.workshop.LaunchStartingSequence();
    }

    void LockColor(Player p, Color color)
    {
        // back to the exact color, online it can arrive a bit darker
        int colorIndex = database.GetPlayerColorIndex(color);
        if (colorIndex >= 0) color = database.allPlayerColors[colorIndex];

        p.SetColor(color);
        if (p.isRemote) return;

        p.config.playerColor = color;
        if (colorIndex >= 0) GameData.SaveColorIndex(colorIndex); // the gallery starts with it
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Starting cards (and cards bought in the shop): the drawing screen starts with blank cards. Once they're drawn and named,
/// Ready brings up a row of stickers and each card gets one dragged onto it, the next Ready is the real one
/// (the cards go to the hand, online the other game gets them then too)
/// </summary>
public class WorkshopDraft : MonoBehaviour
{
    [Header("sticker row")]
    [SerializeField] Transform stickerRow; // under the cards (child of the draw slots, so it hides with them)
    [SerializeField] DraftSticker stickerPrefab;
    [SerializeField] int stickersPerGroup = 4; // default stickers, random stickers
    [SerializeField] float stickerSpacing = 125f;
    [SerializeField] float stickerZigZag = 30f; // every other sticker is this much higher, the rest this much lower
    [SerializeField] Vector2 lastStickerOffset = new Vector2(22.5f, 94f); // moves the last sticker up, out from under the Ready button
    [SerializeField] float stickerSlapTime = 0.45f; // the cards here are big, a slower slap looks as fast as the small shop cards' one

    [Header("drawing screen")]
    [SerializeField] Transform drawSlotsParent;
    [SerializeField] WorkshopOption drawSlotPrefab; // has a DraftSlotCard (name field + art button)
    [SerializeField] float drawSlotSpacing = 400f;
    [SerializeField] float drawSlotScale = 1.3f;
    [SerializeField] float shopCardScale = 1.5f; // shop: the only card, bigger
    [SerializeField] float shopCardOffsetY = 50f; // shop: the bigger card moves up, away from the stickers
    [SerializeField] UIParticleBurst artStars; // fly out of a card when it gets its art (drawn or from the gallery button)
    [SerializeField] float artStarsIntensity = 2f;

    [Header("rat tutorial pointer targets")] // first match: the rat walks through making the first card and the stickers
    [SerializeField] Transform canvasTarget;
    [SerializeField] Transform markerTarget;
    [SerializeField] Transform eraserTarget;
    [SerializeField] Transform doneButtonTarget;

    /// <summary>
    /// Blank card, gets its art from the canvas and its name on the drawing screen (goes to the hand and to the other game on Ready)
    /// </summary>
    class DrawSlot
    {
        public Sticker sticker; // null until one is dragged on
        public DraftSticker rowSticker; // the sticker from the row that's on it
        public WorkshopOption option;
        public DraftSlotCard slotCard;
        public CreatureObj drawnCard;
        public UnitPreset preset; // empty canvas = premade card
        public Texture2D[] layers;
        public Sprite[] art;
        public Color artColor;
        public string cardName = "";
        public UnitPreset galleryPreset; // gallery drawing (or premade card) the art was made from, also after editing it
        public bool SaveToGallery => preset == null && galleryPreset == null; // only the player's own new drawings

        public bool Done => art != null && cardName.Trim() != "";
    }

    readonly List<DrawSlot> drawSlots = new List<DrawSlot>();
    readonly List<DraftSticker> rowStickers = new List<DraftSticker>();
    bool stickerStep; // art and names are done, stickers go on
    DrawSlot drawingSlot; // the canvas is open for this one
    Workshop workshop;
    DrawSlot ratNamingSlot; // rat tutorial: the first drawn card, waiting for its name
    bool ratStickerDone; // rat tutorial: first sticker is on a card

    /// <summary>
    /// Card bought in the shop: one empty card, then 3 stickers to pick from (works like the starting cards)
    /// </summary>
    public bool MakingShopCard { get; private set; }
    public bool MakingSpecialCard { get; private set; }
    public bool HasCardsToGive =>drawSlots.Count > 0 && drawSlots.TrueForAll(slot => slot.Done && (!stickerStep || slot.sticker != null));

    /// <summary>
    /// From the drawing screen until the workshop is over (arranging), the hand is hidden
    /// </summary>
    public bool HidesHand => drawScreenStateNr == GameManager.instance.stateNr;
    int drawScreenStateNr = -1;

    /// <summary>
    /// Random basic sticker, never the given default one. It also tries to be different from the ones in the list
    /// (only repeats if there are not enough) and is added to it
    /// </summary>
    Sticker PickRandomSticker(AbilityObj defaultAbility, List<AbilityObj> different)
    {
        CardGenerator generator = GameManager.instance.cardGenerator;
        Sticker sticker = generator.PickRandomSticker("basic");
        for (int tries = 0; tries < 50 && (sticker.ability == defaultAbility || (tries < 20 && different.Contains(sticker.ability))); tries++)
            sticker = generator.PickRandomSticker("basic");
        different.Add(sticker.ability);
        return sticker;
    }

    /// <summary>
    /// Match start: the drawing screen with blank cards (the bot gets its usual random hand)
    /// </summary>
    public void StartStartingCards(Workshop owner)
    {
        workshop = owner;
        ClearDrawSlots();
        MakingShopCard = false;
        MakingSpecialCard = false;
        gameObject.SetActive(true);

        Player opponent = GameManager.instance.opponent;
        if (opponent.isAI) opponent.AIplayer.CreateAIStartingHand();

        for (int i = 0; i < GameManager.instance.startingCardAmount; i++) drawSlots.Add(new DrawSlot());
        drawScreenStateNr = GameManager.instance.stateNr;
        ShowDrawSlots();

        workshop.drawingCanvas.strokeDone = RatStrokeDone;
        if (GameData.FirstTimePlaying && !RatSmart.instance.dialoguesOff) StartCoroutine(RatWelcome());
    }

    /// <summary>
    /// Shop: one blank card to draw and name, then Ready brings up 3 stickers (basic: the color's guaranteed sticker + 2 random ones, special: 3 special ones)
    /// </summary>
    public void StartShopCard(Workshop owner, bool special)
    {
        workshop = owner;
        ClearDrawSlots();
        MakingShopCard = true;
        MakingSpecialCard = special;
        gameObject.SetActive(true);

        drawSlots.Add(new DrawSlot());
        drawScreenStateNr = GameManager.instance.stateNr;
        ShowDrawSlots();
    }

    /// <summary>
    /// Ready on the drawing screen: art and names are final, the sticker row comes up.
    /// False = the stickers are already there (it's the real Ready)
    /// </summary>
    public bool TryStartStickerStep()
    {
        if (stickerStep) return false;

        stickerStep = true;
        AudioManager.instance.PlaySFX("ShopStarSFX");
        foreach (DrawSlot slot in drawSlots) slot.slotCard.SetEditable(false);
        BuildStickerRow();
        ShowDrawSlots();

        RatBuddy.instance.ClearHint("GalleryLoadHint");
        RatBuddy.instance.CommentAt("StickersComment", stickerRow);
        RatBuddy.instance.HintAt("PickStickerHint", stickerRow);
        return true;
    }

    /// <summary>
    /// Default stickers, then random ones, in a zig zag row under the cards (local random, the cards are sent with their stickers)
    /// </summary>
    void BuildStickerRow()
    {
        List<Sticker> stickers = MakingShopCard ? ShopCardStickers() : StartingStickers();
        int count = stickers.Count;

        stickerRow.gameObject.SetActive(true);
        stickerRow.SetAsLastSibling(); // dragged stickers go over the cards

        // shop card: the middle sticker is right under the card
        float rowCenterX = MakingShopCard ? stickerRow.InverseTransformPoint(drawSlots[0].option.transform.position).x : 0f;
        for (int i = 0; i < count; i++)
        {
            Sticker sticker = stickers[i];
            DraftSticker rowSticker = Instantiate(stickerPrefab, stickerRow);
            Vector3 position = new Vector3(rowCenterX + (i - (count - 1) / 2f) * stickerSpacing, (i % 2 == 0) ? stickerZigZag : -stickerZigZag, 0);
            if (i == count - 1 && !MakingShopCard) position += (Vector3)lastStickerOffset;
            rowSticker.Init(sticker, position);
            rowSticker.dragStarted = RatStickerGrabbed;
            rowSticker.droppedOff = RatStickerLetGo;
            rowStickers.Add(rowSticker);
        }
    }

    /// <summary>
    /// Copies of the guaranteed sticker of the player's color (the default sticker if there's none), then different random ones
    /// </summary>
    List<Sticker> StartingStickers()
    {
        AbilityObj guaranteed = GuaranteedSticker();
        List<AbilityObj> randomAbilities = new List<AbilityObj>();
        List<Sticker> stickers = new List<Sticker>();
        for (int i = 0; i < stickersPerGroup * 2; i++)
            stickers.Add((i < stickersPerGroup) ? new Sticker(guaranteed, Random.value < 0.5f) : PickRandomSticker(guaranteed, randomAbilities));
        return stickers;
    }

    /// <summary>
    /// Basic card: the color's guaranteed sticker + 2 different random basic ones. Special card: 3 different special stickers
    /// </summary>
    List<Sticker> ShopCardStickers()
    {
        CardGenerator generator = GameManager.instance.cardGenerator;
        List<Sticker> stickers = new List<Sticker>();
        if (MakingSpecialCard)
        {
            for (int i = 0; i < 3; i++)
            {
                Sticker sticker = generator.PickRandomSticker("special");
                for (int tries = 0; tries < 20 && stickers.Exists(other => other.ability == sticker.ability); tries++) sticker = generator.PickRandomSticker("special");
                stickers.Add(sticker);
            }
            return stickers;
        }

        AbilityObj guaranteed = GuaranteedSticker();
        List<AbilityObj> randomAbilities = new List<AbilityObj>();
        stickers.Add(new Sticker(guaranteed, Random.value < 0.5f));
        for (int i = 0; i < 2; i++) stickers.Add(PickRandomSticker(guaranteed, randomAbilities));
        return stickers;
    }

    /// <summary>
    /// Sticker of the player's color (the default sticker if there's none)
    /// </summary>
    AbilityObj GuaranteedSticker()
    {
        AbilityObj guaranteed = GameManager.instance.player.guaranteedSticker;
        return (guaranteed != null) ? guaranteed : GameManager.instance.cardGenerator.PickRandomAbility("default");
    }

    void ClearStickerRow()
    {
        foreach (DraftSticker rowSticker in rowStickers) Destroy(rowSticker.gameObject);
        rowStickers.Clear();
        stickerRow.gameObject.SetActive(false);
        stickerStep = false;
    }

    /// <summary>
    /// A row sticker was dropped on a card: it goes on, the card's previous one goes back to the row
    /// </summary>
    void StickerDropped(DrawSlot slot, DraftSticker dropped)
    {
        if (!stickerStep) return;

        // first sticker = the card is ready: glow behind it, over the other cards (the stickers stay on top)
        if (slot.sticker == null)
        {
            slot.option.transform.SetAsLastSibling();
            stickerRow.SetAsLastSibling();
            slot.slotCard.PresentReady();
        }

        if (slot.rowSticker != null) slot.rowSticker.SetOnCard(false);
        slot.rowSticker = dropped;
        slot.sticker = dropped.Sticker;
        dropped.SetOnCard(true);
        AudioManager.instance.PlaySFX("Paper3SFX");

        RefreshSlot(slot);
        ShowDrawSlots();
        slot.option.card.SlapSticker(slot.option.card.cardData.stickers.Count - 1, stickerSlapTime);

        if (RatStickerTutorial)
        {
            ratStickerDone = true;
            RatBuddy.instance.ClearHint("StickersComment", "PickStickerHint", "StickerDragHint");
            RatBuddy.instance.Comment("RestStickersComment");
        }
    }

    // ==================== DRAWING SCREEN ============================

    void ClearDrawSlots()
    {
        foreach (DrawSlot slot in drawSlots) if (slot.option != null) Destroy(slot.option.gameObject);
        drawSlots.Clear();
        drawingSlot = null;
        ClearStickerRow();
    }

    /// <summary>
    /// The new cards left to right: the art area opens the canvas, the name is typed on the card, the sticker does nothing
    /// </summary>
    public void ShowDrawSlots()
    {
        gameObject.SetActive(true);
        drawSlotsParent.gameObject.SetActive(true);

        for (int i = 0; i < drawSlots.Count; i++)
        {
            DrawSlot slot = drawSlots[i];
            if (slot.option != null) continue;

            slot.option = Instantiate(drawSlotPrefab, drawSlotsParent);
            slot.option.transform.localPosition = new Vector3((i - (drawSlots.Count - 1) / 2f) * drawSlotSpacing, MakingShopCard ? shopCardOffsetY : 0, 0);
            slot.option.transform.localScale = Vector3.one * (MakingShopCard ? shopCardScale : drawSlotScale);
            slot.option.workshop = workshop;
            slot.option.Show(slot.sticker, GameManager.instance.player, workshop.chosenSecondColor);
            slot.option.Clickable = false;
            slot.option.GetComponent<HoverEffect>().enabled = false;

            DrawSlot thisSlot = slot;
            slot.slotCard = slot.option.GetComponent<DraftSlotCard>();
            slot.slotCard.SetHasArt(false);
            slot.slotCard.drawClicked = () => OpenCanvas(thisSlot);
            slot.slotCard.galleryClicked = () => LoadFromGallery(thisSlot);
            slot.slotCard.nameChanged = newName => { thisSlot.cardName = newName; RefreshSlot(thisSlot); ShowDrawSlots(); RatNamed(thisSlot); };
            slot.slotCard.stickerDropped = dropped => StickerDropped(thisSlot, dropped);
        }

        // gallery buttons only where there's a drawing to switch to
        foreach (DrawSlot slot in drawSlots)
        {
            List<UnitPreset> options = GalleryOptions(slot);
            slot.slotCard.ShowGalleryButton(options.Count > (options.Contains(slot.galleryPreset) ? 1 : 0));
            slot.slotCard.ShowStickerHint(stickerStep && slot.sticker == null);
        }

        // gallery buttons for the first time (not in the first match, the rat is teaching drawing then)
        if (!GameData.FirstTimePlaying)
        {
            DrawSlot gallerySlot = drawSlots.Find(slot => slot.slotCard.GalleryButton.gameObject.activeSelf);
            if (gallerySlot != null) RatBuddy.instance.HintOnceEver("GalleryLoadHint", gallerySlot.slotCard.GalleryButton);
        }

        if (HasCardsToGive)
        {
            workshop.ChangeHint(stickerStep ? "All cards are ready!" : "All cards are drawn!");
            GameManager.instance.readyButton.gameObject.SetActive(true);
            GameManager.instance.readyButton.UpdateButtonState("Ready");        }
        else
        {
            workshop.ChangeHint(stickerStep ? "Drag a sticker onto each card" : "Draw and name your cards");
            GameManager.instance.readyButton.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// A gallery drawing is on one of the cards (the canvas gallery button skips it). except = that card doesn't count
    /// </summary>
    public bool HoldsGalleryPreset(UnitPreset preset, object except = null) => drawSlots.Exists(slot => slot != except && slot.galleryPreset == preset);

    /// <summary>
    /// Gallery drawings not used this game and not on the other cards
    /// </summary>
    List<UnitPreset> GalleryOptions(DrawSlot slot) => workshop.GetUnusedGalleryDrawings().FindAll(preset => !HoldsGalleryPreset(preset, slot));

    /// <summary>
    /// Gallery button under a card: a random gallery drawing goes on it with its name (not the one it already has)
    /// </summary>
    void LoadFromGallery(DrawSlot slot)
    {
        AudioManager.instance.PlaySFX("ButtonSFX");
        RatBuddy.instance.ClearHint("GalleryLoadHint");
        List<UnitPreset> options = GalleryOptions(slot);
        if (options.Count > 1) options.Remove(slot.galleryPreset);
        if (options.Count == 0) return;

        UnitPreset preset = options[Random.Range(0, options.Count)];
        slot.galleryPreset = preset;
        slot.art = preset.sprite;
        slot.artColor = workshop.chosenSecondColor;
        slot.preset = null; // not a premade card, online it's sent as a drawing
        slot.layers = System.Array.ConvertAll(preset.sprite, sprite => sprite != null ? sprite.texture : null);

        slot.slotCard.SetName(preset.unitName); // refreshes through nameChanged
        RefreshSlot(slot);
        ShowDrawSlots();
        PlayArtStars(slot);
    }

    void PlayArtStars(DrawSlot slot)
    {
        if (artStars != null) UIParticleBurst.SpawnOn(artStars, slot.option.card.transform, artStarsIntensity);
    }

    void OpenCanvas(DrawSlot slot)
    {
        drawingSlot = slot;
        drawSlotsParent.gameObject.SetActive(false);
        GameManager.instance.readyButton.gameObject.SetActive(false); // all cards can be done already, ShowDrawSlots brings it back
        workshop.PickAbilityOption(slot.sticker);
        if (slot.art != null) workshop.EditDrawing(slot.art, (slot.galleryPreset != null) ? slot.galleryPreset : slot.preset);

        RatBuddy.instance.ClearHint("FirstCardHint", "GalleryLoadHint", "NamingHint");
        RatBuddy.instance.HintAt("DrawingHint", canvasTarget);
    }

    /// <summary>
    /// The slot shows the art and name made so far
    /// </summary>
    void RefreshSlot(DrawSlot slot)
    {
        Player player = GameManager.instance.player;
        Sprite[] art = slot.art ?? new Sprite[2];
        Color color = (slot.art != null) ? slot.artColor : workshop.chosenSecondColor;
        CardGenerator generator = GameManager.instance.cardGenerator;

        slot.drawnCard = generator.ConstructNewCard(slot.cardName.Trim(), art, slot.sticker, color);
        slot.option.card.AssignCardData(generator.ConstructNewCard("", art, slot.sticker, color), player); // the name field shows the name
        slot.slotCard.SetHasArt(slot.art != null);
    }

    /// <summary>
    /// The canvas made the art for the open slot (a premade card's or gallery drawing's name is used if it has none yet).
    /// galleryPreset = the drawing it was made from, null for a new one. Nothing is saved to the gallery before Ready
    /// </summary>
    public void ArtDrawn(Sprite[] art, Color artColor, UnitPreset preset, Texture2D[] layers, string suggestedName, UnitPreset galleryPreset)
    {
        DrawSlot slot = drawingSlot;
        drawingSlot = null;
        slot.art = art;
        slot.artColor = artColor;
        slot.preset = preset;
        slot.layers = layers;
        slot.galleryPreset = galleryPreset;

        drawSlotsParent.gameObject.SetActive(true);
        if (slot.cardName.Trim() == "" && suggestedName != "") slot.slotCard.SetName(suggestedName); // refreshes through nameChanged
        RefreshSlot(slot);
        ShowDrawSlots();
        PlayArtStars(slot);
        RatArtDrawn(slot, preset == null);
    }

    /// <summary>
    /// Ready: the drawn cards go to the hand, online the other game gets them now, left to right (before the Ready)
    /// </summary>
    public void GiveCards()
    {
        GameManager gm = GameManager.instance;
        foreach (DrawSlot slot in drawSlots)
        {
            gm.cardGenerator.CreateCard(slot.drawnCard, gm.player);
            if (slot.SaveToGallery) workshop.SaveToGallery(slot.drawnCard.name, slot.layers);
            if (slot.galleryPreset != null) workshop.MarkGalleryPresetUsed(slot.galleryPreset);
            if (!gm.playerConfig.offlineMatch) MatchNetwork.instance.SendCreateCard(slot.drawnCard, slot.preset, slot.layers);
        }

        RatBuddy.instance.ClearHint("GalleryLoadHint");
        ClearDrawSlots();
        MakingShopCard = false;
        MakingSpecialCard = false;
        gameObject.SetActive(false);
    }

    // ==================== RAT TUTORIAL ============================
    // first match: welcome, then the rat walks through the first card (draw, name) and the first sticker.
    // RatBuddy plays every line set once and only in the first match, so these are safe to call every time

    Transform LeftCard => drawSlots[0].option.card.transform;

    IEnumerator RatWelcome()
    {
        yield return RatSmart.instance.PlayDialogue("WelcomeDial");
        RatBuddy.instance.HintFrom("FirstCardHint", Vector2.left, LeftCard); // from the right, the bubble stays where it is
    }

    void RatStrokeDone()
    {
        RatBuddy.instance.ClearHint("DrawingHint");
        RatBuddy.instance.CommentAt("ToolsComment", markerTarget, eraserTarget);
        RatBuddy.instance.CommentAt("DoneComment", doneButtonTarget);
    }

    /// <summary>
    /// Canvas is closed: the canvas comments stop, a drawing gets a compliment, then the name (unless it has one)
    /// </summary>
    void RatArtDrawn(DrawSlot slot, bool drawn)
    {
        RatBuddy.instance.ClearHint("DrawingHint", "ToolsComment", "DoneComment");
        if (drawn) RatBuddy.instance.Comment("ComplimentComment");

        if (ratNamingSlot != null)
        {
            // a card is still waiting for its name, the open canvas hid the hint
            RatBuddy.instance.Rehint("NamingHint", ratNamingSlot.slotCard.NameField);
            return;
        }
        if (slot.cardName.Trim() != "") RatBuddy.instance.Comment("FinishRestComment");
        else
        {
            ratNamingSlot = slot;
            RatBuddy.instance.HintAt("NamingHint", slot.slotCard.NameField);
        }
    }

    void RatNamed(DrawSlot slot)
    {
        if (slot != ratNamingSlot || slot.cardName.Trim() == "") return;
        ratNamingSlot = null;
        RatBuddy.instance.ClearHint("NamingHint");
        RatBuddy.instance.Comment("FinishRestComment");
    }

    /// <summary>
    /// Until the first sticker is on a card: picking one up points at the card, letting it go anywhere else points back at the stickers
    /// </summary>
    bool RatStickerTutorial => !ratStickerDone && RatBuddy.instance.WasShown("PickStickerHint");

    void RatStickerGrabbed()
    {
        if (!RatStickerTutorial) return;
        RatBuddy.instance.ClearHint("StickersComment", "PickStickerHint");
        RatBuddy.instance.Rehint("StickerDragHint", LeftCard);
    }

    void RatStickerLetGo()
    {
        if (!RatStickerTutorial) return;
        RatBuddy.instance.ClearHint("StickerDragHint");
        RatBuddy.instance.Rehint("PickStickerHint", stickerRow);
    }
}

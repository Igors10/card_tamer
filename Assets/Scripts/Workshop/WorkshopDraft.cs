using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Starting cards: players take turns picking empty cards from a shared pool (defaults, random stickers, face down),
/// then draw and name their picks on the drawing screen. Picks go straight to the hand as empty cards and get the art and name
/// as they're made, online the other game gets them on Ready (Workshop.GiveDraftCards).
/// Online the pool is rolled from the match seed, so both games have the same one, picks are DraftPick commands.
/// Quick start (pickInTurns off): no picking, the drawing screen starts with blank cards. Once they're drawn and named,
/// Ready brings up a row of stickers and each card gets one dragged onto it, the next Ready is the real one
/// </summary>
public class WorkshopDraft : MonoBehaviour
{
    [SerializeField] bool pickInTurns = true; // on: the draft, off: quick start

    [Header("quick start")]
    [SerializeField] Transform stickerRow; // under the cards (child of the draw slots, so it hides with them)
    [SerializeField] DraftSticker stickerPrefab;
    [SerializeField] int stickersPerGroup = 4; // default stickers, random stickers
    [SerializeField] float stickerSpacing = 125f;
    [SerializeField] float stickerZigZag = 30f; // every other sticker is this much higher, the rest this much lower
    [SerializeField] Vector2 lastStickerOffset = new Vector2(22.5f, 94f); // moves the last sticker up, out from under the Ready button
    [SerializeField] float stickerSlapTime = 0.45f; // the cards here are big, a slower slap looks as fast as the small shop cards' one
    [Header("pool")]
    [SerializeField] WorkshopOption optionPrefab;
    [SerializeField] Transform poolParent;
    [SerializeField] int cardsPerGroup = 4; // defaults, random stickers, face down
    [SerializeField] Vector2 poolCardSpacing = new Vector2(245f, 345f);
    [SerializeField] float poolCardScale = 0.85f;
    [SerializeField] DraftPickIcon opponentIcon;
    [SerializeField] float lastPickScale = 0.45f; // opponent's last pick under their icon
    [SerializeField] float revealPause = 0.6f; // own face down pick is turned over before it goes to the hand
    [SerializeField] float clickPopTime = 0.3f;
    [SerializeField] float flyTime = 0.35f;
    [SerializeField] float aiPickDelay = 0.9f;
    [SerializeField] float drawScreenDelay = 0.6f; // after the last pick

    [Header("drawing screen")]
    [SerializeField] Transform drawSlotsParent;
    [SerializeField] WorkshopOption drawSlotPrefab; // has a DraftSlotCard (name field + art button)
    [SerializeField] float drawSlotSpacing = 400f;
    [SerializeField] float drawSlotScale = 1.3f;
    [SerializeField] float shopCardScale = 1.5f; // shop: the only card, bigger
    [SerializeField] float shopCardOffsetY = 50f; // shop: the bigger card moves up, away from the stickers

    [Header("rat tutorial pointer targets")] // first match: the rat walks through making the first card and the stickers
    [SerializeField] Transform canvasTarget;
    [SerializeField] Transform markerTarget;
    [SerializeField] Transform eraserTarget;
    [SerializeField] Transform doneButtonTarget;

    class PoolCard
    {
        public Sticker sticker;
        public bool faceDown;
        public WorkshopOption option;
        public bool taken;
    }

    /// <summary>
    /// Picked empty card (already in the hand), gets its art from the canvas and its name on the drawing screen (sent to the other game on Ready)
    /// </summary>
    class DrawSlot
    {
        public Sticker sticker; // quick start: null until one is dragged on
        public DraftSticker rowSticker; // quick start: the sticker from the row that's on it
        public WorkshopOption option;
        public DraftSlotCard slotCard;
        public Card handCard; // quick start: made on Ready
        public CreatureObj drawnCard;
        public UnitPreset preset; // empty canvas = premade card
        public Texture2D[] layers;
        public Sprite[] art;
        public Color artColor;
        public string cardName = "";
        public bool saveToGallery;
        public UnitPreset galleryPreset; // art loaded from the gallery with the button under the card

        public bool Done => art != null && cardName.Trim() != "";
    }

    readonly List<PoolCard> pool = new List<PoolCard>();
    readonly List<Sticker> opponentPicks = new List<Sticker>();
    readonly List<DrawSlot> drawSlots = new List<DrawSlot>();
    readonly List<DraftSticker> rowStickers = new List<DraftSticker>();
    bool stickerStep; // quick start: art and names are done, stickers go on
    DrawSlot drawingSlot; // the canvas is open for this one
    Player picker;
    bool pickSent; // online: waiting for our pick to come back
    Workshop workshop;
    DrawSlot ratNamingSlot; // rat tutorial: the first drawn card, waiting for its name
    bool ratStickerDone; // rat tutorial: first sticker is on a card

    /// <summary>
    /// Picking is going on (online the other player's picks wait until this game is drafting too)
    /// </summary>
    public bool IsDrafting { get; private set; }
    /// <summary>
    /// Card bought in the shop: one empty card, then 3 stickers to pick from (works like the quick start)
    /// </summary>
    public bool MakingShopCard { get; private set; }
    public bool MakingSpecialCard { get; private set; }
    public bool HasCardsToGive =>drawSlots.Count > 0 && drawSlots.TrueForAll(slot => slot.Done && (!stickerStep || slot.sticker != null));

    /// <summary>
    /// From the drawing screen until the workshop is over (arranging), the hand is hidden
    /// </summary>
    public bool HidesHand => drawScreenStateNr == GameManager.instance.stateNr;
    int drawScreenStateNr = -1;

    public void StartDraft(Workshop owner)
    {
        workshop = owner;
        GameManager gm = GameManager.instance;

        ClearDrawSlots();
        MakingShopCard = false;
        MakingSpecialCard = false;
        opponentPicks.Clear();
        opponentIcon.Clear();
        opponentIcon.gameObject.SetActive(pickInTurns);
        poolParent.gameObject.SetActive(pickInTurns);
        drawSlotsParent.gameObject.SetActive(false);
        gameObject.SetActive(true);

        if (!pickInTurns) { StartQuickStart(); return; }

        BuildPool();
        IsDrafting = true;
        picker = gm.firstPlayer;
        StartPickTurn();
    }

    /// <summary>
    /// Same pool on both games: the stickers are rolled with UnityEngine.Random seeded from the match seed
    /// (the usual random state is put back afterwards, so visuals stay random)
    /// </summary>
    void BuildPool()
    {
        foreach (PoolCard old in pool) if (old.option != null) Destroy(old.option.gameObject);
        pool.Clear();

        CardGenerator generator = GameManager.instance.cardGenerator;
        Random.State oldState = Random.state;
        Random.InitState(GameRandom.Seed);

        AbilityObj defaultAbility = generator.PickRandomAbility("default");
        List<AbilityObj> randomAbilities = new List<AbilityObj>();
        for (int i = 0; i < cardsPerGroup * 3; i++)
        {
            int group = i / cardsPerGroup;
            PoolCard poolCard = new PoolCard { faceDown = group == 2 };

            if (group == 0) poolCard.sticker = generator.PickRandomSticker("default");
            else poolCard.sticker = PickRandomSticker(defaultAbility, (group == 1) ? randomAbilities : null);
            pool.Add(poolCard);
        }

        Random.state = oldState;

        // cards: one grid, two rows, each group takes two columns (defaults, random stickers, face down)
        Player player = GameManager.instance.player;
        int columns = cardsPerGroup / 2 * 3;
        for (int i = 0; i < pool.Count; i++)
        {
            int group = i / cardsPerGroup, inGroup = i % cardsPerGroup;
            int column = group * 2 + inGroup % 2;
            float x = (column - (columns - 1) / 2f) * poolCardSpacing.x;
            float y = (0.5f - inGroup / 2) * poolCardSpacing.y;

            WorkshopOption option = Instantiate(optionPrefab, poolParent);
            option.transform.localPosition = new Vector3(x, y, 0);
            option.transform.localScale = Vector3.one * poolCardScale;
            option.workshop = workshop;
            option.onClick = OnPoolCardClicked;
            option.card.unknownCard = pool[i].faceDown;
            option.Show(pool[i].sticker, player, workshop.chosenSecondColor);
            pool[i].option = option;
        }
    }

    /// <summary>
    /// Random basic sticker, never the default one. With a list it also tries to be different from the ones in it
    /// (only repeats if there are not enough) and is added to it
    /// </summary>
    Sticker PickRandomSticker(AbilityObj defaultAbility, List<AbilityObj> different)
    {
        CardGenerator generator = GameManager.instance.cardGenerator;
        Sticker sticker = generator.PickRandomSticker("basic");
        for (int tries = 0; tries < 50 && (sticker.ability == defaultAbility || (different != null && tries < 20 && different.Contains(sticker.ability))); tries++)
            sticker = generator.PickRandomSticker("basic");
        different?.Add(sticker.ability);
        return sticker;
    }

    // ==================== QUICK START ============================

    /// <summary>
    /// Straight to the drawing screen with blank cards (the bot gets its usual random hand)
    /// </summary>
    void StartQuickStart()
    {
        Player opponent = GameManager.instance.opponent;
        if (opponent.isAI) opponent.AIplayer.CreateAIStartingHand();

        for (int i = 0; i < GameManager.instance.startingCardAmount; i++) drawSlots.Add(new DrawSlot());
        drawScreenStateNr = GameManager.instance.stateNr;
        ShowDrawSlots();

        workshop.drawingCanvas.strokeDone = RatStrokeDone;
        if (GameData.FirstTimePlaying && !RatSmart.instance.dialoguesOff) StartCoroutine(RatWelcome());
    }

    /// <summary>
    /// Shop: one blank card to draw and name, then Ready brings up 3 stickers (basic: the attack sticker + 2 random ones, special: 3 special ones)
    /// </summary>
    public void StartShopCard(Workshop owner, bool special)
    {
        workshop = owner;
        ClearDrawSlots();
        MakingShopCard = true;
        MakingSpecialCard = special;
        opponentIcon.gameObject.SetActive(false);
        poolParent.gameObject.SetActive(false);
        gameObject.SetActive(true);

        drawSlots.Add(new DrawSlot());
        drawScreenStateNr = GameManager.instance.stateNr;
        ShowDrawSlots();
    }

    /// <summary>
    /// Ready on the quick start (or shop card) drawing screen: art and names are final, the sticker row comes up.
    /// False = not the quick start or the stickers are already there (it's the real Ready)
    /// </summary>
    public bool TryStartStickerStep()
    {
        if ((pickInTurns && !MakingShopCard) || stickerStep) return false;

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
        List<Sticker> stickers = MakingShopCard ? ShopCardStickers() : QuickStartStickers();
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

    List<Sticker> QuickStartStickers()
    {
        CardGenerator generator = GameManager.instance.cardGenerator;
        AbilityObj defaultAbility = generator.PickRandomAbility("default");
        List<AbilityObj> randomAbilities = new List<AbilityObj>();
        List<Sticker> stickers = new List<Sticker>();
        for (int i = 0; i < stickersPerGroup * 2; i++)
            stickers.Add((i < stickersPerGroup) ? generator.PickRandomSticker("default") : PickRandomSticker(defaultAbility, randomAbilities));
        return stickers;
    }

    /// <summary>
    /// Basic card: the attack sticker + 2 different random basic ones. Special card: 3 different special stickers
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

        AbilityObj defaultAbility = generator.PickRandomAbility("default");
        List<AbilityObj> randomAbilities = new List<AbilityObj>();
        stickers.Add(generator.PickRandomSticker("default"));
        for (int i = 0; i < 2; i++) stickers.Add(PickRandomSticker(defaultAbility, randomAbilities));
        return stickers;
    }

    void ClearStickerRow()
    {
        foreach (DraftSticker rowSticker in rowStickers) Destroy(rowSticker.gameObject);
        rowStickers.Clear();
        if (stickerRow != null) stickerRow.gameObject.SetActive(false); // the draft doesn't need it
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
        AudioManager.instance.PlaySFX("StickerOnSFX");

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

    void StartPickTurn()
    {
        GameManager gm = GameManager.instance;
        if (picker == gm.player) workshop.ChangeHint("Pick an empty card");
        else
        {
            workshop.ChangeHint(gm.opponent.playerName + " is picking...");
            if (gm.opponent.isAI) StartCoroutine(AIPick());
        }
    }

    IEnumerator AIPick()
    {
        yield return new WaitForSeconds(aiPickDelay);
        List<int> free = new List<int>();
        for (int i = 0; i < pool.Count; i++) if (!pool[i].taken) free.Add(i);
        ApplyPick(GameManager.instance.opponent, free[Random.Range(0, free.Count)]);
    }

    void OnPoolCardClicked(WorkshopOption option)
    {
        GameManager gm = GameManager.instance;
        int index = pool.FindIndex(poolCard => poolCard.option == option);
        if (!IsDrafting || picker != gm.player || pickSent || index < 0 || pool[index].taken) return;

        AudioManager.instance.PlaySFX("ShopStarSFX");

        // online both games apply it when it comes back (MatchNetwork)
        if (gm.playerConfig.offlineMatch) ApplyPick(gm.player, index);
        else
        {
            pickSent = true;
            MatchNetwork.instance.SendDraftPick(index);
        }
    }

    /// <summary>
    /// A player took a pool card (online: called by MatchNetwork for both players' picks)
    /// </summary>
    public void ApplyPick(Player p, int index)
    {
        GameManager gm = GameManager.instance;
        if (index < 0 || index >= pool.Count || pool[index].taken) { Debug.LogError("WorkshopDraft: pool card " + index + " can't be picked"); return; }
        if (p != picker) Debug.LogError("WorkshopDraft: [" + p.playerName + "] picked out of turn");

        PoolCard poolCard = pool[index];
        poolCard.taken = true;
        if (p == gm.player) pickSent = false;
        poolCard.option.Clickable = false;
        poolCard.option.GetComponent<HoverEffect>().enabled = false;

        if (p == gm.player)
        {
            DrawSlot slot = new DrawSlot { sticker = poolCard.sticker };
            drawSlots.Add(slot);
            StartCoroutine(PickToHand(poolCard, slot));
        }
        else
        {
            opponentPicks.Add(poolCard.sticker);
            StartCoroutine(PickToOpponentIcon(poolCard, p));
        }

        // next pick, alternating. Done when both have their starting cards
        int perPlayer = gm.startingCardAmount;
        if (drawSlots.Count >= perPlayer && opponentPicks.Count >= perPlayer) { IsDrafting = false; StartCoroutine(FinishDraft()); return; }
        Player other = gm.GetOpponentOfPlayer(p);
        int otherCount = (other == gm.player) ? drawSlots.Count : opponentPicks.Count;
        picker = (otherCount < perPlayer) ? other : p;
        StartPickTurn();
    }

    /// <summary>
    /// Own pick (turned over first if it was face down) becomes an empty card in the hand, sliding down from the pool
    /// </summary>
    IEnumerator PickToHand(PoolCard poolCard, DrawSlot slot)
    {
        WorkshopOption option = poolCard.option;
        if (poolCard.faceDown)
        {
            option.card.unknownCard = false;
            option.card.ShowFace();
            yield return new WaitForSeconds(revealPause);
        }
        else yield return new WaitForSeconds(clickPopTime); // click pop (HoverEffect) plays out

        GameManager gm = GameManager.instance;
        CreatureObj emptyCard = gm.cardGenerator.ConstructNewCard("", option.card.cardData.unitSprite, poolCard.sticker, workshop.chosenSecondColor);
        gm.cardGenerator.CreateCard(emptyCard, gm.player);
        slot.handCard = gm.player.cardsInHand[gm.player.cardsInHand.Count - 1];
        slot.handCard.transform.position = option.card.transform.position;
        option.gameObject.SetActive(false);
    }

    /// <summary>
    /// Opponent's pick flies under their icon and stays there until the next one (face down picks stay hidden)
    /// </summary>
    IEnumerator PickToOpponentIcon(PoolCard poolCard, Player p)
    {
        WorkshopOption option = poolCard.option;
        Transform spot = opponentIcon.LastPickSpot;
        Vector3 from = option.transform.position;
        Vector3 startScale = option.transform.localScale;
        Vector3 endScale = Vector3.one * lastPickScale;
        float t = 0;
        while (t < flyTime)
        {
            t += Time.deltaTime;
            float clampedT = Mathf.Clamp01(t / flyTime);
            float coolT = 1 - (1 - clampedT) * (1 - clampedT);
            option.transform.position = Vector3.Lerp(from, spot.position, coolT);
            option.transform.localScale = Vector3.Lerp(startScale, endScale, coolT);
            yield return null;
        }

        CreatureObj cardData = GameManager.instance.cardGenerator.ConstructNewCard("", option.card.cardData.unitSprite, poolCard.sticker, Colors.instance.GetLightenColor(p.playerColor));
        opponentIcon.AddCard(cardData, p, poolCard.faceDown);
        opponentIcon.SetLastPick(option.gameObject);
        Animations.instance.ShakeAnim(opponentIcon.gameObject, 5f, 0.3f);
    }

    IEnumerator FinishDraft()
    {
        yield return new WaitForSeconds(flyTime + revealPause + drawScreenDelay);

        // the bot makes its starting hand from its picks
        Player opponent = GameManager.instance.opponent;
        if (opponent.isAI) foreach (Sticker sticker in opponentPicks) opponent.AIplayer.AddBasic(sticker);

        poolParent.gameObject.SetActive(false);
        drawScreenStateNr = GameManager.instance.stateNr;
        ShowDrawSlots();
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
    /// The picked cards left to right: the art area opens the canvas, the name is typed on the card, the sticker does nothing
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
            workshop.ChangeHint(stickerStep || pickInTurns ? "All cards are ready!" : "All cards are drawn!");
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
        slot.saveToGallery = false;

        slot.slotCard.SetName(preset.unitName); // refreshes through nameChanged
        RefreshSlot(slot);
        ShowDrawSlots();
    }

    void OpenCanvas(DrawSlot slot)
    {
        drawingSlot = slot;
        drawSlotsParent.gameObject.SetActive(false);
        workshop.PickAbilityOption(slot.sticker);

        RatBuddy.instance.ClearHint("FirstCardHint", "GalleryLoadHint");
        RatBuddy.instance.HintAt("DrawingHint", canvasTarget);
    }

    /// <summary>
    /// The slot and the hand card show the art and name made so far
    /// </summary>
    void RefreshSlot(DrawSlot slot)
    {
        Player player = GameManager.instance.player;
        Sprite[] art = slot.art ?? new Sprite[3];
        Color color = (slot.art != null) ? slot.artColor : workshop.chosenSecondColor;
        CardGenerator generator = GameManager.instance.cardGenerator;

        slot.drawnCard = generator.ConstructNewCard(slot.cardName.Trim(), art, slot.sticker, color);
        if (slot.handCard != null) slot.handCard.AssignCardData(slot.drawnCard, player);
        slot.option.card.AssignCardData(generator.ConstructNewCard("", art, slot.sticker, color), player); // the name field shows the name
        slot.slotCard.SetHasArt(slot.art != null);
    }

    /// <summary>
    /// The canvas made the art for the open slot (a premade card's or gallery drawing's name is used if it has none yet)
    /// </summary>
    public void ArtDrawn(Sprite[] art, Color artColor, UnitPreset preset, Texture2D[] layers, string suggestedName, bool saveToGallery)
    {
        DrawSlot slot = drawingSlot;
        drawingSlot = null;
        slot.art = art;
        slot.artColor = artColor;
        slot.preset = preset;
        slot.layers = layers;
        slot.saveToGallery = saveToGallery;
        slot.galleryPreset = null;

        drawSlotsParent.gameObject.SetActive(true);
        if (slot.cardName.Trim() == "" && suggestedName != "") slot.slotCard.SetName(suggestedName); // refreshes through nameChanged
        RefreshSlot(slot);
        ShowDrawSlots();
        RatArtDrawn(slot, preset == null);
    }

    /// <summary>
    /// Ready: the drawn cards are already in the hand (quick start: they go there now), online the other game gets them now, left to right (before the Ready)
    /// </summary>
    public void GiveCards()
    {
        GameManager gm = GameManager.instance;
        foreach (DrawSlot slot in drawSlots)
        {
            if (slot.handCard == null) gm.cardGenerator.CreateCard(slot.drawnCard, gm.player);
            if (slot.saveToGallery) workshop.SaveToGallery(slot.drawnCard.name, slot.layers);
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

        if (ratNamingSlot != null) return; // another card is still waiting for its name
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

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Starting cards: players take turns picking empty cards from a shared pool (defaults, random stickers, face down),
/// then draw and name their picks on the drawing screen. Picks go straight to the hand as empty cards and get the art and name
/// as they're made, online the other game gets them on Ready (Workshop.GiveDraftCards).
/// Online the pool is rolled from the match seed, so both games have the same one, picks are DraftPick commands
/// </summary>
public class WorkshopDraft : MonoBehaviour
{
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
        public Sticker sticker;
        public WorkshopOption option;
        public DraftSlotCard slotCard;
        public Card handCard;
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
    DrawSlot drawingSlot; // the canvas is open for this one
    Player picker;
    bool pickSent; // online: waiting for our pick to come back
    Workshop workshop;

    /// <summary>
    /// Picking is going on (online the other player's picks wait until this game is drafting too)
    /// </summary>
    public bool IsDrafting { get; private set; }
    public bool HasCardsToGive => drawSlots.Count > 0 && drawSlots.TrueForAll(slot => slot.Done);

    /// <summary>
    /// From the drawing screen until the workshop is over (arranging), the hand is hidden
    /// </summary>
    public bool HidesHand => drawScreenStateNr == GameManager.instance.stateNr;
    int drawScreenStateNr = -1;

    public void StartDraft(Workshop owner)
    {
        workshop = owner;
        GameManager gm = GameManager.instance;

        BuildPool();
        ClearDrawSlots();
        opponentPicks.Clear();
        opponentIcon.Clear();
        poolParent.gameObject.SetActive(true);
        drawSlotsParent.gameObject.SetActive(false);
        gameObject.SetActive(true);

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
            else
            {
                // never the default sticker, random stickers also try to be different from each other (only repeat if there are not enough)
                poolCard.sticker = generator.PickRandomSticker("basic");
                for (int tries = 0; tries < 50 && (poolCard.sticker.ability == defaultAbility || (group == 1 && tries < 20 && randomAbilities.Contains(poolCard.sticker.ability))); tries++)
                    poolCard.sticker = generator.PickRandomSticker("basic");
                if (group == 1) randomAbilities.Add(poolCard.sticker.ability);
            }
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
            slot.option.transform.localPosition = new Vector3((i - (drawSlots.Count - 1) / 2f) * drawSlotSpacing, 0, 0);
            slot.option.transform.localScale = Vector3.one * drawSlotScale;
            slot.option.workshop = workshop;
            slot.option.Show(slot.sticker, GameManager.instance.player, workshop.chosenSecondColor);
            slot.option.Clickable = false;
            slot.option.GetComponent<HoverEffect>().enabled = false;

            DrawSlot thisSlot = slot;
            slot.slotCard = slot.option.GetComponent<DraftSlotCard>();
            slot.slotCard.SetHasArt(false);
            slot.slotCard.drawClicked = () => OpenCanvas(thisSlot);
            slot.slotCard.galleryClicked = () => LoadFromGallery(thisSlot);
            slot.slotCard.nameChanged = newName => { thisSlot.cardName = newName; RefreshSlot(thisSlot); ShowDrawSlots(); };
        }

        // gallery buttons only where there's a drawing to switch to
        foreach (DrawSlot slot in drawSlots)
        {
            List<UnitPreset> options = GalleryOptions(slot);
            slot.slotCard.ShowGalleryButton(options.Count > (options.Contains(slot.galleryPreset) ? 1 : 0));
        }

        if (HasCardsToGive)
        {
            workshop.ChangeHint("All cards are ready!");
            GameManager.instance.readyButton.gameObject.SetActive(true);
            GameManager.instance.readyButton.UpdateButtonState("Ready");
        }
        else
        {
            workshop.ChangeHint("Draw and name your cards");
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
    /// Gallery button under a card: the next gallery drawing goes on it with its name (starts from the first one, wraps around)
    /// </summary>
    void LoadFromGallery(DrawSlot slot)
    {
        AudioManager.instance.PlaySFX("ButtonSFX");
        List<UnitPreset> options = GalleryOptions(slot);
        if (options.Count == 0) return;

        UnitPreset preset = options[(options.IndexOf(slot.galleryPreset) + 1) % options.Count];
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
        slot.handCard.AssignCardData(slot.drawnCard, player);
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
    }

    /// <summary>
    /// Ready: the drawn cards are already in the hand, online the other game gets them now, left to right (before the Ready)
    /// </summary>
    public void GiveCards()
    {
        GameManager gm = GameManager.instance;
        foreach (DrawSlot slot in drawSlots)
        {
            if (slot.saveToGallery) workshop.SaveToGallery(slot.drawnCard.name, slot.layers);
            if (slot.galleryPreset != null) workshop.MarkGalleryPresetUsed(slot.galleryPreset);
            if (!gm.playerConfig.offlineMatch) MatchNetwork.instance.SendCreateCard(slot.drawnCard, slot.preset, slot.layers);
        }

        ClearDrawSlots();
        gameObject.SetActive(false);
    }
}

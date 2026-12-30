using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using System.Collections;
using System.Linq;

/// <summary>
/// Workshop shop: the hand is shown in card slots (basic cards left to right, the special card in its own slot).
/// Empty slots are clicked to make a new card, stickers on the right are dragged onto the cards
/// </summary>
public class ShopManager : MonoBehaviour
{
    [Header("refs")]
    [SerializeField] GameObject shopContents; // slots and stickers, shown once the intro text and the stars are done
    [SerializeField] ShopCardSlot[] cardSlots; // basic cards, filled left to right
    [SerializeField] ShopCardSlot specialSlot;
    [SerializeField] WorkshopOption slotCardPrefab; // how a hand card looks in a slot
    [SerializeField] DraftSticker[] stickerOffers; // random stickers for sale, new ones every round, a bought one is replaced right away
    [SerializeField] DraftSticker stickerPrefab;
    [SerializeField] TextMeshProUGUI stickerLabel; // "(1 free)" is added while the player has a free sticker
    [SerializeField] Color freeStickerTextColor = new Color(0.55f, 0.75f, 0.52f);
    string stickerLabelText;
    [SerializeField] TextMeshProUGUI nextStarAmountText;
    [SerializeField] Player player;
    [SerializeField] KnownCardsIcon knownCardsIcon; // the rat points at it

    [Header("prices")]
    public int drawCardPrice;
    public int drawSpecialPrice = 4;
    public int stickerPrice = 2;
    [SerializeField] int freeStickers = 1; // the first sticker purchases of every round are free (for the bot too)
    public int stickerRefreshPrice = 1; // the bot still refreshes its offers
    public int discardReward;

    [Header("shop stars")]
    public int shopStarsAfterBattle;
    [SerializeField] GameObject shopStarPrefab;
    [SerializeField] Color starColor;
    [SerializeField] Color deadUnitsStarColor;
    [SerializeField] GameObject starsObj;
    [SerializeField] float starSpacing;
    [SerializeField] int bonusStarsOnLose = 2;
    [SerializeField] float starRowSpacing = 90f; // too many stars for one row: the next row goes below
    [SerializeField] float starEdgeMargin = 20f; // space kept free next to the cards and the right edge of the screen
    [SerializeField] float starAppearIntervals;
    List<Image> shopStars = new List<Image>();
    [HideInInspector] public bool skipStarAppearance = false;

    [HideInInspector] public bool cardDisarded = false;
    bool stickersOffered; // this round's stickers are already rolled
    bool shopLoaded; // the shop is shown after the intro text and the stars
    Vector3[] offerPositions; // where each sticker offer sits (a new sticker appears there)
    Vector3[] offerScales;

    private void Awake()
    {
        offerPositions = stickerOffers.Select(offer => offer.transform.localPosition).ToArray();
        offerScales = stickerOffers.Select(offer => offer.transform.localScale).ToArray();
        stickerLabelText = stickerLabel.text.Replace("(1 free)", "").TrimEnd(); // the free part is added by Refresh
        spendTextStart = spendText.transform.localPosition;
    }

    private void Start()
    {
        foreach (ShopCardSlot slot in cardSlots)
        {
            ShopCardSlot thisSlot = slot;
            slot.clicked = () => BuyCard(thisSlot, false);
            slot.stickerDropped = sticker => BuySticker(thisSlot, sticker);
        }
        specialSlot.clicked = () => BuyCard(specialSlot, true);
        specialSlot.stickerDropped = sticker => BuySticker(specialSlot, sticker);
    }

    private void OnEnable()
    {
        Debug.Log("ShopManager: OnEnable triggers");

        // new stickers for sale every round
        if (!stickersOffered)
        {
            RollStickers();
            stickersOffered = true;
        }

        StartCoroutine(CreateShopStars());

        Refresh();
    }

    public void ResetShopValues()
    {
        skipStarAppearance = false;
        cardDisarded = false;
        stickersOffered = false;
    }

    public void Refresh(bool onlyRefreshStars = false)
    {
        // refreshing shopStars: centered rows around the spawn point, wrapping before the cards or the edge of the screen
        int perRow = StarsPerRow();
        for (int i = 0; i < shopStars.Count; i++)
        {
            int row = i / perRow;
            int inRow = Mathf.Min(perRow, shopStars.Count - row * perRow);
            float starX = starSpacing * (i % perRow - (inRow - 1) / 2f);
            shopStars[i].transform.localPosition = new Vector2(starX, -row * starRowSpacing);
        }

        if (onlyRefreshStars) return;

        shopContents.SetActive(shopLoaded);
        bool handFull = player.cardsInHand.Count >= GameManager.instance.maxHandSize;

        // basic cards left to right, then the empty slots
        List<Card> basicCards = player.cardsInHand.FindAll(card => !card.cardData.IsSpecial);
        bool cardAffordable = drawCardPrice <= player.shopStars;
        for (int i = 0; i < cardSlots.Length; i++)
        {
            Card card = (i < basicCards.Count) ? basicCards[i] : null;
            cardSlots[i].Show(card, slotCardPrefab, drawCardPrice, cardAffordable, cardAffordable && !handFull);
        }

        // only one special card per player
        bool specialAffordable = drawSpecialPrice <= player.shopStars;
        specialSlot.Show(player.cardsInHand.Find(card => card.cardData.IsSpecial), slotCardPrefab, drawSpecialPrice, specialAffordable, specialAffordable && !handFull);

        // the offered stickers (free ones cost 0)
        int stickerPriceNow = StickerPriceFor(player);
        int freeLeft = freeStickers - player.freeStickersUsed;
        stickerLabel.text = (freeLeft > 0) ? $"{stickerLabelText} <color=#{ColorUtility.ToHtmlStringRGB(freeStickerTextColor)}>({freeLeft} free)</color>" : stickerLabelText;
        bool stickerAffordable = stickerPriceNow <= player.shopStars;
        foreach (DraftSticker offer in stickerOffers)
        {
            ShopSticker shopSticker = offer.GetComponent<ShopSticker>();
            shopSticker.PriceTag.gameObject.SetActive(!offer.Dragging); // hidden while it's carried
            shopSticker.PriceTag.SetPrice(stickerPriceNow, stickerAffordable);
            shopSticker.SetDimmed(!stickerAffordable);
        }
    }

    // SHOP SLOTS
    // ===============

    void Pay(Player playerToPay, int price)
    {
        playerToPay.shopStars -= price;
        if (playerToPay.shopStars < 0) playerToPay.shopStars = 0;
        Debug.Log("ShopManager: player pays " + price + " stars; player has " + playerToPay.shopStars + " stars left");

        // a "-price" slowly rises from the counter
        if (price > 0)
        {
            AudioManager.instance.PlaySFX("CashSFX", 0.5f);
            if (spendRoutine != null) StopCoroutine(spendRoutine);
            spendText.transform.localPosition = spendTextStart;
            spendRoutine = StartCoroutine(SpendText(price));
        }
        for (int i = 0; i < price; i++)
        {
            if (shopStars.Count < 1) break;
            Image nextShopStar = shopStars[0];
            shopStars.Remove(nextShopStar);
            Destroy(nextShopStar.gameObject);
        }

        Refresh();
    }

    // SPENDING FEEDBACK
    // ==================

    [Header("spending")]
    [SerializeField] CanvasGroup spendText; // "-2" with a star, inactive until stars are spent
    [SerializeField] TextMeshProUGUI spendTextLabel;
    [SerializeField] float spendTextRise = 40f;
    [SerializeField] float spendTextTime = 2.2f; // rises at an even, slow speed and fades out the whole time
    [SerializeField] float cardMakingDelay = 0.45f; // card bought: the card making screen opens after this
    Vector3 spendTextStart;
    Coroutine spendRoutine;

    /// <summary>
    /// "-2" with a star next to it slowly rises from where it's placed in the scene and fades out
    /// </summary>
    IEnumerator SpendText(int price)
    {
        Transform rt = spendText.transform;
        spendTextLabel.text = "-" + price;
        spendText.gameObject.SetActive(true);
        Vector3 endPos = spendTextStart + Vector3.up * spendTextRise;

        float t = 0;
        while (t < spendTextTime)
        {
            t += Time.deltaTime;
            float clampedT = Mathf.Clamp01(t / spendTextTime);
            rt.localPosition = Vector3.Lerp(spendTextStart, endPos, clampedT);
            spendText.alpha = 1 - clampedT;
            yield return null;
        }
        HideSpendText();
    }

    void HideSpendText()
    {
        spendRoutine = null;
        spendText.transform.localPosition = spendTextStart;
        spendText.gameObject.SetActive(false);
    }

    void OnDisable()
    {
        openingCardMaking = false;
        HideSpendText();
        if (RatBuddy.instance != null) RatBuddy.instance.ClearHint(shopComments); // the rest play when the shop is back
    }

    /// <summary>
    /// Empty slot clicked: paid, then a new card is made on the card making screen (one empty card, 3 stickers to pick from)
    /// </summary>
    void BuyCard(ShopCardSlot slot, bool special)
    {
        int price = special ? drawSpecialPrice : drawCardPrice;
        bool handFull = player.cardsInHand.Count >= GameManager.instance.maxHandSize;
        if (openingCardMaking || GameManager.instance.readyButton.ReadySent) return;
        if (!shopLoaded || price > player.shopStars || handFull || (special && player.HasSpecialCard()))
        {
            slot.Shake();
            return;
        }

        Pay(player, price);
        StartCoroutine(OpenCardMaking(special));
    }

    public bool OpeningCardMaking => openingCardMaking;
    bool openingCardMaking; // a card was bought, the shop waits a moment so the spending can be seen (nothing else can be bought meanwhile)

    IEnumerator OpenCardMaking(bool special)
    {
        openingCardMaking = true;
        yield return new WaitForSeconds(cardMakingDelay);
        openingCardMaking = false;
        GameManager.instance.managerUI.workshop.StartShopCard(special);

        // Rat explaining special cards
        if (special && RatSmart.instance.specialExplained == false)
        {
            RatSmart.instance.StartCoroutine(RatSmart.instance.PlayDialogue("SpecialDial")); // on the rat, the shop is hidden by now
            RatSmart.instance.specialExplained = true;
        }
    }

    /// <summary>
    /// Sticker price for this player: 0 while they still have free ones
    /// </summary>
    public int StickerPriceFor(Player p) => (p.freeStickersUsed < freeStickers) ? 0 : stickerPrice;

    /// <summary>
    /// Price of the sticker the player is buying now (uses up a free one if there is one left)
    /// </summary>
    public int TakeStickerPrice(Player p)
    {
        int price = StickerPriceFor(p);
        if (price == 0) p.freeStickersUsed++;
        return price;
    }

    /// <summary>
    /// Offered sticker dropped on a slot's card: it's paid and goes on the card, a new sticker appears in its place
    /// </summary>
    void BuySticker(ShopCardSlot slot, DraftSticker dropped)
    {
        int offerIndex = Array.IndexOf(stickerOffers, dropped);
        Card card = slot.HandCard;
        if (offerIndex < 0 || card == null || openingCardMaking || GameManager.instance.readyButton.ReadySent) return;
        if (!card.cardData.CanAddSticker || StickerPriceFor(player) > player.shopStars)
        {
            slot.Shake();
            return;
        }

        Sticker sticker = dropped.Sticker;
        Pay(player, TakeStickerPrice(player));

        // online the other game puts the same sticker on the same card
        if (!GameManager.instance.playerConfig.offlineMatch) MatchNetwork.instance.SendAddSticker(player.cardsInHand.IndexOf(card), sticker);
        card.AddSticker(sticker);
        AudioManager.instance.PlaySFX("Paper3SFX");

        // a new sticker in the same spot
        dropped.SetOnCard(true);
        Destroy(dropped.gameObject);
        stickerOffers[offerIndex] = CreateOffer(offerIndex, RollNewOffer());
        Animations.instance.PopAnim(stickerOffers[offerIndex].gameObject, 0.3f, 0.15f);

        Refresh();
        slot.PlayStickerAdded();
    }

    DraftSticker CreateOffer(int index, Sticker sticker)
    {
        DraftSticker offer = Instantiate(stickerPrefab, offerPositions[index], Quaternion.identity, stickerOffers[index].transform.parent);
        offer.transform.SetSiblingIndex(stickerOffers[index].transform.GetSiblingIndex());
        offer.transform.localScale = offerScales[index];
        offer.Init(sticker, offerPositions[index]);
        return offer;
    }

    /// <summary>
    /// Random basic sticker, different from the ones still offered while the pool has enough
    /// </summary>
    Sticker RollNewOffer()
    {
        CardGenerator generator = GameManager.instance.cardGenerator;
        Sticker sticker = generator.PickRandomSticker("basic");
        for (int tries = 0; tries < 20 && stickerOffers.Any(offer => offer != null && offer.Sticker != null && offer.Sticker.ability == sticker.ability); tries++) sticker = generator.PickRandomSticker("basic");
        return sticker;
    }

    /// <summary>
    /// Every offer slot gets a new random sticker
    /// </summary>
    void RollStickers()
    {
        List<Sticker> stickers = RollStickerOffers();
        for (int i = 0; i < stickerOffers.Length; i++) stickerOffers[i].Init(stickers[i], offerPositions[i]);
    }

    /// <summary>
    /// Random stickers for the offer slots (the bot uses its own), different ones while the pool has enough
    /// </summary>
    public List<Sticker> RollStickerOffers()
    {
        CardGenerator generator = GameManager.instance.cardGenerator;
        List<Sticker> stickers = new List<Sticker>();
        for (int i = 0; i < stickerOffers.Length; i++)
        {
            Sticker sticker = generator.PickRandomSticker("basic");
            for (int tries = 0; tries < 20 && stickers.Exists(other => other.ability == sticker.ability); tries++) sticker = generator.PickRandomSticker("basic");
            stickers.Add(sticker);
        }
        return stickers;
    }

    // SHOP STARS (MONEY)
    // ==================

    private void Update()
    {
        if (Input.GetButtonDown("Fire1")) { skipStarAppearance = true; Debug.Log("ShopManager: star appearance anim skipped"); }
    }

    IEnumerator CreateShopStars()
    {
        // if stars were already created don't make more
        if (skipStarAppearance)
        {
            StartCoroutine(RatShopTalk()); // goes on if making a card interrupted it
            yield break;
        }

        // the shop is hidden before the workshop fully loaded
        shopLoaded = false;
        shopContents.SetActive(false);

        // pause while intro text is on the screen
        while (GameManager.instance.managerUI.stateTransitionObj.activeSelf)
        {
            yield return null;
        }

        shopLoaded = true;
        Refresh();

        // calculating player's shop stars
        int newStars = shopStarsAfterBattle;
        //player.shopStars += newStars;

        Debug.Log("ShopManager: Player has " + player.shopStars + " shop stars");

        for (int i = 0; i < newStars; i++)
        {
            AddShopStar();

            if (skipStarAppearance) starAppearIntervals = 0.05f;
            yield return new WaitForSeconds(starAppearIntervals);
        }

        // CHAT WITH RAT
        // lost round (= lost a heart): a warning if only one heart is left (the roast comes last, after the tutorials)
        bool lostRound = GameManager.instance.battleManager.lostCurrentRound;
        if (lostRound && player.health == 1) yield return RatSmart.instance.PlayDialogue("OneHeartLeftDial");

        // adding the star if player lost previous round
        if (lostRound)
        {
            yield return RatSmart.instance.PlayDialogue("PlusStarDial");
            for (int i = 0; i < bonusStarsOnLose; i++)
            {
                AddShopStar();
            }
            roastWaiting = true;
        }
        StartCoroutine(RatShopTalk());

        // a star for every card the opponent's Beast destroyed
        for (; player.compensationStars > 0; player.compensationStars--)
        {
            AddShopStar();
            yield return new WaitForSeconds(starAppearIntervals);
        }

        Refresh();
    }

    // RAT
    // ===============

    static readonly string[] shopComments = { "WorkshopComment", "StarsComment", "BuyCardComment", "ShopStickerComment", "EnemyCardsComment" }; // in this order
    int nextShopComment;
    bool roastWaiting; // lost round, the roast comes after the shop tutorial

    /// <summary>
    /// First shop: the tutorial comments one after another, then the roast if the round was lost.
    /// Stops when the shop is hidden (a card is being made) and goes on with the next comment when it's back
    /// </summary>
    IEnumerator RatShopTalk()
    {
        while (!RatSmart.instance.shopExplained && nextShopComment < shopComments.Length)
        {
            string comment = shopComments[nextShopComment];
            nextShopComment++;
            RatBuddy.instance.LateCommentAt(comment, ShopCommentTarget(comment));
            yield return RatBuddy.instance.WaitUntilQuiet();
        }
        RatSmart.instance.shopExplained = true;

        if (roastWaiting) RatSmart.instance.Roast();
        roastWaiting = false;
    }

    /// <summary>
    /// What the rat points at (null = nothing)
    /// </summary>
    Transform ShopCommentTarget(string comment)
    {
        switch (comment)
        {
            case "StarsComment": return starsObj.transform;
            case "BuyCardComment":
                ShopCardSlot emptySlot = Array.Find(cardSlots, slot => slot.HandCard == null);
                return (emptySlot != null) ? emptySlot.CardSpot : null;
            case "ShopStickerComment": return stickerOffers[0].transform;
            case "EnemyCardsComment": return knownCardsIcon.Icon;
            default: return null;
        }
    }

    /// <summary>
    /// How many stars fit in a row: the row is centered on the spawn point, so it gets the smaller of
    /// the room to the card slots on the left and to the right edge of the screen
    /// </summary>
    int StarsPerRow()
    {
        RectTransform screen = (RectTransform)GetComponentInParent<Canvas>().rootCanvas.transform;
        Transform stars = starsObj.transform;
        float center = screen.InverseTransformPoint(stars.position).x;

        float cardsRight = float.MinValue;
        Vector3[] corners = new Vector3[4];
        foreach (ShopCardSlot slot in cardSlots.Append(specialSlot))
        {
            slot.CardSpot.GetWorldCorners(corners);
            cardsRight = Mathf.Max(cardsRight, screen.InverseTransformPoint(corners[2]).x);
        }

        // star sizes in screen canvas units
        float toScreen = stars.lossyScale.x / screen.lossyScale.x;
        float starHalfWidth = ((RectTransform)shopStarPrefab.transform).rect.width / 2f * toScreen;
        float halfRoom = Mathf.Min(center - cardsRight, screen.rect.xMax - center) - starHalfWidth - starEdgeMargin;
        return Mathf.Max(1, Mathf.FloorToInt(halfRoom * 2f / (starSpacing * toScreen)) + 1);
    }

    // used by effects that fly a star into the counter before adding it
    public Sprite ShopStarSprite => shopStarPrefab.GetComponent<Image>().sprite;
    public Color ShopStarColor => starColor;
    public Vector3 ShopStarsPosition => starsObj.transform.position;

    /// <summary>
    /// Adds one shop star
    /// </summary>
    public void AddShopStar()
    {
        // creating the star
        Image newShopStar = Instantiate(shopStarPrefab, starsObj.transform.position, Quaternion.identity, starsObj.transform).GetComponent<Image>();
        shopStars.Add(newShopStar);
        newShopStar.color = starColor;
        Animations.instance.PopAnim(newShopStar.gameObject, 0.4f, 0.2f);
        Debug.Log("ShopManager: new shop star created");

        // updating player's star count
        player.shopStars++;

        // playing sound effect
        AudioManager.instance.PlaySFX("ShopStarSFX");

        // prices can turn affordable
        Refresh();
    }
}

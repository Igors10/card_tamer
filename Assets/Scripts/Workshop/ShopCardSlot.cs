using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Shop: one of the card slots. Shows a card from the hand, or is empty ("+" and the price, clicking it makes a new card).
/// Shop stickers are dropped on the card in it (the card glows while one is dragged over it)
/// </summary>
public class ShopCardSlot : MonoBehaviour, IPointerClickHandler, IDropHandler, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] RectTransform cardSpot; // slot borders, the card sits on them
    [SerializeField] GameObject emptyLook; // "+"
    [SerializeField] PriceTag priceTag;
    [Header("hover")]
    [SerializeField] float hoverScale = 1.07f;
    [SerializeField] float hoverPopTime = 0.25f;
    [SerializeField] float hoverPopOvershoot = 2f; // how far past hoverScale it pops before settling
    [SerializeField] Color hoverBorderColor = Color.white;
    Image border;
    Color borderColor;
    Graphic plus;
    Color plusColor;
    Coroutine hoverRoutine;

    public System.Action clicked; // empty slot clicked
    public System.Action<DraftSticker> stickerDropped;

    public Card HandCard { get; private set; } // the hand card shown here, null = empty
    public RectTransform CardSpot => cardSpot;
    WorkshopOption shownCard;
    bool clickable;

    void Awake()
    {
        border = cardSpot.GetComponent<Image>();
        borderColor = border.color;
        plus = emptyLook.GetComponent<Graphic>();
        plusColor = plus.color;
    }

    void OnDisable() => StopHover();

    /// <summary>
    /// Shows a hand card (it can't be clicked), or the empty slot with its price
    /// </summary>
    public void Show(Card handCard, WorkshopOption cardPrefab, int price, bool affordable, bool canBuy)
    {
        HandCard = handCard;
        bool empty = handCard == null;
        clickable = empty && canBuy;
        emptyLook.SetActive(empty);
        cardSpot.GetComponent<Image>().enabled = empty; // under a card the border would show around it
        priceTag.gameObject.SetActive(empty);
        priceTag.SetPrice(price, affordable);
        if (!clickable) StopHover();

        if (empty)
        {
            if (shownCard != null) shownCard.gameObject.SetActive(false);
            return;
        }

        if (shownCard == null)
        {
            shownCard = Instantiate(cardPrefab, transform);
            shownCard.Clickable = false;
            shownCard.GetComponent<HoverEffect>().popOnClick = false; // clicking it does nothing
            // fits the card in the slot borders
            Rect cardRect = ((RectTransform)shownCard.card.transform).rect;
            shownCard.transform.localScale = Vector3.one * Mathf.Min(cardSpot.rect.width / cardRect.width, cardSpot.rect.height / cardRect.height);
            shownCard.transform.localPosition = cardSpot.localPosition;
        }
        shownCard.gameObject.SetActive(true);
        shownCard.card.AssignCardData(handCard.cardData, handCard.player);
    }

    static DraftSticker DraggedSticker(PointerEventData eventData) => eventData.pointerDrag != null ? eventData.pointerDrag.GetComponent<DraftSticker>() : null;

    bool CanTakeSticker => HandCard != null && HandCard.cardData.CanAddSticker;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (HandCard != null) return;
        clicked?.Invoke();
    }

    public void OnDrop(PointerEventData eventData)
    {
        DraftSticker sticker = DraggedSticker(eventData);
        if (sticker == null || HandCard == null) return;
        shownCard.card.CardGlow(false);
        stickerDropped?.Invoke(sticker);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (DraggedSticker(eventData) != null) { if (CanTakeSticker) shownCard.card.CardGlow(true); return; }
        if (clickable && hoverRoutine == null)
        {
            border.color = plus.color = hoverBorderColor;
            hoverRoutine = StartCoroutine(HoverAnim());
        }
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (shownCard != null) shownCard.card.CardGlow(false);
        StopHover();
    }

    /// <summary>
    /// The border and the "+" pop up (past hoverScale, then settle) and stay big while hovered
    /// </summary>
    IEnumerator HoverAnim()
    {
        float t = 0;
        while (t < hoverPopTime)
        {
            t += Time.deltaTime;
            float x = Mathf.Clamp01(t / hoverPopTime) - 1;
            float easeOutBack = 1 + (hoverPopOvershoot + 1) * x * x * x + hoverPopOvershoot * x * x;
            cardSpot.localScale = emptyLook.transform.localScale = Vector3.one * Mathf.LerpUnclamped(1, hoverScale, easeOutBack);
            yield return null;
        }
    }

    void StopHover()
    {
        if (hoverRoutine != null) StopCoroutine(hoverRoutine);
        hoverRoutine = null;
        if (border != null)
        {
            border.color = borderColor;
            plus.color = plusColor;
        }
        cardSpot.localScale = emptyLook.transform.localScale = Vector3.one;
    }

    /// <summary>
    /// A sticker was just put on the card: the new strip slaps on (starts big and tilted, snaps into place)
    /// </summary>
    public void PlayStickerAdded()
    {
        if (shownCard != null) shownCard.card.SlapSticker(HandCard.cardData.stickers.Count - 1);
    }

    /// <summary>
    /// Can't be bought or can't take the sticker
    /// </summary>
    public void Shake() => Animations.instance.ShakeAnim(gameObject, 5f, 1f);
}

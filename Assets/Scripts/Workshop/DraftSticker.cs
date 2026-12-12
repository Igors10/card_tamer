using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Quick start: one of the stickers under the starting cards, dragged onto a card to put it on (DraftSlotCard catches the drop).
/// Looks like a shop sticker (icon, the whole sticker shows on hover) without the price, a small sunburst behind it while hovered.
/// Dropped anywhere else it slides back to its spot
/// </summary>
[RequireComponent(typeof(ShopSticker))]
public class DraftSticker : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] float dragScale = 1.15f;
    [SerializeField] float returnTime = 0.2f;
    [SerializeField] AutoFade hoverPresenter; // stays until FadeOut
    bool presenterShown;

    public System.Action dragStarted;
    public System.Action droppedOff; // let go not on a card

    public Sticker Sticker { get; private set; }
    Vector3 restPosition;
    Vector3 restScale;
    Vector3 grabOffset;
    CanvasGroup group;
    bool priceHidden; // the price tag was showing when the drag started
    public bool Dragging => group != null && !group.blocksRaycasts;
    PriceTag PriceTag => GetComponent<ShopSticker>().PriceTag;

    public void Init(Sticker sticker, Vector3 localPosition)
    {
        Sticker = sticker;
        ShopSticker shopSticker = GetComponent<ShopSticker>();
        shopSticker.Show(sticker);
        shopSticker.PriceTag.gameObject.SetActive(false); // free

        group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();

        restPosition = localPosition;
        transform.localPosition = localPosition;
        restScale = transform.localScale;
    }

    /// <summary>
    /// On a card = hidden from the row, taken off a card = back in its spot
    /// </summary>
    public void SetOnCard(bool onCard)
    {
        StopAllCoroutines();
        group.blocksRaycasts = true;
        transform.localPosition = restPosition;
        transform.localScale = restScale;
        // off, or it would flash again when the sticker comes back
        hoverPresenter.gameObject.SetActive(false);
        presenterShown = false;
        gameObject.SetActive(!onCard);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (eventData.dragging) return;
        presenterShown = true;
        hoverPresenter.gameObject.SetActive(false); // restarts a fade out that's still going
        hoverPresenter.gameObject.SetActive(true);
    }

    public void OnPointerExit(PointerEventData eventData) => HidePresenter();

    void HidePresenter()
    {
        if (!presenterShown) return;
        presenterShown = false;
        hoverPresenter.FadeOut();
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        HidePresenter();
        StopAllCoroutines();
        // the cards under it get the drop
        group.blocksRaycasts = false;
        transform.localScale = restScale * dragScale;
        transform.SetAsLastSibling();
        // shop: the price is hidden while it's carried
        priceHidden = PriceTag.gameObject.activeSelf;
        PriceTag.gameObject.SetActive(false);
        grabOffset = transform.position - PointerWorldPosition(eventData);
        AudioManager.instance.PlaySFX("ButtonSFX");
        dragStarted?.Invoke();
    }

    public void OnDrag(PointerEventData eventData) => transform.position = PointerWorldPosition(eventData) + grabOffset;

    /// <summary>
    /// Not dropped on a card (a card hides it before this)
    /// </summary>
    public void OnEndDrag(PointerEventData eventData)
    {
        group.blocksRaycasts = true;
        if (priceHidden) PriceTag.gameObject.SetActive(true);
        priceHidden = false;
        StartCoroutine(SlideBack());
        droppedOff?.Invoke();
    }

    IEnumerator SlideBack()
    {
        Vector3 from = transform.localPosition;
        Vector3 fromScale = transform.localScale;
        float t = 0;
        while (t < returnTime)
        {
            t += Time.deltaTime;
            float clampedT = Mathf.Clamp01(t / returnTime);
            float coolT = 1 - (1 - clampedT) * (1 - clampedT);
            transform.localPosition = Vector3.Lerp(from, restPosition, coolT);
            transform.localScale = Vector3.Lerp(fromScale, restScale, coolT);
            yield return null;
        }
    }

    Vector3 PointerWorldPosition(PointerEventData eventData)
    {
        RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)transform.parent, eventData.position, eventData.pressEventCamera, out Vector3 world);
        return world;
    }
}

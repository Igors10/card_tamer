using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One of the stickers offered in the shop, only its icon and price show. Hovering it shows the whole sticker with its text next to it.
/// Clicking it buys the sticker, then the player clicks a card in hand to put it on
/// </summary>
public class ShopSticker : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] Button button;
    [SerializeField] StickerIcon icon;
    [SerializeField] float iconSize = 82f;
    [SerializeField] Ability tooltip; // the whole sticker (colored paper and text), shown while hovered
    [SerializeField] PriceTag priceTag;
    [SerializeField] float stickerHeight = 54f;
    [SerializeField] float stickerFontSize = 24f;
    [SerializeField] float hoverScale = 1.15f; // the icon grows a bit while hovered
    [SerializeField] float dimmedAlpha = 0.4f; // too expensive stickers fade to this
    CanvasGroup group;
    float rightPivotX, rightPosX; // the tooltip's usual side (right of the icon)
    bool tooltipSideSaved;
    const float maxTooltipSlide = 55f; // about the gap between the icon and the text, in UI pixels

    public Sticker Offered { get; private set; } // null once it's bought
    public Button Button => button;
    public PriceTag PriceTag => priceTag;

    /// <summary>
    /// Shows a new sticker in the slot (null = empty slot)
    /// </summary>
    public void Show(Sticker sticker)
    {
        Offered = sticker;
        bool hasSticker = sticker != null;

        icon.gameObject.SetActive(hasSticker);
        if (hasSticker)
        {
            icon.Show(sticker.ability);
            icon.SetSize(iconSize);
        }

        tooltip.InitSticker(sticker);
        if (hasSticker) tooltip.SetSize(stickerHeight, stickerFontSize);
        ShowTooltip(false);

        priceTag.gameObject.SetActive(hasSticker);
    }

    public void OnPointerEnter(PointerEventData eventData) => ShowTooltip(Offered != null);

    public void OnPointerExit(PointerEventData eventData) => ShowTooltip(false);

    void OnDisable() => ShowTooltip(false);

    void ShowTooltip(bool show)
    {
        tooltip.gameObject.SetActive(show);

        // drawn over the rest of the UI (Unity turns the sorting off on an inactive canvas, so it's set after enabling)
        if (show && tooltip.TryGetComponent(out Canvas tooltipCanvas))
        {
            tooltipCanvas.overrideSorting = true;
            tooltipCanvas.sortingOrder = 1; // main UI canvas is 0
        }
        if (show) KeepTooltipOnScreen();
        icon.transform.localScale = Vector3.one * (show ? hoverScale : 1f);
    }

    /// <summary>
    /// The text goes on the right of the icon, or on the left if it wouldn't fit on the screen there
    /// </summary>
    void KeepTooltipOnScreen()
    {
        RectTransform rt = (RectTransform)tooltip.transform;
        if (!tooltipSideSaved) { rightPivotX = rt.pivot.x; rightPosX = rt.anchoredPosition.x; tooltipSideSaved = true; }

        // on the right first, then checking its right edge against the edge of the UI (the root canvas covers the screen)
        rt.pivot = new Vector2(rightPivotX, rt.pivot.y);
        rt.anchoredPosition = new Vector2(rightPosX, rt.anchoredPosition.y);
        Vector3[] corners = new Vector3[4];
        rt.GetWorldCorners(corners);
        RectTransform screen = (RectTransform)GetComponentInParent<Canvas>().rootCanvas.transform;
        float overflow = screen.InverseTransformPoint(corners[2]).x - screen.rect.xMax;
        if (overflow <= 0) return;

        // only a bit too wide: it moves closer to the icon
        if (overflow <= maxTooltipSlide)
        {
            rt.position += Vector3.left * overflow * screen.lossyScale.x;
            return;
        }

        rt.pivot = new Vector2(1 - rightPivotX, rt.pivot.y);
        rt.anchoredPosition = new Vector2(-rightPosX, rt.anchoredPosition.y);
    }

    /// <summary>
    /// Fades the icon and hides its background when the player can't afford it (the price, its star and the hover text stay clear)
    /// </summary>
    public void SetDimmed(bool dimmed)
    {
        if (group == null)
        {
            if (!TryGetComponent(out group)) group = gameObject.AddComponent<CanvasGroup>();
            // the price and the hover text have their own groups that ignore the fade
            IgnoreFade(priceTag.gameObject);
            IgnoreFade(tooltip.gameObject);
        }
        group.alpha = dimmed ? dimmedAlpha : 1f;
        icon.ShowBackground(!dimmed);
    }

    static void IgnoreFade(GameObject child)
    {
        if (!child.TryGetComponent(out CanvasGroup childGroup)) childGroup = child.AddComponent<CanvasGroup>();
        childGroup.ignoreParentGroups = true;
    }
}

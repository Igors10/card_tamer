using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Workshop: one of the empty cards to pick from, it already has its base sticker on it (the player draws on the picked one)
/// </summary>
public class WorkshopOption : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    public Card card; // its own input is off, clicks land here
    Sticker sticker;
    [HideInInspector] public Workshop workshop;
    public System.Action<WorkshopOption> onClick; // set = the draft handles the click instead of the workshop
    bool clickable = true;

    public Sticker Sticker => sticker;

    /// <summary>
    /// Can't be clicked = no glow on hover either
    /// </summary>
    public bool Clickable
    {
        get => clickable;
        set { clickable = value; if (!value) card.CardGlow(false); }
    }

    /// <summary>
    /// Shows an empty card (no art) with the sticker
    /// </summary>
    public void Show(Sticker newSticker, Player player, Color secondColor, string cardName = "")
    {
        sticker = newSticker;
        CreatureObj emptyCard = GameManager.instance.cardGenerator.ConstructNewCard(cardName, new Sprite[3], newSticker, secondColor);
        card.AssignCardData(emptyCard, player);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!clickable) return;
        card.CardGlow(false);
        if (onClick != null) onClick(this);
        else workshop.PickAbilityOption(sticker);
    }

    // hovered cards glow (not while something is dragged over, the draft slot glows for a dragged sticker itself)
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (eventData.pointerDrag == null) card.CardGlow(clickable);
    }

    public void OnPointerExit(PointerEventData eventData) => card.CardGlow(false);

    void OnDisable()
    {
        card.CardGlow(false);
    }
}

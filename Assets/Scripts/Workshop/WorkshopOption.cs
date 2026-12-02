using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Workshop: one of the empty cards to pick from, it already has its base sticker on it (the player draws on the picked one)
/// </summary>
public class WorkshopOption : MonoBehaviour, IPointerClickHandler
{
    public Card card; // its own input is off, clicks land here
    Sticker sticker;
    [HideInInspector] public Workshop workshop;

    /// <summary>
    /// Shows an empty card (no drawing, no name) with the sticker
    /// </summary>
    public void Show(Sticker newSticker, Player player, Color secondColor)
    {
        sticker = newSticker;
        CreatureObj emptyCard = GameManager.instance.cardGenerator.ConstructNewCard("", new Sprite[2], newSticker, secondColor);
        card.AssignCardData(emptyCard, player);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        workshop.PickAbilityOption(sticker);
    }
}

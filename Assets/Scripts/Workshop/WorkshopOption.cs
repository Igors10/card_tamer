using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Workshop: one of the empty cards to pick from, it already has its base sticker on it (the player draws on the picked one)
/// </summary>
public class WorkshopOption : MonoBehaviour, IPointerClickHandler
{
    public Card card; // its own input is off, clicks land here
    Sticker sticker;
    Texture2D shape; // random paper shape, the canvas starts with it if this card is picked
    [HideInInspector] public Workshop workshop;

    /// <summary>
    /// Shows an empty card (no drawing, no name) with the sticker and a random paper shape
    /// </summary>
    public void Show(Sticker newSticker, Player player, Color secondColor)
    {
        sticker = newSticker;
        shape = workshop.drawingCanvas.MakeRandomShape();
        Sprite shapeSprite = Sprite.Create(shape, new Rect(0, 0, shape.width, shape.height), new Vector2(0.5f, 0.5f));

        CreatureObj emptyCard = GameManager.instance.cardGenerator.ConstructNewCard("", new Sprite[] { null, null, shapeSprite }, newSticker, secondColor);
        card.AssignCardData(emptyCard, player);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        workshop.PickAbilityOption(sticker, shape);
    }
}

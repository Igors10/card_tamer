using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Pops up before a sticker of a card that isn't fighting triggers (Cheerer, Guard, Joker, Scout...):
/// shows the sticker (the card itself is highlighted in its row, an opponent's face down card shows a question mark instead), stays a moment, then the effect plays.
/// The local player's notifier appears where it's placed in the scene (above the card when it's in their hand), the opponent's mirrored on the right.
/// A fighting card's own sticker pops up under its unit instead
/// </summary>
[RequireComponent(typeof(AutoFade))]
public class EffectNotifier : MonoBehaviour
{
    [Header("refs")]
    [SerializeField] Image portraitBG; // owner player's color, lighter
    [SerializeField] UnitSprite unitSprite;
    [SerializeField] GameObject questionMark; // instead of the creature when the local player doesn't know the card
    [SerializeField] Ability sticker;

    [Header("timing")]
    [SerializeField] float showTime = 0.8f; // on the screen this long before the effect triggers
    [SerializeField] float fadeOutTime = 0.3f;

    [Header("card in the player's hand")]
    [SerializeField] Vector2 aboveCardOffset = new Vector2(0f, 135f); // from the top of the card, the sticker sits right above it

    [Header("opponent")]
    [SerializeField] Vector2 opponentOffset = new Vector2(-150f, 0f); // from the mirrored spot, so it doesn't cover the power counter of their shown card

    Vector3 playerPosition;
    bool playerPositionSaved;
    Unit stickerUnit; // a fighting unit showing its own sticker under itself instead of the notifier (null: the notifier is used)
    Card highlightedCard; // the sticker's card, lifted in its row while the notifier is up

    /// <summary>
    /// Shows the notifier for the sticker strip's card, done after the show time (the effect triggers next).
    /// customText replaces the sticker description (short text about what the sticker is doing)
    /// </summary>
    public IEnumerator Show(Ability strip, string customText = null)
    {
        if (strip == null || strip.card == null) yield break;

        Card owner = strip.card;
        Player p = owner.player;

        // a fighting card's own sticker pops up under its unit instead (the unit is right there)
        if (owner.onDisplay && owner.unit != null && !owner.unit.knockedOut)
        {
            stickerUnit = owner.unit;
            AudioManager.instance.PlaySFX("EffectSFX");
            stickerUnit.ShowEffectSticker(strip, customText);
            yield break;
        }
        stickerUnit = null;

        // the opponent's one is mirrored to the top right, near their hand (the parent is centered on the screen)
        if (!playerPositionSaved) { playerPosition = transform.localPosition; playerPositionSaved = true; }
        transform.localPosition = (p == GameManager.instance.player) ? playerPosition
            : new Vector3(-playerPosition.x + opponentOffset.x, -playerPosition.y + opponentOffset.y, playerPosition.z);
        // a card in the player's hand: right above that card
        if (p == GameManager.instance.player && p.cardsInHand.Contains(owner))
        {
            Vector3[] corners = new Vector3[4];
            ((RectTransform)owner.transform).GetWorldCorners(corners);
            Vector3 cardTop = transform.parent.InverseTransformPoint((corners[1] + corners[2]) / 2f);
            transform.localPosition = new Vector3(cardTop.x + aboveCardOffset.x, cardTop.y + aboveCardOffset.y, playerPosition.z);
        }

        // the card with the sticker lifts up in its row too (not the opponent's face down one, that would give it away)
        if (highlightedCard != null) highlightedCard.HighlightCard(false);
        highlightedCard = null;
        if (!owner.HiddenFromLocalPlayer)
        {
            highlightedCard = owner;
            owner.HighlightCard(true);
        }

        // the portrait only shows for an unknown card (opponent's face down), as a question mark. A known card is highlighted
        // in its row already, a second picture of it would split the player's attention
        bool unknown = owner.HiddenFromLocalPlayer;
        portraitBG.gameObject.SetActive(unknown);
        portraitBG.color = Colors.Lighten(p.playerColor);
        unitSprite.gameObject.SetActive(false);
        questionMark.SetActive(unknown);
        //if (!unknown) unitSprite.RefreshSprite(owner.cardData.unitSprite, p.playerColor, owner.cardData.secondaryColor);
        sticker.InitAbility(new Sticker(strip.abilityData, strip.onRight), owner);
        if (!string.IsNullOrEmpty(customText)) sticker.SetText(customText);

        // turning it off first restarts the fade in (and stops a fade out left from the previous effect)
        gameObject.SetActive(false);
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        AudioManager.instance.PlaySFX("EffectSFX");

        yield return Animations.instance.StepPause(showTime);
    }

    /// <summary>
    /// Fades out after the effect
    /// </summary>
    public void Hide()
    {
        if (stickerUnit != null)
        {
            stickerUnit.HideEffectSticker();
            stickerUnit = null;
            return;
        }

        if (highlightedCard != null)
        {
            highlightedCard.HighlightCard(false);
            highlightedCard = null;
        }

        if (gameObject.activeInHierarchy) GetComponent<AutoFade>().FadeOut(fadeOutTime);
    }
}

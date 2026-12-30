using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Card icon with how many of the opponent's cards the player has seen revealed in fights (destroyed ones drop out), hovering it shows them.
/// Shown from the first shop (round 2) to game over
/// </summary>
public class KnownCardsIcon : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] GameObject icon; // hidden before the first round and after game over
    [SerializeField] TextMeshProUGUI countText;
    [SerializeField] GameObject cardList; // shown while hovered, the known cards go in here (HorizontalLayoutGroup)
    [SerializeField] Card cardPrefab;
    [SerializeField] Image cardSpread; // tinted a lighter opponent color
    [SerializeField] Image circle; // tinted a darker opponent color
    [SerializeField, Range(0, 1)] float cardSpreadBlend = 0.8f; // 1 = pure opponent color, lower = whiter
    [SerializeField, Range(0, 1)] float circleBlend = 0.85f; // 1 = pure opponent color, lower = blacker
    readonly List<Card> shownCards = new List<Card>();
    public Transform Icon => icon.transform; // rat pointer target
    int shownCount = -1;
    Color shownColor;

    void Update()
    {
        GameManager gm = GameManager.instance;
        bool show = !gm.gameOver && gm.roundNr > 1; // nothing is known in round 1, the icon comes with the first shop
        if (icon.activeSelf != show) icon.SetActive(show);
        if (!show) cardList.SetActive(false);

        int count = KnownCards().Count;
        if (count != shownCount)
        {
            shownCount = count;
            countText.text = count.ToString();
        }

        Color oppColor = gm.opponent.playerColor;
        if (oppColor != shownColor)
        {
            shownColor = oppColor;
            cardSpread.color = Colors.instance.BlendColor(oppColor, cardSpreadBlend);
            circle.color = Colors.instance.BlendColor(oppColor, circleBlend, false);
        }
    }

    /// <summary>
    /// Seen cards the opponent still has (hand, field or knocked out), destroyed ones are gone
    /// </summary>
    List<CreatureObj> KnownCards()
    {
        GameManager gm = GameManager.instance;
        Player opponent = gm.opponent;
        List<CreatureObj> known = new List<CreatureObj>();
        foreach (List<Card> cards in new[] { opponent.cardsInHand, opponent.cardsOnField, opponent.cardsInDiscard })
        {
            foreach (Card card in cards) if (gm.player.seenCards.Contains(card.cardData) && !known.Contains(card.cardData)) known.Add(card.cardData);
        }
        return known;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        List<CreatureObj> known = KnownCards();
        if (!icon.activeSelf || known.Count == 0) return;

        foreach (Card card in shownCards) Destroy(card.gameObject);
        shownCards.Clear();
        foreach (CreatureObj cardData in known)
        {
            Card card = Instantiate(cardPrefab, cardList.transform);
            card.GetComponent<CardInput>().enabled = false;
            card.AssignCardData(cardData, GameManager.instance.opponent);
            shownCards.Add(card);
        }
        cardList.SetActive(true);
    }

    public void OnPointerExit(PointerEventData eventData) => cardList.SetActive(false);
}

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Card icon with how many opponent cards the player has seen revealed in fights, hovering it shows them.
/// Shown from the first round to game over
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
    int shownCount = -1;
    Color shownColor;

    void Update()
    {
        GameManager gm = GameManager.instance;
        bool show = !gm.gameOver && (gm.roundNr > 1 || gm.currentState != GameState.BUYING); // round 1 workshop = starting cards
        if (icon.activeSelf != show) icon.SetActive(show);
        if (!show) cardList.SetActive(false);

        int count = gm.player.seenCards.Count;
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

    public void OnPointerEnter(PointerEventData eventData)
    {
        HashSet<CreatureObj> seen = GameManager.instance.player.seenCards;
        if (!icon.activeSelf || seen.Count == 0) return;

        foreach (Card card in shownCards) Destroy(card.gameObject);
        shownCards.Clear();
        foreach (CreatureObj cardData in seen)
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

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Workshop draft: card icon with how many cards a player picked, hovering it shows the picked cards
/// (the opponent's face down picks only show their back)
/// </summary>
public class DraftPickIcon : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] TextMeshProUGUI countText;
    [SerializeField] GameObject pickList; // shown while hovered, picked cards go in here (HorizontalLayoutGroup)
    [SerializeField] Card cardPrefab;
    [SerializeField] Transform lastPickSpot; // the latest picked card sits here, under the icon
    readonly List<Card> pickedCards = new List<Card>();
    GameObject lastPick;

    public Transform LastPickSpot => lastPickSpot;

    public void Clear()
    {
        foreach (Card card in pickedCards) Destroy(card.gameObject);
        pickedCards.Clear();
        lastPick = null;
        pickList.SetActive(false);
        RefreshCount();
    }

    /// <summary>
    /// The card that just flew under the icon replaces the previous last pick
    /// </summary>
    public void SetLastPick(GameObject pick)
    {
        if (lastPick != null) lastPick.SetActive(false);
        lastPick = pick;
    }

    public void AddCard(CreatureObj cardData, Player owner, bool hidden)
    {
        Card card = Instantiate(cardPrefab, pickList.transform);
        card.GetComponent<CardInput>().enabled = false;
        card.unknownCard = hidden;
        card.AssignCardData(cardData, owner);
        pickedCards.Add(card);
        RefreshCount();
    }

    void RefreshCount()
    {
        countText.text = pickedCards.Count + "/" + GameManager.instance.startingCardAmount;
    }

    public void OnPointerEnter(PointerEventData eventData) => pickList.SetActive(pickedCards.Count > 0);

    public void OnPointerExit(PointerEventData eventData) => pickList.SetActive(false);
}

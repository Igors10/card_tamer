using Unity.VisualScripting;
using UnityEngine;
using System.Collections.Generic;
 
public class CardGenerator : MonoBehaviour
{
    // temporary variable for how many random cards to create at the beginning
    [SerializeField] int startingCardNumber;

    [Header("refs")]
    HandManager handManager;
    [SerializeField] CardList mainList;
    [SerializeField] CardList basicList;
    [SerializeField] CardList specialList;
    [SerializeField] AbiltiyList basicAbilityList; // stickers for new cards and for adding to cards in the workshop
    [SerializeField] AbiltiyList specialAbilityList; // special stickers (special cards)
    [SerializeField] AbilityObj defaultAbility;

    [Header("prefabs")]
    [SerializeField] GameObject cardPrefab;
    public CreatureObj basicCardData;

    [Header("Card search")]
    [SerializeField] bool searchEnabled;
    [SerializeField] string cardsName;

    private void Start()
    {
        handManager = GameManager.instance.handManager;
        //CreateStartingHand(GameManager.instance.playerConfig.startingCards, GameManager.instance.player);
    }

    /// <summary>
    /// Picks random card scriptalbe object from an array of all available cards
    /// </summary>
    /// <returns></returns>
    public CreatureObj PickRandomCard(string listName = "")
    {
        CardList list = mainList;

        // Picking from a specific list if asked in parameters
        switch (listName)
        {
            case "basic":
                list = basicList;
                break;

            case "special":
                list = specialList;
                break;
        }

        int randomCard_ID = Random.Range(0, list.cardList.Count);
        return list.cardList[randomCard_ID];
    }

    public AbilityObj PickRandomAbility(string listName)
    {
        AbiltiyList list;

        // Picking from a specific list if asked in parameters
        switch (listName)
        {
            case "basic":
                list = basicAbilityList;
                break;

            case "special":
                list = specialAbilityList;
                break;

            default: return defaultAbility;
        }

        int randomAbility_ID = Random.Range(0, list.abilityList.Count);
        return list.abilityList[randomAbility_ID];
    }

    /// <summary>
    /// Random sticker from a list ("basic", "special"), stickers with a side get a random side
    /// </summary>
    public Sticker PickRandomSticker(string listName)
    {
        return new Sticker(PickRandomAbility(listName), Random.value < 0.5f);
    }

    /// <summary>
    /// Random basic sticker rolled with GameRandom, for battle effects (online both games pick the same one)
    /// </summary>
    public Sticker PickSyncedBasicSticker()
    {
        List<AbilityObj> list = basicAbilityList.abilityList;
        return new Sticker(list[GameRandom.Range(0, list.Count)], GameRandom.Range(0, 2) == 1);
    }

    /// <summary>
    /// Finds an ability by its asset name (online, cards are sent with the ability's name)
    /// </summary>
    public AbilityObj GetAbilityByName(string abilityName)
    {
        if (defaultAbility.name == abilityName) return defaultAbility;

        AbilityObj ability = basicAbilityList.abilityList.Find(a => a != null && a.name == abilityName);
        if (ability == null) ability = specialAbilityList.abilityList.Find(a => a != null && a.name == abilityName);
        return ability;
    }

    /// <summary>
    /// Looks up a specific card from the pool
    /// </summary>
    /// <param name="cardName"></param>
    /// <returns></returns>
    CreatureObj GetSpecificCard(string cardName)
    {
        foreach (CreatureObj card in mainList.cardList)
        {
            if (card.name == cardName) return card;
        }

        return null;
    }

    // creates new card scriptable object (temp before I remake cards into c# classes)
    public CreatureObj ConstructNewCard(string cardName, Sprite[] cardSprite, Sticker baseSticker, Color secondaryColor)
    {
        CreatureObj newCard = ScriptableObject.CreateInstance<CreatureObj>();

        newCard.name = cardName;
        newCard.unitSprite = cardSprite;
        if (baseSticker != null) newCard.stickers.Add(baseSticker); // null = blank card (quick start, the sticker comes later)
        newCard.secondaryColor = secondaryColor;

        return newCard;
    }

    public void CreateStartingHand(List<CreatureObj> startingCardList, Player player)
    {
        // Creating starting hand for the player
        for (int a = 0; a <  startingCardList.Count; a++)
        {
            CreateCard(startingCardList[a], player);
        }
    }

    /// <summary>
    /// Creates card gameObject from chosen card data
    /// </summary>
    /// <param name="cardData"></param>
    public void CreateCard(CreatureObj cardData, Player player)
    {
        // checking if player has reached their card limit
        if (player.cardsInHand.Count >= GameManager.instance.maxHandSize) return;

        Transform ParentTransform = (player == GameManager.instance.player) ? handManager.hand.transform : handManager.opponentHand.transform;
        GameObject newCardObject = Instantiate(cardPrefab, transform.position, Quaternion.identity, ParentTransform);
        Card newCard = newCardObject.GetComponent<Card>();
        newCard.AssignCardData(cardData, player);

        // Adding new card to the hand
        GameManager.instance.handManager.AddCardToHand(newCard, player);

        Debug.Log("CardGenerator: card " + cardData.name + " has been added to " + player.playerName + "'s hand");
    }

    /// <summary>
    /// Card object that isn't in anyone's hand (phantom copies, Seer guess options)
    /// </summary>
    public Card CreateLooseCard(CreatureObj cardData, Player owner, Transform parent)
    {
        Card newCard = Instantiate(cardPrefab, parent).GetComponent<Card>();
        newCard.AssignCardData(cardData, owner);
        return newCard;
    }

    private void Update()
    {
        // temp solution for adding cards to hand
        if (GameManager.instance.DebugKeysEnabled && Input.GetKeyDown(KeyCode.A) && GameManager.instance.currentState == GameState.PLACING)
        {
            if (cardsName != null || searchEnabled == false) CreateCard(PickRandomCard(), GameManager.instance.player);

            // getting a specific card if field with name is not empty
            else CreateCard(GetSpecificCard(cardsName), GameManager.instance.player);
        }
    }
}

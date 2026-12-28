using FishNet.Demo.AdditiveScenes;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class Player : MonoBehaviour
{
    [Header("refs")]
    public PlayerUI playerUI;
    public List<Card> cardsInHand = new List<Card>();
    public List<Card> cardsOnField = new List<Card>();
    public List<Card> cardsInDiscard = new List<Card>();
    [HideInInspector] public List<Card> roundStartOrder = new List<Card>(); // field order before arranging (online the arranged order is sent relative to it)

    /// <summary>
    /// Each player can only own 1 special card (in hand, on the field or knocked out)
    /// </summary>
    public bool HasSpecialCard()
    {
        System.Predicate<Card> isSpecial = card => card != null && card.cardData.IsSpecial;
        return cardsInHand.Exists(isSpecial) || cardsOnField.Exists(isSpecial) || cardsInDiscard.Exists(isSpecial);
    }

    /// <summary>
    /// Returns the special card in hand, or null if there is none
    /// </summary>
    public Card GetSpecialInHand() => cardsInHand.Find(card => card != null && card.cardData.IsSpecial);

    /// <summary>
    /// Returns false if the card can't be played right now because a must play special effect forces another card
    /// </summary>
    public bool CanPlayCard(Card card)
    {
        if (!mustPlaySpecial) return true;
        Card special = GetSpecialInHand();
        return special == null || special == card;
    }

    /// <summary>
    /// Battle: locked cards can't attack, unless all field cards are locked (the unlocked ones got knocked out)
    /// </summary>
    public bool CanAttackWith(Card card) => !card.locked || !cardsOnField.Exists(other => !other.locked);
    public Field[] fields = new Field[4];
    public PowerCounter powerCounter;

    [Header("player attributes")]
    public int health; // hearts left
    public int maxStars;
    public int currentStars;
    public string playerName;
    public bool endStateReady = false;
    public bool cardPlayed = false;
    [HideInInspector] public bool dead;
    [HideInInspector] public bool playsOnRandomLane; // next card goes to a random free lane
    [HideInInspector] public bool mustPlaySpecial; // next card has to be the special card (if it's in hand)


    [Header("config")]
    [HideInInspector] public PlayerConfigObj config;
    [HideInInspector] public AIOpponent AIplayer;
    public bool isAI;
    public Color playerColor = Color.green;
    [HideInInspector] public AbilityObj guaranteedSticker; // comes with the picked color (CardDatabase.colorStickers), the default stickers of the starting cards
    [HideInInspector] public bool isOpponent;
    [HideInInspector] public bool isRemote; // online opponent, controlled by the other player's game

    [Header("resources")]
    [HideInInspector] public int[] food = new int[3];
    [HideInInspector] public int deadUnitsThisRound = 0;
    [HideInInspector] public int shopStars = 0;
    [HideInInspector] public int freeStickersUsed = 0; // the first stickers of every round are free (ShopManager.freeStickers)

    [HideInInspector] public int damageTakenThisRound = 0;

    [Header("fights")]
    [HideInInspector] public bool lostLastFight; // this side lost its previous fight this round (a tie counts as lost)
    [HideInInspector] public int nextFightPowerUps; // power-ups waiting for the next card of this player to fight
    [HideInInspector] public int compensationStars; // Beast destroyed this player's cards, paid out in the next workshop
    public HashSet<CreatureObj> seenCards = new HashSet<CreatureObj>(); // opponent cards this player has seen revealed (Seer guesses)

    /// <summary>
    /// Color picked at the match start, it comes with its guaranteed sticker
    /// </summary>
    public void SetColor(Color color)
    {
        playerColor = color;
        guaranteedSticker = GameManager.instance.cardDatabase.GetColorSticker(color);
        powerCounter.RefreshColor();
    }

    private void Awake()
    {
        // hearts are set before any Start: PlayerUI.Start spawns the hearts for them
        health = GameManager.instance.startingHearts;
    }

    private void Start()
    {
        InitPlayer();
    }

    void InitPlayer()
    {
        // getting config
        config = GameManager.instance.playerConfig;

        // checking if its AI
        AIplayer = GetComponent<AIOpponent>();
        if (AIplayer != null && config.offlineMatch) isAI = true; // online the AIOpponent removes itself
        if (GameManager.instance.opponent == this) isOpponent = true;
        if (isOpponent && !config.offlineMatch) isRemote = true;

        maxStars = GameManager.instance.startingStars;
        currentStars = maxStars;

        // food
        for (int i = 0; i < food.Length; i++)
        {
            food[i] = GameManager.instance.startingResourceAmount;
        }

        // player color until the color select at the match start (the bot picks its own)
        if (!isAI && !isRemote) playerColor = config.playerColor;
        if (!config.offlineMatch) powerCounter.RefreshColor();

        // always "Player" in bot matches, online the nickname from the lobby (bots set their own name in AIOpponent)
        if (!isAI && !isOpponent)
        {
            playerName = config.offlineMatch ? "" : GameData.seatNicknames[GameData.localSeat];
            if (string.IsNullOrEmpty(playerName)) playerName = GameData.defaultNickname;
            playerUI.playerName.text = playerName;
        }

        // online opponent's nickname from the lobby (seats are 0 and 1, so the other seat is 1 - ours)
        if (isRemote)
        {
            playerName = GameData.seatNicknames[1 - GameData.localSeat];
            if (string.IsNullOrEmpty(playerName)) playerName = "Player";
            playerUI.playerName.text = playerName;
        }

        RefreshCardVisuals();
    }

    void RefreshCardVisuals()
    {
        foreach (Card card in cardsInHand)
        {
            card.Refresh();
        }

        foreach (Card card in cardsOnField)
        {
            card.Refresh();
        }
    }

    public void EndTurn()
    {
        foreach (Field field in fields)
        {
            field.FieldEndTurn();
        }

        if (isAI) AIplayer.AIEndTurn();
        else if (isRemote) GameManager.instance.EndRemoteTurn();
        else GameManager.instance.EndTurn();
    }

    public void StartTurn() // this doesnt even trigger every time ??? 
    {
        Debug.Log("Player: [" + playerName + "] starting the turn.");

        // resetting vals
        cardPlayed = false;

        // battle: back to the placing soundtrack until the next attack target is picked
        if (GameManager.instance.currentState == GameState.BATTLING) AudioManager.instance.PlaySoundtrack("AltMainTrack");

        // Rat buddy: the opponent's first turn, your first turn (how to attack) and your second one
        if (GameManager.instance.currentState == GameState.BATTLING)
        {
            if (this != GameManager.instance.player) RatBuddy.instance.Comment("OpponentTurnCom");
            else if (!RatBuddy.instance.WasShown("AttackHint")) RatBuddy.instance.HintAt("AttackHint", null, null, GameManager.instance.handManager.hand.transform); // last line points at your hand
            else RatBuddy.instance.Comment("SecondTurnCom");
        }

        // Triggering player specific events
        StartTurnEvents();

        // battle: your turn message, the turn really starts after the rat's comment
        if (GameManager.instance.currentState == GameState.BATTLING)
        {
            if (this == GameManager.instance.player) GameManager.instance.ShowYourTurn();
            FightManager.instance.StartBattleTurn(BeginTurn);
        }
        else BeginTurn();
    }

    void BeginTurn()
    {
        if (isAI) AIplayer.AIStartTurn();
        else if (isRemote) GameManager.instance.StartRemoteTurn();
        else GameManager.instance.StartTurn();
    }

    void StartTurnEvents()
    {
       
    }

    public void StartRound()
    {
        // refresh stars 
        currentStars = maxStars;
        deadUnitsThisRound = 0;
        damageTakenThisRound = 0;
        cardsInDiscard.Clear();
        lostLastFight = false;
        nextFightPowerUps = 0;

        // all cards go to the field face down
        GameManager.instance.handManager.MoveHandToField(this);

        playerUI.Refresh(); // the hearts show with the board title (GameManager.FogTransition)
    }


    public void FinishStatePlayer()
    {
        // resetting endStateReady
        endStateReady = false;

        // returning all cards back to hand
        //if (GameManager.instance.currentState == GameState.BATTLING) GameManager.instance.handManager.ReturnCardsToHand(this);
    }

    public void TakeDamage(int damageAmount)
    {
        // playing soundeffect
        AudioManager.instance.PlaySFX("HitSFX");

        damageAmount = (damageAmount > health) ? health : damageAmount;

        damageTakenThisRound += damageAmount;
        health -= damageAmount;
        playerUI.Refresh();

        if (health < 1) PlayerDeath();
    }

    /// <summary>
    /// Lost the round: one heart breaks. The game over is left to the caller (BattleManager lets the heart break first)
    /// </summary>
    public void LoseHeart()
    {
        if (health < 1) return;
        AudioManager.instance.PlaySFX("HitSFX");
        damageTakenThisRound++;
        health--;
        playerUI.Refresh();
    }

    public void PlayerDeath()
    {
        dead = true;
        GameManager.instance.GameOver(this);
    }

    // Refreshes the battlefield on players side
    public void EndRound()
    {
        GameData.MarkPlayed();

        // hearts shown since one was lost hide now, at the workshop
        playerUI.ReleaseHearts();

        // the next workshop has free stickers again
        freeStickersUsed = 0;

        GameManager.instance.handManager.ReturnCardsToHand(this);

        foreach (Field field in fields)
        {
            field.FieldEndRound();
        }
    }
}

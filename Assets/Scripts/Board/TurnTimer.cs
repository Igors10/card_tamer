using TMPro;
using UnityEngine;

/// <summary>
/// Online matches only: one clock for whatever the local player has to decide right now. When it runs out, this game decides
/// for them and sends it like a normal move, so both games stay in sync. It also watches how long the opponent takes:
/// if nothing comes long after their time ran out, they count as having left.
/// Match start (color + starting cards, one clock) and workshop: the clock only starts once the other player is ready, nobody is rushed while both are busy
/// </summary>
public class TurnTimer : MonoBehaviour
{
    enum Decision { None, MakeCards, Shop, Arrange, Attack, Choice, Dice }

    [System.Serializable]
    struct Limit
    {
        public float time;
        public float shownFor; // the clock only shows for the last seconds, 0 = always
        public Limit(float time, float shownFor = 0f) { this.time = time; this.shownFor = shownFor; }
    }

    [Header("refs")]
    [SerializeField] AutoFade clock; // stays until FadeOut
    [SerializeField] TextMeshProUGUI clockText;

    [Header("workshop limits")]
    [SerializeField] Limit makeCards = new Limit(240f); // match start: color, drawing, names and stickers together
    [SerializeField] Limit shop = new Limit(90f);

    [Header("round limits")]
    [SerializeField] Limit arrange = new Limit(60f, 20f);
    [SerializeField] Limit attack = new Limit(30f, 10f); // attacker and target together, cancelling doesn't restart it
    [SerializeField] Limit choice = new Limit(20f, 10f);
    [SerializeField] Limit dice = new Limit(20f, 10f);

    [Header("settings")]
    [SerializeField] float redTime = 10f;
    [SerializeField] float opponentGrace = 20f; // on top of the opponent's own limit
    [SerializeField] float ratPauseLimit = 30f; // the tutorial rat stops the clock, but only this long per decision

    // local player's decision
    Decision current;
    int currentNr;
    float used;
    float ratPaused;

    // opponent's decision
    Decision awaited;
    int awaitedNr;
    float waited;

    bool shown;
    int shownSeconds = -1;
    Color normalColor;

    void Awake()
    {
        normalColor = clockText.color;
        clock.gameObject.SetActive(false);
    }

    void Update()
    {
        GameManager gm = GameManager.instance;
        if (gm.playerConfig.offlineMatch || !gm.MatchStarted || gm.gameOver || gm.opponentLeft) { Show(false); return; }

        // the fog also covers the board while someone reconnects
        if (gm.loadingFog.Covering) return;

        // real time, the game speed button doesn't change it. If this game froze for a while, that doesn't count as waiting
        float deltaTime = Mathf.Min(Time.unscaledDeltaTime, Time.maximumDeltaTime);
        UpdateLocal(deltaTime);
        UpdateOpponent(deltaTime);
    }

    void UpdateLocal(float deltaTime)
    {
        Decision decision = LocalDecision(out bool canAct);
        int nr = DecisionNr(decision);
        if (decision != current || nr != currentNr)
        {
            current = decision;
            currentNr = nr;
            used = 0f;
            ratPaused = 0f;
        }
        if (decision == Decision.None) { Show(false); return; }

        bool ratTalking = RatSmart.instance.Talking || RatBuddy.instance.IsTalking;
        if (ratTalking && ratPaused < ratPauseLimit) ratPaused += deltaTime;
        else if (canAct) used += deltaTime;

        Limit limit = GetLimit(decision);
        float timeLeft = limit.time - used;
        Show(limit.shownFor <= 0f || timeLeft <= limit.shownFor);
        if (shown) ShowSeconds(Mathf.Max(0, Mathf.CeilToInt(timeLeft)));

        if (timeLeft <= 0f && canAct) TimeOut(decision);
    }

    /// <summary>
    /// The opponent's own game decides for them when their time is up. If that doesn't come either, their game is stuck or changed
    /// </summary>
    void UpdateOpponent(float deltaTime)
    {
        Decision decision = OpponentDecision();
        int nr = DecisionNr(decision);
        if (decision != awaited || nr != awaitedNr)
        {
            awaited = decision;
            awaitedNr = nr;
            waited = 0f;
        }
        if (decision == Decision.None) return;

        waited += deltaTime;
        if (waited > GetLimit(decision).time + opponentGrace + ratPauseLimit) GameManager.instance.OnOpponentTimedOut();
    }

    // ===============
    // DECISIONS
    // ===============

    /// <summary>
    /// What the local player has to do now. canAct false = something is animating or on its way to the server, the clock waits
    /// </summary>
    Decision LocalDecision(out bool canAct)
    {
        GameManager gm = GameManager.instance;
        FightManager fight = FightManager.instance;
        Workshop workshop = gm.managerUI.workshop;
        canAct = true;

        // match start: color and starting cards share one clock
        if (gm.stateNr == 0)
        {
            canAct = !workshop.colorSelect.WaitingForPick;
            bool busy = workshop.colorSelect.Picking || workshop.MakingStartingCards;
            return (busy && gm.opponent.endStateReady && !gm.readyButton.ReadySent) ? Decision.MakeCards : Decision.None;
        }

        switch (gm.currentState)
        {
            case GameState.BUYING:
                canAct = !gm.shopManager.OpeningCardMaking;
                return (gm.opponent.endStateReady && !gm.readyButton.ReadySent) ? Decision.Shop : Decision.None;

            case GameState.PLACING:
                canAct = gm.readyButton.button.gameObject.activeInHierarchy; // it waits for the board title
                return gm.readyButton.ReadySent ? Decision.None : Decision.Arrange;

            default:
                if (D6.CountRolling(gm.player) > 0) return Decision.Dice;
                if (fight.WaitingForChoice) return fight.ChoosingCard ? Decision.Choice : Decision.None;
                canAct = fight.CanPickAttack;
                return fight.PickingAttack ? Decision.Attack : Decision.None;
        }
    }

    Decision OpponentDecision()
    {
        GameManager gm = GameManager.instance;
        FightManager fight = FightManager.instance;

        if (gm.currentState != GameState.BATTLING || gm.stateNr == 0)
        {
            if (gm.opponent.endStateReady) return Decision.None;
            if (gm.stateNr != 0 && gm.currentState != GameState.BUYING) return Decision.Arrange;

            // their clock starts with our Ready
            if (!gm.player.endStateReady) return Decision.None;
            return (gm.stateNr == 0) ? Decision.MakeCards : Decision.Shop;
        }

        if (D6.CountRolling(gm.opponent) > 0) return Decision.Dice;
        if (fight.WaitingForChoice) return fight.ChoosingCard ? Decision.None : Decision.Choice;
        return (gm.waitingForRemote || fight.RemoteAttackPending) ? Decision.Attack : Decision.None;
    }

    /// <summary>
    /// Tells two decisions of the same kind apart (two questions right after each other)
    /// </summary>
    int DecisionNr(Decision decision) => (decision == Decision.Choice) ? FightManager.instance.ChoiceNr : GameManager.instance.stateNr;

    Limit GetLimit(Decision decision)
    {
        switch (decision)
        {
            case Decision.MakeCards: return makeCards;
            case Decision.Shop: return shop;
            case Decision.Arrange: return arrange;
            case Decision.Attack: return attack;
            case Decision.Choice: return choice;
            default: return dice;
        }
    }

    /// <summary>
    /// Decides for the local player. Can take a few calls (attacker, then target), it's called until the decision is made
    /// </summary>
    void TimeOut(Decision decision)
    {
        Debug.Log("TurnTimer: time is up for " + decision);
        GameManager gm = GameManager.instance;
        Workshop workshop = gm.managerUI.workshop;

        // a card in the air is dropped where it is
        if (gm.handManager.activeCard != null) gm.handManager.activeCard.EndDrag();

        switch (decision)
        {
            // no color yet: it's picked first, the cards are filled in once the pick is back from the server
            case Decision.MakeCards:
                if (workshop.colorSelect.Picking) { workshop.colorSelect.PickForPlayer(); break; }
                workshop.FinishCards();
                gm.readyButton.ButtonClick();
                break;

            // a card that's already paid is finished first, the next call is the Ready
            case Decision.Shop:
                if (workshop.draft.MakingShopCard) workshop.FinishCards();
                gm.readyButton.ButtonClick();
                break;

            // the order stays as it is
            case Decision.Arrange:
                gm.readyButton.ButtonClick();
                break;

            case Decision.Attack:
                FightManager.instance.PickAttackForPlayer();
                break;

            case Decision.Choice:
                FightManager.instance.PickChoiceForPlayer();
                break;

            case Decision.Dice:
                D6.StopLocalDice();
                break;
        }
    }

    // ===============
    // CLOCK
    // ===============

    void Show(bool show)
    {
        if (show == shown) return;
        shown = show;
        shownSeconds = -1;

        if (!show) { clock.FadeOut(); return; }
        clock.gameObject.SetActive(false); // could still be fading out
        clock.gameObject.SetActive(true);
    }

    void ShowSeconds(int seconds)
    {
        if (seconds == shownSeconds) return;
        shownSeconds = seconds;

        bool red = seconds <= redTime;
        Color color = red ? Colors.instance.debuffColor : normalColor;
        color.a = clockText.color.a; // the fade changes it
        clockText.color = color;
        clockText.text = (seconds / 60) + ":" + (seconds % 60).ToString("00");
        if (red) Animations.instance.PopAnim(clockText.gameObject, 0.25f, 0.2f);
    }
}

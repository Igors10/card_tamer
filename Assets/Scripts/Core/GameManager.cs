using System;
using System.Collections.Generic;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.VisualScripting;
using Unity.Multiplayer.Playmode;

public enum GameState
{
    PLACING,
    BATTLING,
    BUYING
}

public class GameManager : MonoBehaviour
{
    public static GameManager instance;

    [Header("Game State")]
    public GameState currentState;
    public List<GameStateData> gameStates = new List<GameStateData>();
    public List<GameObject> gameStateUI = new List<GameObject>();
    public bool yourTurn;
    [HideInInspector] public Player firstPlayer; // starts every placing phase. Offline always the player, online chosen by the server
    bool matchStarted; // online matches wait for MatchNetwork to start them
    public bool MatchStarted => matchStarted;
    [SerializeField] float opponentLoadTime = 40f; // online: an opponent who hasn't loaded the Board by then isn't coming
    [HideInInspector] public int stateNr; // counts state transitions, online commands wait until both games are in the same state
    [HideInInspector] public bool waitingForRemote; // online: the other player's turn, their next move can be applied
    [HideInInspector] public bool gameOver;
    [HideInInspector] public bool opponentLeft;
    [SerializeField] float opponentLeftMenuDelay = 2f; // online: how long "left the match" stays on the fog before going to the main menu
    [SerializeField] float reconnectTime = 60f; // online: how long a player whose connection dropped has to come back
    [SerializeField] float reconnectRetryDelay = 2f; // guest: pause between join tries
    bool reconnecting; // online: someone's connection dropped, the fog is down until they're back
    Coroutine reconnectRoutine;
    public int roundNr = 1;

    [Header("Managers")]
    public HandManager handManager;
    public CardGenerator cardGenerator;
    public FieldManager fieldManager;
    public PlanningManager planningManager;
    public ExecuteManager executeManager;
    public ManagerUI managerUI;
    public VFXManager VFXmanager;
    public BattleManager battleManager;
    public Animations animations;
    public ShopManager shopManager;
    public Viewpoint mainCamera;
    public CardDatabase cardDatabase;
    public DiscardManager discardManager;

    [Header("UI stuff")]
    [SerializeField] TextMeshProUGUI hintMessage;
    public ReadyButton readyButton;
    public LoadingFog loadingFog;
    [SerializeField] float loadingTime;

    [Header("players")]
    public Player player;
    public Player opponent;
    public int startingHearts = 3; // losing a round costs a heart, the last one lost loses the game
    public int startingStars;
    public int startingResourceAmount;
    public int startingCardAmount = 4;    public int maxHandSize;
    public PlayerConfigObj playerConfig;

    // debug keys (O, A, K, E, Backspace) only in editor bot matches, in builds/online they'd fire while typing card names
    public bool DebugKeysEnabled => Application.isEditor && playerConfig.offlineMatch;

    [Header("debug (editor bot matches only)")]
    [SerializeField] bool debugStartInPlacing; // skips the card making, both players start arranging random cards
    [SerializeField] bool debugStartInShop; // skips the card making, both players start in the shop with random cards
    [SerializeField] bool debugShowTutorial; // Rat Smart talks like in the very first match, even if it was played already (also with the debug starts)
    public bool ShowTutorial => DebugKeysEnabled && debugShowTutorial;

    //[Header("events")]
    public static event Action OnStateTransition;
    public static event Action OnRoundEnd;
    public static event Action<Card, int> OnDiceRolled;
    public static event Action<Card> OnCardPlayed;
    public static event Action<Card> OnCardPlayResolved;
    public static event Action OnLineResolved;
    public static event Action<Card> OnCardHovered;

    private void Awake()
    {
        // Making GameManager accessible from anywhere
        instance = this;

        // not connected to anyone (Board started straight from the editor, the config asset can still say online from an earlier test): bot match
        ConnectionScript connection = ConnectionScript.connectionManager;
        if (connection == null || !connection.networkManager.ClientManager.Started) playerConfig.offlineMatch = true;

        // fresh gameplay random numbers for every match (online, the host's seed will replace this)
        GameRandom.Init(GameRandom.NewSeed());

        mainCamera = Camera.main.GetComponent<Viewpoint>();
    }
    void Start()
    {
        // in offline matches player always goes first
        if (playerConfig.offlineMatch)
        {
            firstPlayer = player;
            matchStarted = true;
            StartTurn();
        }
        StartCoroutine(StartGame());
    }

    private void OnEnable()
    {
        // host hears it from the server, the guest from its own connection stopping (host left or connection lost)
        ConnectionScript.OnRemotePlayerLeft += OnRemotePlayerLeft;
        ConnectionScript.OnLocalConnectionStopped += OnLocalConnectionStopped;
    }

    private void OnDisable()
    {
        ConnectionScript.OnRemotePlayerLeft -= OnRemotePlayerLeft;
        ConnectionScript.OnLocalConnectionStopped -= OnLocalConnectionStopped;
    }

    /// <summary>
    /// Host: the guest's connection stopped. During the match they get some time to come back
    /// </summary>
    void OnRemotePlayerLeft()
    {
        if (playerConfig.offlineMatch || opponentLeft || reconnecting) return;
        if (!matchStarted || gameOver) { OnOpponentLeft(); return; }

        reconnectRoutine = StartCoroutine(WaitForOpponentReconnect());
    }

    /// <summary>
    /// This machine's connection stopped. A guest tries to reconnect during the match, a host can't (the lobby closes with it)
    /// </summary>
    void OnLocalConnectionStopped(bool wasConnected)
    {
        if (playerConfig.offlineMatch || opponentLeft || reconnecting) return; // failed reconnect tries are handled by GuestReconnect
        if (GameData.hostingLobby || !matchStarted || gameOver) { OnOpponentLeft(); return; }

        reconnectRoutine = StartCoroutine(GuestReconnect());
    }

    IEnumerator WaitForOpponentReconnect()
    {
        Debug.Log("GameManager: " + opponent.playerName + " lost connection, waiting for them");
        CoverForReconnect(true);

        for (float timeLeft = reconnectTime; timeLeft > 0f; timeLeft -= Time.deltaTime)
        {
            loadingFog.StartLoading(opponent.playerName + " lost connection\nWaiting for them... " + Mathf.CeilToInt(timeLeft));
            yield return null;
        }

        reconnectRoutine = null;
        OnOpponentLeft();
    }

    IEnumerator GuestReconnect()
    {
        Debug.Log("GameManager: connection lost, reconnecting");
        CoverForReconnect(true);
        ConnectionScript connection = ConnectionScript.connectionManager;
        string failMessage = "Couldn't reconnect to the match";

        float endTime = Time.time + reconnectTime;
        while (Time.time < endTime)
        {
            loadingFog.StartLoading("Connection lost\nReconnecting... " + Mathf.CeilToInt(endTime - Time.time));

            // nothing going on: next try (a connected client waits for MatchNetwork, which ends this with OnPlayerReconnected)
            if (connection.ClientStopped)
            {
                var join = connection.JoinAsync(GameData.joinCode);
                while (!join.IsCompleted) yield return null;

                if (join.IsFaulted)
                {
                    Debug.LogWarning("GameManager: reconnect try failed: " + join.Exception);
                    if (ConnectionScript.IsLobbyGone(join.Exception)) { failMessage = opponent.playerName + " left the match"; break; }
                    yield return new WaitForSeconds(reconnectRetryDelay);
                }
            }
            yield return null;
        }

        reconnectRoutine = null;
        connection.Leave();
        OnOpponentLeft(failMessage);
    }

    /// <summary>
    /// MatchNetwork: a player is back and has every command, both games continue
    /// </summary>
    public void OnPlayerReconnected(int seat)
    {
        if (!reconnecting) return;
        Debug.Log("GameManager: seat " + seat + " reconnected");

        if (reconnectRoutine != null) StopCoroutine(reconnectRoutine);
        reconnectRoutine = null;
        CoverForReconnect(false);
    }

    /// <summary>
    /// The fog covers the board (nothing can be clicked) while waiting, and stays down until released
    /// </summary>
    void CoverForReconnect(bool cover)
    {
        reconnecting = cover;
        loadingFog.held = cover;

        if (cover)
        {
            loadingFog.gameObject.SetActive(true);
            StartCoroutine(loadingFog.ApplyLoadingFog(true));
        }
        else
        {
            loadingFog.StopLoading();
            StartCoroutine(loadingFog.ApplyLoadingFog(false));
        }
    }

    /// <summary>
    /// Online: the other player is gone (or this player couldn't reconnect). Before the match starts back to the main menu, during it the game ends
    /// </summary>
    public void OnOpponentLeft() => OnOpponentLeft(null);

    /// <summary>
    /// Online: the other player's moves stopped coming long after their time ran out (TurnTimer), counts as leaving
    /// </summary>
    public void OnOpponentTimedOut() => OnOpponentLeft(opponent.playerName + " took too long");

    void OnOpponentLeft(string customMessage)
    {
        if (playerConfig.offlineMatch || opponentLeft) return;
        opponentLeft = true;

        // no more waiting for a reconnect
        if (reconnectRoutine != null) StopCoroutine(reconnectRoutine);
        reconnectRoutine = null;
        if (reconnecting) CoverForReconnect(false);
        ConnectionScript connection = ConnectionScript.connectionManager;
        if (connection != null) connection.rejoinAllowed = false;

        // left after the game ended, nobody to restart with
        if (gameOver) { managerUI.EnableRematch(false); return; }

        string message = customMessage ?? opponent.playerName + " left the match";
        Debug.Log("GameManager: " + message);

        if (!matchStarted) StartCoroutine(OpponentLeftBeforeStart(message));
        else
        {
            gameOver = true;
            managerUI.GameOverScreen(opponent, message);
        }
    }

    IEnumerator OpponentLeftBeforeStart(string message)
    {
        loadingFog.StartLoading(message);
        yield return new WaitForSeconds(opponentLeftMenuDelay);
        SceneManager.LoadScene("Main Menu");
    }

    /// <summary>
    /// Online: called on both players by MatchNetwork once both have loaded the Board
    /// </summary>
    public void StartOnlineMatch(int seed, int firstSeat)
    {
        GameRandom.Init(seed);
        firstPlayer = (firstSeat == GameData.localSeat) ? player : opponent;
        Debug.Log("GameManager: online match started, seat " + firstSeat + " goes first, you are seat " + GameData.localSeat);

        matchStarted = true;
        StartTurn();
    }

    IEnumerator StartGame()
    {
        loadingFog.gameObject.SetActive(true);

        // online, the fog stays until the other player has loaded too
        if (!matchStarted)
        {
            loadingFog.StartLoading("Waiting for opponent...");
            float waitUntil = Time.unscaledTime + opponentLoadTime;
            while (!matchStarted)
            {
                if (Time.unscaledTime > waitUntil) OnOpponentLeft();
                yield return null;
            }
            loadingFog.StopLoading();
        }

        // debug: straight to arranging or the shop with random cards (under the fog)
        if (DebugKeysEnabled && (debugStartInPlacing || debugStartInShop))
        {
            yield return null; // every Start has run (workshop, bot)
            if (!ShowTutorial) RatSmart.instance.dialoguesOff = true; // the show tutorial toggle keeps the rat talking
            managerUI.workshop.DebugSkipStartingSequence();
            managerUI.EnableUI(false);
            TransitionGameState(debugStartInPlacing ? GameState.PLACING : GameState.BUYING);
            player.playerUI.Refresh();
            yield return StartCoroutine(loadingFog.LoadingAnimation(loadingTime));
            if (currentState == GameState.PLACING) RatBuddy.instance.Hint("ArrangeHint");
            yield break;
        }

        // Loading fog fading away effect (the title waits until it's gone)
        yield return StartCoroutine(loadingFog.LoadingAnimation(loadingTime, true));

        // ransom note "workshop" title
        managerUI.workshopTitle.SetActive(true);

        // pause while the title is on the screen
        while (managerUI.workshopTitle.activeSelf)
        {
            yield return null;
        }

        // starting workshop starting sequence after a short pause
        //managerUI.workshop.LaunchStartingSequence();

        // refreshing player UI
        player.playerUI.Refresh();

        // the title is gone, the pencils of the color select fly in
        yield return StartCoroutine(managerUI.workshop.colorSelect.FlyPencilsIn());
    }


    public void TransitionGameState(GameState newState)
    {
        Debug.Log("GameManager: Transitioning to state: " + newState.ToString());

        // Changing the state
        currentState = newState;
        stateNr++;

        // online both games should be exactly the same here, the server compares them
        if (!playerConfig.offlineMatch) MatchNetwork.instance.CheckSync();

        // Enabling new UI 
        managerUI.EnableUI(true);
        managerUI.Refresh();

        // Setting the button correctly
        readyButton.UpdateButtonState();

        // Moving the camera
        //if (currentState != GameState.BATTLING)
        //mainCamera.ChangeViewpoint(GetState());   No longer there is a need to move the camera between game states

        // Applying new state to the game
        switch (currentState)
        {
            case GameState.PLACING:
                // disabling resource UI after shop (instantly, it happens under the loading fog)
                StartCoroutine(player.playerUI.ShowTokens(false, true));
                StartCoroutine(opponent.playerUI.ShowTokens(false, true));

                // playing placing soundtrack
                AudioManager.instance.PlaySoundtrack("AltMainTrack");

                managerUI.EnableWorkshop(false, instant: true);

                // starting new round (cards go to the field face down)
                RoundStart();

                // both players arrange at the same time, the bot is done right away
                if (opponent.isAI) opponent.AIplayer.ArrangeField();
                break;

            case GameState.BATTLING:
                managerUI.EnableUI(true);
                battleManager.ResetBattleVals();

                // the placing soundtrack keeps going, battle music starts when an attack target is picked (FightManager)
                AudioManager.instance.PlaySoundtrack("AltMainTrack");
                break;

            case GameState.BUYING:
                // Ending round
                RoundEnd();

                // playing workshop soundtrack
                AudioManager.instance.PlaySoundtrack("WorkshopTrack");

                // Enabling hand UI
                gameStateUI[0].SetActive(true);
                managerUI.RefreshTurnHints(false);

                // resetting shop values
                shopManager.ResetShopValues();
                managerUI.EnableUI(true);
                managerUI.EnableWorkshop(true, instant: true);
                readyButton.gameObject.SetActive(true);

                // opponent buys cards
                if (opponent.isAI) StartCoroutine(opponent.GetComponent<AIOpponent>().DrawNewCards());
                break;
        }

        // trigger the event
        OnStateTransition?.Invoke();

        // battle: round start stickers (Phantom, Dragon) first, then the first attacker's turn
        if (currentState == GameState.BATTLING) FightManager.instance.StartBattle();
        // arranging and the workshop: both act at the same time, the player starts right away
        else player.StartTurn();
    }

    /// <summary>
    /// Battle: players take turns attacking, the first attacker changes every round
    /// </summary>
    public void StartFirstAttack()
    {
        if (firstPlayer != player)
        {
            yourTurn = false;
            managerUI.NewHint("It's your opponents turn");
            managerUI.UpdateTurnMessage();
        }
        firstPlayer.StartTurn();
    }

    void RoundEnd()
    {
        // Resets field state for next round
        player.EndRound();
        opponent.EndRound();

        OnRoundEnd?.Invoke();
        roundNr++;

        // the other player attacks first next round
        firstPlayer = GetOpponentOfPlayer(firstPlayer);
    }

    /// <summary>
    /// Triggers at the beginning of each round
    /// </summary>
    void RoundStart()
    {
        player.StartRound();
        opponent.StartRound();

        fieldManager.Refresh();
    }
    private void Update()
    {
        DebugStateInput();
    }

    void DebugStateInput()
    {
        if (DebugKeysEnabled && Input.GetKeyDown(KeyCode.O)) opponent.endStateReady = true;    }

    public void EndTurn()
    {
        yourTurn = false;

        // updating UI
        readyButton.gameObject.SetActive(false);
        managerUI.NewHint("It's your opponents turn");
        managerUI.UpdateTurnMessage();

        // debug solution for transitioning states
        CheckEndState();
    }
   
    /// <summary>
    /// Online: the other player's turn. Waits until their moves arrive over the network
    /// </summary>
    public void StartRemoteTurn()
    {
        Debug.Log("GameManager: [" + opponent.playerName + "] (online) starting the turn.");

        yourTurn = false;
        waitingForRemote = true;

        // updating UI
        readyButton.gameObject.SetActive(false);
        managerUI.NewHint("It's your opponents turn");
        managerUI.UpdateTurnMessage();
    }

    /// <summary>
    /// Online: the other player's turn ended (their move arrived over the network)
    /// </summary>
    public void EndRemoteTurn()
    {
        // we're done with this state, so the opponent goes again or the state ends
        if (player.endStateReady) CheckEndState();

        // in the workshop both act at the same time, so it can already be our turn
        else if (!yourTurn) player.StartTurn();
    }

    /// <summary>
    /// Player is finished with the current state (ready button). Online it arrives as a command for both players
    /// </summary>
    public void PlayerReady(Player p)
    {
        p.endStateReady = true;

        if (p.isRemote) EndRemoteTurn();
        else EndTurn();
    }

    /// <summary>
    /// Battle: your turn message shows right away, the turn itself starts after the rat's comment (StartTurn)
    /// </summary>
    public void ShowYourTurn()
    {
        yourTurn = true;
        managerUI.UpdateTurnMessage();
    }

    public void StartTurn()
    {
        Debug.Log("GameManager: [" + player.playerName + "] starting the turn.");

        yourTurn = true;

        // updating UI (in the battle the turn message already showed, ShowYourTurn)
        managerUI.NewHint(GetState().defaultHintText);
        if (currentState != GameState.BATTLING) managerUI.UpdateTurnMessage();

        // state specific effects
        switch (GameManager.instance.currentState)
        {
            case GameState.PLACING:
                // arranging cards, ready when the order is good
                readyButton.gameObject.SetActive(true);
                readyButton.UpdateButtonState();
                break;

            case GameState.BATTLING:

                readyButton.gameObject.SetActive(false);
                break;

            case GameState.BUYING:
             
                break;
        }
    }

    /// <summary>
    /// Transitions to next state if both players are finished with current one, or restarts the turn if only opponent is finished
    /// </summary>
    public void CheckEndState() // rework it so that it keeps track of the current players and stores both players in a list
    {
        // Do nothing if game over
        if (gameOver) return;

        // go to next state if both players are finished with the current one
        if (player.endStateReady && opponent.endStateReady) FinishCurrentState();

        // start player's turn
        else if (opponent.endStateReady) player.StartTurn();

        // start opponent's turn
        else opponent.StartTurn();
    }

    /// <summary>
    /// Ends the game
    /// </summary>
    public void GameOver(Player lostPlayer)
    {
        gameOver = true;
        managerUI.GameOverScreen(lostPlayer);
    }

    /// <summary>
    /// Returns player object whos turn it is currently
    /// </summary>
    /// <returns></returns>
    public Player GetCurrentPlayer()
    {
        Player playerToReturn = (yourTurn) ? player : opponent;
        Debug.Log("GameManager: gives away player object, it is player's turn: " + yourTurn);
        return playerToReturn;
    }

    /// <summary>
    /// Returns the opponent of given player
    /// </summary>
    /// <param name="p"></param>
    /// <returns></returns>
    public Player GetOpponentOfPlayer(Player p)
    {
       return (player == p) ? opponent : player;
    }

    public GameStateData GetState()
    {
        return gameStates[(int)currentState];
    }

    void FinishCurrentState()
    {
        Debug.Log("GameManager: wrapping up state: " + currentState.ToString());
        // resetting turn logic values
        opponent.FinishStatePlayer();
        player.FinishStatePlayer();

        // hearts shown with the "board" title stay until arranging ends
        if (currentState == GameState.PLACING)
        {
            player.playerUI.ReleaseHearts();
            opponent.playerUI.ReleaseHearts();
        }

        // Deciding which next state should be
        //GameState nextGameState = ((int)currentState + 1 < gameStates.Count) ? (GameState)(currentState + 1) : GameState.PLACING;
        GameState nextGameState = (GameState)(((int)currentState + 1) % Enum.GetNames(typeof(GameState)).Length);

        // workshop to board and battle to workshop happen under the loading fog
        if (currentState == GameState.BUYING || currentState == GameState.BATTLING)
        {
            StartCoroutine(FogTransition(nextGameState));
            return;
        }

        // disabling current state UI
        managerUI.EnableUI(false);
        TransitionGameState(nextGameState);
    }

    /// <summary>
    /// The loading fog covers the screen, the UI changes instantly under it, then the fog lifts.
    /// Online the other player's commands for the new state wait meanwhile (stateNr)
    /// </summary>
    IEnumerator FogTransition(GameState nextState)
    {
        RatBuddy.instance.ClearHint("NoteSendComment"); // the wait is over
        yield return StartCoroutine(loadingFog.ApplyLoadingFog(true));
        managerUI.EnableUI(false);
        TransitionGameState(nextState);

        // back on the board: the arrange cards and the ready button wait for the "board" title
        bool toBoard = nextState == GameState.PLACING;
        if (toBoard)
        {
            StartCoroutine(handManager.ShowArrangeRow(false));
            readyButton.button.gameObject.SetActive(false);
        }

        yield return StartCoroutine(loadingFog.ApplyLoadingFog(false));
        if (!toBoard) yield break;

        // ransom note "board" title once the fog is gone (with the hearts, they stay until arranging ends), then the cards
        managerUI.boardTitle.SetActive(true);
        player.playerUI.ShowHearts();
        opponent.playerUI.ShowHearts();
        while (managerUI.boardTitle.activeSelf) yield return null;
        readyButton.button.gameObject.SetActive(true);
        RatBuddy.instance.Hint("ArrangeHint"); // goes away on Ready, the board is explained after that (FightManager)
        yield return StartCoroutine(handManager.ShowArrangeRow(true));
    }

    // EVENTS
    // ========
    public void BroadcastOnCardPlayed(Card card)
    {
        OnCardPlayed?.Invoke(card);
    }

    public void BroadcastOnCardPlayResolved(Card card)
    {
        OnCardPlayResolved?.Invoke(card);
    }

    public void BroadcastOnDiceRolled(Card card, int diceResult)
    {
        OnDiceRolled?.Invoke(card, diceResult);
    }

    public void BroadcastOnLineResolved()
    {
        OnLineResolved?.Invoke();
    }

    public void BroadcastOnCardHovered(Card card)
    {
        OnCardHovered?.Invoke(card);
    }}

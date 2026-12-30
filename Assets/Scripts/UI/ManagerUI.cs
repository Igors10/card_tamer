using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using Unity.VisualScripting;

public class ManagerUI : MonoBehaviour
{
    [Header("refs")]
    [SerializeField] GameObject gameplayUI;
    public TextMeshProUGUI hintMessage;
    [SerializeField] Color yourTurnColor;
    [SerializeField] Color oppTurnColor;
    [SerializeField] GameObject turnMessageObj;
    [SerializeField] TextMeshProUGUI turnMessage;
    [SerializeField] GameObject workshopObj;
    public Workshop workshop;
    [SerializeField] TextMeshProUGUI stateTransitionText;
    public GameObject stateTransitionObj;
    public GameObject workshopTitle; // ransom note letters shown when entering the workshop (fades out by itself)
    public GameObject boardTitle; // ransom note letters shown when coming back to the board from the workshop (fades out by itself)
    [SerializeField] GameOverDoodle[] gameOverDoodles;
    public EffectNotifier effectNotifier; // pops up when a sticker of a card that isn't fighting triggers

    [Header("player UI")]
    public bool heartsAlwaysShown; // the hearts never fade out (otherwise shown at round start, on name hover and when one is lost)

    [Header("card preview")]
    [SerializeField] Card previewCard;
    [SerializeField] Vector3 cardPreviewOffset = new Vector3(0f, 400f, 0f);
    [SerializeField] float zoomScale = 2f; // right click zoom size

    [Header("screen dim")]
    [SerializeField] float dimAlpha = 0.6f; // every dim (arranging, Rat Smart, game over) uses the same darkness
    [SerializeField] float dimFadeTime = 0.3f;
    readonly Dictionary<Image, Coroutine> dimFades = new Dictionary<Image, Coroutine>();

    [Header("game over")]
    [SerializeField] GameObject gameOverScreen;
    [SerializeField] float fadeInTime;
    [SerializeField] Image gameOverBG;
    [SerializeField] TextMeshProUGUI gameOverText;
    [SerializeField] string lostText;
    [SerializeField] GameObject rematchButton;

    [Header("game over card stats")]
    [SerializeField] bool hideCardNameInStats = false; // "Knocked out 3 units" instead of "Rat knocked out 3 units"
    [SerializeField] bool showStatOnClick = false; // a stat only shows when its card is clicked (clicking another card hides it)
    [SerializeField] float statDelay = 0.3f; // stats fade in this long after the last drawing popped up
    [SerializeField] float statFadeTime = 0.5f;

    /// <summary>
    /// Makes a readOnly card version above specific unit
    /// </summary>
    /// <param name="enable"></param>
    /// <param name="unit"></param>
    public void PreviewCard(bool enable, CreatureObj cardData, Player player, Vector3 position, bool worldToScreen = true)
    {
        previewCard.gameObject.SetActive(enable);
        ZoomedCard = null;

        // Passing correct data to the card and positioning it above the unit
        if (!enable) return;
        if (previewRestScale != Vector3.zero) previewCard.transform.localScale = previewRestScale; // right click zoom made it bigger
        previewCard.AssignCardData(cardData, player);
        Vector3 previewPos = (worldToScreen) ? Camera.main.WorldToScreenPoint(position) : position;
        previewCard.transform.position = previewPos;
        previewCard.transform.position += cardPreviewOffset;

        // If preview is away from the screen, move it down
        RectTransform cardRT = previewCard.GetComponent<RectTransform>();
        float cardTopY = cardRT.position.y + (1f - cardRT.pivot.y) * cardRT.rect.height;
        if (cardTopY - 50f > Screen.height) previewCard.transform.position -= cardPreviewOffset * 2f;
    }

    /// <summary>
    /// Right click zoom: the preview card shows a big copy of the card in the middle of the screen, null hides it
    /// </summary>
    public void ZoomCard(Card card)
    {
        ZoomedCard = card;
        previewCard.gameObject.SetActive(card != null);
        if (card == null) return;

        // the zoomed copy never catches the mouse, so the card under it keeps its hover
        CanvasGroup group = previewCard.GetComponent<CanvasGroup>();
        if (group == null) group = previewCard.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;

        if (previewRestScale == Vector3.zero) previewRestScale = previewCard.transform.localScale;
        previewCard.AssignCardData(card.cardData, card.player);
        previewCard.transform.position = new Vector3(Screen.width / 2f, Screen.height / 2f, 0f);
        previewCard.transform.localScale = previewRestScale * zoomScale;
        previewCard.transform.SetAsLastSibling();
    }

    public Card ZoomedCard { get; private set; }
    Vector3 previewRestScale;

    /// <summary>
    /// Fades a dark screen image in or out (each dim sits under the UI it highlights, they all look the same)
    /// </summary>
    public void DimActivate(Image dim, bool activate, bool instant = false)
    {
        if (dimFades.TryGetValue(dim, out Coroutine running) && running != null) StopCoroutine(running);
        dimFades.Remove(dim);

        if (instant)
        {
            Color color = dim.color;
            color.a = activate ? dimAlpha : 0f;
            dim.color = color;
            dim.enabled = activate;
            return;
        }
        dimFades[dim] = StartCoroutine(DimFade(dim, activate ? dimAlpha : 0f));
    }

    IEnumerator DimFade(Image dim, float targetAlpha)
    {
        dim.enabled = true;
        Color color = dim.color;
        float startAlpha = color.a;

        float t = 0;
        while (t < dimFadeTime)
        {
            t += Time.deltaTime;
            color.a = Mathf.Lerp(startAlpha, targetAlpha, Mathf.Clamp01(t / dimFadeTime));
            dim.color = color;
            yield return null;
        }
        color.a = targetAlpha;
        dim.color = color;

        // a hidden dim doesn't block clicks
        dim.enabled = targetAlpha > 0f;
    }

    public void StateChangeMessage(string messageText)
    {
        stateTransitionObj.SetActive(true);
        stateTransitionText.text = messageText;
    }

    /// <summary>
    /// Enabling or disabling all in-game interaction UI
    /// </summary>
    /// <param name="enable"></param>
    public void EnableUI(bool enable)
    {
        gameplayUI.SetActive(enable);
        GameManager.instance.gameStateUI[(int)GameManager.instance.currentState].SetActive(enable);
    }

    public void Refresh()
    {
        GameManager.instance.player.playerUI.Refresh();
        GameManager.instance.opponent.playerUI.Refresh();
    }

    /// <summary>
    /// Changes hint text on the top of UI
    /// </summary>
    /// <param name="hintText"></param>
    public void NewHint(string hintText)
    {
        hintMessage.text = hintText;
    }

    /// <summary>
    /// The big "YOUR TURN" / "OPPONENT'S TURN" message is still on screen (it fades out by itself)
    /// </summary>
    public bool TurnMessageShowing => turnMessageObj.activeSelf;

    public void UpdateTurnMessage()
    {
        // play soundeffect
        AudioManager.instance.PlaySFX("RerollSFX");

        // updating turn hints (on the player UIs), only the battle has turns
        RefreshTurnHints(GameManager.instance.currentState == GameState.BATTLING);

        // enabling turn message only in the battle (players take turns attacking)
        if (GameManager.instance.currentState != GameState.BATTLING) return;

        // enabling the turn message
        turnMessage.color = (GameManager.instance.yourTurn) ? yourTurnColor : oppTurnColor;
        turnMessage.text = (GameManager.instance.yourTurn) ? "YOUR TURN" : "OPPONENT'S TURN";
        turnMessageObj.SetActive(true);
    }

    /// <summary>
    /// The turn hint shows on the UI of whoever's turn it is, show false hides both
    /// </summary>
    public void RefreshTurnHints(bool show)
    {
        GameManager.instance.player.playerUI.ShowTurnHint(show && GameManager.instance.yourTurn);
        GameManager.instance.opponent.playerUI.ShowTurnHint(show && !GameManager.instance.yourTurn);
    }

    public void GameOverScreen(Player lostPlayer, string customText = null)
    {
        // everything is shown from the local player's side
        Player localPlayer = GameManager.instance.player;

        // creating game over text
        gameOverScreen.SetActive(true);
        DimActivate(gameOverBG, true);
        gameOverText.text = customText ?? ((lostPlayer == localPlayer) ? lostText : localPlayer.playerName + " won!");
        gameOverText.color = localPlayer.playerColor;
        if (lostPlayer != localPlayer) UIConfetti.instance.Celebrate(); // with its sound

        // online only the host restarts (for both players), and only while the opponent is still there
        if (!GameManager.instance.playerConfig.offlineMatch) EnableRematch(ConnectionScript.connectionManager.networkManager.IsServerStarted && !GameManager.instance.opponentLeft);

        // every card you still have (knocked out ones too), each with a stat line
        List<Card> cards = GetAllCards(localPlayer);
        List<Card> enemyCards = GetAllCards(GameManager.instance.opponent);
        string[] stats = CardStatTexts.Pick(cards, enemyCards, lostPlayer != localPlayer, hideCardNameInStats);
        List<GameObject> shownDoodles = new List<GameObject>();
        for (int i = 0; i < gameOverDoodles.Length && i < cards.Count; i++)
        {
            gameOverDoodles[i].SetCard(cards[i], stats[i]);
            gameOverDoodles[i].onClick = OnGameOverDoodleClicked;
            shownDoodles.Add(gameOverDoodles[i].gameObject);
        }
        StartCoroutine(ShowGameOverDoodles(shownDoodles));
    }

    /// <summary>
    /// The drawings pop up one by one once the screen has faded in, then their stats fade in together
    /// </summary>
    IEnumerator ShowGameOverDoodles(List<GameObject> doodles)
    {
        yield return new WaitForSeconds(gameOverScreen.GetComponent<AutoFade>().fadeInTime);
        yield return Animations.instance.AppearOneByOne(doodles);

        if (showStatOnClick) yield break;
        foreach (GameObject doodle in doodles) doodle.GetComponent<GameOverDoodle>().ShowStat(true, statDelay, statFadeTime);
    }

    List<Card> GetAllCards(Player p)
    {
        List<Card> cards = new List<Card>();
        cards.AddRange(p.cardsOnField);
        cards.AddRange(p.cardsInDiscard);
        cards.AddRange(p.cardsInHand);
        cards.RemoveAll(card => card == null || card.isPhantom);
        return cards;
    }

    void OnGameOverDoodleClicked(GameOverDoodle clicked)
    {
        if (!showStatOnClick) return;
        foreach (GameOverDoodle doodle in gameOverDoodles)
        {
            if (doodle.gameObject.activeSelf) doodle.ShowStat(doodle == clicked, 0f, statFadeTime);
        }
    }

    public void BackToMainMenu()
    {
        MatchNetwork.QuitMatch();
        SceneManager.LoadScene("Main Menu");
    }

    public void Rematch()
    {
        // online the host's server loads a new Board for both players
        if (!GameManager.instance.playerConfig.offlineMatch)
        {
            EnableRematch(false); // no second click
            ConnectionScript.connectionManager.RestartMatch();
            return;
        }

        SceneManager.LoadScene("Board");
    }

    public void EnableRematch(bool enable)
    {
        rematchButton.SetActive(enable);
    }

    /// <summary>
    /// instant: no slide animations (transitions between the workshop and the board happen under the loading fog)
    /// </summary>
    public void EnableWorkshop(bool isEnable, bool moveWorkshopBG = true, bool instant = false)
    {
        if (isEnable) workshopObj.SetActive(true);
        if (instant) workshop.SetShownInstantly(isEnable);
        else StartCoroutine(workshop.WorkshopAnim(isEnable, moveWorkshopBG));
        hintMessage.gameObject.SetActive(!isEnable);
        if (isEnable) RefreshTurnHints(false);
        GameManager.instance.opponent.playerUI.UIobj.SetActive(!isEnable);
    }
}

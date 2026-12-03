using FishNet.Component.Transforming.Beta;
using FishNet.Utility.Extension;
using NUnit.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PlayerUI : MonoBehaviour
{
    Player player;

    [Header("refs")]
    public List<SpriteRenderer> stunnedPlaceholders;
    public GameObject UIobj;
    public TextMeshProUGUI playerName;
    [SerializeField] RectTransform nameBackground; // the black backdrop, resized to fit the name
    [SerializeField] float nameBackgroundPadding = 60f; // added on both sides of the name

    [Header("Hearts")]
    public GameObject healthbar; // holds the hearts, hidden in the scene: shown at the start of each round and while the name is hovered
    [SerializeField] AutoFade healthbarFade;
    [SerializeField] PlayerHeart heartTemplate; // copied until there are GameManager.startingHearts, the row keeps its height
    [SerializeField] float heartSpacing = 90f;
    [SerializeField] float heartNameGap = 90f; // from the name's edge to the nearest heart's center, same on both sides
    [SerializeField] float heartBlinkTime = 1.5f; // the hearts blink this long after one is lost
    [SerializeField] float heartBlinkInterval = 0.15f;
    readonly List<PlayerHeart> hearts = new List<PlayerHeart>();
    bool nameHovered;
    bool heartsHeld; // a heart was lost this round: the hearts stay shown until the workshop
    Coroutine heartBlink;
    bool HeartsAlwaysShown => GameManager.instance.managerUI.heartsAlwaysShown;

    [Header("Stars")]
    [SerializeField] GameObject starsObj;
    [SerializeField] TextMeshProUGUI starsText;

    [Header("Heart break effects")]
    [SerializeField] float shakeLenght;
    [SerializeField] float shakeIntensity;
    [SerializeField] float heartVFXDistance = 8f; // the broken heart VFX plays this far in front of the camera, over the lost heart
    [Header("Avatar")]
    [SerializeField] Image head;
    [SerializeField] Image face;
    [SerializeField] Color avatarColor;

    [Header("Food tokens")]
    public FoodToken[] foodCounters = new FoodToken[3];
    [SerializeField] GameObject foodObj;
    [SerializeField] float offsetX;
    public float tokenStayTime;
    public float tokenShowTime = 0.6f;
    Vector3 defaultTokenPos;
    Vector3 shownTokenPos;

    [Header("Card Count")]
    [SerializeField] TextMeshProUGUI cardCountText;
    [SerializeField] GameObject cardCountObj;

    [Header("Status effects")]
    [SerializeField] GameObject randomLaneIndicator;
    [SerializeField] GameObject mustPlaySpecialIndicator; // sits below the turn hint, so it hides together with it

    [Header("Turn hint")]
    [SerializeField] GameObject turnHint; // shown during the battle while it's this player's turn

    public void ShowTurnHint(bool show)
    {
        turnHint.SetActive(show);
    }

    /// <summary>
    /// Fits the backdrop to the name and lines the hearts up next to it, once, a frame after the start
    /// (the name is set in other Starts: nickname, lobby, bot). The opponent's UI starts hidden, so it waits until it's shown
    /// </summary>
    IEnumerator LayoutNameAndHearts()
    {
        yield return null;

        // a text that was never active isn't set up yet and measures 0 wide
        yield return new WaitUntil(() => playerName.isActiveAndEnabled);

        // the backdrop centers on the drawn text (auto-sized and aligned) and is as wide as it plus padding
        playerName.ForceMeshUpdate(true);
        Bounds bounds = playerName.textBounds;
        Transform uiRoot = nameBackground.parent;
        Vector3 center = uiRoot.InverseTransformPoint(playerName.rectTransform.TransformPoint(bounds.center));
        float width = Mathf.Abs(uiRoot.InverseTransformVector(playerName.rectTransform.TransformVector(bounds.size)).x);

        nameBackground.localPosition = new Vector3(center.x, nameBackground.localPosition.y, nameBackground.localPosition.z);
        nameBackground.sizeDelta = new Vector2(width + 2f * nameBackgroundPadding, nameBackground.sizeDelta.y);

        // the hearts go right of the player's name, left of the opponent's. The first heart is the last to be lost, so it sits
        // next to the name and the row is lost from the outer end
        float direction = player.isOpponent ? -1f : 1f;
        float nameEdge = center.x + direction * width / 2f;
        for (int i = 0; i < hearts.Count; i++)
        {
            Transform heart = hearts[i].transform;
            Vector3 position = uiRoot.InverseTransformPoint(heart.position);
            position.x = nameEdge + direction * (heartNameGap + heartSpacing * i);
            heart.position = uiRoot.TransformPoint(position);
        }
    }

    private void Start()
    {
        // getting reference for the player
        player = GetComponent<Player>();

        // Getting positions for food tokens UI positions
        defaultTokenPos = foodObj.transform.localPosition;
        shownTokenPos = (player.isOpponent) ? defaultTokenPos - new Vector3(offsetX, 0, 0) : defaultTokenPos + new Vector3(offsetX, 0, 0);

        SpawnHearts();
        if (HeartsAlwaysShown)
        {
            healthbarFade.enabled = false; // no fade in when shown
            healthbar.SetActive(true);
        }
        Refresh();
        StartCoroutine(LayoutNameAndHearts());
    }

    /// <summary>
    /// Copies the heart until there are as many as GameManager.startingHearts (LayoutNameAndHearts lines them up)
    /// </summary>
    void SpawnHearts()
    {
        hearts.Add(heartTemplate);
        for (int i = 1; i < GameManager.instance.startingHearts; i++) hearts.Add(Instantiate(heartTemplate, heartTemplate.transform.parent));
        foreach (PlayerHeart heart in hearts) heart.SetFull(true);
    }

    /// <summary>
    /// Fades the hearts in (restarting the fade), they stay until ReleaseHearts (end of arranging). While the name is hovered they just stay shown
    /// </summary>
    public void ShowHearts()
    {
        if (HeartsAlwaysShown) return;
        heartsHeld = true;
        healthbar.SetActive(false);
        healthbar.SetActive(true);
        if (nameHovered) healthbarFade.ShowInstantly();
    }

    /// <summary>
    /// Called by the name backdrop's EventTrigger: the hearts show and hide right away, no fade
    /// </summary>
    public void OnNameHover(bool hovered)
    {
        nameHovered = hovered;
        if (heartsHeld || HeartsAlwaysShown) return;
        healthbar.SetActive(hovered);
        if (hovered) healthbarFade.ShowInstantly();
    }

    /// <summary>
    /// Shows the hearts right away until the workshop (ReleaseHearts), blinking for a bit for the player who lost one
    /// </summary>
    public void HoldHearts(bool blink)
    {
        heartsHeld = true;
        healthbar.SetActive(true);
        if (healthbar.activeInHierarchy) healthbarFade.ShowInstantly();

        if (!blink) return;
        if (heartBlink != null) StopCoroutine(heartBlink);
        heartBlink = StartCoroutine(BlinkHearts());
    }

    IEnumerator BlinkHearts()
    {
        bool visible = true;
        for (float t = 0f; t < heartBlinkTime; t += heartBlinkInterval)
        {
            visible = !visible;
            foreach (PlayerHeart heart in hearts) heart.gameObject.SetActive(visible);
            yield return new WaitForSeconds(heartBlinkInterval);
        }
        foreach (PlayerHeart heart in hearts) heart.gameObject.SetActive(true);
        heartBlink = null;
    }

    /// <summary>
    /// The held hearts fade out (at the workshop and when arranging ends)
    /// </summary>
    public void ReleaseHearts()
    {
        if (!heartsHeld) return;
        heartsHeld = false;

        if (heartBlink != null) StopCoroutine(heartBlink);
        heartBlink = null;
        foreach (PlayerHeart heart in hearts) heart.gameObject.SetActive(true);

        if (HeartsAlwaysShown) return;
        if (healthbar.activeInHierarchy) healthbarFade.FadeOut();
        else healthbar.SetActive(false);
    }

    /// <summary>
    /// Updates the hearts (a heart that just got lost breaks) and the rest of the player UI
    /// </summary>
    public void Refresh()
    {
        // REFRESHING HEARTS
        // ==============
        // hearts are lost from the last one. Both players' hearts show until the workshop, the loser's blink
        for (int i = 0; i < hearts.Count; i++)
        {
            bool full = i < player.health;
            if (hearts[i].IsFull && !full)
            {
                HoldHearts(true);
                GameManager.instance.GetOpponentOfPlayer(player).playerUI.HoldHearts(false);
                HeartBreakEffect(hearts[i]);
            }
            hearts[i].SetFull(full);
        }

        // REFRESHING CARD COUNT
        if (cardCountObj != null)
        {
            // the opponent's count stays hidden while arranging
            cardCountObj.SetActive(GameManager.instance.currentState == GameState.PLACING && !player.isOpponent);
            cardCountText.text = player.cardsInHand.Count.ToString();
        }

        // REFRESHING STATUS EFFECTS
        if (randomLaneIndicator != null) randomLaneIndicator.SetActive(player.playsOnRandomLane);
        if (mustPlaySpecialIndicator != null) mustPlaySpecialIndicator.SetActive(player.mustPlaySpecial && player.GetSpecialInHand() != null);


        // REFRESHING STARS
        // ================
        starsObj.SetActive(player.currentStars > 0);

        // playing the animation if star value has changed
        //if (Convert.ToInt32(starsText.text) != player.currentStars) Animations.instance.PopAnim(starsObj, 0.3f, 0.45f);
        starsText.text = player.currentStars.ToString();
    } 

    /// <summary>
    /// Juice for losing a heart: the broken heart VFX plays over it (rising for the player, sinking for the opponent
    /// at the top of the screen) and the hearts shake. The VFX is in the world, hearts are only lost in battle when nothing covers it
    /// </summary>
    void HeartBreakEffect(PlayerHeart heart)
    {
        Vector3 screenPosition = heart.transform.position;
        screenPosition.z = heartVFXDistance;
        Vector3 worldPosition = Camera.main.ScreenToWorldPoint(screenPosition);
        ParticleManager.instance.SpawnVFX(worldPosition, player.isOpponent ? "BrokenHeartDownVFX" : "BrokenHeartVFX");
        Animations.instance.ShakeAnim(healthbar, shakeLenght, shakeIntensity);
    }

    /// <summary>
    /// Add (or reduce) food tokens on the player
    /// </summary>
    /// <param name="type"></param>
    /// <param name="amount"></param>
    public void AddRandomFoodToken(bool showing = false)
    {
        // playing soundeffect
        AudioManager.instance.PlaySFX("GainResourceSFX");

        FoodType type = (FoodType)GameRandom.Range(0, Enum.GetNames(typeof(FoodType)).Length);
        player.food[(int)type]++;
        StartCoroutine(TokenUpdateAnim(type, showing));
    }
    public IEnumerator ShowTokens(bool show, bool instant = false)
    {
        Vector3 startingPosition = foodObj.transform.localPosition;
        Vector3 targetPosition = (show) ? shownTokenPos : defaultTokenPos;
        if (instant)
        {
            foodObj.transform.localPosition = targetPosition;
            yield break;
        }
        float t = 0;
        float timeAppearing = tokenShowTime;

        while (t < timeAppearing)
        {
            t += Time.deltaTime;
            float clampedT = t / timeAppearing;
            float coolT = (show) ? 1 - (1 - clampedT) * (1 - clampedT) : clampedT * clampedT; 

            foodObj.transform.localPosition = Vector3.Lerp(startingPosition, targetPosition, coolT);

            yield return null;
        }

        // snapping to correct position
        foodObj.transform.localPosition = targetPosition;
    }
    IEnumerator TokenUpdateAnim(FoodType type, bool showing)
    {
        if (showing) yield return StartCoroutine(ShowTokens(true));
        foodCounters[(int)type].RefreshToken(true);

        yield return new WaitForSeconds(tokenStayTime);
        if (showing) yield return StartCoroutine(ShowTokens(false));
    }
}

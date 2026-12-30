using GameKit.Dependencies.Utilities;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class D6 : MonoBehaviour
{
    [Header("refs")]
    [SerializeField] Unit unit;
    [SerializeField] Image sprite;
    [SerializeField] Sprite[] diceFaces;

    [Header("rolling")]
    bool rolling = false;
    int diceValue = 1;
    [SerializeField] float rollingTime;
    [SerializeField] float botStopTime = 1.6f; // the bot stops its die after rolling this long
    [SerializeField] float pauseAfterRolling;
    [SerializeField] float diceIntervals;
    [SerializeField] float rollDistance;
    [SerializeField] float rotationSpeed;
    [HideInInspector] public bool clickable;
    static readonly List<D6> rollingDice = new List<D6>(); // dice waiting for a click (or the online opponent's StopDice), oldest first

    [Header("juice")]
    [SerializeField] float hopHeight = 22f; // how high the die bounces while rolling
    [SerializeField] float hopsPerSecond = 3.5f;
    [SerializeField] float groundSquash = 0.18f; // squash every time the die touches the ground while rolling
    [SerializeField] float faceChangePunch = 0.15f; // little scale punch every time the face changes
    [SerializeField] float landSquash = 0.3f;
    [SerializeField] float landSquashTime = 0.35f;
    [SerializeField] float sixLandMultiplier = 1.6f; // rolling a 6 lands harder
    [SerializeField] float oneShakeIntensity = 8f;
    [SerializeField] float oneShakeTime = 0.35f;
    [Header("result")]
    [SerializeField] TMPro.TextMeshProUGUI resultText; // the rolled number pops up over the die
    [SerializeField] float resultPopScale = 1.8f; // starts this big and shrinks into place
    [SerializeField] float resultPopTime = 0.2f;
    [SerializeField] float resultRise = 50f; // then floats up this much while fading out
    [SerializeField] float resultStayTime = 0.9f;
    [SerializeField] UIParticleBurst starBurst; // stars fly out of the die when it lands
    [SerializeField] float burstIntensity = 0.5f; // part of the full burst (20 stars)
    [SerializeField] float sixBurstIntensity = 1.6f; // more stars on a 6
    [SerializeField] float oneBurstIntensity = 0.5f; // fewer on a 1
    [SerializeField] float powerAddDelay = 0.6f; // the result goes to the power counter this long after landing
    [Header("fading away after the roll")]
    [SerializeField] float fadeStayTime = 1f; // stays this long after landing
    [SerializeField] float fadeTime = 1.5f;
    [SerializeField] float quickFadeTime = 0.15f; // when the clash starts before the slow fade is done
    Vector3 restScale;
    Vector2 spriteRestPos;
    float rollTime;
    float facePunch;

    private void Start()
    {
        sprite.color = unit.card.player.playerColor;
    }

    private void OnDisable()
    {
        // disabled or destroyed mid roll (also the Board being reloaded)
        rollingDice.Remove(this);
        rolling = false;
    }
    /// <summary>
    /// waitForInput: the die waits for a click (bot: stops by itself, online opponent: StopDice command).
    /// Without it the die keeps rolling until Stop is called (dice after the first one stop one by one).
    /// baseRoll above 0: the card's base power roll, lands on this result (rolled beforehand) and adds it as base power
    /// </summary>
    public IEnumerator RollAnimation(bool waitForInput = true, int baseRoll = 0)
    {
        Vector3 diceStartingPos = transform.position;
        Vector3 diceTargetPos = new Vector3(diceStartingPos.x, diceStartingPos.y + rollDistance, diceStartingPos.z);
        // the base power die can be rolling already (it comes out with the unit)
        StartRolling();

        // stopped from outside (Stop)
        if (!waitForInput)
        {
            while (rolling) yield return null;
        }
        // automatically stop the die after some time if its AI (only the final roll counts, so timing doesn't matter)
        else if (unit.card.player.isAI)
        {
            yield return new WaitForSeconds(botStopTime);
            rolling = false;
        }
        // wait for input if it is player (online opponent: until their StopDice command comes)
        else
        {
            rollingDice.Add(this);
            while (rolling)
            {
                yield return null;
            }
        }

        /*
        // Floating up
        float t = 0;
        while (t < rollingTime)
        {
            t += Time.deltaTime;
            float actualT = t / rollingTime;
            float coolT = actualT * actualT;

            transform.position = Vector3.Lerp(diceStartingPos, diceTargetPos, coolT);
            yield return null;
        }
        // Floating down
        t = 0;
        while (t < rollingTime)
        {
            t += Time.deltaTime;
            float actualT = t / rollingTime;
            float coolT = 1 - (1 - actualT) * (1 - actualT);

            transform.position = Vector3.Lerp(diceTargetPos, diceStartingPos, coolT);
            yield return null;
        }*/

        // changing dice value again to prevent player from clicking at the correct value
        // this is the only roll that counts, so it comes from GameRandom (same result for both players online)
        diceValue = ChangeDiceValue((baseRoll > 0) ? baseRoll : GameRandom.Range(1, 7));

        // snapping to correct position, rotation and scale
        transform.position = diceStartingPos;
        sprite.transform.localRotation = Quaternion.identity;
        sprite.rectTransform.anchoredPosition = spriteRestPos;
        sprite.rectTransform.localScale = Vector3.one;
        transform.localScale = restScale;

        // landing thud, harder on a 6, with a shake on a 1
        float landAmount = (GetDiceValue() == 6) ? landSquash * sixLandMultiplier : landSquash;
        StartCoroutine(Animations.instance.SquashStretch(transform, restScale, landAmount, landSquashTime));

        if (GetDiceValue() == 1) Animations.instance.ShakeAnim(sprite.gameObject, oneShakeIntensity, oneShakeTime);

        // playing sound effect
        string sfxName = "DiceRollSFX";

        if (GetDiceValue() == 1) sfxName = "NegativeSFX";
        //else if (GetDiceValue() == 6) sfxName = "sixRollSFX";
        AudioManager.instance.PlaySFX(sfxName);
        ShowResult(GetDiceValue());

        // adding rolled power a moment after landing, like a sticker bonus (base roll: base power, no green outline. Power-up: green outline)
        yield return new WaitForSeconds(powerAddDelay);
        yield return unit.PowerDip();
        if (baseRoll > 0) unit.card.AddBasePower(GetDiceValue(), true);
        else unit.card.GainPower(GetDiceValue());

        // little pause after rolling
        yield return new WaitForSeconds(pauseAfterRolling);

        // triggering event
        GameManager.instance.BroadcastOnDiceRolled(unit.card, GetDiceValue());
    }

    /// <summary>
    /// The die starts rolling just for show: nothing stops it until RollAnimation (does nothing if it's rolling already)
    /// </summary>
    public void StartRolling()
    {
        if (rolling) return;

        restScale = transform.localScale;
        spriteRestPos = sprite.rectTransform.anchoredPosition;
        rollTime = 0f;
        facePunch = 0f;
        rolling = true;
        PutResultBack();

        // randomly picking dice values while it is rolling
        StartCoroutine(RandomizeDiceValue());
    }

    /// <summary>
    /// Landed: the number pops up over the die and stars fly out of it
    /// </summary>
    void ShowResult(int value)
    {
        if (starBurst != null)
        {
            float intensity = (value == 6) ? sixBurstIntensity : (value == 1) ? oneBurstIntensity : 1f;
            UIParticleBurst burst = UIParticleBurst.Spawn(starBurst, transform.position, transform.parent, burstIntensity * intensity);
            burst.transform.localScale = restScale; // the die's canvas is in world units, the burst is in pixels like the die
        }
        if (resultText != null) StartCoroutine(ResultPop(value));
    }

    IEnumerator ResultPop(int value)
    {
        RectTransform rect = resultText.rectTransform;
        // saved once, a quick fade can stop the pop halfway up
        if (!resultRestSaved) { resultRestPos = rect.anchoredPosition; resultRestSaved = true; }
        Vector2 restPos = resultRestPos;
        rect.anchoredPosition = restPos;
        resultText.text = value.ToString();
        resultText.alpha = 1f;
        resultText.gameObject.SetActive(true);
        // out from under the die while it shows, so it stays after the die fades away
        rect.SetParent(transform.parent, true);
        rect.SetAsLastSibling();
        Vector3 startPos = rect.localPosition;
        Vector3 riseDirection = transform.localRotation * Vector3.up * transform.localScale.y;

        // pops in big and shrinks into place
        float t = 0;
        while (t < resultPopTime)
        {
            t += Time.deltaTime;
            float coolT = 1 - Mathf.Pow(1 - Mathf.Clamp01(t / resultPopTime), 3);
            rect.localScale = restScale * Mathf.Lerp(resultPopScale, 1f, coolT);
            yield return null;
        }
        rect.localScale = restScale;

        // floats up and fades out
        t = 0;
        while (t < resultStayTime)
        {
            t += Time.deltaTime;
            float clampedT = Mathf.Clamp01(t / resultStayTime);
            rect.localPosition = startPos + riseDirection * resultRise * (1 - Mathf.Pow(1 - clampedT, 2));
            resultText.alpha = 1 - Mathf.Clamp01((clampedT - 0.7f) / 0.3f);
            yield return null;
        }
        PutResultBack();
    }

    /// <summary>
    /// The number goes back under the die, hidden
    /// </summary>
    void PutResultBack()
    {
        if (resultText == null || !resultRestSaved) return;
        RectTransform rect = resultText.rectTransform;
        resultText.gameObject.SetActive(false);
        rect.SetParent(transform, false);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
        rect.anchoredPosition = resultRestPos;
    }

    Vector2 resultRestPos;
    bool resultRestSaved;

    private void Update()
    {
        DiceInput();
        AnimateRolling();
    }

    /// <summary>
    /// Makes the die bounce around while rolling, squashing a little every time it hits the ground
    /// </summary>
    void AnimateRolling()
    {
        if (!rolling) return;

        rollTime += Time.deltaTime;
        float hop = Mathf.Abs(Mathf.Sin(rollTime * hopsPerSecond * Mathf.PI));
        sprite.rectTransform.anchoredPosition = spriteRestPos + new Vector2(0f, hop * hopHeight);

        // squash is strongest right when the die touches the ground
        float contact = Mathf.Pow(1 - hop, 6);
        Animations.instance.SetSquash(transform, restScale, contact * groundSquash);

        // face change punch dying down
        facePunch *= Mathf.Exp(-12f * Time.deltaTime);
        sprite.rectTransform.localScale = Vector3.one * (1 + facePunch);
    }

    // Dice stop rolling when player clicks anywhere
    void DiceInput()
    {
        Player owner = unit.card.player;
        if (!Input.GetButtonDown("Fire1") || owner != GameManager.instance.player) return;

        // the oldest rolling die handles the click for all of the player's dice
        if (rollingDice.Find(die => die.unit.card.player == owner) == this) StopLocalDice();
    }

    /// <summary>
    /// The local player's rolling dice stop (a click, or the timer ran out), online the other game gets it too
    /// </summary>
    public static void StopLocalDice()
    {
        Player owner = GameManager.instance.player;
        int count = CountRolling(owner);
        if (count == 0) return;

        StopDice(owner, count);
        if (!GameManager.instance.playerConfig.offlineMatch) MatchNetwork.instance.SendStopDice(count);
    }

    /// <summary>
    /// Player's dice that are rolling and waiting to be stopped
    /// </summary>
    public static int CountRolling(Player owner)
    {
        return rollingDice.FindAll(die => die.unit.card.player == owner).Count;
    }

    /// <summary>
    /// Stops the player's oldest rolling dice (online the opponent's dice stop when their command comes)
    /// </summary>
    public static void StopDice(Player owner, int count)
    {
        foreach (D6 die in rollingDice.FindAll(die => die.unit.card.player == owner))
        {
            if (count-- <= 0) break;
            die.rolling = false;
            rollingDice.Remove(die);
        }
    }

    /// <summary>
    /// Stops a die that was rolled without waiting for input
    /// </summary>
    public void Stop()
    {
        rolling = false;
    }

    void RotateDice()
    {
        if (!rolling) return;
        RectTransform rect = sprite.GetComponent<RectTransform>();

        float rotationThisFrame =rotationSpeed * Time.deltaTime;
        rect.Rotate(0f, 0f, -rotationThisFrame); 
    }

    void FixedUpdate()
    {
        RotateDice();
    }

    /// <summary>
    /// Changes dice value every now and then
    /// </summary>
    /// <returns></returns>
    IEnumerator RandomizeDiceValue()
    {
        while (rolling)
        {
            // just for show, how many faces flash by depends on timing
            diceValue = ChangeDiceValue(Random.Range(1, 7));
            facePunch = faceChangePunch;
            yield return new WaitForSeconds(diceIntervals);
        }
    }

    int ChangeDiceValue(int newDiceValue)
    {
        sprite.sprite = diceFaces[newDiceValue - 1];

        return newDiceValue;
    }

    public int GetDiceValue()
    {
        return diceValue;
    }

    /// <summary>
    /// Deactivating die's object
    /// </summary>
    public void DisableDie()
    {
        // the landing squash might still be playing, so the die has to come back in the resting state
        if (restScale != Vector3.zero) transform.localScale = restScale;
        PutResultBack(); // a quick fade can stop the number halfway
        gameObject.SetActive(false);
    }

    /// <summary>
    /// After the roll: the die stays for a bit, slowly fades away and turns off
    /// </summary>
    public IEnumerator FadeAway()
    {
        yield return new WaitForSeconds(fadeStayTime);

        CanvasGroup group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();

        float t = 0;
        while (t < fadeTime)
        {
            t += Time.deltaTime;
            group.alpha = 1 - Mathf.Clamp01(t / fadeTime);
            yield return null;
        }

        DisableDie();
        group.alpha = 1; // back to normal for the next roll
    }

    /// <summary>
    /// The clash starts: the die fades out quickly from where its slow fade is, before the unit starts moving
    /// </summary>
    public IEnumerator QuickFade()
    {
        StopAllCoroutines(); // the slow FadeAway
        CanvasGroup group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();

        float startAlpha = group.alpha;
        float t = 0;
        while (t < quickFadeTime && !Animations.instance.Skipping)
        {
            t += Time.deltaTime;
            group.alpha = startAlpha * (1 - Mathf.Clamp01(t / quickFadeTime));
            yield return null;
        }

        DisableDie();
        group.alpha = 1; // back to normal for the next roll
    }

    /*
     * // ================== MOUSE INPUT =====================
     * 
    void ManualRoll()
    {
        if (!clickable) return;

        glow.SetActive(false);
        StartCoroutine(powerCounter.RollDicePower());
    }

    void OnHover(bool mouseOver)
    {
        if (!clickable) return;

        glow.SetActive(mouseOver);
    }

    
    public void OnPointerEnter(PointerEventData eventData)
    {
        OnHover(true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        OnHover(false);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        ManualRoll();
    }*/
}

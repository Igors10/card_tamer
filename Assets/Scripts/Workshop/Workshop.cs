using System.Collections;
using System.Collections.Generic;
using System.IO;
using TMPro;
using Unity.VisualScripting;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.UI;

public class Workshop : MonoBehaviour
{
    [Header("starting")]
    bool startingSequence;
    [SerializeField] TextMeshProUGUI startingMinionCounter;

    [Header("creating cards")]
    [SerializeField] GameObject cardCreationUI;
    [SerializeField] GameObject abilitySelectUI;
    [SerializeField] GameObject canvasUI;
    [SerializeField] WorkshopOption[] abilityOption = new WorkshopOption[2];
    public WorkshopDraft draft; // starting cards are picked in turns, then drawn
    [SerializeField] TMP_InputField nameInput;
    [HideInInspector] public Sticker chosenAbility; // base sticker of the new card
    Sticker chosenSticker; // sticker bought in the shop, waiting for a card
    public bool ChoosingStickerCard { get; private set; } // player has to click a card in hand
    [HideInInspector] public Color chosenSecondColor;
    public DrawingTool drawingCanvas;
    [SerializeField] Sprite placeholderSprite;

    [Header("drawing, then naming")]
    [SerializeField] GameObject[] drawStepObjects; // canvas + tools, shown while drawing
    [SerializeField] GameObject[] nameStepObjects; // card + name input + gallery toggle, shown while naming
    [SerializeField] Card drawingCard; // big card with the chosen sticker and the drawing as its art, the name input sits on its name
    [SerializeField] Ability stickerReminder; // chosen sticker shown below the drawing canvas
    [SerializeField] string nextButtonText = "Next";
    [SerializeField] string createButtonText = "Create card";
    [SerializeField] string doneDrawingText = "Done";
    bool namingStep;

    /// <summary>
    /// Drawing and naming a new card (the hand is hidden meanwhile)
    /// </summary>
    public bool MakingCard => canvasUI.activeInHierarchy;

    /// <summary>
    /// Hand is hidden in the whole workshop (the shop shows the cards in its slots), it's only there during the round
    /// </summary>
    public bool HandHidden => MakingCard || draft.HidesHand || GameManager.instance.currentState == GameState.BUYING;

    /// <summary>
    /// The card making screen is used: starting cards, or a card bought in the shop
    /// </summary>
    bool DraftScreen => startingSequence || draft.MakingShopCard;

    [Header("refs")]
    Player player;
    CardGenerator generator;
    [SerializeField] float stickerHeight = 66f; // strip size of the sticker reminder and sticker choice sticker
    [SerializeField] float stickerFontSize = 28f;
    [SerializeField] GameObject stickerChoiceUI; // "choose a card to attach the sticker to" with the bought sticker above it
    [SerializeField] Ability stickerChoiceSticker;
    [SerializeField] Toggle saveToGalleryToggle; // drawing is saved when the card is created. Editor saves into the project gallery, builds into the player's save folder
    [SerializeField] GameObject randomPresetButton;
    [SerializeField] UnitPresetList galleryList;
    UnitPreset loadedGalleryPreset;
    HashSet<UnitPreset> usedGalleryPresets = new HashSet<UnitPreset>(); // drawings already made into cards this game
    [SerializeField] GameObject createButton;
    [SerializeField] AutoFade createdCardPresenter;
    [SerializeField] Card cardPresenterPreviewCard;
    [SerializeField] GameObject missingNameText;
    [SerializeField] GameObject workshopHintObj;
    [SerializeField] TextMeshProUGUI workshopHintText;
    [SerializeField] GameObject colorSelectUI;
    CanvasGroup colorSelectGroup;

    [Header("workshop animation")]
    [SerializeField] GameObject background;
    [SerializeField] GameObject[] bgItems;
    [SerializeField] Transform[] bgItemPositions;
    Vector3[] bgItemStartingPositions = new Vector3[3];
    Vector3[] bgItemWorkshopPositions = new Vector3[3];
    [SerializeField] GameObject title;
    [SerializeField] float slideInTime = 0.45f; // background speeds up while sliding in
    [SerializeField] float slideOutTime = 0.35f;
    [SerializeField] float propStagger = 0.07f; // delay between each prop starting to move
    [SerializeField] float propMoveTime = 0.4f;
    [SerializeField] Vector3 hintHiddenOffset = new Vector3(0, 300f, 0); // hint slides in from above the screen
    Vector3 titleRestScale;
    Vector3 hintRestPos;

    [Header("color select")]
    [SerializeField] GameObject pencil;

    private void Start()
    {
        player = GameManager.instance.player;
        generator = GameManager.instance.cardGenerator;

        // passing workshop reference to card options
        for (int a = 0; a < abilityOption.Length; a++)
        {
            abilityOption[a].workshop = this;
        }

        // getting starting bg items positions
        for (int a = 0; a < bgItems.Length;  a++)
        {
            bgItemStartingPositions[a] = bgItems[a].transform.localPosition;
            bgItemWorkshopPositions[a] = bgItemPositions[a].transform.localPosition;
        }
        titleRestScale = title.transform.localScale;
        hintRestPos = workshopHintObj.transform.localPosition;

        // online the colors were picked in the lobby, the workshop starts with making cards (see PlayWelcomeDialogue)
        if (GameManager.instance.playerConfig.offlineMatch) WorkshopColorSelect();
        else colorSelectUI.SetActive(false);
    }

    /// <summary>
    /// Workshop slides in and then the props appear one after another,
    /// or the props leave in reverse order and then the workshop slides out
    /// </summary>
    public IEnumerator WorkshopAnim(bool isAppearing, bool moveBackground = true)
    {
        if (isAppearing) yield return Appear(moveBackground, BgHiddenPos);
        else yield return Disappear(moveBackground, BgHiddenPos);
    }

    Vector3 BgHiddenPos => new Vector3(0, -Camera.main.pixelHeight - 200f, 0);

    /// <summary>
    /// Workshop is there or gone right away, everything ends up where Appear / Disappear leave it (used under the loading fog)
    /// </summary>
    public void SetShownInstantly(bool shown)
    {
        for (int i = 0; i < bgItems.Length; i++) bgItems[i].transform.localPosition = shown ? bgItemWorkshopPositions[i] : bgItemStartingPositions[i];
        background.transform.localPosition = shown ? Vector3.zero : BgHiddenPos;
        workshopHintObj.SetActive(shown);
        workshopHintObj.transform.localPosition = hintRestPos;
        title.transform.localScale = titleRestScale;
        gameObject.SetActive(shown);
    }

    IEnumerator Appear(bool moveBackground, Vector3 bgHiddenPos)
    {
        // when the background doesn't move (starting sequence) title and hint are already on the screen
        bool popTitleAndHint = moveBackground;

        // hiding props before they come in
        for (int i = 0; i < bgItems.Length; i++) bgItems[i].transform.localPosition = bgItemStartingPositions[i];
        workshopHintObj.SetActive(true);
        if (popTitleAndHint)
        {
            title.transform.localScale = Vector3.zero;
            workshopHintObj.transform.localPosition = hintRestPos + hintHiddenOffset;
        }

        // background slides in, speeding up
        if (moveBackground) yield return SlideBackground(bgHiddenPos, Vector3.zero, slideInTime);

        // props come in one after another: title, decor, hint
        int order = 0;
        if (popTitleAndHint) StartCoroutine(ScaleProp(title.transform, Vector3.zero, titleRestScale, propStagger * order++));
        for (int i = 0; i < bgItems.Length; i++)
        {
            StartCoroutine(MoveProp(bgItems[i].transform, bgItemStartingPositions[i], bgItemWorkshopPositions[i], propStagger * order++));
        }
        if (popTitleAndHint) StartCoroutine(MoveProp(workshopHintObj.transform, hintRestPos + hintHiddenOffset, hintRestPos, propStagger * order++));
    }

    IEnumerator Disappear(bool moveBackground, Vector3 bgHiddenPos)
    {
        // props leave in reverse order: hint, decor, title
        int order = 0;
        StartCoroutine(MoveProp(workshopHintObj.transform, hintRestPos, hintRestPos + hintHiddenOffset, propStagger * order++));
        for (int i = bgItems.Length - 1; i >= 0; i--)
        {
            StartCoroutine(MoveProp(bgItems[i].transform, bgItemWorkshopPositions[i], bgItemStartingPositions[i], propStagger * order++));
        }
        StartCoroutine(ScaleProp(title.transform, titleRestScale, Vector3.zero, propStagger * order++));

        // waiting until the last prop is gone
        yield return new WaitForSeconds(propStagger * (order - 1) + propMoveTime);

        // background slides out, speeding up
        if (moveBackground) yield return SlideBackground(Vector3.zero, bgHiddenPos, slideOutTime);

        // putting title and hint back in place for the next time
        workshopHintObj.SetActive(false);
        workshopHintObj.transform.localPosition = hintRestPos;
        title.transform.localScale = titleRestScale;

        gameObject.SetActive(false);
    }

    IEnumerator SlideBackground(Vector3 from, Vector3 to, float time)
    {
        float t = 0;
        while (t < time)
        {
            t += Time.deltaTime;
            float clampedT = Mathf.Clamp01(t / time);
            float coolT = clampedT * clampedT;
            background.transform.localPosition = Vector3.Lerp(from, to, coolT);
            yield return null;
        }
        background.transform.localPosition = to;
    }

    IEnumerator MoveProp(Transform prop, Vector3 from, Vector3 to, float delay)
    {
        prop.localPosition = from;
        if (delay > 0) yield return new WaitForSeconds(delay);

        float t = 0;
        while (t < propMoveTime)
        {
            t += Time.deltaTime;
            float clampedT = Mathf.Clamp01(t / propMoveTime);
            float coolT = 1 - (1 - clampedT) * (1 - clampedT);
            prop.localPosition = Vector3.Lerp(from, to, coolT);
            yield return null;
        }
        prop.localPosition = to;
    }

    IEnumerator ScaleProp(Transform prop, Vector3 from, Vector3 to, float delay)
    {
        if (delay > 0) yield return new WaitForSeconds(delay);

        float t = 0;
        while (t < propMoveTime)
        {
            t += Time.deltaTime;
            float clampedT = Mathf.Clamp01(t / propMoveTime);
            float coolT = 1 - (1 - clampedT) * (1 - clampedT);
            prop.localScale = Vector3.Lerp(from, to, coolT);
            yield return null;
        }
        prop.localScale = to;
    }

    public void LaunchStartingSequence()
    {
        // getting secondary color (lighter version of the main color, used by the marker)
        chosenSecondColor = Colors.instance.GetLightenColor(player.playerColor);

        // enabling correct workshop visuals
        colorSelectUI.SetActive(false);
        GameManager.instance.managerUI.EnableWorkshop(true, false);

        // both players pick empty cards in turns (the bot makes its hand from its picks), then draw on them
        startingSequence = true;
        GameManager.instance.gameStateUI[(int)GameState.BUYING].SetActive(false);
        GameManager.instance.readyButton.gameObject.SetActive(false);
        cardCreationUI.SetActive(true);
        abilitySelectUI.SetActive(false);
        canvasUI.SetActive(false);
        startingMinionCounter.gameObject.SetActive(false);
        draft.StartDraft(this);

        // Rat explaining the abilities
        if (RatSmart.instance.abilitiesExplained == false && GameData.FirstTimePlaying)
        {
            StartCoroutine(RatSmart.instance.PlayDialogue("AbilityExplainDial"));
            RatSmart.instance.abilitiesExplained = true;
        }
    }

    /// <summary>
    /// Ready pressed: the starting cards drawn in the draft go to the hand (does nothing outside the starting sequence).
    /// True = the press only moved the quick start on to the stickers, it isn't a Ready
    /// </summary>
    public bool DraftReadyPressed()
    {
        // card bought in the shop: the first press brings up the stickers, the second one puts the card in the hand and goes back to the shop
        if (draft.MakingShopCard)
        {
            if (!draft.HasCardsToGive || draft.TryStartStickerStep()) return true;

            draft.GiveCards();
            cardCreationUI.SetActive(false);
            ReturnToShop(); // the new card shows up in its slot
            return true;
        }

        if (!startingSequence || !draft.HasCardsToGive) return false;
        if (draft.TryStartStickerStep()) return true;

        draft.GiveCards();
        startingSequence = false;
        cardCreationUI.SetActive(false);
        return false;
    }

    /// <summary>
    /// Debug: skips color select and card making, both players get random starting cards (the player keeps the last picked color)
    /// </summary>
    public void DebugSkipStartingSequence()
    {
        colorSelectUI.SetActive(false);
        startingMinionCounter.gameObject.SetActive(false);

        // last picked color, the bot never has the same one
        List<Color> colors = GameManager.instance.cardDatabase.allPlayerColors;
        player.playerColor = colors[GameData.GetColorIndex(colors.Count)];
        player.powerCounter.RefreshColor();
        Player opponent = GameManager.instance.opponent;
        if (opponent.isAI && opponent.playerColor == player.playerColor) opponent.AIplayer.PickColor();

        // random premade cards, like when the canvas is left empty
        for (int i = 0; i < GameManager.instance.startingCardAmount; i++)
        {
            UnitPreset preset = GameManager.instance.cardDatabase.GetRandomBasicPreset();
            CreatureObj cardData = generator.ConstructNewCard(preset.unitName, preset.sprite, generator.PickRandomSticker("basic"), Colors.instance.GetDarkenColor(player.playerColor));
            generator.CreateCard(cardData, player);
        }
        if (opponent.isAI) opponent.AIplayer.CreateAIStartingHand();
    }

    public void ChangeHint(string newHintText)
    {
        workshopHintText.text = newHintText;
    }

    /// <summary>
    /// Welcoming message from Rat Smart, called once the "Workshop" intro text is gone.
    /// Online there's no color select here, making cards starts after it (or right away)
    /// </summary>
    public void PlayWelcomeDialogue()
    {
        if (GameData.FirstTimePlaying)
        {
            StartCoroutine(WelcomeDialogue());
        }
        else if (!GameManager.instance.playerConfig.offlineMatch) LaunchStartingSequence();
    }

    IEnumerator WelcomeDialogue()
    {
        yield return RatSmart.instance.PlayDialogue("WelcomeDial");

        // color can be picked only after the rat is done talking
        if (GameManager.instance.playerConfig.offlineMatch) EnableColorSelect(true);
        else LaunchStartingSequence();
    }

    /// <summary>
    /// Blocks clicking and hovering the pencils
    /// </summary>
    void EnableColorSelect(bool enable)
    {
        if (colorSelectGroup == null)
        {
            colorSelectGroup = colorSelectUI.GetComponent<CanvasGroup>();
            if (colorSelectGroup == null) colorSelectGroup = colorSelectUI.AddComponent<CanvasGroup>();
        }

        colorSelectGroup.interactable = enable;
        colorSelectGroup.blocksRaycasts = enable;
    }

    public void WorkshopColorSelect()
    {
        colorSelectUI.SetActive(true);

        // first time players have to listen to the welcome dialogue before picking (unlocked in WelcomeDialogue)
        EnableColorSelect(!GameData.FirstTimePlaying);
        workshopHintText.text = "Pick a color you like!";
    }

    /// <summary>
    /// Shop slot bought: the card making screen with one empty card, then 3 stickers to pick from
    /// (basic: the attack sticker + 2 random ones, special: 3 random special stickers)
    /// </summary>
    public void StartShopCard(bool special)
    {
        GameManager.instance.gameStateUI[(int)GameState.BUYING].SetActive(false);
        GameManager.instance.readyButton.gameObject.SetActive(false);

        cardCreationUI.SetActive(true);
        abilitySelectUI.SetActive(false);
        canvasUI.SetActive(false);
        startingMinionCounter.gameObject.SetActive(false);
        draft.StartShopCard(this, special);
    }

    public void AbilityOptions(bool drawSpecial = false)
    {
        // disabling shop UI
        GameManager.instance.gameStateUI[(int)GameState.BUYING].SetActive(false);
        GameManager.instance.readyButton.gameObject.SetActive(false);

        // enabling card choice buttons
        cardCreationUI.SetActive(true);
        EnableAbilityOptions(true);

        // writing the correct hint text
        workshopHintText.text = "Choose a card to draw on";

        
        // empty cards to pick from, each with a base sticker, special or basic
        string listName = (drawSpecial) ? "special" : "basic";
        List<AbilityObj> pickedAbilities = new List<AbilityObj>();
        for (int a = 0; a < abilityOption.Length; a++)
        {
            // basic cards: first option is always the default sticker (power-up on attack)
            if (!drawSpecial && a == 0)
            {
                Sticker defaultSticker = generator.PickRandomSticker("default");
                pickedAbilities.Add(defaultSticker.ability);
                abilityOption[a].Show(defaultSticker, player, chosenSecondColor);
                continue;
            }

            // trying to give different options (only repeats if there are not enough stickers)
            Sticker stickerToAssign = generator.PickRandomSticker(listName);
            for (int tries = 0; tries < 20 && pickedAbilities.Contains(stickerToAssign.ability); tries++) stickerToAssign = generator.PickRandomSticker(listName);
            pickedAbilities.Add(stickerToAssign.ability);

            abilityOption[a].Show(stickerToAssign, player, chosenSecondColor);
        }

        // Rat explaining the abilities
        if (RatSmart.instance.abilitiesExplained == false && GameData.FirstTimePlaying)
        {
            StartCoroutine(RatSmart.instance.PlayDialogue("AbilityExplainDial"));
            RatSmart.instance.abilitiesExplained = true;
        }
    }

    // ====================
    // Stickers
    // ====================

    void ShowSticker(Ability stickerUI, Sticker sticker)
    {
        stickerUI.InitSticker(sticker);
        stickerUI.SetSize(stickerHeight, stickerFontSize);
    }

    /// <summary>
    /// Shop sticker bought: the shop hides, the hand comes up and the cards that still have room for a sticker glow
    /// </summary>
    public void ChooseCardForSticker(Sticker boughtSticker)
    {
        GameManager.instance.gameStateUI[(int)GameState.BUYING].SetActive(false);
        GameManager.instance.readyButton.gameObject.SetActive(false);

        chosenSticker = boughtSticker;
        AudioManager.instance.PlaySFX("ShopStarSFX");
        ChoosingStickerCard = true;
        workshopHintText.text = "Click a card to put the sticker on";
        stickerChoiceUI.SetActive(true);
        ShowSticker(stickerChoiceSticker, boughtSticker);
        foreach (Card card in player.cardsInHand) card.CardGlow(card.cardData.CanAddSticker);
    }

    /// <summary>
    /// A sticker is waiting and this hand card can take it
    /// </summary>
    public bool IsStickerOption(Card card) => ChoosingStickerCard && card.player == player
        && player.cardsInHand.Contains(card) && card.cardData.CanAddSticker;

    /// <summary>
    /// Card in hand was clicked: gets the chosen sticker if one is waiting
    /// </summary>
    public void TryPutSticker(Card card)
    {
        if (!IsStickerOption(card)) return;

        ChoosingStickerCard = false;
        stickerChoiceUI.SetActive(false);
        foreach (Card handCard in player.cardsInHand) handCard.HighlightCard(false);

        // online the other game puts the same sticker on the same card
        if (!GameManager.instance.playerConfig.offlineMatch) MatchNetwork.instance.SendAddSticker(player.cardsInHand.IndexOf(card), chosenSticker);
        card.AddSticker(chosenSticker);
        AudioManager.instance.PlaySFX("CardPlaySFX");

        // showing the card with its new sticker, then back to the shop
        PresentNewCard(card.cardData);
        ReturnToShop();
    }

    void ReturnToShop()
    {
        GameManager.instance.readyButton.gameObject.SetActive(true);
        GameManager.instance.readyButton.buttonText.text = "Ready";
        GameManager.instance.gameStateUI[(int)GameState.BUYING].SetActive(true);
        workshopHintText.text = "Create new cards!";
    }

    void EnableAbilityOptions(bool isEnable)
    {
        abilitySelectUI.SetActive(isEnable);
        canvasUI.SetActive(false);
    }

    void EnableDrawingCanvas()
    {
        // enalbing the drawing canvas gameObject
        canvasUI.SetActive(true);

        ShowCreationStep(false);
        ShowSticker(stickerReminder, chosenAbility);
        missingNameText.SetActive(false);

        // resetting name input field
        nameInput.text = "";

        // new drawings are saved by default
        saveToGalleryToggle.isOn = true;

        // nothing loaded from the gallery yet, the button is only shown when there's an unused drawing
        loadedGalleryPreset = null;
        randomPresetButton.SetActive(CanvasGalleryOptions().Count > 0);

        // Rat explaining the drawing
        if (RatSmart.instance.drawingExplained == false && GameData.FirstTimePlaying)
        {
            StartCoroutine(RatSmart.instance.PlayDialogue("DrawingExplainDial"));
            RatSmart.instance.drawingExplained = true;
        }
    }

    /// <summary>
    /// Drawing step: the big canvas. Naming step: the card with the drawing as its art and the name input on it
    /// </summary>
    void ShowCreationStep(bool naming)
    {
        namingStep = naming;
        foreach (GameObject obj in drawStepObjects) obj.SetActive(!naming);
        foreach (GameObject obj in nameStepObjects) obj.SetActive(naming);
        createButton.GetComponent<ReadyButton>().buttonText.text = naming ? createButtonText : (DraftScreen ? doneDrawingText : nextButtonText);
        workshopHintText.text = naming ? "Name the card" : "Draw the card";

        if (naming) drawingCard.AssignCardData(generator.ConstructNewCard("", GetCanvasSprites(), chosenAbility, chosenSecondColor), player);
    }

    /// <summary>
    /// The canvas layers as sprites (empty canvas = no sprites)
    /// </summary>
    Sprite[] GetCanvasSprites()
    {
        if (drawingCanvas.IsCanvasEmpty()) return new Sprite[2];

        Texture2D[] canvasTextures = drawingCanvas.GetTextures();
        Sprite[] sprites = new Sprite[canvasTextures.Length];
        for (int i = 0; i < sprites.Length; i++)
        {
            // the shape layer is bigger than the drawing layers
            if (canvasTextures[i] != null) sprites[i] = Sprite.Create(canvasTextures[i], new Rect(0, 0, canvasTextures[i].width, canvasTextures[i].height), new Vector2(0.5f, 0.5f));
        }
        return sprites;
    }

    public void PickAbilityOption(Sticker pickedAbility)
    {
        // save the ability
        chosenAbility = pickedAbility;

        // play Audio Effect
        AudioManager.instance.PlaySFX("ShopStarSFX");

        // switching to drawing UI
        abilitySelectUI.SetActive(false);
        EnableDrawingCanvas();

        // the canvas starts without a paper shape (the shape button adds one)
        drawingCanvas.SetShape(null);
    }

    void PresentNewCard(CreatureObj newCardData)
    {
        createdCardPresenter.gameObject.SetActive(true);
        cardPresenterPreviewCard.AssignCardData(newCardData, GameManager.instance.player);
    }

    private void Update()
    {
        WorkshopInput();
    }

    void WorkshopInput()
    {
        // stop presenting card
        if (createdCardPresenter.gameObject.activeSelf && Input.GetKeyDown(KeyCode.Mouse0)) createdCardPresenter.gameObject.SetActive(false);

        // ctrl + z undo (not while naming, the canvas is hidden then)
        if (!namingStep && Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.Z)) drawingCanvas.UndoStroke();
    }

    public void CreateNewCard()
    {
        AudioManager.instance.PlaySFX("ButtonSFX");

        // starting cards and shop cards: only the drawing is made here, the name is typed on the draft screen
        if (DraftScreen) { FinishDraftDrawing(); return; }

        // drawing done: naming next (an empty canvas skips naming, it becomes a random premade card)
        if (!namingStep && !drawingCanvas.IsCanvasEmpty())
        {
            ShowCreationStep(true);
            return;
        }

        // if in developers mode save the card
        if (drawingCanvas.developersMode)
        {
            SaveCardToProject(nameInput.text, drawingCanvas.GetTextures());

            // reset the canvas
            nameInput.text = "";
            drawingCanvas.ClearCanvas();

            return;
        }

        // creating the card and giving it to player
        CreatureObj newCardData;

        Texture2D[] canvasTextures = drawingCanvas.GetTextures();
        newCardData = generator.ConstructNewCard(nameInput.text, GetCanvasSprites(), chosenAbility, chosenSecondColor);

        // if the canvas is empty applying a random unit sprite and name instead
        UnitPreset randomUnitPreset = null;
        if (drawingCanvas.IsCanvasEmpty())
        {
            randomUnitPreset = (chosenAbility.ability.isSpecial) ? GameManager.instance.cardDatabase.GetRandomSpecialPreset() : GameManager.instance.cardDatabase.GetRandomBasicPreset();
            // presets are made with the darker second color in mind (same as AI cards)
            newCardData = generator.ConstructNewCard(randomUnitPreset.unitName, randomUnitPreset.sprite, chosenAbility, Colors.instance.GetDarkenColor(player.playerColor));
        }
        // also checking if the minion is named
        else if (nameInput.text == "")
        {
            // telling player to name the card
            missingNameText.SetActive(true);
            Animations.instance.ShakeAnim(nameInput.gameObject, 5f, 1f);

            return;
        }
        // named drawing, saving it if the checkmark is on
        else if (saveToGalleryToggle.isOn) SaveCanvasToGallery();

        // the loaded gallery drawing is used now, the gallery button skips it for the rest of the game
        if (!drawingCanvas.IsCanvasEmpty() && loadedGalleryPreset != null) usedGalleryPresets.Add(loadedGalleryPreset);

        // online the other game creates the same card in this player's hand
        if (!GameManager.instance.playerConfig.offlineMatch) MatchNetwork.instance.SendCreateCard(newCardData, randomUnitPreset, canvasTextures);

        generator.CreateCard(newCardData, GameManager.instance.player);

        // Present new card to player
        PresentNewCard(newCardData);

        // back to the shop
        cardCreationUI.SetActive(false);
        ReturnToShop();
    }

    /// <summary>
    /// Drawing-only canvas (starting cards without paper shapes) is done: the art goes to the draft screen card.
    /// Empty canvas = a random premade card (its name is used if the card isn't named yet)
    /// </summary>
    void FinishDraftDrawing()
    {
        Texture2D[] layers = drawingCanvas.GetTextures();
        UnitPreset preset = null;
        Sprite[] sprites;
        Color artColor = chosenSecondColor;
        string suggestedName = "";

        if (drawingCanvas.IsCanvasEmpty())
        {
            // (quick start and shop cards are drawn before they have a sticker)
            bool special = (chosenAbility != null && chosenAbility.ability.isSpecial) || draft.MakingSpecialCard;
            preset = special ?GameManager.instance.cardDatabase.GetRandomSpecialPreset() : GameManager.instance.cardDatabase.GetRandomBasicPreset();
            sprites = preset.sprite;
            artColor = Colors.instance.GetDarkenColor(player.playerColor); // presets are made with the darker second color in mind
            suggestedName = preset.unitName;
        }
        else
        {
            sprites = GetCanvasSprites();
            if (loadedGalleryPreset != null) { usedGalleryPresets.Add(loadedGalleryPreset); suggestedName = loadedGalleryPreset.unitName; }
        }

        canvasUI.SetActive(false);
        // new drawings are saved to the gallery on Ready, once they have a name
        draft.ArtDrawn(sprites, artColor, preset, layers, suggestedName, preset == null && loadedGalleryPreset == null);
    }

    /// <summary>
    /// Saves the current drawing to the gallery (called by CreateNewCard when "save to gallery" is checked, canvas and name are already checked)
    /// </summary>
    void SaveCanvasToGallery() => SaveToGallery(nameInput.text, drawingCanvas.GetTextures());

    /// <summary>
    /// Saves a named drawing to the gallery. Editor saves into the project gallery, builds into the player's save folder
    /// </summary>
    public void SaveToGallery(string cardName, Texture2D[] layers)
    {
#if UNITY_EDITOR
        UnitPreset savedPreset = SaveCardToProject(Gallery.GetFreeFileName(cardName, Gallery.projectFolderPath, ".asset"), layers, Gallery.projectTextureFolderPath, Gallery.projectFolderPath, false);
        if (savedPreset != null)
        {
            // file name can have a number added, the preset keeps the typed name
            savedPreset.unitName = cardName;
            EditorUtility.SetDirty(savedPreset);
            AssetDatabase.SaveAssets();
            usedGalleryPresets.Add(savedPreset); // just drawn, it's used this game
        }
        SyncGalleryList();
#else
        usedGalleryPresets.Add(Gallery.SaveToSaveFolder(cardName, layers));
#endif
    }

    /// <summary>
    /// Load from gallery button: puts a random gallery drawing not used this game on the canvas (not the one already loaded) and enters its name
    /// </summary>
    public void LoadNextGalleryPreset()
    {
        AudioManager.instance.PlaySFX("ButtonSFX");

        List<UnitPreset> options = CanvasGalleryOptions();
        if (options.Count > 1) options.Remove(loadedGalleryPreset);
        if (options.Count == 0) { Animations.instance.ShakeAnim(randomPresetButton, 5f, 1f); return; }

        loadedGalleryPreset = options[Random.Range(0, options.Count)];
        drawingCanvas.LoadLayers(loadedGalleryPreset.sprite);

        nameInput.text = loadedGalleryPreset.unitName;
        missingNameText.SetActive(false);

        // it's already in the gallery
        saveToGalleryToggle.isOn = false;
    }

    /// <summary>
    /// Drawings the gallery button goes through, without the ones used this game. Builds start with an empty gallery, only the player's own saved drawings
    /// </summary>
    public List<UnitPreset> GetUnusedGalleryDrawings()
    {
        List<UnitPreset> gallery = new List<UnitPreset>();
#if UNITY_EDITOR
        SyncGalleryList();
        gallery.AddRange(galleryList.presets);
#endif
        gallery.AddRange(Gallery.GetSavedDrawings());
        return gallery.FindAll(preset => preset != null && !usedGalleryPresets.Contains(preset));
    }

    /// <summary>
    /// Canvas gallery button: also skips drawings already put on a starting card with its own gallery button
    /// </summary>
    List<UnitPreset> CanvasGalleryOptions() => GetUnusedGalleryDrawings().FindAll(preset => !draft.HoldsGalleryPreset(preset));

    /// <summary>
    /// The gallery buttons skip this drawing for the rest of the game
    /// </summary>
    public void MarkGalleryPresetUsed(UnitPreset preset) => usedGalleryPresets.Add(preset);

#if UNITY_EDITOR
    /// <summary>
    /// Makes the gallery list match the presets in the gallery folder (the list is what builds use)
    /// </summary>
    void SyncGalleryList()
    {
        galleryList.presets = Gallery.GetPlayerDrawings();
        EditorUtility.SetDirty(galleryList);
        AssetDatabase.SaveAssets();
    }
#endif

    // Calling the function:
    // Texture2D[] splitTextures = drawingCanvas.GetTwoToneTextures();
    // if (splitTextures != null) SaveCardToProject(nameInput.text, splitTextures[0], splitTextures[1]);

    public UnitPreset SaveCardToProject(string cardName, Texture2D[] cardTextureArray,
        string spriteFolderPath = "Assets/Graphics/CardGraphics/UnitSprites/", string presetFolderPath = "Assets/ScrObjects/UnitPresets/", bool selectInProject = true)
    {
#if UNITY_EDITOR
        // 1. Define folder and file paths for both layers
        Directory.CreateDirectory(spriteFolderPath);
        Directory.CreateDirectory(presetFolderPath);

        // pencil, marker and the paper shape if there is one
        string[] layerPaths = new string[cardTextureArray.Length];
        for (int i = 0; i < layerPaths.Length; i++) layerPaths[i] = $"{spriteFolderPath}{cardName}_{i + 1}.png";
        string presetFilePath = $"{presetFolderPath}{cardName}.asset";

        // 2. Encode and save the layer textures as PNG files
        for (int i = 0; i < layerPaths.Length; i++) File.WriteAllBytes(layerPaths[i], cardTextureArray[i].EncodeToPNG());

        // 3. Force Unity to recognize the new PNG files
        AssetDatabase.Refresh();

        // 4. Set import settings for the layer PNGs
        for (int i = 0; i < layerPaths.Length; i++) ConfigureSpriteImporter(layerPaths[i], i == 2); // paper shape is smooth, the drawing is pixelated

        // Refresh database again to ensure Sprite sub-assets are generated
        AssetDatabase.Refresh();

        // 5. Load the newly imported Sprite assets
        Sprite[] presetSpritesArray = new Sprite[layerPaths.Length];
        for (int i = 0; i < layerPaths.Length; i++) presetSpritesArray[i] = AssetDatabase.LoadAssetAtPath<Sprite>(layerPaths[i]);

        // 6. Create a new instance of your ScriptableObject 
        UnitPreset newCardAsset = ScriptableObject.CreateInstance<UnitPreset>();

        // 7. Assign both layer sprites to the ScriptableObject 
        newCardAsset.unitName = cardName;
        newCardAsset.sprite = presetSpritesArray;   
        
        // 8. Create the actual .asset file in the project folder 
        AssetDatabase.CreateAsset(newCardAsset, presetFilePath);

        // 9. Save changes and focus in Inspector 
        AssetDatabase.SaveAssets();
        if (selectInProject)
        {
            EditorUtility.FocusProjectWindow();
            Selection.activeObject = newCardAsset;
        }

        Debug.Log($"Successfully created dual-layer preset for: {cardName}");
        return newCardAsset;
#else
    Debug.LogWarning("Card saving is only supported inside the Unity Editor.");
    return null;
#endif
    }

    // Helper method to keep importer logic clean
    private void ConfigureSpriteImporter(string filePath, bool smooth = false)
    {
#if UNITY_EDITOR
        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(filePath);
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Sprite; // [cite: 232]
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = smooth ? FilterMode.Bilinear : FilterMode.Point;
            importer.isReadable = true; // needed to load the drawing back onto the canvas
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
#endif
    }

}

using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
public class RatSmart : MonoBehaviour
{
    public static RatSmart instance;

    [Header("refs")]
    [SerializeField] GameObject RSobj;
    [SerializeField] Image ratAvatar;
    [SerializeField] TextMeshProUGUI ratText;
    [SerializeField] Image screenDarken;

    [Header("dialogue settings")]
    [SerializeField] float fadeTime = 0.5f;
    [SerializeField] bool soundOn = true;
    [SerializeField] Vector2 rsPitch = new Vector3(1.1f, 1.4f);
    [SerializeField] float ratSFXvolume = 0.8f;

    [Header("dialogue list")]
    [SerializeField] List<RSDialogueObj> winDialogues = new List<RSDialogueObj>();
    [SerializeField] List<RSDialogueObj> lostDialogues = new List<RSDialogueObj>();
    [SerializeField] RSDialogueObj[] allDialogues;
    [SerializeField] RSDialogueObj defaultDialogue;

    [Header("completed dialogues")]
    [HideInInspector] public bool discardingExplained;
    [HideInInspector] public bool battleExplained;
    [HideInInspector] public bool placingExplained;
    [HideInInspector] public bool shopExplained;
    [HideInInspector] public bool specialExplained;
    [HideInInspector] public bool dialoguesOff; // debug start in placing/shop: no dialogues at all


    public bool Talking => RSobj.activeSelf;

    bool clicked;

    private void Awake()
    {
        instance = this;

        // the rat only talks in the player's very first match (FirstTimePlaying turns off after its first round, so it's checked once here)
        if (!GameData.FirstTimePlaying) dialoguesOff = true;

        // the workshop tutorials come after the first round, when FirstTimePlaying is already off, so they only check these
        if (!GameData.FirstTimePlaying)
        {
            shopExplained = true;
            specialExplained = true;
        }
    }

    /// <summary>
    /// Can be called from anywhere to launch a specific dialogue
    /// </summary>
    /// <param name="dialogueName"></param>
    /// <returns></returns>
    public IEnumerator PlayDialogue(string dialogueName = "win")
    {
        RSDialogueObj dialogueToPlay = defaultDialogue;

        switch (dialogueName)
        {
            case "win":
                dialogueToPlay = winDialogues[UnityEngine.Random.Range(0, winDialogues.Count)];
                break;
            default:
                dialogueToPlay = Array.Find(allDialogues, x => x.name == dialogueName); // finding the dialogue with the matching name
                if (dialogueToPlay == null) { dialogueToPlay = defaultDialogue; Debug.Log("RatSmart: dialogue was not found"); }
                break;
        }

        yield return PlayDialogueObj(dialogueToPlay);
    }

    /// <summary>
    /// Lost round: a random roast in the rat buddy's bubble, in every match (off for now, GameData.RoastsOn)
    /// </summary>
    public void Roast()
    {
        if (GameData.RoastsOn) RatBuddy.instance.Say(lostDialogues[UnityEngine.Random.Range(0, lostDialogues.Count)]);
    }

    public IEnumerator PlayDialogueObj(RSDialogueObj dialogue)
    {
        if (dialoguesOff) yield break;

        clicked = false; // a click from before the dialogue (e.g. skipping an animation) doesn't skip its first line

        // Enabling the rat
        RSobj.SetActive(true);
        GameManager.instance.managerUI.DimActivate(screenDarken, true, true);
        ratText.GetComponent<AutoFade>().fadeInTime = fadeTime;

        for (int i = 0; i < dialogue.line.Count; i++)
        {
            ratText.gameObject.SetActive(false);
            ratText.gameObject.SetActive(true); // triggering fading in effect

            // changing the text
            ratText.text = dialogue.line[i];

            // playing squash animation
            StartCoroutine(Animations.instance.SquashStretch(ratAvatar.transform, new Vector3(1f, 1f, 1f), 0.15f, 0.25f));

            // playing random SFX
            if (soundOn)
            {
                int ratSFXnr = UnityEngine.Random.Range(1, 4);
                string ratSFXname = "Rat" + ratSFXnr.ToString() + "SFX";
                float ratSFXpitch = UnityEngine.Random.Range(rsPitch.x, rsPitch.y);
                AudioManager.instance.PlaySFX(ratSFXname, ratSFXvolume, ratSFXpitch);
            }

            // pause here until player presses LMB
            do
            {
                yield return null;
            } while (clicked == false);

            ratText.gameObject.GetComponent<AutoFade>().FadeOut(fadeTime);
            yield return new WaitForSeconds(fadeTime);
        }

        StopDialogue();
    }

    public void StopDialogue()
    {
        // the dim goes away instantly together with the rat
        GameManager.instance.managerUI.DimActivate(screenDarken, false, true);
        RSobj.SetActive(false);
    }

    private void Update()
    {
        // registering clicks
        if (Input.GetButtonDown("Fire1"))
        {
            clicked = true;
        }
        if (Input.GetButtonUp("Fire1")) clicked = false;
    }
}

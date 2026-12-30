using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Big name tag over the dimmed drawing canvas: the card's name is typed here, the name button or Enter confirms it
/// </summary>
public class CardNamePopup : MonoBehaviour
{
    [Header("refs")]
    [SerializeField] Image dim; // behind everything, also blocks the canvas
    [SerializeField] GameObject nameTag; // shakes when the name is missing
    [SerializeField] TMP_InputField nameInput;
    [SerializeField] Button nameButton;

    System.Action<string> named;
    float shakeEnd;
    const float shakeTime = 0.5f;

    public bool IsOpen => gameObject.activeSelf;
    public string TypedName => nameInput.text.Trim();

    void Awake()
    {
        nameButton.onClick.AddListener(Confirm);
    }

    /// <summary>
    /// startName = already in the field. onNamed is called with the typed name, the popup is closed by then
    /// </summary>
    public void Open(string startName, System.Action<string> onNamed)
    {
        named = onNamed;
        gameObject.SetActive(true);
        GameManager.instance.managerUI.DimActivate(dim, true);
        Animations.instance.StartCoroutine(Animations.instance.SquashStretch(nameTag.transform, Vector3.one, 0.15f, 0.3f));

        nameInput.text = startName;
        nameInput.ActivateInputField(); // can type right away
    }

    public void Close()
    {
        if (!IsOpen) return;
        GameManager.instance.managerUI.DimActivate(dim, false, true);
        gameObject.SetActive(false);
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Confirm();
    }

    void Confirm()
    {
        if (!IsOpen) return; // Enter also presses the button when it's selected

        if (TypedName == "")
        {
            // one shake at a time, a second one would start from the shaken position
            if (Time.time >= shakeEnd)
            {
                shakeEnd = Time.time + shakeTime + 0.1f;
                Animations.instance.ShakeAnim(nameTag, 5f, shakeTime);
            }
            nameInput.ActivateInputField();
            return;
        }

        AudioManager.instance.PlaySFX("ButtonSFX");
        string cardName = TypedName;
        Close();
        named?.Invoke(cardName);
    }
}

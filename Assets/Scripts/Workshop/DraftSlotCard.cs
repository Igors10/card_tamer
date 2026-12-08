using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Draft drawing screen card: the name is typed right on the card,
/// clicking the art area opens the canvas (the sticker does nothing).
/// Name tag and art area glow when hovered
/// </summary>
public class DraftSlotCard : MonoBehaviour
{
    [SerializeField] TMP_InputField nameInput; // over the name tag
    [SerializeField] Button artButton; // over the art
    [SerializeField] GameObject artHint; // "click here to draw", until there's art
    [SerializeField] HoverGlow nameGlow; // on the name field
    [SerializeField] HoverGlow artGlow; // on the art button
    [SerializeField] Button galleryButton; // under the card, puts the next unused gallery drawing on it

    public System.Action drawClicked;
    public System.Action galleryClicked;
    public System.Action<string> nameChanged;

    void Awake()
    {
        artButton.onClick.AddListener(() => drawClicked?.Invoke());
        galleryButton.onClick.AddListener(() => galleryClicked?.Invoke());
        nameInput.onValueChanged.AddListener(text => nameChanged?.Invoke(text));
    }

    public void SetName(string cardName) => nameInput.text = cardName;

    /// <summary>
    /// Only there when the gallery has a drawing this card can switch to
    /// </summary>
    public void ShowGalleryButton(bool show) => galleryButton.gameObject.SetActive(show);

    /// <summary>
    /// Art is drawn: the hint goes away and the art can't be clicked (or glow) anymore
    /// </summary>
    public void SetHasArt(bool hasArt)
    {
        artHint.SetActive(!hasArt);
        artButton.interactable = !hasArt;
        artGlow.SetHoverable(!hasArt);
    }
}

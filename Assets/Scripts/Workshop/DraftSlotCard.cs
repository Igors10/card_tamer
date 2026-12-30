using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Draft drawing screen card: the name is typed right on the card,
/// clicking the art area or the draw button opens the canvas, also to edit art that's already there (the sticker does nothing).
/// Name tag and art area glow when hovered. Quick start sticker step: stickers are dropped on it (the card glows while one is dragged over it)
/// </summary>
public class DraftSlotCard : MonoBehaviour, IDropHandler, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] TMP_InputField nameInput; // over the name tag
    [SerializeField] Button artButton; // over the art
    [SerializeField] GameObject artHint; // "click here to draw", until there's art
    [SerializeField] HoverGlow nameGlow; // on the name field
    [SerializeField] HoverGlow artGlow; // on the art button
    [SerializeField] Button drawButton; // under the card, same as clicking the art
    [SerializeField] Button galleryButton; // under the card, puts a random unused gallery drawing on it
    [SerializeField] GameObject stickerHint; // "drag a sticker here", quick start sticker step until it has one
    [SerializeField] AutoFade readyGlow; // glow behind the card, fades in when it gets its first sticker and stays (gone with the card on Ready)
    [SerializeField] AutoFade readyText; // "ready", fades in with the glow and stays
    [SerializeField] CartoonShakeEffect artShake; // on the card's art, off until it gets its first sticker (it comes alive)

    public System.Action drawClicked;
    public System.Action galleryClicked;
    public System.Action<string> nameChanged;
    public System.Action<DraftSticker> stickerDropped;

    bool editable = true;

    void Awake()
    {
        artButton.onClick.AddListener(() => drawClicked?.Invoke());
        drawButton.onClick.AddListener(() => drawClicked?.Invoke());
        galleryButton.onClick.AddListener(() => galleryClicked?.Invoke());
        nameInput.onValueChanged.AddListener(text => nameChanged?.Invoke(text));
        // the name tag stays lit while the name is typed
        nameInput.onSelect.AddListener(_ => nameGlow.SetHeld(true));
        nameInput.onDeselect.AddListener(_ => nameGlow.SetHeld(false));
    }

    public void SetName(string cardName) => nameInput.text = cardName;

    // rat pointer target
    public Transform GalleryButton => galleryButton.transform;

    /// <summary>
    /// Only there when the gallery has a drawing this card can switch to
    /// </summary>
    public void ShowGalleryButton(bool show) => galleryButton.gameObject.SetActive(show && editable);

    /// <summary>
    /// Art is drawn: the hint goes away (the art can still be clicked to edit it) and the name tag shows up
    /// </summary>
    public void SetHasArt(bool hasArt)
    {
        artHint.SetActive(!hasArt);
        SlotCard.ShowNameTag(hasArt);
        nameInput.gameObject.SetActive(hasArt);
    }

    /// <summary>
    /// Off = art and name are final (quick start sticker step)
    /// </summary>
    public void SetEditable(bool on)
    {
        editable = on;
        nameInput.interactable = on;
        nameGlow.SetHoverable(on);
        if (!on) galleryButton.gameObject.SetActive(false);
        drawButton.gameObject.SetActive(on);
        artButton.interactable = on;
        artGlow.SetHoverable(on);
    }

    public void ShowStickerHint(bool show) => stickerHint.SetActive(show);

    /// <summary>
    /// The card is ready: the glow behind it and the ready text fade in and stay, the art starts wobbling like a unit
    /// (off again if a shop card's name is deleted)
    /// </summary>
    public void PresentReady(bool ready = true)
    {
        artShake.enabled = ready;
        readyGlow.gameObject.SetActive(ready);
        readyText.gameObject.SetActive(ready);
    }

    static DraftSticker DraggedSticker(PointerEventData eventData) => eventData.pointerDrag != null ? eventData.pointerDrag.GetComponent<DraftSticker>() : null;

    Card SlotCard => GetComponent<WorkshopOption>().card;

    public void OnDrop(PointerEventData eventData)
    {
        DraftSticker sticker = DraggedSticker(eventData);
        if (sticker == null) return;
        SlotCard.CardGlow(false);
        stickerDropped?.Invoke(sticker);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (DraggedSticker(eventData) != null) SlotCard.CardGlow(true);
    }

    public void OnPointerExit(PointerEventData eventData) => SlotCard.CardGlow(false);
}

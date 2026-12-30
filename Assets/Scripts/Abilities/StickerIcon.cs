using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Sticker icon on a background tinted with a lighter version of the sticker's color (used everywhere a sticker icon shows)
/// </summary>
public class StickerIcon : MonoBehaviour
{
    [SerializeField] Image background;
    [SerializeField] Image icon;
    [SerializeField, Range(0f, 1f)] float backgroundBlend = 0.45f; // 0 = white, 1 = the sticker's color

    public RectTransform Rect => (RectTransform)transform;

    // sizes in the prefab, the icon and its background keep these proportions
    Vector2 baseBackgroundSize, baseIconSize, baseIconPos;
    bool baseSaved;

    /// <summary>
    /// Scales the icon to this width, the background and the icon's offset scale with it.
    /// iconScale shrinks only the icon, the background keeps its size
    /// </summary>
    public void SetSize(float iconWidth, float iconScale = 1f)
    {
        if (!baseSaved)
        {
            baseBackgroundSize = Rect.sizeDelta;
            baseIconSize = icon.rectTransform.sizeDelta;
            baseIconPos = icon.rectTransform.anchoredPosition;
            baseSaved = true;
        }
        float factor = iconWidth / baseIconSize.x;
        Rect.sizeDelta = baseBackgroundSize * factor;
        icon.rectTransform.sizeDelta = baseIconSize * factor * iconScale;
        icon.rectTransform.anchoredPosition = baseIconPos * factor;
    }

    public void ShowBackground(bool show) => background.enabled = show;

    public void Show(AbilityObj ability)
    {
        icon.sprite = ability.icon;
        icon.color = ability.IconColor;
        background.color = Colors.instance != null ? Colors.instance.BlendColor(ability.stickerColor, backgroundBlend) : Color.Lerp(Color.white, ability.stickerColor, backgroundBlend);
    }
}

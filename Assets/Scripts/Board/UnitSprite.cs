using UnityEngine;
using UnityEngine.UI;

public class UnitSprite : MonoBehaviour
{
    [Header("refs")]
    [SerializeField] Image[] spriteArray; // pencil, marker
    [SerializeField] Image[] materialSpriteArray;

    // layer colors without the tint (Phantom tints the whole sprite)
    Color[] baseColors;
    Color tint;
    float tintAmount;

    /// <summary>
    /// Updates the visuals of combined sprite
    /// </summary>
    /// <param name="sprites"></param>
    /// <param name="primaryColor"></param>
    /// <param name="secondaryColor"></param>
    public void RefreshSprite(Sprite[] sprites, Color primaryColor, Color secondaryColor)
    {
        for (int i = 0; i < spriteArray.Length; i++)
        {
            Sprite sprite = (i < sprites.Length) ? sprites[i] : null;

            // disabling the image component if there's no sprite for current layer
            spriteArray[i].enabled = sprite != null;
            materialSpriteArray[i].enabled = sprite != null;

            spriteArray[i].sprite = sprite;
            materialSpriteArray[i].sprite = sprite;
            spriteArray[i].color = (i == 0) ? primaryColor : secondaryColor;
        }
        SaveBaseColors();
    }

    public void RefreshColor(Color primaryColor, Color secondaryColor)
    {
        spriteArray[0].color = primaryColor;
        spriteArray[1].color = secondaryColor;
        SaveBaseColors();
    }

    /// <summary>
    /// Every layer blends this much towards the tint color (0 = no tint). Stays on when the sprite is refreshed
    /// </summary>
    public void SetTint(Color tintColor, float amount)
    {
        if (baseColors == null) SaveBaseColors();
        tint = tintColor;
        tintAmount = amount;
        ApplyTint();
    }

    void SaveBaseColors()
    {
        baseColors = new Color[spriteArray.Length];
        for (int i = 0; i < spriteArray.Length; i++) baseColors[i] = spriteArray[i].color;
        ApplyTint();
    }

    void ApplyTint()
    {
        for (int i = 0; i < spriteArray.Length; i++)
        {
            Color color = Color.Lerp(baseColors[i], tint, tintAmount);
            color.a = spriteArray[i].color.a;
            spriteArray[i].color = color;
        }
    }

    public void RefreshSpriteMaterial(Material newMaterial)
    {
        for (int i = 0; i < spriteArray.Length; i++)
        {
            materialSpriteArray[i].material = newMaterial;
        }
    }

    public void SetSpriteAlpha(float newAlpha)
    {
        for (int i = 0; i < spriteArray.Length; i++)
        {
            Color prevColor = spriteArray[i].color;
            Color newColor = new Color(prevColor.r, prevColor.g, prevColor.b, newAlpha);
            spriteArray[i].color = newColor;
        }
    }
}

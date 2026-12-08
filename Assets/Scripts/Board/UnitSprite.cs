using UnityEngine;
using UnityEngine.UI;

public class UnitSprite : MonoBehaviour
{
    [Header("refs")]
    [SerializeField] Image[] spriteArray; // pencil, marker, paper shape (has its own color)
    [SerializeField] Image[] materialSpriteArray;

    /// <summary>
    /// Updates the visuals of combined sprite (presets without a shape have only two layers)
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
            spriteArray[i].color = (i == 0) ? primaryColor : (i == 1) ? secondaryColor : Color.white;
        }
    }

    public void RefreshColor(Color primaryColor, Color secondaryColor)
    {
        spriteArray[0].color = primaryColor;
        spriteArray[1].color = secondaryColor;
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

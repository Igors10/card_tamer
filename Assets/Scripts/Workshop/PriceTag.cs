using TMPro;
using UnityEngine;

/// <summary>
/// Price tag on a shop button: the price with a star, or "Free"
/// </summary>
public class PriceTag : MonoBehaviour
{
    [SerializeField] TextMeshProUGUI priceText;
    [SerializeField] TextMeshProUGUI freeText;
    [SerializeField] GameObject star;

    /// <summary>
    /// Shows the price (0 = free), red if the player can't afford it
    /// </summary>
    public void SetPrice(int price, bool affordable = true)
    {
        bool free = price == 0;
        priceText.gameObject.SetActive(!free);
        star.SetActive(!free);
        freeText.gameObject.SetActive(free);

        priceText.text = price.ToString();
        priceText.color = affordable ? Color.black : Color.red;
    }
}

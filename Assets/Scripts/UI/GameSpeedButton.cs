using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Speeds up all animations (x1 -> x1.5 -> x2 -> x1) through Time.timeScale. Only this game, nothing goes over the network
/// </summary>
public class GameSpeedButton : MonoBehaviour
{
    public static float speed = 1f; // hit stops put Time.timeScale back to this, card hover/drag divides by it to stay at normal speed

    [SerializeField] TextMeshProUGUI speedText; // hidden at x1
    [SerializeField] GameObject speedIndicatorObj;
    [SerializeField] Image icon;
    [SerializeField] float[] speeds = { 1f, 1.5f, 2f };
    [SerializeField] Color[] iconColors = { new Color(1f, 0.85f, 0.2f), new Color(1f, 0.55f, 0.15f) }; // for each speed after x1 (x1 keeps the scene color)

    Color normalIconColor;

    private void Start()
    {
        normalIconColor = icon.color;

        // the chosen speed stays for the next match
        Time.timeScale = speed;
        RefreshText();
    }

    private void OnDestroy()
    {
        // other scenes always run at normal speed
        Time.timeScale = 1f;
    }

    public void NextSpeed()
    {
        AudioManager.instance.PlaySFX("PaperSFX");

        int index = System.Array.IndexOf(speeds, speed);
        speed = speeds[(index + 1) % speeds.Length];
        Time.timeScale = speed;
        RefreshText();
    }

    void RefreshText()
    {
        speedIndicatorObj.SetActive(speed != 1f);
        speedText.text = "x" + speed.ToString(System.Globalization.CultureInfo.InvariantCulture); // "1.5", not "1,5" on some PCs

        int index = System.Array.IndexOf(speeds, speed);
        icon.color = (index > 0) ? iconColors[index - 1] : normalIconColor;
    }
}

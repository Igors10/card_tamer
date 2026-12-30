using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Letter of a ransom note word: gets a random color (its shake is a ShakeEffect, LettersFlyOff flies it in and off)
/// </summary>
public class RansomeNoteLetter : MonoBehaviour
{
    [SerializeField] Image image;

    private void Start()
    {
        // assigning random color
        image.color = Colors.instance.GetRandomColor();
    }
}

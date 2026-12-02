using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// On/off box, clicking the box or the label flips it
/// </summary>
public class Checkbox : MonoBehaviour
{
    [SerializeField] GameObject checkIcon;
    public UnityEvent<bool> onValueChanged;

    /// <summary>
    /// Setting this doesn't call onValueChanged
    /// </summary>
    public bool IsOn
    {
        get => checkIcon.activeSelf;
        set => checkIcon.SetActive(value);
    }

    public void Click()
    {
        IsOn = !IsOn;
        onValueChanged.Invoke(IsOn);
    }
}

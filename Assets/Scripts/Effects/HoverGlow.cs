using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// A glow image lights up while this is hovered
/// </summary>
public class HoverGlow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] Image glow;
    bool hoverable = true;

    void Awake()
    {
        glow.raycastTarget = false;
        glow.enabled = false;
    }

    /// <summary>
    /// Off = hovering doesn't light it up
    /// </summary>
    public void SetHoverable(bool on)
    {
        hoverable = on;
        if (!on) glow.enabled = false;
    }

    public void OnPointerEnter(PointerEventData eventData) => glow.enabled = hoverable;

    public void OnPointerExit(PointerEventData eventData) => glow.enabled = false;

    void OnDisable() => glow.enabled = false;
}

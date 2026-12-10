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
    bool held; // stays lit without the hover (a name being typed)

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
        if (!on) { held = false; glow.enabled = false; }
    }

    /// <summary>
    /// On = lit until it's let go, hovered or not
    /// </summary>
    public void SetHeld(bool on)
    {
        held = on && hoverable;
        glow.enabled = held;
    }

    public void OnPointerEnter(PointerEventData eventData) => glow.enabled = hoverable;

    public void OnPointerExit(PointerEventData eventData) => glow.enabled = held;

    void OnDisable()
    {
        held = false;
        glow.enabled = false;
    }
}

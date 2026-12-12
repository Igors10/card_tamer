using UnityEngine;

/// <summary>
/// Optional on something the rat points at: the pointer comes from a set side instead of from the rat, at a set distance
/// </summary>
public class RatPointerTarget : MonoBehaviour
{
    public Vector2 pointDirection = Vector2.down; // the way the arrow points (down = it sits above the target)
    public float gap = 20f; // tip distance from the target's edge (negative = goes into it)
}

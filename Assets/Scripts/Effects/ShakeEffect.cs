using System.Collections;
using UnityEngine;

/// <summary>
/// Jumps the object to a random spot around its place every interval (the ransom note letters).
/// Works on any object while the component is on, turning it off puts the object back in its place
/// </summary>
public class ShakeEffect : MonoBehaviour
{
    [SerializeField] float interval = 0.3f; // seconds between the jumps
    [SerializeField] float intensity = 5f; // farthest it jumps to each side, in the parent's units

    Vector3 restPos;
    Coroutine shaking;

    void OnEnable()
    {
        // local, so the object still moves with its parent (like the menu panning)
        restPos = transform.localPosition;
        Resume();
    }

    void OnDisable() => Pause();

    /// <summary>
    /// Stops and puts the object back in its place, so something else can move it
    /// </summary>
    public void Pause()
    {
        if (shaking == null) return;
        StopCoroutine(shaking);
        shaking = null;
        transform.localPosition = restPos;
    }

    /// <summary>
    /// Shakes again around the same place (does nothing while the component is off)
    /// </summary>
    public void Resume()
    {
        if (shaking == null && isActiveAndEnabled) shaking = StartCoroutine(Shake());
    }

    IEnumerator Shake()
    {
        while (true)
        {
            transform.localPosition = restPos + new Vector3(Random.Range(-intensity, intensity), Random.Range(-intensity, intensity), 0f);
            yield return new WaitForSeconds(interval);
        }
    }
}

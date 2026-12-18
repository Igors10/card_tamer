using UnityEngine;
using UnityEngine.UI;
using System.Collections;
public class RansomeNoteLetter : MonoBehaviour
{
    [SerializeField] Image image;

    [Header("Shake anim")]
    Vector3 defaultPos;
    [SerializeField] bool shakeAnimEnabled;
    [SerializeField] float shakeIntervals = 0.3f;
    [SerializeField] float shakeIntensity = 50f;

    private void Start()
    {
        // assigning random color
        image.color = Colors.instance.GetRandomColor();
    }

    private void OnEnable()
    {
        // saving the position (local, so the letters move with their parent, like the menu panning)
        defaultPos = transform.localPosition;

        // starting the shake
        if (shakeAnimEnabled) StartCoroutine(RansomeLetterShake());
    }

    /// <summary>
    /// Starts the shake again (LettersFlyOff stops it while the letter flies)
    /// </summary>
    public void ResumeShake()
    {
        StopAllCoroutines();
        if (shakeAnimEnabled && isActiveAndEnabled) StartCoroutine(RansomeLetterShake());
    }

    IEnumerator RansomeLetterShake()
    {
        while (true)
        {
            // new position
            float newX = defaultPos.x + Random.Range(-shakeIntensity, shakeIntensity);
            float newY = defaultPos.y + Random.Range(-shakeIntensity, shakeIntensity);
            transform.localPosition = new Vector3(newX, newY, defaultPos.z);

            yield return new WaitForSeconds(shakeIntervals);
        }
    }

}

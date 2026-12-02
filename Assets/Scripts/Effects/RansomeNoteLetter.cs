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
        // saving the position
        defaultPos = transform.position;

        // starting the shake
        if (shakeAnimEnabled) StartCoroutine(RansomeLetterShake());
    }

    IEnumerator RansomeLetterShake()
    {
        while (true)
        {
            // new position
            float newX = defaultPos.x + Random.Range(-shakeIntensity, shakeIntensity);
            float newY = defaultPos.y + Random.Range(-shakeIntensity, shakeIntensity);
            transform.position = new Vector3(newX, newY, defaultPos.z);

            yield return new WaitForSeconds(shakeIntervals);
        }
    }

}

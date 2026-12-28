using UnityEngine;
using UnityEngine.UI;

public enum Background 
{
    FOREST,
    SEA
}

public class DecorManager : MonoBehaviour
{
    public Background chosenBG;

    [Header("refs")]
    [SerializeField] GameObject[] decorObjs;
    [SerializeField] GameObject[] surfaceObjs;
    [SerializeField] GameObject tableObj;

    private void Start()
    {
        SetDecor();  
    }

    // Sets the decor according to chosen theme
    void SetDecor()
    {
        // table surfaces
        foreach (GameObject surface in surfaceObjs) surface.SetActive(false);
        surfaceObjs[(int)chosenBG].SetActive(true);

        // decorations
        foreach (GameObject decor in decorObjs) decor.SetActive(false);
        decorObjs[(int)chosenBG].SetActive(true);
    }

    // Changing the decor set outside of playmode
    void OnValidate()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += SetDecor;
#endif
    }

}

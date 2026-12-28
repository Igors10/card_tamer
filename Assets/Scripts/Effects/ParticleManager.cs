using System;
using UnityEngine;

public class ParticleManager : MonoBehaviour
{
    [Header("list of particle systems")]
    [SerializeField] ParticleSystem[] VFXs;
    [SerializeField] UIParticleBurst[] uiVFXs; // versions for the overlay canvas (particle systems can't show over it), named like the effect + "UI"

    [Header("refs")]
    public static ParticleManager instance;
    [SerializeField] GameObject canvasObj;

    private void Start()
    {
        instance = this;
    }

    /// <summary>
    /// Instantiates chosen VFXs on a given position
    /// </summary>
    /// <param name="position"></param>
    /// <param name="name"></param>
    /// <param name="onUI"></param>
    public void SpawnVFX(Vector3 position, string name, bool onUI = false, Color? tint = null)
    {
        // effects on the overlay canvas play their UI version if there is one
        UIParticleBurst uiPrefab = onUI ? Array.Find(uiVFXs, x => x.name == name + "UI") : null;
        if (uiPrefab != null) { UIParticleBurst.Spawn(uiPrefab, position, canvasObj.transform); return; }

        ParticleSystem vfxPrefab = Array.Find(VFXs, x => x.name == name);
        if (vfxPrefab == null) { Debug.Log("ParticleManager: could not find particle effect"); return; }
        else Debug.Log("ParticleManager: spawning particle effect " + name + " at " + position);

        ParticleSystem newVFX;
        if (onUI)
        {
            newVFX = Instantiate(vfxPrefab, canvasObj.transform);
            position.z = -1f;
            newVFX.transform.position = position;
            newVFX.transform.localScale = Vector3.one * 100f;
        }
        else
        {
            newVFX = Instantiate(vfxPrefab, position, vfxPrefab.transform.rotation); // prefab's own rotation (broken hearts are tilted to face the camera)
        }

        // recoloring the effect (like the purple poof of special units)
        if (tint.HasValue)
        {
            foreach (ParticleSystem system in newVFX.GetComponentsInChildren<ParticleSystem>())
            {
                ParticleSystem.MainModule main = system.main;
                main.startColor = tint.Value;
            }
        }
    }
}

using System;
using System.Collections;
using UnityEngine;

public class AudioManager : MonoBehaviour
{
    [Header("refs")]
    public static AudioManager instance;
    [SerializeField] AudioSource audioSource;
    [SerializeField] AudioSource musicSource;

    [Header("sounds")]
    [SerializeField] AudioClip[] audioClips;
    [SerializeField] AudioClip[] musicClips;
    float savedSoundVolume = 0;
    bool isSoundMuted = false;

    [Header("pitch variation")]
    [SerializeField] float pitchVariation = 0.07f; // random +- pitch offset for sounds played without a set pitch
    [SerializeField] int sfxSourceCount = 8;
    AudioSource[] sfxSources; // each sound gets its own source so changing pitch doesn't affect sounds already playing
    int nextSfxSource = 0;

    [Header("music")]
    [SerializeField] float musicDelay = 0;
    [SerializeField] bool playMusic = true;
    float savedMusicVolume = 0;
    bool isMusicMuted = false;

    // mute settings are saved so every scene's AudioManager starts with them
    const string SoundMutedKey = "SoundMuted";
    const string MusicMutedKey = "MusicMuted";
    public bool SoundMuted => isSoundMuted;
    public bool MusicMuted => isMusicMuted;


    private void Awake()
    {
        instance = this;
        savedMusicVolume = musicSource.volume;
        CreateSfxSources();
        MuteSound(PlayerPrefs.GetInt(SoundMutedKey, 0) == 1);
        MuteMusic(PlayerPrefs.GetInt(MusicMutedKey, 0) == 1);
        StartCoroutine(PlayMusic());
    }

    void CreateSfxSources()
    {
        sfxSources = new AudioSource[sfxSourceCount];
        for (int i = 0; i < sfxSourceCount; i++)
        {
            sfxSources[i] = audioSource.gameObject.AddComponent<AudioSource>();
            sfxSources[i].playOnAwake = false;
        }
    }

    AudioSource GetFreeSfxSource()
    {
        // preferring a source that is not playing anything (a paused looping sound keeps its source)
        for (int i = 0; i < sfxSources.Length; i++)
        {
            AudioSource source = sfxSources[(nextSfxSource + i) % sfxSources.Length];
            if (!source.isPlaying && !source.loop)
            {
                nextSfxSource = (nextSfxSource + i + 1) % sfxSources.Length;
                return source;
            }
        }

        // all sources are busy, reusing the next one in line that isn't a looping sound
        // (playing on a paused looping source would unpause it)
        for (int i = 0; i < sfxSources.Length; i++)
        {
            AudioSource source = sfxSources[(nextSfxSource + i) % sfxSources.Length];
            if (source.loop) continue;
            nextSfxSource = (nextSfxSource + i + 1) % sfxSources.Length;
            return source;
        }

        // every source is looping, taking the next one anyway
        AudioSource oldest = sfxSources[nextSfxSource];
        nextSfxSource = (nextSfxSource + 1) % sfxSources.Length;
        return oldest;
    }

    IEnumerator PlayMusic()
    {
        if (!playMusic) yield break;

        yield return new WaitForSeconds(musicDelay);
        musicSource.Play();
    }

    /// <summary>
    /// Plays a sound effect. Volume is relative to the main sound source volume. 
    /// When pitch is not set the sound gets a slightly random pitch so repeated sounds don't feel samey
    /// </summary>
    public void PlaySFX(string name, float volume = 0, float pitch = 0)
    {
        AudioClip clip = Array.Find(audioClips, x => x.name == name);

        if (clip == null) Debug.Log("Sound Not Found");
        else
        {
            AudioSource source = GetFreeSfxSource();

            // copying settings from the main sound source so muting and volume still work the same way
            source.outputAudioMixerGroup = audioSource.outputAudioMixerGroup;
            source.volume = audioSource.volume;
            source.mute = audioSource.mute;
            source.spatialBlend = audioSource.spatialBlend;
            source.priority = audioSource.priority;

            source.pitch = (pitch != 0) ? pitch : audioSource.pitch * (1f + UnityEngine.Random.Range(-pitchVariation, pitchVariation));
            source.PlayOneShot(clip, (volume != 0) ? volume : 1f);
        }
    }

    /// <summary>
    /// Plays a sound on repeat until StopLoopingSFX is called with the returned source (null if the sound isn't found).
    /// The source can be paused and unpaused (Pause / UnPause), it isn't given to other sounds until it's stopped
    /// </summary>
    public AudioSource PlayLoopingSFX(string name, float volume = 1f)
    {
        AudioClip clip = Array.Find(audioClips, x => x.name == name);
        if (clip == null) { Debug.Log("Sound Not Found"); return null; }

        AudioSource source = GetFreeSfxSource();
        source.outputAudioMixerGroup = audioSource.outputAudioMixerGroup;
        source.volume = audioSource.volume * volume;
        source.mute = audioSource.mute;
        source.spatialBlend = audioSource.spatialBlend;
        source.priority = audioSource.priority;
        source.pitch = audioSource.pitch;
        source.clip = clip;
        source.loop = true;
        source.Play();
        return source;
    }

    public void StopLoopingSFX(AudioSource source)
    {
        if (source == null) return;
        source.Stop();
        source.loop = false;
        source.clip = null;
    }

    public void PlaySoundtrack(string name)
    {
        AudioClip soundtrack = Array.Find(musicClips, x => x.name == name);

        if (soundtrack == null) Debug.Log("Sound Not Found");
        // already playing, it keeps going instead of starting over
        else if (musicSource.clip == soundtrack && musicSource.isPlaying) return;
        else
        {
            musicSource.Stop();
            musicSource.clip = soundtrack;
            musicSource.Play();
        }
    }

    /// <summary>
    /// Mutes every sound effect in the scene
    /// </summary>
    /// <param name="mute"></param>
    public bool MuteSound(bool mute)
    {
        isSoundMuted = mute;
        audioSource.mute = mute;
        foreach (AudioSource source in sfxSources) source.mute = mute;
        PlayerPrefs.SetInt(SoundMutedKey, mute ? 1 : 0);

        // returns true if sound was muted
        return audioSource.mute;
    }

    /// <summary>
    /// Mutes music in the scene
    /// </summary>
    /// <param name="mute"></param>
    public bool MuteMusic(bool mute)
    {
        isMusicMuted = mute;
        PlayerPrefs.SetInt(MusicMutedKey, mute ? 1 : 0);

        // volume goes to 0 while muted, back to the scene's music volume (saved in Awake) when unmuted
        musicSource.volume = mute ? 0 : savedMusicVolume;

        // returns true if music was muted
        return isMusicMuted;
    }
}

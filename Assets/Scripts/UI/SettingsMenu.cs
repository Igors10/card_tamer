using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;
using System.Collections.Generic;
using TMPro;
public class SettingsMenu : MonoBehaviour
{
    [Header("refs")]
    [SerializeField] GameObject settingsWindow;
    [SerializeField] GameObject exitConfirmWindow;
    [SerializeField] Checkbox muteSoundCheckbox;
    [SerializeField] Checkbox muteMusicCheckbox;
    [SerializeField] TMP_Dropdown resolutionDropdown;
    [SerializeField] Checkbox fullscreenCheckbox;
    [SerializeField] Checkbox tutorialCheckbox; // the rat's tutorials for one more match, turns itself off after it
    [SerializeField] bool quitGameOnExit; // main menu closes the game instead of going back to main menu

    [Header("resolution")]
    [SerializeField] Vector2Int[] popularResolutions =
    {
        new Vector2Int(1280, 720), new Vector2Int(1366, 768), new Vector2Int(1600, 900), new Vector2Int(1920, 1080),
        new Vector2Int(2560, 1440), new Vector2Int(3440, 1440), new Vector2Int(3840, 2160)
    };

    const string AutoResolutionKey = "AutoResolution";

    // dropdown options in order, first one is "Auto" (the monitor's own resolution)
    List<Vector2Int> resolutions = new List<Vector2Int>();

    private void Start()
    {
        SetupResolutionDropdown();
        fullscreenCheckbox.IsOn = Screen.fullScreenMode != FullScreenMode.Windowed;
        fullscreenCheckbox.onValueChanged.AddListener(SetFullscreen);
        muteSoundCheckbox.IsOn = AudioManager.instance.SoundMuted;
        muteMusicCheckbox.IsOn = AudioManager.instance.MusicMuted;
        muteSoundCheckbox.onValueChanged.AddListener(MuteSound);
        muteMusicCheckbox.onValueChanged.AddListener(MuteMusic);
        tutorialCheckbox.IsOn = GameData.TutorialOn;
        tutorialCheckbox.onValueChanged.AddListener(SetTutorial);
    }

    /// <summary>
    /// On: the next match is a tutorial match again. Off: the rat also stops in the match that's going on
    /// </summary>
    void SetTutorial(bool on)
    {
        GameData.TutorialOn = on;
        if (!on && RatSmart.instance != null) RatSmart.instance.dialoguesOff = true;
    }

    void SetupResolutionDropdown()
    {
        var native = new Vector2Int(Display.main.systemWidth, Display.main.systemHeight);
        var options = new List<string> { "Auto" };
        resolutions.Add(native);

        // only the ones that fit on this monitor
        int current = 0;
        foreach (Vector2Int size in popularResolutions)
        {
            if (size.x > native.x || size.y > native.y) continue;
            if (size.x == Screen.width && size.y == Screen.height) current = resolutions.Count;
            resolutions.Add(size);
            options.Add(size.x + " x " + size.y);
        }

        bool auto = PlayerPrefs.GetInt(AutoResolutionKey, 1) == 1;
        if (auto || current == 0)
        {
            current = 0;
            // follows the monitor, e.g. if the player switched to a different screen
            if (Screen.width != native.x || Screen.height != native.y) SetResolution(0);
        }

        resolutionDropdown.ClearOptions();
        resolutionDropdown.AddOptions(options);
        resolutionDropdown.SetValueWithoutNotify(current);
        resolutionDropdown.onValueChanged.AddListener(SetResolution);
    }

    void SetResolution(int index)
    {
        PlayerPrefs.SetInt(AutoResolutionKey, index == 0 ? 1 : 0);
        Screen.SetResolution(resolutions[index].x, resolutions[index].y, Screen.fullScreenMode);
    }

    void SetFullscreen(bool fullscreen)
    {
        Vector2Int size = resolutions[resolutionDropdown.value];
        Screen.SetResolution(size.x, size.y, fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
    }

    void MuteSound(bool mute)
    {
        muteSoundCheckbox.IsOn = AudioManager.instance.MuteSound(mute);
    }

    void MuteMusic(bool mute)
    {
        muteMusicCheckbox.IsOn = AudioManager.instance.MuteMusic(mute);
    }

    /// <summary>
    /// Exits tomain menu
    /// </summary>
    public void ExitGameButton()
    {
        // first the use will be asked to confirm that they want to exit
        if (!exitConfirmWindow.activeSelf) 
        {
            // playing soundeffect
            AudioManager.instance.PlaySFX("PaperSFX");

            // asks the player for confirmation
            exitConfirmWindow.SetActive(true);
        }
        // actually exiting if user confirms they want to exit
        else if (quitGameOnExit)
        {
            MatchNetwork.QuitMatch();
            Application.Quit();
        }
        // the lobby leaves through its own leave button (closes the connection properly)
        else if (LobbyManager.instance != null)
        {
            settingsWindow.SetActive(false);
            LobbyManager.instance.LeaveButton();
        }
        else
        {
            MatchNetwork.QuitMatch();
            StartCoroutine(ExitGame());
        }
    }

    IEnumerator ExitGame()
    {
        // masking the transition with loading fog
        yield return StartCoroutine(GameManager.instance.loadingFog.ApplyLoadingFog(true));

        // changing the scene to main menu
        SceneManager.LoadScene("Main Menu");
    }

    /// <summary>
    /// Closes chosen window
    /// </summary>
    /// <param name="windowToClose"></param>
    public void CloseWindow(GameObject windowToClose)
    {
        windowToClose.SetActive(false);
    }

    /// <summary>
    /// Opens the settings window
    /// </summary>
    public void OpenSettings()
    {
        // playing soundeffect
        AudioManager.instance.PlaySFX("PaperSFX");

        settingsWindow.SetActive(true);
        tutorialCheckbox.IsOn = GameData.TutorialOn; // turns off by itself during the tutorial match
        exitConfirmWindow.SetActive(false);
    }

    private void Update()
    {
        SettingsMenuInput();
    }

    void SettingsMenuInput()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (settingsWindow.activeSelf) settingsWindow.SetActive(false);
            else OpenSettings();
        }
    }
}

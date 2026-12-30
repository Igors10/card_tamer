using UnityEngine;

public static class GameData
{
    public static bool randomOpponentIdentity = false;
    public static bool menuIntroPlayed = false; // the main menu title animation only plays the first time after launching the game

    /// <summary>
    /// Card presets, card sets and player colors, usable in every scene (loaded from Resources/MainCardDatabase the first time)
    /// </summary>
    public static CardDatabase CardDatabase
    {
        get
        {
            if (cardDatabase == null) cardDatabase = Resources.Load<CardDatabase>("MainCardDatabase");
            return cardDatabase;
        }
    }
    static CardDatabase cardDatabase;

    // Rat Smart tutorials only play in the very first match, remembered between game launches
    const string playedPrefKey = "playedBefore";
    public static bool FirstTimePlaying => TutorialOn || TutorialToggleOn;

    /// <summary>
    /// The next match has the rat's tutorials: on for the very first match, the settings can turn it on for one more
    /// </summary>
    public static bool TutorialOn
    {
        get => PlayerPrefs.GetInt(playedPrefKey, 0) == 0;
        set { PlayerPrefs.SetInt(playedPrefKey, value ? 0 : 1); PlayerPrefs.Save(); }
    }

    /// <summary>
    /// The rat makes fun of the player after a lost round, in every match. Off for now
    /// </summary>
    public static readonly bool RoastsOn = false;

    // the game manager's "show tutorial" debug toggle. Found directly, other Awakes can run before the game manager's
    static bool TutorialToggleOn
    {
        get
        {
            GameManager manager = (GameManager.instance != null) ? GameManager.instance : Object.FindFirstObjectByType<GameManager>();
            return manager != null && manager.ShowTutorial;
        }
    }

    public const string nicknamePrefKey = "nickname";
    public const string defaultNickname = "Player"; // player's name in bot matches (and online if a nickname is missing)
    public const int maxNicknameLength = 16;

    static int colorIndex = -1; // player color picked last (index in CardDatabase.allPlayerColors), -1 = not loaded yet
    public const string colorPrefKey = "colorIndex";

    // online play
    public static bool hostingLobby = false; // set by the title screen, tells the lobby scene if it should host or join
    public static bool quickMatch = false; // set by the title screen, the lobby scene looks for a random opponent (QuickMatch) instead of hosting or joining with a code
    public static string joinCode = ""; // lobby code typed in the main menu, the lobby scene joins with it
    public static string menuMessage = ""; // set by the lobby when it sends a joining player back to the main menu (wrong code, host left...)
    public static int localSeat = 0; // 0 = host, 1 = guest, saved when the online match starts
    public static string[] seatNicknames = { "", "" }; // nicknames by seat, saved when the online match starts

    /// <summary>
    /// Nickname typed in the lobby last time, "" if none was saved (the lobby then names players by seat)
    /// </summary>
    public static string SavedNickname => PlayerPrefs.GetString(nicknamePrefKey, "");

    /// <summary>
    /// Player color picked last (gallery or match start), saved in PlayerPrefs. The first color if none was picked yet
    /// </summary>
    public static int GetColorIndex(int colorCount)
    {
        if (colorIndex < 0) colorIndex = PlayerPrefs.GetInt(colorPrefKey, 0);
        return Mathf.Clamp(colorIndex, 0, colorCount - 1);
    }

    public static void SaveColorIndex(int index)
    {
        colorIndex = index;
        PlayerPrefs.SetInt(colorPrefKey, index);
        PlayerPrefs.Save(); // written right away, not only on a clean quit
    }

    /// <summary>
    /// Empty name forgets the saved one, so the next lobby uses the seat name again
    /// </summary>
    public static void SaveNickname(string name)
    {
        if (name == "") PlayerPrefs.DeleteKey(nicknamePrefKey);
        else PlayerPrefs.SetString(nicknamePrefKey, name);
        PlayerPrefs.Save();
    }

    /// <summary>
    /// After the first round of the tutorial match, no more tutorials (also after restarting the game).
    /// Turned on in the settings during a normal match: it stays on for the next one
    /// </summary>
    public static void MarkPlayed()
    {
        if (TutorialOn && !RatSmart.instance.dialoguesOff) TutorialOn = false;
    }
}

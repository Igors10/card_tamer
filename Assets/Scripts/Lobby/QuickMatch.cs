using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Quick Match: finds a random opponent (GameData.quickMatch, runs in the Lobby scene under the loading fog).
/// Unity Lobby is only used as a public list of waiting players: an entry holds the Relay code of its host.
/// Joins the oldest entry, or hosts and posts its own entry. While waiting it keeps looking for an older entry,
/// so two players who pressed at the same time find each other. The match starts by itself once both are in
/// </summary>
public class QuickMatch : MonoBehaviour
{
    [Header("refs")]
    [SerializeField] LoadingFog loadingFog;
    [SerializeField] PlayerConfigObj playerConfig;
    [SerializeField] GameObject searchUI; // over the fog
    [SerializeField] Button cancelButton;
    [SerializeField] GameObject botOffer;
    [SerializeField] Button botButton;

    [Header("timing")]
    [SerializeField] float botOfferDelay = 30f;
    [SerializeField] float searchInterval = 3f;
    [SerializeField] float heartbeatInterval = 15f; // Unity hides entries that are quiet for 30s
    [SerializeField] float connectTimeout = 10f; // joined, but the match doesn't start: next entry
    [SerializeField] float startDelay = 0.5f; // host: both are in, their nicknames get synced before the start

    const string codeKey = "code";
    const string versionKey = "version";

    Lobby entry; // our own entry in the list, null = not listed
    readonly HashSet<string> deadEntries = new HashSet<string>(); // couldn't join these
    bool stopped;
    float searchStart;
    float nextHeartbeat;
    float bothInTime;
    string errorMessage = "";
    string shownMessage;

    ConnectionScript Connection => ConnectionScript.connectionManager;
    bool MatchStarting => LobbyManager.instance.matchStarting;
    bool Stopped => this == null || stopped || Connection == null; // the scene can be gone after every await

    void Awake()
    {
        searchUI.SetActive(false);
        cancelButton.onClick.AddListener(() => LobbyManager.instance.LeaveButton());
        botButton.onClick.AddListener(PlayAgainstBot);
    }

    /// <summary>
    /// Every way out of the scene (match start, cancel, bot match) takes the entry off the list
    /// </summary>
    void OnDestroy()
    {
        stopped = true;
        CloseEntry();
    }

    public void StartSearch()
    {
        searchStart = Time.unscaledTime;
        botOffer.SetActive(false);
        searchUI.SetActive(true);
        SearchLoop();
    }

    void Update()
    {
        if (!searchUI.activeSelf && !MatchStarting) return;

        LobbyClient host = LobbyClient.GetBySeat(0);
        LobbyClient guest = LobbyClient.GetBySeat(1);
        bool bothIn = host != null && guest != null;

        string message = bothIn || MatchStarting ? "Opponent found!" : (errorMessage != "") ? errorMessage : "Looking for an opponent...";
        if (message != shownMessage) loadingFog.StartLoading(message);
        shownMessage = message;

        searchUI.SetActive(!MatchStarting);
        botOffer.SetActive(Time.unscaledTime - searchStart > botOfferDelay);

        // the host starts the match, no Ready or Start buttons here
        bothInTime = (bothIn && guest.nicknameSent) ? bothInTime + Time.unscaledDeltaTime : 0f;
        if (bothInTime > startDelay && Connection != null && Connection.Hosting) LobbyManager.instance.TryStartMatchServer(host);
    }

    void PlayAgainstBot()
    {
        if (Stopped || MatchStarting) return;
        stopped = true;
        AudioManager.instance.PlaySFX("ButtonSFX");
        AudioManager.instance.PlaySFX("StartGameSFX");

        Connection.Shutdown();
        playerConfig.ResetCardConfig();
        playerConfig.offlineMatch = true;
        UnityEngine.SceneManagement.SceneManager.LoadScene("Board");
    }

    // ===============
    // SEARCHING
    // ===============

    async void SearchLoop()
    {
        while (!Stopped)
        {
            try
            {
                // it goes on if the opponent leaves again before the Board loads
                if (!MatchStarting) await Search();
                errorMessage = "";
            }
            catch (Exception exception)
            {
                if (Stopped) return;
                bool tooFast = exception is LobbyServiceException lobbyException && lobbyException.Reason == LobbyExceptionReason.RateLimited;
                if (!tooFast) errorMessage = ConnectionScript.GetErrorMessage(exception, false) + "\nTrying again...";
            }
            await WaitUntil(() => false, searchInterval);
        }
    }

    async Task Search()
    {
        // someone joined us, nobody else should try to
        if (Connection.Hosting && Connection.GuestConnected) { CloseEntry(); return; }

        await ConnectionScript.SignInAsync();
        if (Stopped) return;

        foreach (Lobby other in await FindEntries())
        {
            if (Stopped || (Connection.Hosting && Connection.GuestConnected)) return;
            if (await TryJoin(other) || Stopped) return;
        }
        if (Stopped) return;

        if (!Connection.Hosting) await Host();
        else if (entry == null) await PostEntry(); // the guest left again
        else if (Time.unscaledTime > nextHeartbeat)
        {
            nextHeartbeat = Time.unscaledTime + heartbeatInterval;
            await LobbyService.Instance.SendHeartbeatPingAsync(entry.Id);
        }
    }

    /// <summary>
    /// Waiting players with the same game version, oldest first. While we're listed too, only the ones older than us:
    /// the newer player always joins the older one
    /// </summary>
    async Task<List<Lobby>> FindEntries()
    {
        QueryResponse response = await LobbyService.Instance.QueryLobbiesAsync(new QueryLobbiesOptions
        {
            Filters = new List<QueryFilter> { new QueryFilter(QueryFilter.FieldOptions.S1, Application.version, QueryFilter.OpOptions.EQ) },
            Order = new List<QueryOrder> { new QueryOrder(true, QueryOrder.FieldOptions.Created) }
        });

        return response.Results.FindAll(other => !deadEntries.Contains(other.Id) && other.Data != null && other.Data.ContainsKey(codeKey)
            && (entry == null || IsOlder(other, entry)));
    }

    static bool IsOlder(Lobby a, Lobby b)
    {
        int order = a.Created.CompareTo(b.Created);
        return (order != 0) ? order < 0 : string.CompareOrdinal(a.Id, b.Id) < 0;
    }

    /// <summary>
    /// Connects to the entry's host and waits for them to start the match. False = didn't work (they left, or someone else was faster)
    /// </summary>
    async Task<bool> TryJoin(Lobby other)
    {
        await Disconnect();
        if (Stopped) return false;

        // the code is saved like a typed one, reconnecting during the match uses it
        GameData.hostingLobby = false;
        GameData.joinCode = other.Data[codeKey].Value;
        try
        {
            await Connection.JoinAsync(GameData.joinCode);
            await WaitUntil(() => MatchStarting || Connection.ClientStopped, connectTimeout);
        }
        catch (Exception exception)
        {
            Debug.Log("QuickMatch: couldn't join an entry: " + exception.Message);
        }
        if (Stopped || MatchStarting) return true;

        deadEntries.Add(other.Id);
        await Disconnect();
        return false;
    }

    async Task Host()
    {
        await Disconnect();
        if (Stopped) return;

        GameData.hostingLobby = true;
        await Connection.HostAsync();
        await WaitUntil(() => Connection.Hosting, connectTimeout);
        if (!Stopped && Connection.Hosting) await PostEntry();
    }

    async Task PostEntry()
    {
        Lobby posted = await LobbyService.Instance.CreateLobbyAsync("Quick match", ConnectionScript.maxPlayers, new CreateLobbyOptions
        {
            Data = new Dictionary<string, DataObject>
            {
                { codeKey, new DataObject(DataObject.VisibilityOptions.Public, Connection.joinCode) },
                { versionKey, new DataObject(DataObject.VisibilityOptions.Public, Application.version, DataObject.IndexOptions.S1) }
            }
        });
        entry = posted;
        nextHeartbeat = Time.unscaledTime + heartbeatInterval;
        if (Stopped) CloseEntry(); // cancelled meanwhile
    }

    async void CloseEntry()
    {
        if (entry == null) return;
        string id = entry.Id;
        entry = null;
        try { await LobbyService.Instance.DeleteLobbyAsync(id); }
        catch (Exception exception) { Debug.Log("QuickMatch: entry wasn't deleted, it goes away by itself: " + exception.Message); }
    }

    /// <summary>
    /// Closes our entry and connection, a new one can be started after it
    /// </summary>
    async Task Disconnect()
    {
        CloseEntry();
        Connection.Leave();
        await WaitUntil(() => Connection.ClientStopped && !Connection.networkManager.IsServerStarted, connectTimeout);
    }

    /// <summary>
    /// Waits until the condition is true, the time is up or the search is over
    /// </summary>
    async Task WaitUntil(Func<bool> condition, float maxTime)
    {
        float endTime = Time.unscaledTime + maxTime;
        while (!Stopped && Time.unscaledTime < endTime && !condition()) await Task.Yield();
    }
}

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Scened;
using FishNet.Transporting;
using FishNet.Transporting.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;

/// <summary>
/// Sits on the NetworkManager object and moves between scenes together with it.
/// Hosts and joins through Unity Relay with a lobby code, and turns away anyone past the second player.
/// </summary>
public class ConnectionScript : MonoBehaviour
{
    public static ConnectionScript connectionManager;
    public const int maxPlayers = 2;
    const string relayConnectionType = "dtls"; // encrypted UDP through the relay
    const string rematchScene = "Rematch";

    [HideInInspector] public bool acceptingPlayers = true; // switched off once the match starts, so nobody can join mid game
    [HideInInspector] public bool rejoinAllowed; // server, during a match: a guest whose connection dropped may connect again (replaces their old connection)

    /// <summary>
    /// Code of the lobby this machine is hosting, empty when not hosting
    /// </summary>
    public string joinCode { get; private set; } = "";

    public NetworkManager networkManager { get; private set; }

    /// <summary>
    /// This machine's client isn't connected and isn't trying to (a new JoinAsync can start)
    /// </summary>
    public bool ClientStopped => networkManager.TransportManager.Transport.GetConnectionState(false) == LocalConnectionState.Stopped;

    /// <summary>
    /// This machine runs the server and its own client is connected to it
    /// </summary>
    public bool Hosting => networkManager.IsServerStarted && networkManager.ClientManager.Started;

    /// <summary>
    /// Host: someone else is connected too
    /// </summary>
    public bool GuestConnected => networkManager.ServerManager.Clients.Count > 1;

    UnityTransport unityTransport;
    bool wasConnected = false;

    /// <summary>
    /// Fires on this machine when its client connection is fully started
    /// </summary>
    public static event Action OnLocalConnectionStarted;

    /// <summary>
    /// Fires on this machine when its client connection stops. True if it was connected before (got kicked/host left), false if it never managed to connect
    /// </summary>
    public static event Action<bool> OnLocalConnectionStopped;

    /// <summary>
    /// Server side: the other player disconnected (not someone who was turned away)
    /// </summary>
    public static event Action OnRemotePlayerLeft;
    readonly HashSet<int> turnedAway = new HashSet<int>(); // ClientIds that got kicked, their disconnect isn't a player leaving

    private void Awake()
    {
        connectionManager = this;
        networkManager = GetComponent<NetworkManager>();
        unityTransport = GetComponent<UnityTransport>();
    }

    private void Start()
    {
        // managers get created in NetworkManager.Awake, so subscribing here
        networkManager.ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
        networkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;
    }

    private void OnDestroy()
    {
        if (connectionManager == this) connectionManager = null;
        if (networkManager == null) return;

        if (networkManager.ServerManager != null) networkManager.ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
        if (networkManager.ClientManager != null) networkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
        if (networkManager.SceneManager != null) networkManager.SceneManager.OnLoadEnd -= LoadBoardAfterRematchScene;
    }

    // ===============
    // STARTING / STOPPING
    // ===============

    /// <summary>
    /// Opens a lobby on Unity Relay, then starts a server and joins it on this machine (host = server + client).
    /// Returns the lobby code for the other player. Throws if the online services can't be reached
    /// </summary>
    public async Task<string> HostAsync()
    {
        await SignInAsync();

        // reserving spots on a relay server for the guest and getting a code that points to it.
        // One spare spot: a guest reconnecting can come in before Relay notices their old connection is gone
        Allocation allocation = await RelayService.Instance.CreateAllocationAsync(maxPlayers);
        string code = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);

        unityTransport.SetRelayServerData(allocation.ToRelayServerData(relayConnectionType));

        joinCode = code;
        acceptingPlayers = true;
        networkManager.ServerManager.StartConnection();
        networkManager.ClientManager.StartConnection(); // the host's own client talks to the server locally, not through the relay
        return code;
    }

    /// <summary>
    /// Finds the lobby with given code on Unity Relay and connects to it. Throws if the code is wrong or the services can't be reached
    /// </summary>
    public async Task JoinAsync(string code)
    {
        await SignInAsync();

        JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(NormalizeCode(code));
        unityTransport.SetRelayServerData(allocation.ToRelayServerData(relayConnectionType));

        networkManager.ClientManager.StartConnection();
    }

    /// <summary>
    /// Disconnects from the lobby/match. Hosts also close the server, which kicks the other player
    /// </summary>
    public void Leave()
    {
        joinCode = "";
        if (!ClientStopped) networkManager.ClientManager.StopConnection(); // also while it's still connecting
        if (networkManager.ServerManager.Started) networkManager.ServerManager.StopConnection(true);
    }

    /// <summary>
    /// Leaves and removes the NetworkManager completely. Used when going back to the main menu, so the next lobby starts fresh
    /// </summary>
    public void Shutdown()
    {
        Leave();
        Destroy(gameObject);
    }

    /// <summary>
    /// Host only: loads a fresh Board for both players. FishNet can't reload a scene that is open on clients,
    /// so it goes through the empty "Rematch" scene first
    /// </summary>
    public void RestartMatch()
    {
        if (!networkManager.IsServerStarted) return;

        networkManager.SceneManager.OnLoadEnd += LoadBoardAfterRematchScene;
        networkManager.SceneManager.LoadGlobalScenes(new SceneLoadData(rematchScene) { ReplaceScenes = ReplaceOption.All });
    }

    void LoadBoardAfterRematchScene(SceneLoadEndEventArgs args)
    {
        if (!args.QueueData.AsServer || args.LoadedScenes.Length == 0 || args.LoadedScenes[0].name != rematchScene) return;

        networkManager.SceneManager.OnLoadEnd -= LoadBoardAfterRematchScene;
        networkManager.SceneManager.LoadGlobalScenes(new SceneLoadData("Board") { ReplaceScenes = ReplaceOption.All });
    }

    // ===============
    // UNITY SERVICES
    // ===============

    /// <summary>
    /// Relay needs a signed in player. Players never see this: it's an anonymous account made on the spot
    /// </summary>
    public static async Task SignInAsync()
    {
        if (UnityServices.State == ServicesInitializationState.Uninitialized)
        {
            // every launch gets its own anonymous profile, so two copies of the game on one computer
            // (Multiplayer Play Mode, or two builds) don't share the same player and can join each other
            InitializationOptions options = new InitializationOptions();
            options.SetProfile("p" + Guid.NewGuid().ToString("N").Substring(0, 20));
            await UnityServices.InitializeAsync(options);
        }
        while (UnityServices.State == ServicesInitializationState.Initializing) await Task.Yield();

        if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    /// <summary>
    /// Codes are typed by people, so ignoring spaces and letter case
    /// </summary>
    public static string NormalizeCode(string code) => (code ?? "").Replace(" ", "").Replace("-", "").Trim().ToUpperInvariant();

    /// <summary>
    /// The exception from JoinAsync means the lobby doesn't exist anymore (host left), so trying again won't help
    /// </summary>
    public static bool IsLobbyGone(Exception exception)
    {
        if (exception is AggregateException aggregate && aggregate.InnerException != null) exception = aggregate.InnerException;
        if (!(exception is RelayServiceException relayException)) return false;

        return relayException.Reason == RelayExceptionReason.JoinCodeNotFound
            || relayException.Reason == RelayExceptionReason.AllocationNotFound
            || relayException.Reason == RelayExceptionReason.EntityNotFound;
    }

    /// <summary>
    /// Turns an exception from HostAsync/JoinAsync into a message for the player
    /// </summary>
    public static string GetErrorMessage(Exception exception, bool joining)
    {
        Debug.LogWarning("ConnectionScript: " + exception);

        if (exception is RelayServiceException relayException)
        {
            switch (relayException.Reason)
            {
                case RelayExceptionReason.JoinCodeNotFound:
                case RelayExceptionReason.InvalidRequest:
                case RelayExceptionReason.InvalidArgument:
                case RelayExceptionReason.EntityNotFound:
                case RelayExceptionReason.AllocationNotFound:
                    if (joining) return "No lobby with that code";
                    break;
                case RelayExceptionReason.RateLimited:
                    return "Too many tries, wait a moment and try again";
            }
        }
        return "Couldn't reach the online service, check your internet connection";
    }

    // ===============
    // CONNECTION EVENTS
    // ===============

    /// <summary>
    /// Server side: someone connected or disconnected
    /// </summary>
    void OnRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState == RemoteConnectionState.Stopped)
        {
            if (!turnedAway.Remove(conn.ClientId)) OnRemotePlayerLeft?.Invoke();
            return;
        }

        if (args.ConnectionState != RemoteConnectionState.Started) return;

        // mid match: the guest coming back. Their old connection might not have timed out yet, it's dropped
        if (rejoinAllowed)
        {
            foreach (NetworkConnection other in new List<NetworkConnection>(networkManager.ServerManager.Clients.Values))
            {
                if (other == conn || other.IsLocalClient) continue;
                Debug.Log("ConnectionScript: connection " + conn.ClientId + " rejoins, dropping the old connection " + other.ClientId);
                turnedAway.Add(other.ClientId);
                other.Disconnect(true);
            }
            return;
        }

        // turning away a third player, or anyone joining after the match started
        if (!acceptingPlayers || networkManager.ServerManager.Clients.Count > maxPlayers)
        {
            Debug.Log("ConnectionScript: turning away connection " + conn.ClientId + ", lobby is full or the match has started");
            turnedAway.Add(conn.ClientId);
            conn.Disconnect(true);
        }
    }

    /// <summary>
    /// This machine's client connected or disconnected
    /// </summary>
    void OnClientConnectionState(ClientConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Started)
        {
            wasConnected = true;
            OnLocalConnectionStarted?.Invoke();
        }
        else if (args.ConnectionState == LocalConnectionState.Stopped)
        {
            OnLocalConnectionStopped?.Invoke(wasConnected);
            wasConnected = false;
        }
    }
}

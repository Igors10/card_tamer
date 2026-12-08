using System.Collections.Generic;
using System.Text;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

public enum CommandType : byte
{
    Ready,          // ready button ("Finish placing", workshop "Ready")
    PickColor,      // workshop pencil color
    CreateCard,     // workshop made a card
    DiscardFromHand, // workshop: card destroyed for a coin
    PlayCard,       // placing: card from hand to a lane
    ChooseTarget,   // ability target
    StopDice,       // clicked to stop rolling dice
    AddSticker,     // workshop: sticker put on a card in hand
    Arrange,        // arranging: final order of the field (sent right before Ready)
    Attack,         // battle: attacking card + target
    Choice,         // battle: card picked when a sticker asks (Phantom, Seer guess, hide and swap), -1 = skipped
    AttackStart,    // battle: card dragged out to attack, its unit comes out (target comes later with Attack)
    AttackCancel,   // battle: the attacker went back before a target was picked
    DraftPick       // workshop: empty card taken from the shared starting pool
}

/// <summary>
/// One player decision sent over the network. FishNet sends structs with public fields automatically
/// </summary>
public struct MatchCommand
{
    public int number;      // order given by the server, 0, 1, 2...
    public int seat;        // who made it (set by the server)
    public int senderNr;    // order of the sender's own commands, so the server can skip ones resent after a reconnect
    public int stateNr;     // GameManager.stateNr when it was made
    public CommandType type;

    // values, which ones are used depends on the type
    public int index;           // DiscardFromHand, PlayCard, AddSticker: card in hand. CreateCard: unit preset (CardDatabase.GetAllPresets), -1 = drawing
                                // ChooseTarget: unit in ExecuteManager.targetOptions. StopDice: how many dice
                                // Attack: attacking card in the sender's cardsOnField. Choice: option, -1 = skipped
                                // DraftPick: card in the draft pool
    public int lane;            // PlayCard: field in Player.fields. Attack: target in the other player's cardsOnField
    public int[] order;         // Arrange: for every field position, the card's place in the round start order
    public string cardName;     // CreateCard
    public string abilityName;  // CreateCard: base sticker, AddSticker: the sticker (AbilityObj asset name)
    public bool onRight;        // CreateCard, AddSticker: sticker side
    public Color color;         // PickColor: player color. CreateCard: second color
    public byte[] layer1;       // CreateCard: drawing layers as PNG
    public byte[] layer2;
    public byte[] layer3;       // CreateCard: paper shape, null = none
}

/// <summary>
/// Networked object in the Board scene (does nothing in bot matches).
/// Starts the match: waits until both players have loaded the Board, then the server picks the random seed and the starting player.
/// Commands: clients send their decisions to the server, the server numbers them and sends them to both players,
/// both games apply them in the same order (the sender too, nothing is applied before the server sends it back).
/// </summary>
public class MatchNetwork : NetworkBehaviour
{
    public static MatchNetwork instance;

    // server only
    readonly Dictionary<int, int> seatByClient = new Dictionary<int, int>(); // ClientId -> seat, for players that have loaded the Board
    bool matchStarted;
    int nextCommandNumber;
    readonly List<MatchCommand> history = new List<MatchCommand>(); // every command sent, a reconnecting player gets the ones they missed
    readonly int[] receivedFromSeat = new int[ConnectionScript.maxPlayers]; // how many of each seat's own commands arrived (senderNr)
    readonly Dictionary<int, string> firstSnapshots = new Dictionary<int, string>(); // stateNr -> snapshot of whoever got there first

    // client
    readonly Queue<MatchCommand> commandQueue = new Queue<MatchCommand>();
    int expectedCommandNumber;
    int nextCommandToReceive; // commands below this already arrived (resent ones are skipped)
    readonly Dictionary<int, MatchCommand> receivedEarly = new Dictionary<int, MatchCommand>(); // number -> command that came before an earlier one
    int nextSenderNr;
    readonly List<MatchCommand> unconfirmed = new List<MatchCommand>(); // own commands that haven't come back from the server yet, resent after a reconnect

    void Awake()
    {
        instance = this;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();

        // this player's Board is loaded and the object is spawned (also after reconnecting), telling the server
        ClientLoaded(GameData.localSeat, nextCommandToReceive);
    }

    [ServerRpc(RequireOwnership = false)]
    void ClientLoaded(int seat, int firstMissedCommand, NetworkConnection sender = null)
    {
        if (matchStarted) { Rejoin(sender, seat, firstMissedCommand); return; }

        seatByClient[sender.ClientId] = seat;
        Debug.Log("MatchNetwork: client " + sender.ClientId + " (seat " + seat + ") loaded the Board (" + seatByClient.Count + "/" + ConnectionScript.maxPlayers + ")");

        if (seatByClient.Count < ConnectionScript.maxPlayers) return;
        matchStarted = true;
        ConnectionScript.connectionManager.rejoinAllowed = true;

        int seed = GameRandom.NewSeed();
        int firstSeat = Random.Range(0, ConnectionScript.maxPlayers);
        StartMatchRpc(seed, firstSeat);
    }

    [ObserversRpc]
    void StartMatchRpc(int seed, int firstSeat)
    {
        GameManager.instance.StartOnlineMatch(seed, firstSeat);
    }

    // ==================== RECONNECTING ============================
    // The game keeps going on the host while the guest is gone (it just waits for their moves).
    // When they're back, the server sends every command they missed, they resend their own that never arrived

    /// <summary>
    /// Server: a player's connection dropped and came back with a new connection
    /// </summary>
    void Rejoin(NetworkConnection conn, int seat, int firstMissedCommand)
    {
        Debug.Log("MatchNetwork: client " + conn.ClientId + " (seat " + seat + ") is back, resending commands from " + firstMissedCommand);

        List<int> oldClients = new List<int>();
        foreach (KeyValuePair<int, int> pair in seatByClient) if (pair.Value == seat) oldClients.Add(pair.Key);
        foreach (int clientId in oldClients) seatByClient.Remove(clientId);
        seatByClient[conn.ClientId] = seat;

        ResumeRpc(conn, receivedFromSeat[seat]);
        for (int i = firstMissedCommand; i < history.Count; i++) MissedCommandRpc(conn, history[i]);
        ReconnectedRpc(seat);
    }

    /// <summary>
    /// The reconnected player resends its own commands that didn't reach the server
    /// </summary>
    [TargetRpc]
    void ResumeRpc(NetworkConnection conn, int receivedCount)
    {
        unconfirmed.RemoveAll(command => command.senderNr < receivedCount);
        foreach (MatchCommand command in unconfirmed) CommandServer(command);
    }

    [TargetRpc]
    void MissedCommandRpc(NetworkConnection conn, MatchCommand command)
    {
        ReceiveCommand(command);
    }

    [ObserversRpc]
    void ReconnectedRpc(int seat)
    {
        GameManager.instance.OnPlayerReconnected(seat);
    }

    /// <summary>
    /// Leaving on purpose (menu buttons): the other player doesn't wait for a reconnect. Does nothing in bot matches
    /// </summary>
    public static void QuitMatch()
    {
        if (instance != null && instance.IsClientInitialized) instance.QuitServer();
    }

    [ServerRpc(RequireOwnership = false)]
    void QuitServer(NetworkConnection sender = null)
    {
        if (!seatByClient.TryGetValue(sender.ClientId, out int seat)) return;
        ConnectionScript.connectionManager.rejoinAllowed = false;
        QuitRpc(seat);
    }

    [ObserversRpc]
    void QuitRpc(int seat)
    {
        if (seat != GameData.localSeat) GameManager.instance.OnOpponentLeft();
    }

    // ==================== NOTES ============================
    // Hand drawn notes between the players. Not commands: they don't change the game, so they aren't ordered or kept
    // in the history (a note sent while the other player is reconnecting is lost)

    /// <summary>
    /// Sends the drawing (PNG) to the other player
    /// </summary>
    public void SendNote(byte[] png)
    {
        if (IsClientInitialized) NoteServer(png);
    }

    [ServerRpc(RequireOwnership = false)]
    void NoteServer(byte[] png, NetworkConnection sender = null)
    {
        if (!seatByClient.TryGetValue(sender.ClientId, out int seat)) return;
        NoteRpc(seat, png);
    }

    [ObserversRpc]
    void NoteRpc(int seat, byte[] png)
    {
        if (seat != GameData.localSeat && NotesUI.instance != null) NotesUI.instance.ReceiveNote(png);
    }

    // ==================== COMMANDS ============================

    public void SendReady()
    {
        SendCommand(new MatchCommand { type = CommandType.Ready });
    }

    public void SendPlayCard(int handIndex, int lane)
    {
        SendCommand(new MatchCommand { type = CommandType.PlayCard, index = handIndex, lane = lane });
    }

    public void SendChooseTarget(int optionIndex)
    {
        SendCommand(new MatchCommand { type = CommandType.ChooseTarget, index = optionIndex });
    }

    /// <summary>
    /// The sender's dice already stopped, the other game keeps them rolling until this comes
    /// </summary>
    public void SendStopDice(int count)
    {
        SendCommand(new MatchCommand { type = CommandType.StopDice, index = count });
    }

    // Workshop results: the sender's game applies them right away (the workshop only changes your own hand),
    // the commands are only applied by the other game

    public void SendPickColor(Color color)
    {
        SendCommand(new MatchCommand { type = CommandType.PickColor, color = color });
    }

    /// <summary>
    /// preset = the unit preset used when the canvas was empty, otherwise layers = the drawing
    /// </summary>
    public void SendCreateCard(CreatureObj cardData, UnitPreset preset, Texture2D[] layers)
    {
        MatchCommand command = new MatchCommand
        {
            type = CommandType.CreateCard,
            cardName = cardData.name,
            abilityName = cardData.BaseSticker.name,
            onRight = cardData.stickers[0].onRight,
            color = cardData.secondaryColor,
            index = -1
        };

        if (preset != null) command.index = GameManager.instance.cardDatabase.GetAllPresets().IndexOf(preset);
        else
        {
            command.layer1 = layers[0].EncodeToPNG();
            command.layer2 = layers[1].EncodeToPNG();
            if (layers.Length > 2 && layers[2] != null) command.layer3 = layers[2].EncodeToPNG();
        }

        SendCommand(command);
    }

    public void SendDiscardFromHand(int handIndex)
    {
        SendCommand(new MatchCommand { type = CommandType.DiscardFromHand, index = handIndex });
    }

    public void SendAddSticker(int handIndex, Sticker sticker)
    {
        SendCommand(new MatchCommand { type = CommandType.AddSticker, index = handIndex, abilityName = sticker.ability.name, onRight = sticker.onRight });
    }

    /// <summary>
    /// Arranging is local until Ready, then the order goes to the other game (the sender's game already has it)
    /// </summary>
    public void SendArrange(Player p)
    {
        int[] order = p.cardsOnField.ConvertAll(card => p.roundStartOrder.IndexOf(card)).ToArray();
        SendCommand(new MatchCommand { type = CommandType.Arrange, order = order });
    }

    public void SendAttack(int attackerIndex, int targetIndex)
    {
        SendCommand(new MatchCommand { type = CommandType.Attack, index = attackerIndex, lane = targetIndex });
    }

    public void SendChoice(int optionIndex)
    {
        SendCommand(new MatchCommand { type = CommandType.Choice, index = optionIndex });
    }

    public void SendAttackStart(int attackerIndex)
    {
        SendCommand(new MatchCommand { type = CommandType.AttackStart, index = attackerIndex });
    }

    public void SendAttackCancel()
    {
        SendCommand(new MatchCommand { type = CommandType.AttackCancel });
    }

    /// <summary>
    /// Draft picks are applied by both games when they come back, so both see the picks in the same order
    /// </summary>
    public void SendDraftPick(int poolIndex)
    {
        SendCommand(new MatchCommand { type = CommandType.DraftPick, index = poolIndex });
    }

    void SendCommand(MatchCommand command)
    {
        command.stateNr = GameManager.instance.stateNr;
        command.senderNr = nextSenderNr++;
        unconfirmed.Add(command);

        // while reconnecting it waits in unconfirmed, ResumeRpc sends it
        Debug.Log("MatchNetwork: sending " + command.type);
        if (IsClientInitialized) CommandServer(command);
    }

    [ServerRpc(RequireOwnership = false)]
    void CommandServer(MatchCommand command, NetworkConnection sender = null)
    {
        if (!seatByClient.TryGetValue(sender.ClientId, out int seat)) return;

        // already got it (resent after a reconnect)
        if (command.senderNr < receivedFromSeat[seat]) return;
        receivedFromSeat[seat] = command.senderNr + 1;

        command.seat = seat;
        command.number = nextCommandNumber++;
        history.Add(command);
        CommandRpc(command);
    }

    [ObserversRpc]
    void CommandRpc(MatchCommand command)
    {
        ReceiveCommand(command);
    }

    /// <summary>
    /// After a reconnect, new commands can arrive before the resent missed ones, so they're put back in order here
    /// </summary>
    void ReceiveCommand(MatchCommand command)
    {
        // already got it before the connection dropped
        if (command.number < nextCommandToReceive) return;
        receivedEarly[command.number] = command;

        while (receivedEarly.TryGetValue(nextCommandToReceive, out MatchCommand next))
        {
            receivedEarly.Remove(nextCommandToReceive);
            nextCommandToReceive++;

            if (next.seat == GameData.localSeat) unconfirmed.RemoveAll(sent => sent.senderNr <= next.senderNr);
            commandQueue.Enqueue(next);
        }
    }

    void Update()
    {
        // applying commands in order, each one waits until this game is at the point where it was made
        while (commandQueue.Count > 0 && CanApply(commandQueue.Peek()))
        {
            Apply(commandQueue.Dequeue());
        }
    }

    bool CanApply(MatchCommand command)
    {
        GameManager gm = GameManager.instance;

        // the other player is already in the next state (skipped animations), waiting until we get there too
        if (command.stateNr > gm.stateNr) return false;

        // targets and choices wait until this game is asking for one too (the other game might still be animating)
        if (command.type == CommandType.ChooseTarget) return gm.executeManager.targetOptions != null;
        if (command.type == CommandType.Choice) return FightManager.instance.WaitingForChoice;

        // picks wait until this game's draft has started too (the rat can still be talking here)
        if (command.type == CommandType.DraftPick) return gm.managerUI.workshop.draft.IsDrafting;

        // own commands were made on our turn, so they fit right away
        if (command.seat == GameData.localSeat) return true;

        // the other player's attacker is out (AttackStart), its target or cancel comes next
        if (command.type == CommandType.Attack || command.type == CommandType.AttackCancel) return FightManager.instance.RemoteAttackPending;

        // the other player's dice have to be rolling here too
        if (command.type == CommandType.StopDice) return D6.CountRolling(gm.opponent) >= command.index;

        // the other player's moves wait until it's their turn here too (in the workshop and while arranging both act at the same time)
        return gm.currentState == GameState.BUYING || gm.currentState == GameState.PLACING || gm.waitingForRemote;
    }

    void Apply(MatchCommand command)
    {
        GameManager gm = GameManager.instance;

        if (command.number != expectedCommandNumber) Debug.LogError("MatchNetwork: expected command " + expectedCommandNumber + ", got " + command.number);
        if (command.stateNr < gm.stateNr) Debug.LogError("MatchNetwork: command " + command.number + " is from an earlier state (" + command.stateNr + ", now " + gm.stateNr + "), games are out of sync");
        expectedCommandNumber = command.number + 1;

        Player p = (command.seat == GameData.localSeat) ? gm.player : gm.opponent;
        if (p.isRemote) gm.waitingForRemote = false;

        Debug.Log("MatchNetwork: applying command " + command.number + " " + command.type + " from [" + p.playerName + "]");

        switch (command.type)
        {
            case CommandType.Ready:
                gm.PlayerReady(p);
                break;

            case CommandType.PlayCard:
                ApplyPlayCard(command, p);
                break;

            case CommandType.ChooseTarget:
                ApplyChooseTarget(command);
                break;

            // the sender's game already did these
            case CommandType.StopDice:
                if (p.isRemote) D6.StopDice(p, command.index);
                break;

            case CommandType.PickColor:
                if (p.isRemote) ApplyPickColor(command, p);
                break;

            case CommandType.CreateCard:
                if (p.isRemote) ApplyCreateCard(command, p);
                break;

            case CommandType.DiscardFromHand:
                if (p.isRemote) ApplyDiscardFromHand(command, p);
                break;

            case CommandType.AddSticker:
                if (p.isRemote) ApplyAddSticker(command, p);
                break;

            case CommandType.Arrange:
                if (p.isRemote) ApplyArrange(command, p);
                break;

            case CommandType.Attack:
                ApplyAttack(command, p);
                break;

            case CommandType.Choice:
                FightManager.instance.AnswerChoice(command.index);
                break;

            case CommandType.AttackStart:
                if (command.index < 0 || command.index >= p.cardsOnField.Count) { Debug.LogError("MatchNetwork: no attacker " + command.index + " on [" + p.playerName + "]'s field"); break; }
                FightManager.instance.ApplyAttackStart(p.cardsOnField[command.index]);
                break;

            case CommandType.AttackCancel:
                FightManager.instance.ApplyAttackCancel(p);
                break;

            case CommandType.DraftPick:
                gm.managerUI.workshop.draft.ApplyPick(p, command.index);
                break;
        }
    }

    void ApplyArrange(MatchCommand command, Player p)
    {
        if (command.order == null || command.order.Length != p.roundStartOrder.Count) { Debug.LogError("MatchNetwork: arrange order doesn't fit [" + p.playerName + "]'s field"); return; }

        p.cardsOnField.Clear();
        foreach (int startIndex in command.order) p.cardsOnField.Add(p.roundStartOrder[startIndex]);
        GameManager.instance.handManager.UpdateHandVisuals(p);
    }

    void ApplyAttack(MatchCommand command, Player p)
    {
        Player target = GameManager.instance.GetOpponentOfPlayer(p);
        if (command.index < 0 || command.index >= p.cardsOnField.Count) { Debug.LogError("MatchNetwork: no attacker " + command.index + " on [" + p.playerName + "]'s field"); return; }
        if (command.lane < 0 || command.lane >= target.cardsOnField.Count) { Debug.LogError("MatchNetwork: no target " + command.lane + " on [" + target.playerName + "]'s field"); return; }

        FightManager.instance.ApplyAttack(p.cardsOnField[command.index], target.cardsOnField[command.lane]);
    }

    void ApplyAddSticker(MatchCommand command, Player p)
    {
        if (command.index < 0 || command.index >= p.cardsInHand.Count) { Debug.LogError("MatchNetwork: no card " + command.index + " in [" + p.playerName + "]'s hand"); return; }

        AbilityObj ability = GameManager.instance.cardGenerator.GetAbilityByName(command.abilityName);
        if (ability == null) { Debug.LogError("MatchNetwork: no sticker called " + command.abilityName); return; }

        p.cardsInHand[command.index].AddSticker(new Sticker(ability, command.onRight));
    }

    void ApplyPlayCard(MatchCommand command, Player p)
    {
        if (command.index < 0 || command.index >= p.cardsInHand.Count) { Debug.LogError("MatchNetwork: no card " + command.index + " in [" + p.playerName + "]'s hand"); return; }
        if (command.lane < 0 || command.lane >= p.fields.Length) { Debug.LogError("MatchNetwork: no lane " + command.lane); return; }

        p.fields[command.lane].PlayCardNow(p.cardsInHand[command.index], p);
    }

    void ApplyChooseTarget(MatchCommand command)
    {
        ExecuteManager executeManager = GameManager.instance.executeManager;
        if (command.index < 0 || command.index >= executeManager.targetOptions.Count) { Debug.LogError("MatchNetwork: no target option " + command.index); return; }

        executeManager.effectTarget = executeManager.targetOptions[command.index];
    }

    void ApplyPickColor(MatchCommand command, Player p)
    {
        p.playerColor = command.color;
        p.powerCounter.RefreshColor();
    }

    void ApplyCreateCard(MatchCommand command, Player p)
    {
        GameManager gm = GameManager.instance;

        AbilityObj ability = gm.cardGenerator.GetAbilityByName(command.abilityName);
        if (ability == null) Debug.LogError("MatchNetwork: no ability called " + command.abilityName);

        Sprite[] sprites = (command.index >= 0)
            ? gm.cardDatabase.GetAllPresets()[command.index].sprite
            : new Sprite[] { PngToSprite(command.layer1), PngToSprite(command.layer2), PngToSprite(command.layer3) };

        CreatureObj cardData = gm.cardGenerator.ConstructNewCard(command.cardName, sprites, new Sticker(ability, command.onRight), command.color);
        gm.cardGenerator.CreateCard(cardData, p);
    }

    void ApplyDiscardFromHand(MatchCommand command, Player p)
    {
        if (command.index < 0 || command.index >= p.cardsInHand.Count) { Debug.LogError("MatchNetwork: no card " + command.index + " in [" + p.playerName + "]'s hand"); return; }

        p.cardsInHand[command.index].DestroyCard();
        GameManager.instance.handManager.UpdateHandVisuals(p);
    }

    // ==================== DESYNC CHECK ============================
    // At every state change both games should be exactly the same, so both send a text snapshot
    // and the server compares them. Different = some gameplay code ran differently on the two games

    /// <summary>
    /// Called by GameManager.TransitionGameState (online), before the new state does anything
    /// </summary>
    public void CheckSync()
    {
        if (!IsClientInitialized) return; // reconnecting, this state isn't compared
        SnapshotServer(GameManager.instance.stateNr, GetSnapshot());
    }

    [ServerRpc(RequireOwnership = false)]
    void SnapshotServer(int stateNr, string snapshot)
    {
        // first one waits for the other
        if (!firstSnapshots.TryGetValue(stateNr, out string otherSnapshot)) { firstSnapshots[stateNr] = snapshot; return; }
        firstSnapshots.Remove(stateNr);

        if (snapshot != otherSnapshot) DesyncRpc(stateNr, otherSnapshot, snapshot);
    }

    [ObserversRpc]
    void DesyncRpc(int stateNr, string snapshotA, string snapshotB)
    {
        Debug.LogError("MatchNetwork: games are OUT OF SYNC at state " + stateNr + "\n---- game A ----\n" + snapshotA + "\n---- game B ----\n" + snapshotB);
    }

    /// <summary>
    /// Everything gameplay related, seat 0 first so it reads the same on both games
    /// </summary>
    string GetSnapshot()
    {
        GameManager gm = GameManager.instance;
        Player seat0 = (GameData.localSeat == 0) ? gm.player : gm.opponent;
        Player seat1 = gm.GetOpponentOfPlayer(seat0);

        StringBuilder snapshot = new StringBuilder();
        snapshot.Append(gm.currentState).Append(", round ").Append(gm.roundNr).Append(", random numbers used ").Append(GameRandom.CallCount);
        AppendPlayer(snapshot, "seat 0", seat0);
        AppendPlayer(snapshot, "seat 1", seat1);
        return snapshot.ToString();
    }

    static void AppendPlayer(StringBuilder snapshot, string label, Player p)
    {
        snapshot.Append('\n').Append(label).Append(": hp ").Append(p.health)
            .Append(", lost last fight ").Append(p.lostLastFight).Append(", saved power-ups ").Append(p.nextFightPowerUps)
            .Append(", compensation stars ").Append(p.compensationStars);

        snapshot.Append("\n  hand:");
        foreach (Card card in p.cardsInHand) AppendCard(snapshot, card);

        // field in order, face down cards marked with v, phantoms with *
        snapshot.Append("\n  field:");
        foreach (Card card in p.cardsOnField) AppendCard(snapshot, card);

        snapshot.Append("\n  knocked out:");
        foreach (Card card in p.cardsInDiscard) AppendCard(snapshot, card);
    }

    static void AppendCard(StringBuilder snapshot, Card card)
    {
        snapshot.Append(" [").Append(card.cardData.name);
        foreach (Sticker sticker in card.cardData.stickers) snapshot.Append(' ').Append(sticker.ability.name).Append(sticker.onRight ? ">" : "<");
        if (card.faceDown) snapshot.Append(" v");
        if (card.isPhantom) snapshot.Append(" *");
        snapshot.Append(']');
    }

    static Sprite PngToSprite(byte[] png)
    {
        if (png == null || png.Length == 0) return null;

        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        texture.LoadImage(png);
        return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
    }
}

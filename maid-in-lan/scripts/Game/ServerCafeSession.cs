using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MaidInLAN.Core;
using Microsoft.AspNetCore.SignalR.Client;

namespace MaidInLAN.Game;

/// <summary>
/// A café that lives on the server. We show its state and send it commands.
///
/// Threads: SignalR calls our handlers on a background thread. Those handlers only put the
/// message into <see cref="_inbox"/>; <see cref="Update"/> takes it out on Godot's main thread.
/// Never touch State or raise events directly from a handler (docs/MULTIPLAYER_PLAN.md, 4.5).
///
/// Messages the server must send (see docs/SERVER_CHANGES_FOR_CLIENT.md):
///   "Snapshot" (CafeState) - the whole café, several times a second
///   "Event"    (CafeEvent) - one-off things that happened, in order, BEFORE the snapshot that contains them
///   "CafeSaved" (SaveData) - only to the host, at the end of every day: we keep it so the café can be opened again
/// </summary>
public class ServerCafeSession : ICafeSession
{
    /// <summary>What the inbox can hold besides snapshots and events.</summary>
    private record ConnectionClosed(string Reason);

    private readonly HubConnection _connection;
    private readonly ConcurrentQueue<object> _inbox = new();
    private readonly List<CafeEvent> _heldEvents = new();
    private bool _left;

    public int MyPlayerId { get; }
    /// <summary>The 4-letter code of the café we are in (shown in the HUD so friends can join).</summary>
    public string RoomCode { get; }
    public bool IsConnected { get; private set; } = true;
    /// <summary>The day of the last save the server sent us (we are the host), or 0 if none yet.</summary>
    public int SavedDay { get; private set; }

    public CafeState State { get; private set; }
    public event Action<CafeEvent> EventRaised;

    /// <summary>Raised once (on the main thread) when the connection to the server is gone. The text says why.</summary>
    public event Action<string> ConnectionLost;

    public ServerCafeSession(HubConnection connection, CafeState firstState, int myPlayerId, string roomCode)
    {
        MyPlayerId = myPlayerId;
        RoomCode = roomCode;
        _connection = connection;
        State = firstState;

        // These run on a network thread, so they only fill the inbox...
        _connection.On<CafeState>("Snapshot", state => _inbox.Enqueue(state));
        _connection.On<CafeEvent>("Event", e => _inbox.Enqueue(e));
        _connection.On<SaveData>("CafeSaved", save => _inbox.Enqueue(save));
        _connection.Closed += error =>
        {
            _inbox.Enqueue(new ConnectionClosed(error?.Message ?? "The server closed the connection."));
            return Task.CompletedTask;
        };
    }

    // ...and the inbox is emptied here, on Godot's main thread, once per frame.
    public void Update(double delta)
    {
        while (_inbox.TryDequeue(out object message))
        {
            switch (message)
            {
                case CafeState snapshot:
                    State = snapshot;
                    // Events are held back until a snapshot arrives that already contains their result,
                    // so a screen that redraws on "Built" or "StaffHired" shows the new state, not the old one.
                    foreach (var e in _heldEvents) EventRaised?.Invoke(e);
                    _heldEvents.Clear();
                    break;

                case CafeEvent e:
                    _heldEvents.Add(e);
                    break;

                case SaveData save: // we host this café: keep it, so it can be opened again from the title screen
                    SaveSystem.Save(save, SaveSystem.OnlineSavePath);
                    SavedDay = save.Day;
                    break;

                case ConnectionClosed closed when IsConnected && !_left:
                    IsConnected = false;
                    GD.PushWarning($"Lost the connection to the server: {closed.Reason}");
                    ConnectionLost?.Invoke(closed.Reason);
                    break;
            }
        }
    }

    /// <summary>Close the connection on purpose (back to the title screen). Does not raise ConnectionLost.</summary>
    public void Leave()
    {
        if (_left) return;
        _left = true;
        IsConnected = false;
        _ = _connection.DisposeAsync();
    }

    // ------------------------------------------------------------------ commands: pass them on to the server
    // The playerId parameters are ignored on purpose: the server knows who we are from our connection.

    public void TakeOrder(int playerId, int customerId) => Send("TakeOrder", customerId);
    public void PickUpOrder(int playerId) => Send("PickUpOrder");
    public void FinishByHand(int playerId) => Send("FinishByHand");
    public void MoeMoeKyun(int playerId) => Send("MoeMoeKyun");
    public void ServeOrder(int playerId, int customerId) => Send("ServeOrder", customerId);
    public void RepairEquipment(int playerId, string equipmentId) => Send("RepairEquipment", equipmentId);

    public void SpendSkillPoint(int playerId, Skill skill) => Send("SpendSkillPoint", skill);
    public void HireStaff(int candidateId, int playerId) => Send("HireStaff", candidateId);
    public void FireStaff(int staffId, int playerId) => Send("FireStaff", staffId);
    public void BuyPc(string slotId, int playerId) => Send("BuyPc", slotId);
    public void UpgradeSlot(string slotId, int playerId) => Send("UpgradeSlot", slotId);
    public void BuyDecor(string slotId, DecorItem item, int playerId) => Send("BuyDecor", slotId, item);
    public void BuyKitchen(KitchenItem item, int playerId) => Send("BuyKitchen", item);

    /// <summary>
    /// The "Next shift" button. On a server we can't start the day ourselves: we say we are ready,
    /// and the server starts it (later: once everybody is ready, see the ready-check in M4).
    /// </summary>
    public void StartShift() => Send("SetReady", true);

    // Called 60 times a second; sending every 4th time (about 15 per second) is plenty.
    private int _frames;
    public void ReportPosition(int playerId, Point2 position)
    {
        if (++_frames % 4 == 0) Send("ReportPosition", position.X, position.Y);
    }

    // The server works out stamina, so we only tell it what the keys say - and only when that changes.
    private bool _sentMoving, _sentSprint;
    public void UpdateMovement(int playerId, bool isMoving, bool wantsToSprint, double delta)
    {
        if (isMoving == _sentMoving && wantsToSprint == _sentSprint) return;
        _sentMoving = isMoving;
        _sentSprint = wantsToSprint;
        Send("SetMovement", isMoving, wantsToSprint);
    }

    /// <summary>Sends a command without waiting for it. Problems are logged instead of crashing the game.</summary>
    private void Send(string method, params object[] args)
    {
        if (!IsConnected || _connection.State != HubConnectionState.Connected) return;
        _ = SendAndLogErrors(method, args);
    }

    private async Task SendAndLogErrors(string method, object[] args)
    {
        try
        {
            await _connection.SendCoreAsync(method, args);
        }
        catch (Exception e)
        {
            GD.PushWarning($"Could not send {method} to the server: {e.Message}");
        }
    }
}

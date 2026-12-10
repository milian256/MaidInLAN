using System;
using MaidInLAN.Core;
using Microsoft.AspNetCore.SignalR.Client;

namespace MaidInLAN.Game;

/// <summary>A café that lives on the server. We show its state and send it commands.</summary>
public class ServerCafeSession : ICafeSession
{
    private readonly HubConnection _connection;
    private CafeState _newest;
    private int _frames;

    public int MyPlayerId { get; }

    public CafeState State { get; private set; }
    public event Action<CafeEvent> EventRaised;

    public ServerCafeSession(HubConnection connection, CafeState firstState, int myPlayerId)
    {
        MyPlayerId = myPlayerId;
        _connection = connection;
        State = firstState;
        _newest = firstState;
        // This runs on a network thread, so we only remember the snapshot here...
        _connection.On<CafeState>("Snapshot", state => _newest = state);
    }

    // ...and start using it here, on Godot's main thread.
    public void Update(double delta) => State = _newest;

    // Commands: pass them on to the server
    public void TakeOrder(int playerId, int customerId) => _connection.SendAsync("TakeOrder", customerId);
    public void PickUpOrder(int playerId) => _connection.SendAsync("PickUpOrder");
    public void ServeOrder(int playerId, int customerId) => _connection.SendAsync("ServeOrder", customerId);
    public void RepairEquipment(int playerId, string equipmentId) => _connection.SendAsync("RepairEquipment", equipmentId);

    // Called 60 times a second; sending every 4th time is plenty
    public void ReportPosition(int playerId, Point2 position)
    {
        if (++_frames % 4 == 0) _connection.SendAsync("ReportPosition", position.X, position.Y);
    }

    // Not connected to the server yet
    public void StartShift() { }
    public void UpdateMovement(int playerId, bool isMoving, bool wantsToSprint, double delta) { }
    public void SpendSkillPoint(int playerId, Skill skill) { }
    public void HireStaff(int candidateId, int playerId) { }
    public void FireStaff(int staffId, int playerId) { }
    public void BuyPc(string slotId, int playerId) { }
    public void UpgradeSlot(string slotId, int playerId) { }
    public void BuyDecor(string slotId, DecorItem item, int playerId) { }
}
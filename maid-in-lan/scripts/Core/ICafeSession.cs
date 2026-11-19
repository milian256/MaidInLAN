using System;

namespace MaidInLAN.Core;

/// <summary>
/// The boundary between the Godot client and "the café" (the game rules + state).
///
/// The client only ever does two things with it:
///   1. send COMMANDS (TakeOrder, ServeOrder, ...) - they return nothing;
///   2. read the resulting STATE and listen to EVENTS.
///
/// Today LocalCafeSession runs the rules inside the game. Later a ServerCafeSession can
/// implement the same interface by POSTing commands to the ASP.NET server and replacing
/// State with the snapshot it receives. Because commands never return results directly,
/// the gameplay/UI code does not have to change when the answer starts arriving over the network.
/// </summary>
public interface ICafeSession
{
    CafeState State { get; }

    /// <summary>Raised for one-off feedback (see CafeEvent).</summary>
    event Action<CafeEvent> EventRaised;

    /// <summary>Called every frame. Local: simulate the rules. Server: poll / apply received updates.</summary>
    void Update(double delta);

    void StartShift();
    void TakeOrder(int playerId, int customerId);
    void PickUpOrder(int playerId);
    void ServeOrder(int playerId, int customerId);
    void RepairEquipment(int playerId, string equipmentId);
}

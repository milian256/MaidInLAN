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

    /// <summary>
    /// Called every physics frame by the player's character. Walking itself happens in the client;
    /// this applies the stamina rules and decides whether the player may sprint (read
    /// PlayerState.IsSprinting afterwards). With a server, the client runs the same rule locally for
    /// instant response and sends it along with its position, so the server can check it.
    /// </summary>
    void UpdateMovement(int playerId, bool isMoving, bool wantsToSprint, double delta);

    void TakeOrder(int playerId, int customerId);
    void PickUpOrder(int playerId);
    /// <summary>Finish the oldest order that needs a hand step (sent after holding the key at the counter).</summary>
    void FinishByHand(int playerId);
    /// <summary>"Moe moe kyun!" right after serving a speciality: extra tip and mood.</summary>
    void MoeMoeKyun(int playerId);
    void ServeOrder(int playerId, int customerId);
    void RepairEquipment(int playerId, string equipmentId);

    /// <summary>Spend one unspent skill point (between days, from the summary screen).</summary>
    void SpendSkillPoint(int playerId, Skill skill);

    /// <summary>Hire one of today's candidates (between days only). Their wage is paid every evening.</summary>
    void HireStaff(int candidateId, int playerId);

    void FireStaff(int staffId, int playerId);

    // Building (between days only). Each command checks the price and reports problems as ActionRejected.
    void BuyPc(string slotId, int playerId);
    void UpgradeSlot(string slotId, int playerId);
    void BuyDecor(string slotId, DecorItem item, int playerId);
    void BuyKitchen(KitchenItem item, int playerId);

    /// <summary>
    /// Called every physics frame with where the player's character is now (world pixels).
    /// Local: just stores it. Server: sends it, so the other players can see where you are.
    /// </summary>
    void ReportPosition(int playerId, Point2 position);
}

namespace MaidInLAN.Core;

/// <summary>
/// The answer to "CreateRoom" / "JoinRoom". Server and game both use this same type.
/// Ok == false: <see cref="Error"/> says why, in words a player can read.
/// Ok == true: you are in room <see cref="Code"/> and your player number is <see cref="PlayerId"/>.
/// </summary>
public record JoinResult(bool Ok, string Error, string Code, int PlayerId)
{
    public static JoinResult Fail(string error) => new(false, error, "", 0);
    public static JoinResult Success(string code, int playerId) => new(true, "", code, playerId);
}

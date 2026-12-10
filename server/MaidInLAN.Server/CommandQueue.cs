using System.Collections.Concurrent;
using MaidInLAN.Core;

public class CommandQueue
{
    public ConcurrentQueue<Action<ICafeSession>> Commands { get; } = new();
}
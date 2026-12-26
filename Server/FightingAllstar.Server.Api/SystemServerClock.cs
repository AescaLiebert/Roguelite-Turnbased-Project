using FightingAllstar.Server.Application;

namespace FightingAllstar.Server.Api;

public sealed class SystemServerClock : IServerClock
{
    public long UtcNowUnixSeconds => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
}

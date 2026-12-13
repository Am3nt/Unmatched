using Unmatched.Input;

namespace Unmatched.UI.Services;

/// <param name="UserId">Our id inside the room (U_0001 is the host).</param>
public record RoomInfo(string Code, string HostName, string UserId, bool IsHost, string PlayerName);

/// <summary>Hero is null until the player has picked one.</summary>
public record PlayerState(string UserId, string Name, string? Hero);

/// <summary>Who is in the room right now and which hero each player has picked.</summary>
public record RoomState(IReadOnlyList<PlayerState> Players);

/// <summary>
/// What the UI needs from the networking layer. Implement this against the real server later;
/// the screens never need to change.
/// </summary>
public interface IRoomService
{
    /// <summary>The room we are currently in (as host or guest), or null.</summary>
    RoomInfo? CurrentRoom { get; }

    Task<RoomInfo> CreateRoomAsync(string playerName, CancellationToken cancellationToken = default);
    Task<RoomInfo> JoinRoomAsync(string roomCode, string playerName, CancellationToken cancellationToken = default);

    /// <summary>Current players and hero picks, or null if the room no longer exists.</summary>
    Task<RoomState?> GetRoomStateAsync(string roomCode);

    Task SelectHeroAsync(RoomInfo room, string heroId);

    /// <summary>A játékbeli döntések átvitele a két gép között (hálózati játék).</summary>
    IMoveChannel CreateMoveChannel(RoomInfo room);

    /// <summary>Host: deletes the room. Guest: removes themselves from it. Does nothing if not in a room.</summary>
    Task LeaveRoomAsync();
}

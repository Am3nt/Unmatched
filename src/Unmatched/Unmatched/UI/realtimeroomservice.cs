using Unmatched.Data;
using Unmatched.Input;
using Unmatched.Room_Generator;

namespace Unmatched.UI.Services;

/// <summary>
/// The UI's Create / Join / lobby buttons go through this class. Rooms live in the
/// Firebase Realtime Database under /rooms/{code}.
/// </summary>
public class RealtimeRoomService : IRoomService
{
    private const string DefaultMapId = "B.P.R.D. HQ";
    private const int MaxPlayers = 2;
    private const string HostUserId = "U_0001";   // must match Room_generator.HostUserId

    private readonly RealtimeDatabaseClient _db;
    private readonly Room_generator _generator;

    public RoomInfo? CurrentRoom { get; private set; }

    public RealtimeRoomService() : this(new RealtimeDatabaseClient()) { }

    public RealtimeRoomService(RealtimeDatabaseClient db)
    {
        _db = db;
        _generator = new Room_generator(db);
    }

    public async Task<RoomInfo> CreateRoomAsync(string playerName, CancellationToken cancellationToken = default)
    {
        // The hero is picked later, in the lobby, so the room starts with just the map and the host.
        var code = await _generator.CreateRoomAsync(playerName, DefaultMapId);
        CurrentRoom = new RoomInfo(code, playerName, HostUserId, IsHost: true, PlayerName: playerName);
        return CurrentRoom;
    }

    public async Task<RoomInfo> JoinRoomAsync(string roomCode, string playerName, CancellationToken cancellationToken = default)
    {
        var room = await _db.GetRoomAsync(roomCode)
                   ?? throw new InvalidOperationException("Room not found.");

        if (room.Users.Count >= MaxPlayers)
            throw new InvalidOperationException("The room is full.");

        string userId = $"U_{room.Users.Count + 1:D4}";
        await _db.SaveUserAsync(roomCode, userId, new UserData { Name = playerName });

        string hostName = room.Users.TryGetValue(HostUserId, out var host) ? host.Name : "Host";
        CurrentRoom = new RoomInfo(roomCode, hostName, userId, IsHost: false, PlayerName: playerName);
        return CurrentRoom;
    }

    public async Task<RoomState?> GetRoomStateAsync(string roomCode)
    {
        var room = await _db.GetRoomAsync(roomCode);
        if (room == null) return null;

        var players = room.Users
            .OrderBy(u => u.Key)
            .Select(u => new PlayerState(u.Key, u.Value.Name, string.IsNullOrEmpty(u.Value.Hero) ? null : u.Value.Hero))
            .ToList();
        return new RoomState(players);
    }

    public async Task SelectHeroAsync(RoomInfo room, string heroId)
    {
        var hero = HeroCatalog.Find(heroId) ?? throw new ArgumentException("Unknown hero.", nameof(heroId));

        var state = await GetRoomStateAsync(room.Code)
                    ?? throw new InvalidOperationException("The room was closed.");

        if (state.Players.Any(p => p.UserId != room.UserId && p.Hero == hero.Id))
            throw new InvalidOperationException("The other player already chose that hero.");

        await _db.SaveUserAsync(room.Code, room.UserId,
            new UserData { Name = room.PlayerName, Hero = hero.Id, Sidekick = hero.SidekickId });
    }

    public IMoveChannel CreateMoveChannel(RoomInfo room) =>
        new RtdbMoveChannel(_db, room.Code, async () =>
        {
            var state = await GetRoomStateAsync(room.Code);
            return state != null && state.Players.Count >= 2;   // az ellenfél még a szobában van
        });

    public async Task LeaveRoomAsync()
    {
        var room = CurrentRoom;
        CurrentRoom = null;   // first, so a second call (e.g. window close) does not delete twice
        if (room == null) return;

        if (room.IsHost) await _db.DeleteRoomAsync(room.Code);
        else await _db.DeleteUserAsync(room.Code, room.UserId);
    }
}

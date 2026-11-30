using Unmatched.Data;
using Unmatched.UI.Services;
using Unmatched.UI.Ui;

namespace Unmatched.UI.Screens;

/// <summary>
/// Lobby step that opens once both players are in the room: each player picks Arthur or Medusa.
/// The hero the other player picked is locked. Polls the room, so it also notices when the other
/// player leaves or the host closes the room.
/// </summary>
public class HeroSelectScreen : ScreenBase
{
    private const int PollIntervalMs = 1500;

    private readonly IRoomService _rooms;
    private readonly RoomInfo _room;
    private readonly Action _onLeave;
    private readonly Action _onRoomClosed;
    private readonly CancellationTokenSource _cts = new();

    private readonly Label _playersLabel = Theme.Muted("", 32);
    private readonly Label _status = Theme.Status();
    private readonly Dictionary<string, Button> _heroButtons = new();
    private readonly Button _leaveButton;

    private RoomState? _lastState;
    private bool _busy;
    private DateTime _holdStatusUntil = DateTime.MinValue;   // keeps an error visible for a few seconds

    /// <param name="onLeave">Called after we left the room (the host's room is deleted).</param>
    /// <param name="onRoomClosed">Called when the room disappeared under us (the host left).</param>
    public HeroSelectScreen(IRoomService rooms, RoomInfo room, Action onLeave, Action onRoomClosed)
    {
        _rooms = rooms;
        _room = room;
        _onLeave = onLeave;
        _onRoomClosed = onRoomClosed;

        Content.Controls.Add(Theme.Heading("Choose your hero"));
        Content.Controls.Add(Theme.Muted($"Room {room.Code}"));
        Content.Controls.Add(_playersLabel);

        foreach (var hero in HeroCatalog.All)
        {
            var button = Theme.SecondaryButton(hero.DisplayName, () => _ = SelectAsync(hero));
            button.Enabled = false;   // enabled once we know both players are here
            _heroButtons[hero.Id] = button;
            Content.Controls.Add(button);
        }

        Content.Controls.Add(_status);

        _leaveButton = Theme.SecondaryButton("Leave room", () => _ = LeaveAsync());
        Content.Controls.Add(_leaveButton);

        _playersLabel.Text = $"{room.PlayerName}  vs  …";
        Theme.SetStatus(_status, "Loading room…", StatusKind.Info);

        _ = WatchAsync();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _cts.Cancel();   // stops the polling loop
        base.Dispose(disposing);
    }

    // ---------- polling ----------

    private async Task WatchAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                await RefreshAsync();
                await Task.Delay(PollIntervalMs, _cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
            // screen closed
        }
    }

    private async Task RefreshAsync()
    {
        try
        {
            var state = await _rooms.GetRoomStateAsync(_room.Code);
            if (IsDisposed || _cts.IsCancellationRequested) return;

            if (state == null)
            {
                // The host left and deleted the room.
                _cts.Cancel();
                try { await _rooms.LeaveRoomAsync(); } catch (Exception) { }   // only clears the local state
                if (!IsDisposed) _onRoomClosed();
                return;
            }

            Apply(state);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (IsDisposed) return;
            if (DateTime.UtcNow >= _holdStatusUntil)
                Theme.SetStatus(_status, "Connection problem, retrying…", StatusKind.Error);
        }
    }

    // ---------- showing the state ----------

    private (PlayerState? Me, PlayerState? Opponent) Split(RoomState state) =>
        (state.Players.FirstOrDefault(p => p.UserId == _room.UserId),
         state.Players.FirstOrDefault(p => p.UserId != _room.UserId));

    private void Apply(RoomState state)
    {
        _lastState = state;
        var (me, opponent) = Split(state);

        _playersLabel.Text = $"{_room.PlayerName}  vs  {opponent?.Name ?? "…"}";
        UpdateButtons(state);

        if (DateTime.UtcNow >= _holdStatusUntil)
            UpdateStatus(me, opponent);
    }

    private void UpdateButtons(RoomState? state)
    {
        var (me, opponent) = state == null ? (null, null) : Split(state);
        bool bothHere = opponent != null;

        foreach (var hero in HeroCatalog.All)
        {
            var button = _heroButtons[hero.Id];
            bool mine = me?.Hero == hero.Id;
            bool takenByOpponent = opponent?.Hero == hero.Id;

            button.Text = takenByOpponent ? $"{hero.DisplayName}  (picked by {opponent!.Name})"
                        : mine ? $"{hero.DisplayName}  ✓"
                        : hero.DisplayName;

            button.Enabled = bothHere && !takenByOpponent && !_busy;
            button.BackColor = mine ? Theme.Accent : Theme.Surface;
            button.FlatAppearance.MouseOverBackColor = mine ? Theme.AccentHover : Theme.SurfaceHover;
            button.FlatAppearance.MouseDownBackColor = button.FlatAppearance.MouseOverBackColor;
        }
    }

    private void UpdateStatus(PlayerState? me, PlayerState? opponent)
    {
        if (opponent == null)
            Theme.SetStatus(_status, "The other player left. Waiting for someone to join…", StatusKind.Info);
        else if (me?.Hero != null && opponent.Hero != null)
            Theme.SetStatus(_status, "Both heroes chosen. (The game itself is not implemented yet.)", StatusKind.Success);
        else if (me?.Hero != null)
            Theme.SetStatus(_status, $"Waiting for {opponent.Name} to choose…", StatusKind.Info);
        else
            Theme.SetStatus(_status, "Pick your hero.", StatusKind.Info);
    }

    // ---------- actions ----------

    private async Task SelectAsync(HeroOption hero)
    {
        if (_busy) return;
        _busy = true;
        UpdateButtons(_lastState);

        try
        {
            await _rooms.SelectHeroAsync(_room, hero.Id);
            _holdStatusUntil = DateTime.MinValue;
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _holdStatusUntil = DateTime.UtcNow.AddSeconds(5);
            Theme.SetStatus(_status, $"Could not select hero: {ex.Message}", StatusKind.Error);
        }
        finally
        {
            _busy = false;
            if (!IsDisposed) UpdateButtons(_lastState);
        }
    }

    /// <summary>Host: deletes the room. Guest: removes themselves from it. Then goes back.</summary>
    private async Task LeaveAsync()
    {
        _leaveButton.Enabled = false;
        _cts.Cancel();

        try { await _rooms.LeaveRoomAsync(); }
        catch (Exception) { /* best effort: if we are offline the room stays in the database */ }

        if (!IsDisposed) _onLeave();
    }
}
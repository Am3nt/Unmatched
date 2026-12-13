using Unmatched.Data;
using Unmatched.UI.Services;
using Unmatched.UI.Ui;

namespace Unmatched.UI.Screens;

/// <summary>
/// Lobby step that opens once both players are in the room: each player picks Arthur or Medusa
/// by clicking the hero's card. The hero the other player picked is locked. Polls the room, so it
/// also notices when the other player leaves or the host closes the room.
/// </summary>
public class HeroSelectScreen : ScreenBase
{
    private const int PollIntervalMs = 1500;
    private const int ImageHeight = 160;
    private const int ButtonHeight = 48;
    private const int ImageButtonGap = 6;
    private const int CardGap = 10;

    private readonly IRoomService _rooms;
    private readonly RoomInfo _room;
    private readonly Action _onLeave;
    private readonly Action _onRoomClosed;
    private readonly Action<RoomState> _onBothReady;
    private readonly CancellationTokenSource _cts = new();

    private readonly Label _playersLabel = Theme.Muted("", 32);
    private readonly Label _status = Theme.Status();
    private readonly Dictionary<string, Button> _heroButtons = new();
    private readonly Dictionary<string, Panel> _heroFrames = new();
    private readonly List<Bitmap> _images = new();
    private readonly Button _leaveButton;

    private RoomState? _lastState;
    private bool _busy;
    private bool _starting;   // mindkét hős megvan, a játékképernyő nyílik
    private DateTime _holdStatusUntil = DateTime.MinValue;   // keeps an error visible for a few seconds

    /// <param name="onLeave">Called after we left the room (the host's room is deleted).</param>
    /// <param name="onRoomClosed">Called when the room disappeared under us (the host left).</param>
    /// <param name="onBothReady">Called once both players have chosen a hero (opens the game screen).</param>
    public HeroSelectScreen(IRoomService rooms, RoomInfo room, Action onLeave, Action onRoomClosed, Action<RoomState> onBothReady)
    {
        SetBackgroundImage(@"Unmatched-Character-Object\card_images\Maps\Unmatched_main_screen.jpg");
        _rooms = rooms;
        _room = room;
        _onLeave = onLeave;
        _onRoomClosed = onRoomClosed;
        _onBothReady = onBothReady;

        Content.Controls.Add(Theme.Heading("Válassz hőst"));
        Content.Controls.Add(Theme.Muted($"Szoba {room.Code}"));
        Content.Controls.Add(_playersLabel);
        Content.Controls.Add(BuildHeroRow());
        Content.Controls.Add(_status);

        _leaveButton = Theme.SecondaryButton("Szoba elhagyása", () => _ = LeaveAsync());
        Content.Controls.Add(_leaveButton);

        _playersLabel.Text = $"{room.PlayerName}  vs  …";
        Theme.SetStatus(_status, "Szoba betöltése…", StatusKind.Info);

        _ = WatchAsync();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts.Cancel();   // stops the polling loop
            foreach (var image in _images) image.Dispose();
            _images.Clear();
        }
        base.Dispose(disposing);
    }

    // ---------- building the hero cards ----------

    private Control BuildHeroRow()
    {
        var row = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 8, 0, 8)
        };

        int count = HeroCatalog.All.Count;
        int cardWidth = (Theme.ContentWidth - CardGap * (count - 1)) / count;

        for (int i = 0; i < count; i++)
            row.Controls.Add(BuildHeroCard(HeroCatalog.All[i], cardWidth, last: i == count - 1));

        return row;
    }

    private Control BuildHeroCard(HeroOption hero, int width, bool last)
    {
        var image = HeroImages.Load(hero);
        if (image != null) _images.Add(image);

        // The frame's colour is the card's border: it shows which hero is yours / taken.
        var frame = new Panel
        {
            Location = new Point(0, 0),
            Size = new Size(width, ImageHeight),
            BackColor = Theme.Surface,
            Padding = new Padding(3)
        };

        var picture = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            Image = image,
            BackColor = Theme.Surface,
            Cursor = Cursors.Hand
        };
        frame.Controls.Add(picture);

        var button = Theme.SecondaryButton(hero.DisplayName, () => _ = SelectAsync(hero));
        button.Size = new Size(width, ButtonHeight);
        button.Location = new Point(0, ImageHeight + ImageButtonGap);
        button.Enabled = false;   // enabled once we know both players are here

        // Clicking the picture works like clicking the button.
        picture.Click += (_, _) => { if (button.Enabled) _ = SelectAsync(hero); };

        _heroButtons[hero.Id] = button;
        _heroFrames[hero.Id] = frame;

        var card = new Panel
        {
            Size = new Size(width, ImageHeight + ImageButtonGap + ButtonHeight),
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, last ? 0 : CardGap, 0)
        };
        card.Controls.Add(frame);
        card.Controls.Add(button);
        return card;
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
                Theme.SetStatus(_status, "Kapcsolódási probléma, újrapróbálkozás…", StatusKind.Error);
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

        if (!_starting && me?.Hero != null && opponent?.Hero != null)
            _ = StartGameAsync(state);
    }

    /// <summary>Mindkét játékos választott: rövid várakozás után megnyílik a játékképernyő.</summary>
    private async Task StartGameAsync(RoomState state)
    {
        _starting = true;
        _cts.Cancel();   // a lekérdezés leáll, a játékképernyő magától figyeli a szobát
        foreach (var button in _heroButtons.Values) button.Enabled = false;
        Theme.SetStatus(_status, "Mindkét hős kiválasztva, a játék indul…", StatusKind.Success);

        await Task.Delay(1200);

        // Ha közben a Szoba elhagyása gombra kattintottak (az letiltja magát), nem lépünk tovább.
        if (!IsDisposed && _leaveButton.Enabled) _onBothReady(state);
    }

    private static string Short(string name) => name.Length <= 10 ? name : name[..9] + "…";

    private void UpdateButtons(RoomState? state)
    {
        var (me, opponent) = state == null ? (null, null) : Split(state);
        bool bothHere = opponent != null;

        foreach (var hero in HeroCatalog.All)
        {
            var button = _heroButtons[hero.Id];
            var frame = _heroFrames[hero.Id];
            bool mine = me?.Hero == hero.Id;
            bool takenByOpponent = opponent?.Hero == hero.Id;

            button.Text = takenByOpponent ? $"Már kiválasztva {Short(opponent!.Name)}"
                        : mine ? $"{hero.DisplayName}  ✓"
                        : hero.DisplayName;

            button.Enabled = bothHere && !takenByOpponent && !_busy && !_starting;
            button.BackColor = mine ? Theme.Accent : Theme.Surface;
            button.FlatAppearance.MouseOverBackColor = mine ? Theme.AccentHover : Theme.SurfaceHover;
            button.FlatAppearance.MouseDownBackColor = button.FlatAppearance.MouseOverBackColor;

            frame.BackColor = mine ? Theme.Accent
                            : takenByOpponent ? Theme.TextMuted
                            : Theme.Surface;
        }
    }

    private void UpdateStatus(PlayerState? me, PlayerState? opponent)
    {
        if (opponent == null)
            Theme.SetStatus(_status, "A másik játékos elhagyta a szobát. Várakozás valakinek a csatlakozására…", StatusKind.Info);
        else if (me?.Hero != null && opponent.Hero != null)
            Theme.SetStatus(_status, "Mindkét hős kiválasztva, a játék indul…", StatusKind.Success);
        else if (me?.Hero != null)
            Theme.SetStatus(_status, $"Várakozás {opponent.Name} kiválasztására…", StatusKind.Info);
        else
            Theme.SetStatus(_status, "Válassz hőst.", StatusKind.Info);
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
            Theme.SetStatus(_status, $"Nem sikerült kiválasztani a hőst: {ex.Message}", StatusKind.Error);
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
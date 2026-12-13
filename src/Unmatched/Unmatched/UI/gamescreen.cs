using System.Text;
using Unmatched.Core.Battles;
using Unmatched.Core.Board;
using Unmatched.Core.Cards;
using Unmatched.Core.Game;
using Unmatched.Core.Players;
using Unmatched.Data;
using Unmatched.Input;
using Unmatched.UI.Services;
using Unmatched.UI.Ui;

namespace Unmatched.UI.Screens;

/// <summary>
/// Kik játszanak és milyen hősökkel. A Seed-ből számolódik minden véletlen (keverés, kezdőjátékos).
/// Hálózati játéknál (Networked) a LocalKey / OpponentKey a két felhasználó azonosítója a szobában.
/// </summary>
public record GameParticipants(
    string LocalName, string LocalHeroId, string OpponentName, string OpponentHeroId, string Seed,
    string LocalKey = "local", string OpponentKey = "bot", bool Networked = false)
{
    /// <summary>A lobbyból: a szobában lévő két játékos, hálózati játékra.</summary>
    public static GameParticipants From(RoomInfo room, RoomState state)
    {
        var me = state.Players.FirstOrDefault(p => p.UserId == room.UserId);
        var opponent = state.Players.FirstOrDefault(p => p.UserId != room.UserId);
        return new GameParticipants(
            room.PlayerName, me?.Hero ?? "", opponent?.Name ?? "Ellenfél", opponent?.Hero ?? "", room.Code,
            LocalKey: room.UserId, OpponentKey: opponent?.UserId ?? "remote", Networked: true);
    }
}

/// <summary>
/// A játékképernyő: egy valódi, játszható játék.
///  - A GameSetup felépíti a játékot (hősök, sidekickek, paklik, kezdőmezők).
///  - A TurnManager viszi a köröket; az ember a UiPlayerInput-on keresztül válaszol a motor kérdéseire.
///  - Hálózati játékban (a lobbyból) mindkét gép lefuttatja a teljes játékot, és csak a döntéseket küldik át egymásnak
///    (NetworkInputRouter, "lockstep"). Gyakorló módban (F10) az ellenfél a gép (BotPlayerInput).
///
///   +-------------------------------------------------------+
///   | Kilépés   a játék állapota (kinek a köre, akciók)     |
///   +-----------------------------------+-------------------+
///   |                                   | harcosok és HP    |
///   |   BoardView (a pálya)             | napló             |
///   +-----------------------------------+ mező adatai       |
///   | PromptBar (kérdés + gombok)       |                   |
///   +-----------------------------------+-------------------+
///   | HandView (a kéz, kártyaképekkel)  | pakli, dobópakli  |
///   +-------------------------------------------------------+
/// A harc közben a pálya fölött a CombatOverlay mutatja a felfordított lapokat és a sebzést.
/// </summary>
public class GameScreen : ScreenBase
{
    private const int SidePanelWidth = 300;
    private const int TopBarHeight = 56;
    private const int PromptBarHeight = 54;
    private const int HandBarHeight = 200;
    private const int HandSidebarWidth = 170;
    private const string LayoutFile = @"Data\Maps\BPRD_HQ.layout.json";
    private const string SpaceHint = "Vidd az egeret egy mező fölé a részletekért.";

    private readonly GameParticipants _participants;
    private readonly IRoomService? _rooms;
    private readonly RoomInfo? _room;
    private readonly Action _onLeave;
    private readonly CancellationTokenSource _cts = new();

    private readonly BoardView _board = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly HandView _hand = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly PromptBar _prompt = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly CombatOverlay _overlay = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 300 };

    // nagyított kártya, amíg az egér egy lap fölött van (a képernyőn lebeg, nem része az elrendezésnek)
    private readonly PictureBox _preview = new()
    {
        Size = new Size(250, 349),
        SizeMode = PictureBoxSizeMode.Zoom,
        BackColor = Theme.Surface,
        Visible = false
    };

    private readonly Label _info = new()
    {
        Location = new Point(180, 0),
        Size = new Size(700, TopBarHeight),
        Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
        ForeColor = Theme.TextPrimary,
        Font = new Font("Segoe UI", 11f),
        TextAlign = ContentAlignment.MiddleLeft,
        AutoEllipsis = true,
        BackColor = Color.Transparent
    };

    private readonly Label _status = new()
    {
        Dock = DockStyle.Fill,
        ForeColor = Theme.TextPrimary,
        Font = new Font("Segoe UI", 9f),
        BackColor = Color.Transparent
    };

    private readonly TextBox _log = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        BorderStyle = BorderStyle.None,
        BackColor = Theme.Surface,
        ForeColor = Theme.TextPrimary,
        Font = new Font("Segoe UI", 9f)
    };

    private readonly Label _spaceInfo = new()
    {
        Dock = DockStyle.Fill,
        ForeColor = Theme.TextMuted,
        Font = new Font("Segoe UI", 9f),
        BackColor = Color.Transparent,
        Text = SpaceHint
    };

    private readonly Label _counts = new()
    {
        Location = new Point(8, 6),
        Size = new Size(HandSidebarWidth - 16, 56),
        ForeColor = Theme.TextPrimary,
        Font = new Font("Segoe UI", 10f),
        BackColor = Color.Transparent
    };

    private readonly Button _leaveButton;
    private readonly Button _myDiscardButton;
    private readonly Button _opponentDiscardButton;

    private MapLayout? _map;
    private GameState? _state;
    private Player? _local;
    private Player? _opponent;
    private TurnManager? _turns;
    private UiPlayerInput? _input;
    private bool _waitingForOpponent;

    /// <summary>A lobbyból: hálózati játék a szobában lévő két játékos között.</summary>
    public GameScreen(IRoomService rooms, RoomInfo room, RoomState state, Action onLeave, Action onRoomClosed)
        : this(GameParticipants.From(room, state), rooms, room, onLeave)
    {
    }

    /// <summary>Gyakorló játék a gép ellen, a lobby nélkül (a MainForm F10 gyorsbillentyűje ezt nyitja meg).</summary>
    public GameScreen(GameParticipants participants, Action onLeave)
        : this(participants, null, null, onLeave)
    {
    }

    private GameScreen(GameParticipants participants, IRoomService? rooms, RoomInfo? room, Action onLeave)
    {
        _participants = participants;
        _rooms = rooms;
        _room = room;
        _onLeave = onLeave;

        Content.Visible = false;   // ez a képernyő nem a középre igazított oszlopot használja

        _leaveButton = Theme.SecondaryButton("Kilépés", () => _ = LeaveAsync());
        _leaveButton.Size = new Size(160, 40);
        _leaveButton.Location = new Point(8, 8);
        _leaveButton.Margin = Padding.Empty;

        _myDiscardButton = MakeHandButton("Saját dobópakli", new Point(8, 66), () => ShowDiscard(_local, "Saját dobópakli"));
        _opponentDiscardButton = MakeHandButton("Ellenfél dobópaklija", new Point(8, 106), () => ShowDiscard(_opponent, "Az ellenfél dobópaklija"));

        // elrendezés: felső sáv / pálya + oldalpanel / kérdés-sáv / kéz
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4,
            BackColor = Color.Transparent
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, SidePanelWidth));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, TopBarHeight));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, PromptBarHeight));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, HandBarHeight));

        var topBar = BuildTopBar();
        root.Controls.Add(topBar, 0, 0);
        root.SetColumnSpan(topBar, 2);

        root.Controls.Add(_board, 0, 1);
        root.Controls.Add(_prompt, 0, 2);

        var side = BuildSidePanel();
        root.Controls.Add(side, 1, 1);
        root.SetRowSpan(side, 2);

        var handBar = BuildHandBar();
        root.Controls.Add(handBar, 0, 3);
        root.SetColumnSpan(handBar, 2);

        Controls.Add(root);
        Controls.Add(_overlay);   // az elrendezés fölött lebeg (harc)
        Controls.Add(_preview);   // az elrendezés fölött lebeg (nagyított kártya)

        _board.SpaceHovered += space => _spaceInfo.Text = space != null ? Describe(space) : SpaceHint;
        _hand.CardHovered += OnCardHovered;

        _timer.Tick += (_, _) => RefreshAll();
        _timer.Start();

        _info.Text = BuildInfo();
        LoadBoard();
        _ = PlayAsync();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts.Cancel();           // megszakítja az ellenfél döntésére várást
            _timer.Stop();
            _timer.Dispose();
            _input?.Cancel();        // a függő kérdés megszakad, a motor leáll
            _preview.Image = null;   // a kártyaképek közösek (CardImages), nem ezt a vezérlőt illeti a felszabadításuk
        }
        base.Dispose(disposing);
    }

    // ---------- felépítés ----------

    private Control BuildTopBar()
    {
        var bar = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = Padding.Empty };
        bar.Controls.Add(_leaveButton);
        bar.Controls.Add(_info);
        return bar;
    }

    private Control BuildSidePanel()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Background,
            Padding = new Padding(10),
            Margin = Padding.Empty
        };

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 200));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));

        table.Controls.Add(_status, 0, 0);
        table.Controls.Add(_log, 0, 1);
        table.Controls.Add(_spaceInfo, 0, 2);

        panel.Controls.Add(table);
        return panel;
    }

    private Control BuildHandBar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Surface,
            Margin = Padding.Empty
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, HandSidebarWidth));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var side = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = Padding.Empty };
        side.Controls.Add(_counts);
        side.Controls.Add(_myDiscardButton);
        side.Controls.Add(_opponentDiscardButton);

        bar.Controls.Add(_hand, 0, 0);
        bar.Controls.Add(side, 1, 0);
        return bar;
    }

    private static Button MakeHandButton(string text, Point location, Action onClick)
    {
        var button = Theme.SecondaryButton(text, onClick);
        button.Size = new Size(HandSidebarWidth - 16, 34);
        button.Location = location;
        button.Margin = Padding.Empty;
        button.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        return button;
    }

    // ---------- a játék ----------

    private async Task PlayAsync()
    {
        try
        {
            _prompt.Idle("Játék előkészítése…");
            if (_map == null) throw new InvalidOperationException("A pálya nem töltődött be.");

            var local = new PlayerSetup(_participants.LocalKey, _participants.LocalName, _participants.LocalHeroId);
            var opponent = new PlayerSetup(_participants.OpponentKey, _participants.OpponentName, _participants.OpponentHeroId);

            // Hálózati játéknál mindkét gépnek ugyanabban a sorrendben kell megadnia a játékosokat (azonosító szerint).
            var setups = new[] { local, opponent };
            if (_participants.Networked) setups = setups.OrderBy(s => s.Key, StringComparer.Ordinal).ToArray();

            var setup = await GameSetup.CreateAsync(_map, setups, _participants.Seed);
            if (IsDisposed) return;

            _state = setup.State;
            _local = setup.PlayersByKey[_participants.LocalKey];
            _opponent = setup.PlayersByKey[_participants.OpponentKey];
            _input = new UiPlayerInput(_board, _hand, _prompt, RefreshAll);
            _state.CombatPresenter = new OverlayPresenter(this);

            IPlayerInput router;
            if (_participants.Networked)
            {
                if (_rooms == null || _room == null)
                    throw new InvalidOperationException("A hálózati játékhoz szoba kell.");

                var network = new NetworkInputRouter(_local, _input, _opponent, _rooms.CreateMoveChannel(_room), _cts.Token);
                network.WaitingForOpponent += waiting => _waitingForOpponent = waiting;
                router = network;
            }
            else
            {
                var bots = new PlayerInputRouter();
                bots.Assign(_local, _input);
                bots.Assign(_opponent, new BotPlayerInput());
                router = bots;
            }

            _state.Logged += AppendLog;
            _turns = new TurnManager();
            _turns.Changed += RefreshAll;

            var catalog = await CardCatalog.GetAsync();
            AppendLog($"Kártyák forrása: {catalog.Source}.");
            foreach (var player in _state.Players)
                AppendLog($"{player.Name}: {string.Join(", ", player.Fighters.Select(f => $"{f.Name} ({f.MaxHealth} HP)"))}");
            AppendLog($"Kezd: {_state.Players[0].Name}.");
            RefreshAll();

            var winner = await _turns.RunGameAsync(_state, router);
            if (IsDisposed) return;

            RefreshAll();
            string result = winner == _local ? "Győztél!" : $"Vesztettél. Győztes: {winner?.Name}";
            _prompt.Show($"Játék vége. {result}", ("Vissza", () => _ = LeaveAsync()));
        }
        catch (OperationCanceledException)
        {
            // kilépés közben megszakadt a játék
        }
        catch (OpponentLeftException)
        {
            if (IsDisposed) return;
            AppendLog("Az ellenfél kilépett a játékból.");
            _prompt.Show("Az ellenfél kilépett. Győztél!", ("Vissza", () => _ = LeaveAsync()));
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            AppendLog($"HIBA: {ex.Message}");
            _prompt.Show("Hiba történt, a részletek a naplóban.", ("Vissza", () => _ = LeaveAsync()));
        }
    }

    // ---------- megjelenítés ----------

    /// <summary>A kéz, a számlálók, az állapot és a pálya frissítése a játék mai állapota szerint.</summary>
    private void RefreshAll()
    {
        if (IsDisposed) return;

        if (_local != null)
        {
            _hand.SetCards(_local.Hand);
            _counts.Text = $"Húzópakli: {_local.DrawPile.Count}\nKéz: {_local.Hand.Count}\nDobópakli: {_local.DiscardPile.Count}";
        }

        _status.Text = BuildStatus();
        _info.Text = BuildInfo();
        _board.Invalidate();
    }

    private string BuildStatus()
    {
        if (_state == null) return "";

        var sb = new StringBuilder();
        foreach (var player in _state.Players)
        {
            string who = player == _local ? "Te" : _participants.Networked ? "Ellenfél" : "Gép";
            string turn = _turns?.Active == player ? "   ◀ köre" : "";
            sb.AppendLine($"{who}: {player.Name}{turn}");
            sb.AppendLine($"   pakli {player.DrawPile.Count} · kéz {player.Hand.Count} · dobó {player.DiscardPile.Count}");
            foreach (var fighter in player.Fighters)
                sb.AppendLine($"   {fighter.Name}: {(fighter.IsDefeated ? "elesett" : $"{fighter.CurrentHealth}/{fighter.MaxHealth}")}");
        }
        return sb.ToString();
    }

    private string BuildInfo()
    {
        string text = $"{_participants.LocalName} ({_participants.LocalHeroId}) vs {_participants.OpponentName} ({_participants.OpponentHeroId})";
        if (_room != null) text = $"Szoba {_room.Code} · {text}";
        if (_turns?.Active is { } active)
            text += $" · {active.Name} köre, hátralévő akciók: {_turns.ActionsRemaining}";
        if (_waitingForOpponent) text += " · az ellenfél gondolkodik…";
        return text;
    }

    private void AppendLog(string message)
    {
        if (!IsDisposed) _log.AppendText(message + Environment.NewLine);
    }

    private string Describe(Space space)
    {
        if (_map == null) return "";

        var layout = _map.LayoutOf(space);
        var zones = string.Join(", ", space.Zones.OrderBy(z => z)
            .Select(z => _map.ZoneNames.TryGetValue(z, out var name) ? name.Replace('_', ' ') : z.ToString()));
        var who = space.Occupant != null ? $"\n{space.Occupant}" : "";
        return $"Mező {layout.Row},{layout.Col}\nZónák: {zones}\nSzomszédok: {space.Adjacent.Count}{who}";
    }

    /// <summary>A dobópakli megtekintése (nyilvános információ).</summary>
    private void ShowDiscard(Player? player, string title)
    {
        if (player == null) return;

        var cards = player.DiscardPile.ToList();
        if (cards.Count == 0)
        {
            AppendLog($"{title}: üres.");
            return;
        }
        CardPickerForm.View(FindForm(), $"{title} ({cards.Count} lap)", cards);
    }

    /// <summary>A kéz fölé vitt kártya nagyított képe a kéz fölött.</summary>
    private void OnCardHovered(Card? card, Rectangle rect)
    {
        if (card == null)
        {
            _preview.Visible = false;
            return;
        }

        var image = CardImages.Load(card);
        if (image == null)
        {
            _preview.Visible = false;
            return;
        }

        // A kártya felső széle fölé kerül; ha nincs elég hely, kisebb lesz, vagy nem jelenik meg.
        var anchor = PointToClient(_hand.PointToScreen(new Point(rect.X + rect.Width / 2, rect.Y)));
        int height = Math.Min(349, anchor.Y - 12);
        if (height < 120)
        {
            _preview.Visible = false;
            return;
        }

        int width = (int)(height * 250f / 349f);
        _preview.Size = new Size(width, height);
        _preview.Image = image;   // közös, gyorsítótárazott kép: nem szabad felszabadítani
        _preview.Location = new Point(
            Math.Clamp(anchor.X - width / 2, 4, Math.Max(4, ClientSize.Width - width - 4)),
            anchor.Y - height - 8);
        _preview.Visible = true;
        _preview.BringToFront();
    }

    // ---------- harc megjelenítése ----------

    /// <summary>A játékmotor harc-eseményeit a CombatOverlay-en mutatja meg (a játék állapotát nem változtatja).</summary>
    private sealed class OverlayPresenter : ICombatPresenter
    {
        private const int RevealMs = 3500;
        private const int DamageMs = 3000;
        private readonly GameScreen _screen;

        public OverlayPresenter(GameScreen screen) { _screen = screen; }

        public async Task RevealAsync(Combat combat)
        {
            if (_screen.IsDisposed) return;
            _screen._overlay.CenterIn(_screen);
            await _screen._overlay.ShowRevealAsync(combat, RevealMs);
        }

        public async Task DamageAsync(Combat combat)
        {
            if (_screen.IsDisposed) return;
            _screen._overlay.CenterIn(_screen);
            await _screen._overlay.ShowDamageAsync(combat, DamageMs);
        }
    }

    // ---------- pálya ----------

    private void LoadBoard()
    {
        try
        {
            var layoutPath = ProjectFiles.Find(LayoutFile);
            if (layoutPath == null) { AppendLog($"HIBA: nem található: {LayoutFile}"); return; }

            var map = MapLayout.LoadFromFile(layoutPath);
            var imagePath = ProjectFiles.Find(map.ImagePath.Replace('/', '\\'));
            if (imagePath == null) { AppendLog($"HIBA: nem található a pálya képe: {map.ImagePath}"); return; }

            using var stream = File.OpenRead(imagePath);
            using var image = Image.FromStream(stream);

            _map = map;
            _board.SetMap(map, new Bitmap(image));   // másolat: a fájl nem záródik le, a nézet birtokolja
        }
        catch (Exception ex)
        {
            AppendLog($"HIBA: a pálya betöltése nem sikerült: {ex.Message}");
        }
    }

    // ---------- kilépés ----------

    /// <summary>Megszakítja a játékot; a lobbyból érkezve a host törli a szobát, a vendég kilép belőle. Utána visszalép.</summary>
    private async Task LeaveAsync()
    {
        _leaveButton.Enabled = false;
        _cts.Cancel();
        _input?.Cancel();

        if (_rooms != null)
        {
            try { await _rooms.LeaveRoomAsync(); }
            catch (Exception) { /* legjobb szándékkal: ha nincs net, a szoba az adatbázisban marad */ }
        }

        if (!IsDisposed) _onLeave();
    }
}

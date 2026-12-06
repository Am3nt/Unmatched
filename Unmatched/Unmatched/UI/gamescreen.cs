using System.Text;
using Unmatched.Core.Board;
using Unmatched.Core.Cards;
using Unmatched.Core.Game;
using Unmatched.Core.Players;
using Unmatched.Data;
using Unmatched.Input;
using Unmatched.UI.Services;
using Unmatched.UI.Ui;

namespace Unmatched.UI.Screens;

/// <summary>Kik játszanak és milyen hősökkel. A Seed-ből számolódik minden véletlen (keverés, kezdőjátékos).</summary>
public record GameParticipants(string LocalName, string LocalHeroId, string OpponentName, string OpponentHeroId, string Seed)
{
    /// <summary>A lobby végéről: a saját és az ellenfél adatai.</summary>
    public static GameParticipants From(RoomInfo room, RoomState state)
    {
        var me = state.Players.FirstOrDefault(p => p.UserId == room.UserId);
        var opponent = state.Players.FirstOrDefault(p => p.UserId != room.UserId);
        return new GameParticipants(room.PlayerName, me?.Hero ?? "", opponent?.Name ?? "Gép", opponent?.Hero ?? "", room.Code);
    }
}

/// <summary>
/// A játékképernyő: egy valódi, játszható játék. A GameSetup felépíti a játékot (hősök, sidekickek, paklik, kezdőmezők),
/// a TurnManager viszi a köröket, az ember a UiPlayerInput-on keresztül, az ellenfél a BotPlayerInput-on keresztül
/// válaszol a motor kérdéseire.
/// IDEIGLENES: az ellenfelet a gép vezérli, a hálózati szinkron még nincs kész. A lobbyból érkezve is ez történik
/// (a másik gép a saját képernyőjén a saját, független játékát játssza).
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

    private readonly BoardView _board = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly HandView _hand = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly PromptBar _prompt = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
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
        Dock = DockStyle.Fill,
        Padding = new Padding(8, 8, 0, 0),
        ForeColor = Theme.TextPrimary,
        Font = new Font("Segoe UI", 10f),
        BackColor = Color.Transparent
    };

    private readonly Button _leaveButton;

    private MapLayout? _map;
    private GameState? _state;
    private Player? _local;
    private TurnManager? _turns;
    private UiPlayerInput? _input;

    /// <summary>A lobbyból: a szobában lévő két játékos.</summary>
    public GameScreen(IRoomService rooms, RoomInfo room, RoomState state, Action onLeave, Action onRoomClosed)
        : this(GameParticipants.From(room, state), rooms, room, onLeave, onRoomClosed)
    {
    }

    /// <summary>Gyakorló játék a lobby nélkül (a MainForm F10 gyorsbillentyűje ezt nyitja meg).</summary>
    public GameScreen(GameParticipants participants, Action onLeave)
        : this(participants, null, null, onLeave, null)
    {
    }

    private GameScreen(GameParticipants participants, IRoomService? rooms, RoomInfo? room, Action onLeave, Action? onRoomClosed)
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
        Controls.Add(_preview);   // az elrendezés fölött lebeg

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
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 170));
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

        bar.Controls.Add(_hand, 0, 0);
        bar.Controls.Add(_counts, 1, 0);
        return bar;
    }

    // ---------- a játék ----------

    private async Task PlayAsync()
    {
        try
        {
            _prompt.Idle("Játék előkészítése…");
            if (_map == null) throw new InvalidOperationException("A pálya nem töltődött be.");

            var setups = new[]
            {
                new PlayerSetup("local", _participants.LocalName, _participants.LocalHeroId),
                new PlayerSetup("bot", _participants.OpponentName, _participants.OpponentHeroId)
            };
            var setup = await GameSetup.CreateAsync(_map, setups, _participants.Seed);
            if (IsDisposed) return;

            _state = setup.State;
            _local = setup.PlayersByKey["local"];
            var opponent = setup.PlayersByKey["bot"];

            var router = new PlayerInputRouter();
            _input = new UiPlayerInput(_board, _hand, _prompt, RefreshAll);
            router.Assign(_local, _input);
            router.Assign(opponent, new BotPlayerInput());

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
        catch (Exception ex)
        {
            if (IsDisposed) return;
            AppendLog($"HIBA: {ex.Message}");
            _prompt.Idle("A játék nem indítható, a részletek a naplóban.");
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
            string who = player == _local ? "Te" : "Gép";
            string turn = _turns?.Active == player ? "   ◀ köre" : "";
            sb.AppendLine($"{who}: {player.Name}{turn}");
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
        if (_room != null) text += " · (ideiglenes: az ellenfelet a gép vezérli)";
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
        _input?.Cancel();

        if (_rooms != null)
        {
            try { await _rooms.LeaveRoomAsync(); }
            catch (Exception) { /* legjobb szándékkal: ha nincs net, a szoba az adatbázisban marad */ }
        }

        if (!IsDisposed) _onLeave();
    }
}
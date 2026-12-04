using Unmatched.Core.Board;
using Unmatched.Core.Cards;
using Unmatched.Core.Players;
using Unmatched.Data;
using Unmatched.UI.Services;
using Unmatched.UI.Ui;

namespace Unmatched.UI.Screens;

/// <summary>
/// A játékképernyő váza: ide lép be mindkét játékos, miután mindketten hőst választottak.
///
///   +-------------------------------------------------------+
///   | Kilépés   Szoba XXXXX · Te (hős) vs Ellenfél (hős)    |
///   +-----------------------------------+-------------------+
///   |                                   | ellenfél kártyája |
///   |   BoardView (a pálya)             | a te kártyád      |
///   |                                   | mező adatai       |
///   +-----------------------------------+-------------------+
///   | HandView (a kéz, kártyaképekkel)  | pakli / gombok    |
///   +-------------------------------------------------------+
///
/// A kártyák a Firestore-ból jönnek (CardCatalog). A saját paklit a szoba kódjából és a felhasználó azonosítójából
/// számolt maggal keveri meg, így ugyanazt a sorrendet bármelyik gép ki tudja számolni.
/// A "Húzás" és "Eldobás" gombok próbagombok: a valódi játékban a Manőver akció húz, a kijátszás dob.
/// </summary>
public class GameScreen : ScreenBase
{
    private const int PollIntervalMs = 1500;
    private const int SidePanelWidth = 300;
    private const int TopBarHeight = 56;
    private const int HandBarHeight = 200;
    private const int HandSidebarWidth = 190;
    private const string LayoutFile = @"Data\Maps\BPRD_HQ.layout.json";
    private const string SpaceHint = "Vidd az egeret egy mező fölé a részletekért.";

    private readonly IRoomService _rooms;
    private readonly RoomInfo _room;
    private readonly Action _onLeave;
    private readonly Action _onRoomClosed;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<Bitmap> _images = new();
    private readonly string _headerText;

    private readonly BoardView _board = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly HandView _hand = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };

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
        BackColor = Color.Transparent
    };

    private readonly Label _spaceInfo = new()
    {
        AutoSize = false,
        Size = new Size(SidePanelWidth - 40, 90),
        ForeColor = Theme.TextMuted,
        Font = new Font("Segoe UI", 10f),
        BackColor = Color.Transparent,
        Margin = new Padding(0, 10, 0, 0),
        Text = SpaceHint
    };

    private readonly Label _counts = new()
    {
        Location = new Point(8, 6),
        Size = new Size(HandSidebarWidth - 16, 58),
        ForeColor = Theme.TextPrimary,
        Font = new Font("Segoe UI", 10f),
        BackColor = Color.Transparent,
        Text = "Kártyák betöltése…"
    };

    private readonly Label _handMessage = new()
    {
        Location = new Point(8, 142),
        Size = new Size(HandSidebarWidth - 16, 52),
        ForeColor = Theme.TextMuted,
        Font = new Font("Segoe UI", 9f),
        BackColor = Color.Transparent
    };

    private readonly Button _leaveButton;
    private readonly Button _drawButton;
    private readonly Button _discardButton;

    private MapLayout? _map;
    private Player? _player;   // a saját pakli, kéz és dobópakli (később a GameState része lesz)

    /// <param name="state">A szoba állapota a hősválasztás végén (kinek mi a hőse).</param>
    /// <param name="onLeave">Kilépés után hívódik (a host szobája törlődik).</param>
    /// <param name="onRoomClosed">Akkor hívódik, ha a szoba megszűnt (a host kilépett).</param>
    public GameScreen(IRoomService rooms, RoomInfo room, RoomState state, Action onLeave, Action onRoomClosed)
    {
        _rooms = rooms;
        _room = room;
        _onLeave = onLeave;
        _onRoomClosed = onRoomClosed;

        Content.Visible = false;   // ez a képernyő nem a középre igazított oszlopot használja

        var me = state.Players.FirstOrDefault(p => p.UserId == room.UserId);
        var opponent = state.Players.FirstOrDefault(p => p.UserId != room.UserId);
        _headerText = $"Szoba {room.Code} · {room.PlayerName} ({HeroName(me)}) vs {opponent?.Name ?? "…"} ({HeroName(opponent)})";
        _info.Text = _headerText;

        _leaveButton = Theme.SecondaryButton("Kilépés", () => _ = LeaveAsync());
        _leaveButton.Size = new Size(160, 40);
        _leaveButton.Location = new Point(8, 8);
        _leaveButton.Margin = Padding.Empty;

        _drawButton = MakeHandButton("Húzás (próba)", new Point(8, 66), DrawCard);
        _discardButton = MakeHandButton("Eldobás (próba)", new Point(8, 104), DiscardSelected);

        // háromsoros elrendezés: felső sáv / pálya + oldalpanel / kéz
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, SidePanelWidth));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, TopBarHeight));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, HandBarHeight));

        var topBar = BuildTopBar();
        root.Controls.Add(topBar, 0, 0);
        root.SetColumnSpan(topBar, 2);

        root.Controls.Add(_board, 0, 1);
        root.Controls.Add(BuildSidePanel(state), 1, 1);

        var handBar = BuildHandBar();
        root.Controls.Add(handBar, 0, 2);
        root.SetColumnSpan(handBar, 2);

        Controls.Add(root);
        Controls.Add(_preview);   // az elrendezés fölött lebeg

        _board.SpaceHovered += space => _spaceInfo.Text = space != null ? Describe(space) : SpaceHint;
        _hand.CardHovered += OnCardHovered;

        LoadBoard();
        _ = LoadCardsAsync(me?.Hero);
        _ = WatchAsync();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts.Cancel();   // leáll a szoba figyelése
            _preview.Image = null;   // a kártyaképek közösek (CardImages), nem ezt a vezérlőt illeti a felszabadításuk
            foreach (var image in _images) image.Dispose();
            _images.Clear();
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

    private Control BuildSidePanel(RoomState state)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Background,
            Padding = new Padding(10),
            Margin = Padding.Empty
        };

        var column = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.Transparent
        };

        // felül az ellenfél, alatta te
        foreach (var player in state.Players.OrderBy(p => p.UserId == _room.UserId ? 1 : 0))
            column.Controls.Add(BuildPlayerCard(player, isMe: player.UserId == _room.UserId));

        column.Controls.Add(_spaceInfo);
        panel.Controls.Add(column);
        return panel;
    }

    private Control BuildPlayerCard(PlayerState player, bool isMe)
    {
        var hero = HeroCatalog.Find(player.Hero);
        var image = hero != null ? HeroImages.Load(hero) : null;
        if (image != null) _images.Add(image);

        // a keret színe: a te kártyád piros
        var frame = new Panel
        {
            Size = new Size(SidePanelWidth - 20, 144),
            BackColor = isMe ? Theme.Accent : Theme.Surface,
            Padding = new Padding(3),
            Margin = new Padding(0, 0, 0, 10)
        };

        var inner = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface };
        frame.Controls.Add(inner);

        inner.Controls.Add(new PictureBox
        {
            Location = new Point(8, 8),
            Size = new Size(96, 122),
            SizeMode = PictureBoxSizeMode.Zoom,
            Image = image,
            BackColor = Theme.Surface
        });

        const int textLeft = 114;
        int textWidth = SidePanelWidth - 20 - 6 - textLeft - 6;

        inner.Controls.Add(MakeCardLabel(player.Name, new Point(textLeft, 10), textWidth, 12f, FontStyle.Bold, Theme.TextPrimary));
        inner.Controls.Add(MakeCardLabel($"Hős: {HeroName(player)}", new Point(textLeft, 44), textWidth, 10f, FontStyle.Regular, Theme.TextPrimary));
        inner.Controls.Add(MakeCardLabel($"Segéd: {hero?.SidekickId ?? "—"}", new Point(textLeft, 70), textWidth, 10f, FontStyle.Regular, Theme.TextMuted));
        if (isMe)
            inner.Controls.Add(MakeCardLabel("● Te vagy", new Point(textLeft, 100), textWidth, 10f, FontStyle.Bold, Theme.Accent));

        return frame;
    }

    private static Label MakeCardLabel(string text, Point location, int width, float size, FontStyle style, Color color) => new()
    {
        Text = text,
        Location = location,
        Size = new Size(width, 26),
        AutoEllipsis = true,
        Font = new Font("Segoe UI", size, style),
        ForeColor = color,
        BackColor = Color.Transparent
    };

    private static Button MakeHandButton(string text, Point location, Action onClick)
    {
        var button = Theme.SecondaryButton(text, onClick);
        button.Size = new Size(HandSidebarWidth - 16, 34);
        button.Location = location;
        button.Margin = Padding.Empty;
        return button;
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
        side.Controls.Add(_drawButton);
        side.Controls.Add(_discardButton);
        side.Controls.Add(_handMessage);

        bar.Controls.Add(_hand, 0, 0);
        bar.Controls.Add(side, 1, 0);
        return bar;
    }

    private static string HeroName(PlayerState? player) =>
        HeroCatalog.Find(player?.Hero)?.DisplayName ?? "—";

    // ---------- kártyák ----------

    /// <summary>Betölti a kártyákat, megépíti a saját paklit, megkeveri és kiosztja a kezdőkezet.</summary>
    private async Task LoadCardsAsync(string? heroId)
    {
        if (heroId == null)
        {
            ShowError("Nincs kiválasztott hős, ezért nincs pakli.");
            return;
        }

        try
        {
            var catalog = await CardCatalog.GetAsync();
            if (IsDisposed) return;

            var deck = catalog.DeckFor(heroId);
            if (deck.Count == 0)
            {
                ShowError($"A(z) '{heroId}' hőshöz nem található kártya a(z) {catalog.Source} adataiban.");
                return;
            }

            // Ugyanabból a szobakódból és felhasználó-azonosítóból bármelyik gép ugyanazt a sorrendet számolja ki.
            var rng = new Random(DeckBuilder.SeedFrom($"{_room.Code}:{_room.UserId}"));
            _player = new Player(_room.PlayerName);
            DeckBuilder.Build(_player, deck, rng);

            _handMessage.Text = $"Kártyák forrása: {catalog.Source}";
            RefreshHand();
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _counts.Text = "Nincs pakli";
            ShowError($"Kártyák: {ex.Message}");
        }
    }

    private void DrawCard()
    {
        if (_player == null) return;

        var card = _player.DrawOne();
        _handMessage.Text = card == null
            ? "Elfogyott a pakli. (A szabály szerint ilyenkor sebzés jár.)"
            : $"Húztál: {card.Name}";
        RefreshHand();
    }

    private void DiscardSelected()
    {
        if (_player == null) return;

        var card = _hand.SelectedCard;
        if (card == null)
        {
            _handMessage.Text = "Előbb kattints egy kártyára a kézben.";
            return;
        }

        _player.Hand.Remove(card);
        _player.DiscardPile.Add(card);
        _handMessage.Text = $"Eldobtad: {card.Name}";
        RefreshHand();
    }

    /// <summary>A kéz és a számlálók frissítése a játékos állapota szerint.</summary>
    private void RefreshHand()
    {
        if (_player == null) return;

        _hand.SetCards(_player.Hand);
        _counts.Text = $"Húzópakli: {_player.DrawPile.Count}\nKéz: {_player.Hand.Count}\nDobópakli: {_player.DiscardPile.Count}";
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
            if (layoutPath == null) { ShowError($"Nem található: {LayoutFile}"); return; }

            var map = MapLayout.LoadFromFile(layoutPath);
            var imagePath = ProjectFiles.Find(map.ImagePath.Replace('/', '\\'));
            if (imagePath == null) { ShowError($"Nem található a pálya képe: {map.ImagePath}"); return; }

            using var stream = File.OpenRead(imagePath);
            using var image = Image.FromStream(stream);

            _map = map;
            _board.SetMap(map, new Bitmap(image));   // másolat: a fájl nem záródik le, a nézet birtokolja
        }
        catch (Exception ex)
        {
            ShowError($"A pálya betöltése nem sikerült: {ex.Message}");
        }
    }

    /// <summary>Hibaüzenet az oldalpanel információs mezőjében (a hosszabb szövegek is elférnek).</summary>
    private void ShowError(string message)
    {
        _spaceInfo.ForeColor = Theme.Error;
        _spaceInfo.Text = message;
    }

    private string Describe(Space space)
    {
        var layout = _map!.LayoutOf(space);
        var zones = string.Join(", ", space.Zones.OrderBy(z => z)
            .Select(z => _map.ZoneNames.TryGetValue(z, out var name) ? name.Replace('_', ' ') : z.ToString()));
        var who = space.Occupant != null ? $"\n{space.Occupant}" : "";
        return $"Mező {layout.Row},{layout.Col}\nZónák: {zones}\nSzomszédok: {space.Adjacent.Count}{who}";
    }

    // ---------- a szoba figyelése ----------

    private async Task WatchAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                await Task.Delay(PollIntervalMs, _cts.Token);

                try
                {
                    var state = await _rooms.GetRoomStateAsync(_room.Code);
                    if (IsDisposed || _cts.IsCancellationRequested) return;

                    if (state == null)
                    {
                        // a host kilépett, a szoba törlődött
                        _cts.Cancel();
                        try { await _rooms.LeaveRoomAsync(); } catch (Exception) { }   // csak a helyi állapotot törli
                        if (!IsDisposed) _onRoomClosed();
                        return;
                    }

                    bool opponentHere = state.Players.Any(p => p.UserId != _room.UserId);
                    _info.ForeColor = opponentHere ? Theme.TextPrimary : Theme.Error;
                    _info.Text = opponentHere ? _headerText : $"{_headerText} · az ellenfél kilépett";
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    if (IsDisposed) return;
                    _info.ForeColor = Theme.Error;
                    _info.Text = "Kapcsolati hiba, újrapróbálkozás…";
                }
            }
        }
        catch (OperationCanceledException)
        {
            // a képernyő bezárult
        }
    }

    /// <summary>Host: törli a szobát. Vendég: kilép belőle. Utána visszalép.</summary>
    private async Task LeaveAsync()
    {
        _leaveButton.Enabled = false;
        _cts.Cancel();

        try { await _rooms.LeaveRoomAsync(); }
        catch (Exception) { /* legjobb szándékkal: ha nincs net, a szoba az adatbázisban marad */ }

        if (!IsDisposed) _onLeave();
    }
}
using Unmatched.Core.Board;
using Unmatched.Core.Fighters;
using Unmatched.Core.Players;
using Unmatched.Data;
using Unmatched.UI.Ui;

namespace Unmatched.UI.Screens;

/// <summary>
/// Fejlesztői próbaképernyő (F9 a főablakban): a pálya képe a mezőkkel és néhány próbafigurával.
/// Kattints egy figurára: kiemeli, hová léphet; kattints egy kiemelt mezőre: odalép. Jobb klikk: mégse.
/// A figurák adatai (életerő, mozgás) csak példák, a valódi értékek a karakterdefinícióból jönnek majd.
/// </summary>
public class BoardPreviewScreen : ScreenBase
{
    private const string LayoutFile = @"Data\Maps\BPRD_HQ.layout.json";
    private const string Hint = "Kattints egy figurára a lépési lehetőségekhez · jobb klikk: mégse";

    private readonly BoardView _board = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };

    private readonly Label _info = new()
    {
        Location = new Point(160, 0),
        Size = new Size(700, 56),
        Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
        ForeColor = Theme.TextPrimary,
        Font = new Font("Segoe UI", 11f),
        TextAlign = ContentAlignment.MiddleLeft,
        BackColor = Color.Transparent
    };

    private MapLayout? _map;
    private Fighter? _selected;

    public BoardPreviewScreen(Action onBack)
    {
        Content.Visible = false;   // ez a képernyő nem a középre igazított oszlopot használja

        var back = Theme.SecondaryButton("Vissza", onBack);
        back.Size = new Size(140, 40);
        back.Location = new Point(8, 8);
        back.Margin = Padding.Empty;

        var topBar = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = Padding.Empty };
        topBar.Controls.Add(back);
        topBar.Controls.Add(_info);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(topBar, 0, 0);
        layout.Controls.Add(_board, 0, 1);
        Controls.Add(layout);

        _board.SpaceClicked += OnSpaceClicked;
        _board.SpaceHovered += space =>
            _info.Text = space != null ? Describe(space) : (_selected == null ? Hint : SelectedText(_selected));
        _board.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Right) CancelSelection();
        };

        LoadMap();
    }

    // ---------- betöltés ----------

    private void LoadMap()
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
            PlaceDemoFighters(map);
            _info.Text = Hint;
        }
        catch (Exception ex)
        {
            ShowError($"A pálya betöltése nem sikerült: {ex.Message}");
        }
    }

    private void ShowError(string message)
    {
        _info.ForeColor = Theme.Error;
        _info.Text = message;
    }

    /// <summary>Próbafigurák a képen látható ◆1..◆4 jelölők mezőin (csak kipróbáláshoz).</summary>
    private static void PlaceDemoFighters(MapLayout map)
    {
        var p1 = new Player("1. játékos");
        var p2 = new Player("2. játékos");

        var arthur = new Hero("Arthur", p1, 18, 2, false);   // a Firestore adatai: 18 HP, mozgás 2, közelharci
        var merlin = new Sidekick("Merlin", arthur, 7, 2, true);   // a Firestore adatai: 7 HP, mozgás 2, távolsági
        var medusa = new Hero("Medúza", p2, 16, 2, true);
        var harpy = new Sidekick("Hárpia", medusa, 1, 3, false);

        PlaceAtMarker(map, 1, arthur);
        PlaceAtMarker(map, 3, merlin);
        PlaceAtMarker(map, 2, medusa);
        PlaceAtMarker(map, 4, harpy);
    }

    private static void PlaceAtMarker(MapLayout map, int marker, Fighter fighter)
    {
        if (map.StartMarkers.TryGetValue(marker, out var space))
            map.Board.Place(fighter, space);
    }

    // ---------- kattintás ----------

    private void OnSpaceClicked(Space space)
    {
        if (_map == null) return;

        // Kiemelt (elérhető) mezőre kattintva a kijelölt figura odalép.
        if (_selected != null && _board.IsHighlighted(space))
        {
            _map.Board.Place(_selected, space);
            CancelSelection();
            _info.Text = Describe(space);
            return;
        }

        if (space.Occupant is Fighter fighter)
        {
            _selected = fighter;
            _board.SetHighlights(_map.Board.ReachableSpaces(fighter, fighter.MoveValue));
            _info.Text = SelectedText(fighter);
        }
        else
        {
            CancelSelection();
        }
    }

    private void CancelSelection()
    {
        _selected = null;
        _board.ClearHighlights();
        _info.Text = Hint;
    }

    private static string SelectedText(Fighter fighter) =>
        $"{fighter} · lépés: {fighter.MoveValue} mező · kattints egy zöld mezőre, jobb klikk: mégse";

    private string Describe(Space space)
    {
        var layout = _map!.LayoutOf(space);
        var zones = string.Join(", ", space.Zones.OrderBy(z => z)
            .Select(z => _map.ZoneNames.TryGetValue(z, out var name) ? name.Replace('_', ' ') : z.ToString()));
        var who = space.Occupant != null ? $" · {space.Occupant}" : "";
        return $"Mező {layout.Row},{layout.Col} · zónák: {zones} · szomszédok: {space.Adjacent.Count}{who}";
    }
}

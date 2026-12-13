using System.Drawing.Drawing2D;
using Unmatched.Core.Board;
using Unmatched.Core.Fighters;
using Unmatched.Core.Players;
using Unmatched.Data;

namespace Unmatched.UI.Ui;

public enum HighlightKind { Reachable, Target, Selected }

/// <summary>
/// A játékpálya: kirajzolja a pálya képét (az ablakhoz igazítva, arányosan), rá a figurákat és a kiemeléseket,
/// és megmondja, melyik mezőre kattintottak. Nem ismeri a szabályokat: a hívó mondja meg, mely mezők választhatók
/// (SetHighlights), a nézet csak azokra enged kattintást. Így ugyanúgy működik, mint az IPlayerInput:
/// mindig a legális lehetőségek közül lehet választani.
/// </summary>
public class BoardView : Control
{
    private static readonly Color[] OwnerPalette =
    {
        Color.FromArgb(255, 196, 0),   // 1. játékos: arany
        Color.FromArgb(150, 90, 230)   // 2. játékos: lila
    };

    private MapLayout? _map;
    private Bitmap? _image;
    private Bitmap? _scaled;            // az ablak méretére előre átméretezett kép (hogy egérmozgásra ne kelljen újraméretezni)
    private Size _scaledFor;
    private RectangleF _imageRect;
    private float _scale = 1f;

    private Space? _hover;
    private readonly Dictionary<Space, HighlightKind> _highlights = new();
    private readonly Dictionary<Player, Color> _ownerColors = new();
    private readonly Dictionary<string, Bitmap?> _tokenImages = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Bal egérgombbal kattintottak egy választható mezőre.</summary>
    public event Action<Space>? SpaceClicked;

    /// <summary>Az egér egy mező fölé ért (vagy null: egyik mező fölött sincs).</summary>
    public event Action<Space?>? SpaceHovered;

    public BoardView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Background;
    }

    /// <summary>A nézet átveszi a kép tulajdonjogát (megszűnésekor felszabadítja).</summary>
    public void SetMap(MapLayout map, Bitmap image)
    {
        _map = map;
        _image?.Dispose();
        _image = image;
        _scaled?.Dispose();
        _scaled = null;
        _highlights.Clear();
        _hover = null;
        Invalidate();
    }

    // ---------- kiemelések ----------

    /// <summary>Kiemeli a megadott mezőket. Amíg van kiemelés, csak ezekre lehet kattintani.</summary>
    public void SetHighlights(IEnumerable<Space> spaces, HighlightKind kind = HighlightKind.Reachable)
    {
        _highlights.Clear();
        foreach (var space in spaces) _highlights[space] = kind;
        Invalidate();
    }

    public void ClearHighlights()
    {
        _highlights.Clear();
        Invalidate();
    }

    public bool IsHighlighted(Space space) => _highlights.ContainsKey(space);

    // ---------- koordináták ----------

    private PointF ToScreen(float x, float y) =>
        new(_imageRect.X + x * _scale, _imageRect.Y + y * _scale);

    private void UpdateTransform()
    {
        if (_map == null || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;

        // a koordináták a layout JSON szerinti képmérethez tartoznak
        float sx = (float)ClientSize.Width / _map.ImageWidth;
        float sy = (float)ClientSize.Height / _map.ImageHeight;
        _scale = Math.Min(sx, sy);

        float w = _map.ImageWidth * _scale;
        float h = _map.ImageHeight * _scale;
        _imageRect = new RectangleF((ClientSize.Width - w) / 2f, (ClientSize.Height - h) / 2f, w, h);
    }

    private void EnsureScaledImage()
    {
        if (_image == null) return;

        var size = new Size(Math.Max(1, (int)Math.Round(_imageRect.Width)),
                            Math.Max(1, (int)Math.Round(_imageRect.Height)));
        if (_scaled != null && _scaledFor == size) return;

        _scaled?.Dispose();
        _scaled = new Bitmap(size.Width, size.Height);
        using var g = Graphics.FromImage(_scaled);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(_image, 0, 0, size.Width, size.Height);
        _scaledFor = size;
    }

    /// <summary>A képernyőpont alatti mező, vagy null.</summary>
    public Space? SpaceAtPoint(Point p)
    {
        if (_map == null) return null;

        foreach (var space in _map.Board.Spaces)
        {
            var layout = _map.LayoutOf(space);
            var center = ToScreen(layout.X, layout.Y);
            float radius = layout.Radius * _scale;
            float dx = p.X - center.X, dy = p.Y - center.Y;
            if (dx * dx + dy * dy <= radius * radius) return space;
        }
        return null;
    }

    // ---------- token portré cache ----------

    private Bitmap? GetTokenImage(Fighter fighter)
    {
        if (_tokenImages.TryGetValue(fighter.Name, out var cached))
            return cached;

        using var loaded = HeroImages.LoadForFighter(fighter);
        var prepared = loaded != null ? PrepareTokenBitmap(loaded) : null;
        _tokenImages[fighter.Name] = prepared;
        return prepared;
    }

    /// <summary>
    /// Négyzetre vágja (álló képnél kissé felfelé igazítva, hogy az arc benne maradjon)
    /// és legfeljebb 256×256-ra méretezi a portrét, hogy az újrarajzolás gyors maradjon.
    /// </summary>
    private static Bitmap PrepareTokenBitmap(Bitmap source)
    {
        int side = Math.Min(source.Width, source.Height);
        int srcX = (source.Width - side) / 2;
        int srcY = source.Height > source.Width ? (source.Height - side) / 4 : 0;
        int targetSize = Math.Min(side, 256);

        var result = new Bitmap(targetSize, targetSize);
        using var g = Graphics.FromImage(result);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawImage(
            source,
            new Rectangle(0, 0, targetSize, targetSize),
            new Rectangle(srcX, srcY, side, side),
            GraphicsUnit.Pixel);
        return result;
    }

    // ---------- rajzolás ----------

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.Clear(BackColor);

        if (_map == null || _image == null || ClientSize.Width <= 0 || ClientSize.Height <= 0)
        {
            TextRenderer.DrawText(g, "Pálya betöltése…", Font, ClientRectangle, Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        UpdateTransform();
        EnsureScaledImage();
        if (_scaled != null)
            g.DrawImageUnscaled(_scaled, (int)Math.Round(_imageRect.X), (int)Math.Round(_imageRect.Y));

        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var space in _map.Board.Spaces)
            DrawSpace(g, space);
    }

    private void DrawSpace(Graphics g, Space space)
    {
        var layout = _map!.LayoutOf(space);
        var center = ToScreen(layout.X, layout.Y);
        float radius = layout.Radius * _scale;
        var rect = new RectangleF(center.X - radius, center.Y - radius, radius * 2, radius * 2);

        if (_highlights.TryGetValue(space, out var kind))
        {
            var color = HighlightColor(kind);
            using var fill = new SolidBrush(Color.FromArgb(80, color));
            using var ring = new Pen(color, Math.Max(3f, radius * 0.08f));
            g.FillEllipse(fill, rect);
            g.DrawEllipse(ring, rect);
        }

        if (space == _hover)
        {
            using var hoverRing = new Pen(Color.White, Math.Max(2f, radius * 0.05f));
            g.DrawEllipse(hoverRing, rect);
        }

        if (space.Occupant is Fighter fighter)
            DrawToken(g, fighter, center, radius);
    }

    private void DrawToken(Graphics g, Fighter fighter, PointF center, float cellRadius)
    {
        float radius = cellRadius * 0.68f;
        var rect = new RectangleF(center.X - radius, center.Y - radius, radius * 2, radius * 2);
        var color = OwnerColor(fighter.Owner);
        var portrait = GetTokenImage(fighter);

        // Háttérkitöltés a játékos színével (átlátszó PNG-k mögött is szépen látszik)
        using (var fill = new SolidBrush(color))
            g.FillEllipse(fill, rect);

        if (portrait != null)
        {
            var state = g.Save();
            using (var clipPath = new GraphicsPath())
            {
                clipPath.AddEllipse(rect);
                g.SetClip(clipPath, CombineMode.Intersect);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(portrait, rect);
            }
            g.Restore(state);

            // Keret: a játékos színe, a hősnek vastagabb gyűrű + vékony fehér kontúr
            float border = Math.Max(2.5f, cellRadius * (fighter is Hero ? 0.11f : 0.065f));
            if (fighter is Hero)
            {
                using var haloPen = new Pen(Color.White, border + Math.Max(2f, cellRadius * 0.04f));
                g.DrawEllipse(haloPen, rect);
            }
            using (var ownerPen = new Pen(color, border))
                g.DrawEllipse(ownerPen, rect);
        }
        else
        {
            // Tartalék: színes kör + kezdőbetű, ha nincs meg a portré
            float border = Math.Max(2f, cellRadius * (fighter is Hero ? 0.10f : 0.05f));
            using (var pen = new Pen(Color.White, border))
                g.DrawEllipse(pen, rect);

            string letter = fighter.Name.Length > 0 ? fighter.Name[..1].ToUpperInvariant() : "?";
            var textColor = Luma(color) > 140 ? Color.Black : Color.White;
            using (var font = new Font("Segoe UI", Math.Max(8f, radius * 0.95f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(textColor))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(letter, font, brush, rect, format);
        }

        // életerő-buborék a token jobb alsó sarkában
        float hp = radius * 0.44f;
        var hpRect = new RectangleF(center.X + radius * 0.58f - hp, center.Y + radius * 0.58f - hp, hp * 2, hp * 2);
        using (var hpFill = new SolidBrush(Color.FromArgb(20, 20, 26))) g.FillEllipse(hpFill, hpRect);
        using (var hpPen = new Pen(Color.White, Math.Max(1.5f, cellRadius * 0.03f))) g.DrawEllipse(hpPen, hpRect);
        using (var hpFont = new Font("Segoe UI", Math.Max(7f, hp * 1.05f), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var hpBrush = new SolidBrush(Color.White))
        using (var hpFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(fighter.CurrentHealth.ToString(), hpFont, hpBrush, hpRect, hpFormat);
    }

    private Color OwnerColor(Player owner)
    {
        if (!_ownerColors.TryGetValue(owner, out var color))
        {
            color = OwnerPalette[_ownerColors.Count % OwnerPalette.Length];
            _ownerColors[owner] = color;
        }
        return color;
    }

    private static int Luma(Color c) => (int)(0.299 * c.R + 0.587 * c.G + 0.114 * c.B);

    private static Color HighlightColor(HighlightKind kind) => kind switch
    {
        HighlightKind.Reachable => Theme.Success,
        HighlightKind.Target => Theme.Error,
        _ => Color.FromArgb(255, 215, 0)
    };

    // ---------- egér ----------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        var space = SpaceAtPoint(e.Location);
        if (space == _hover) return;

        _hover = space;
        bool clickable = space != null && (_highlights.Count == 0 || _highlights.ContainsKey(space));
        Cursor = clickable ? Cursors.Hand : Cursors.Default;
        SpaceHovered?.Invoke(space);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover == null) return;

        _hover = null;
        SpaceHovered?.Invoke(null);
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left || _hover == null) return;

        // ha van kiemelés, csak a kiemelt (legális) mezőkre lehet kattintani
        if (_highlights.Count > 0 && !_highlights.ContainsKey(_hover)) return;
        SpaceClicked?.Invoke(_hover);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _image?.Dispose();
            _scaled?.Dispose();
            foreach (var bmp in _tokenImages.Values)
                bmp?.Dispose();
            _tokenImages.Clear();
        }
        base.Dispose(disposing);
    }
}
using System.Drawing.Drawing2D;
using Unmatched.Core.Cards;

namespace Unmatched.UI.Ui;

/// <summary>
/// A kéz: a kártyák egymás mellett, a képükkel. Ha nem férnek el, átfedik egymást. Az egér alatti lap kiemelkedik,
/// kattintásra kijelölődik (újabb kattintásra vagy jobb gombbal a kijelölés megszűnik).
/// A nézet nem ismeri a szabályokat: csak azt mutatja, amit a SetCards kap.
/// </summary>
public class HandView : Control
{
    private const float CardAspect = 250f / 349f;   // a kártyaképek 250 x 349 pixelesek
    private const int Pad = 8;
    private const int Lift = 14;                    // ennyivel emelkedik ki a kiemelt / kijelölt lap
    private const int Gap = 10;

    private List<Card> _cards = new();
    private Card? _selected;
    private Card? _hover;
    private HashSet<Card>? _selectable;   // null: minden lap kattintható; egyébként csak ezek

    /// <summary>Bal egérgombbal kattintottak egy lapra.</summary>
    public event Action<Card>? CardClicked;

    /// <summary>Az egér egy lap fölé ért (null: egyik lap fölött sincs). A téglalap a vezérlő koordinátáiban van.</summary>
    public event Action<Card?, Rectangle>? CardHovered;

    public Card? SelectedCard => _selected;

    public HandView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
    }

    public void SetCards(IEnumerable<Card> cards)
    {
        var list = cards.ToList();
        if (list.SequenceEqual(_cards)) return;   // nem változott a kéz: nincs mit újrarajzolni

        _cards = list;
        if (_selected != null && !_cards.Contains(_selected)) _selected = null;
        if (_hover != null && !_cards.Contains(_hover))
        {
            _hover = null;
            CardHovered?.Invoke(null, Rectangle.Empty);
        }
        Invalidate();
    }

    /// <summary>
    /// A játékmotor kérdéséhez: csak a megadott lapokra lehet kattintani, a többi elhalványul.
    /// Null: minden lap kattintható (alapállapot).
    /// </summary>
    public void SetSelectable(IEnumerable<Card>? cards)
    {
        _selectable = cards == null ? null : new HashSet<Card>(cards);
        _selected = null;
        Invalidate();
    }

    // ---------- elrendezés ----------

    /// <summary>Az egyes lapok helye nyugalmi állapotban (kiemelés nélkül).</summary>
    private Rectangle[] RestingRects()
    {
        int n = _cards.Count;
        var rects = new Rectangle[n];
        if (n == 0) return rects;

        int cardH = Math.Max(20, ClientSize.Height - 2 * Pad - Lift);
        int cardW = (int)(cardH * CardAspect);
        int available = ClientSize.Width - 2 * Pad;
        int natural = n * cardW + (n - 1) * Gap;

        int step, startX;
        if (natural <= available)
        {
            step = cardW + Gap;                          // elférnek: középre igazítva, szünettel
            startX = (ClientSize.Width - natural) / 2;
        }
        else
        {
            step = n > 1 ? Math.Max(1, (available - cardW) / (n - 1)) : 0;   // átfedik egymást
            startX = Pad;
        }

        int y = Pad + Lift;
        for (int i = 0; i < n; i++)
            rects[i] = new Rectangle(startX + i * step, y, cardW, cardH);
        return rects;
    }

    private Rectangle VisualRect(Card card, Rectangle resting) =>
        card == _hover || card == _selected
            ? new Rectangle(resting.X, resting.Y - Lift, resting.Width, resting.Height)
            : resting;

    /// <summary>A pont alatti lap. A kiemelt lap van legfelül, utána jobbról balra (a későbbi lapok takarják a korábbiakat).</summary>
    private Card? CardAt(Point p)
    {
        var rects = RestingRects();

        // A találati terület a kiemelés magasságával följebb nyúlik, hogy a lap ne villogjon a széle közelében.
        Rectangle Hit(int i) => new(rects[i].X, rects[i].Y - Lift, rects[i].Width, rects[i].Height + Lift);

        int hoverIndex = _hover == null ? -1 : _cards.IndexOf(_hover);
        if (hoverIndex >= 0 && Hit(hoverIndex).Contains(p)) return _hover;

        for (int i = _cards.Count - 1; i >= 0; i--)
            if (Hit(i).Contains(p)) return _cards[i];
        return null;
    }

    // ---------- rajzolás ----------

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.Clear(BackColor);

        if (_cards.Count == 0)
        {
            TextRenderer.DrawText(g, "Nincs kártya a kézben", Font, ClientRectangle, Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rects = RestingRects();
        for (int i = 0; i < _cards.Count; i++)
            if (_cards[i] != _hover) DrawCard(g, _cards[i], VisualRect(_cards[i], rects[i]));

        int hoverIndex = _hover == null ? -1 : _cards.IndexOf(_hover);
        if (hoverIndex >= 0) DrawCard(g, _cards[hoverIndex], VisualRect(_cards[hoverIndex], rects[hoverIndex]));
    }

    private void DrawCard(Graphics g, Card card, Rectangle rect)
    {
        var image = CardImages.Load(card);
        if (image != null) g.DrawImage(image, rect);
        else DrawPlaceholder(g, card, rect);

        if (_selectable != null && !_selectable.Contains(card))
        {
            using var dim = new SolidBrush(Color.FromArgb(150, Theme.Surface));
            g.FillRectangle(dim, rect);
        }

        if (card == _selected)
        {
            using var pen = new Pen(Theme.Accent, 4f);
            g.DrawRectangle(pen, rect);
        }
        else if (card == _hover)
        {
            using var pen = new Pen(Color.White, 2f);
            g.DrawRectangle(pen, rect);
        }
    }

    /// <summary>Ha a kártya képe nem található, a legfontosabb adatokat írja ki.</summary>
    private void DrawPlaceholder(Graphics g, Card card, Rectangle rect)
    {
        using (var fill = new SolidBrush(Theme.SurfaceHover)) g.FillRectangle(fill, rect);
        using (var border = new Pen(Theme.TextMuted)) g.DrawRectangle(border, rect);

        var text = $"{card.Name}\n{card.Type}\nérték {card.Value} · boost {card.Boost}";
        var inner = Rectangle.Inflate(rect, -6, -6);
        TextRenderer.DrawText(g, text, Font, inner, Theme.TextPrimary,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
    }

    // ---------- egér ----------

    private void RaiseHover()
    {
        if (_hover == null)
        {
            CardHovered?.Invoke(null, Rectangle.Empty);
            return;
        }

        int index = _cards.IndexOf(_hover);
        if (index < 0) return;
        CardHovered?.Invoke(_hover, VisualRect(_hover, RestingRects()[index]));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        var card = CardAt(e.Location);
        if (card == _hover) return;

        _hover = card;
        Cursor = card != null ? Cursors.Hand : Cursors.Default;
        RaiseHover();
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover == null) return;

        _hover = null;
        RaiseHover();
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);

        if (e.Button == MouseButtons.Right)
        {
            _selected = null;
            Invalidate();
            return;
        }
        if (e.Button != MouseButtons.Left) return;

        var card = CardAt(e.Location);
        if (card == null) return;
        if (_selectable != null && !_selectable.Contains(card)) return;   // ezt a lapot most nem lehet választani

        _selected = card == _selected ? null : card;
        Invalidate();
        CardClicked?.Invoke(card);
    }
}

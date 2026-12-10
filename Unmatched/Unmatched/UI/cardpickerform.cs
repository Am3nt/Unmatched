using Unmatched.Core.Cards;

namespace Unmatched.UI.Ui;

/// <summary>
/// Felugró ablak kártyaképekkel. Két módja van:
///  - Pick: egyet ki kell választani (olyan lapokból, amelyek nincsenek a kézben, pl. Prophecy); az ablakot nem lehet választás nélkül bezárni.
///  - View: csak megnézni a lapokat (pl. a dobópakli), a "Bezár" gombbal zárható.
/// </summary>
public class CardPickerForm : Form
{
    private const int CardWidth = 188;     // a kártyaképek 250 x 349 pixelesek, ennek 75%-a
    private const int CardHeight = 262;

    private readonly bool _viewOnly;
    private Card? _picked;

    private CardPickerForm(string title, IReadOnlyList<Card> cards, bool viewOnly)
    {
        _viewOnly = viewOnly;

        Text = "Unmatched";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ControlBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Background;

        int width = Math.Clamp(cards.Count * (CardWidth + 16) + 40, 420, 1100);
        int footer = viewOnly ? 56 : 0;
        ClientSize = new Size(width, CardHeight + 44 + 50 + footer);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = viewOnly ? 3 : 2,
            BackColor = Color.Transparent
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        if (viewOnly) root.RowStyles.Add(new RowStyle(SizeType.Absolute, footer));

        root.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = title,
            ForeColor = Theme.TextPrimary,
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter
        }, 0, 0);

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = false,
            AutoScroll = true,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(8, 4, 8, 4),
            BackColor = Color.Transparent
        };
        foreach (var card in cards)
            flow.Controls.Add(BuildCard(card));
        root.Controls.Add(flow, 0, 1);

        if (viewOnly)
        {
            var close = Theme.PrimaryButton("Bezár", Close);
            close.Size = new Size(160, 40);
            close.Anchor = AnchorStyles.None;
            root.Controls.Add(close, 0, 2);
        }

        Controls.Add(root);
    }

    private Control BuildCard(Card card)
    {
        var image = CardImages.Load(card);
        if (image != null)
        {
            var picture = new PictureBox
            {
                Size = new Size(CardWidth, CardHeight),
                SizeMode = PictureBoxSizeMode.Zoom,
                Image = image,   // közös, gyorsítótárazott kép: nem szabad felszabadítani
                Cursor = _viewOnly ? Cursors.Default : Cursors.Hand,
                Margin = new Padding(8)
            };
            if (!_viewOnly) picture.Click += (_, _) => Choose(card);
            return picture;
        }

        // ha nincs kép, a lap neve a gombon
        var button = Theme.SecondaryButton(card.Name, () => { if (!_viewOnly) Choose(card); });
        button.Size = new Size(CardWidth, 60);
        button.Margin = new Padding(8);
        return button;
    }

    private void Choose(Card card)
    {
        _picked = card;
        Close();
    }

    /// <summary>Megmutatja a lapokat, és visszaadja a kiválasztottat.</summary>
    public static Card Pick(IWin32Window? owner, string title, IReadOnlyList<Card> cards)
    {
        using var form = new CardPickerForm(title, cards, viewOnly: false);
        form.ShowDialog(owner);
        return form._picked ?? cards[0];
    }

    /// <summary>Csak megmutatja a lapokat (pl. a dobópaklit).</summary>
    public static void View(IWin32Window? owner, string title, IReadOnlyList<Card> cards)
    {
        using var form = new CardPickerForm(title, cards, viewOnly: true);
        form.ShowDialog(owner);
    }
}

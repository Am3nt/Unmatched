using Unmatched.Core.Cards;

namespace Unmatched.UI.Ui;

/// <summary>
/// Felugró ablak, amely kártyaképeket mutat, és egyet ki kell választani. Akkor használjuk, ha a lapok nincsenek a kézben
/// (pl. Prophecy: a pakli felső lapjai), ezért a kézből nem lehet választani. Az ablakot nem lehet választás nélkül bezárni.
/// </summary>
public class CardPickerForm : Form
{
    private const int CardWidth = 188;     // a kártyaképek 250 x 349 pixelesek, ennek 75%-a
    private const int CardHeight = 262;

    private Card? _picked;

    private CardPickerForm(string title, IReadOnlyList<Card> cards)
    {
        Text = "Unmatched";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ControlBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Background;

        int width = Math.Clamp(cards.Count * (CardWidth + 16) + 40, 420, 1100);
        ClientSize = new Size(width, CardHeight + 44 + 50);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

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
                Cursor = Cursors.Hand,
                Margin = new Padding(8)
            };
            picture.Click += (_, _) => Pick(card);
            return picture;
        }

        // ha nincs kép, a lap neve a gombon
        var button = Theme.SecondaryButton(card.Name, () => Pick(card));
        button.Size = new Size(CardWidth, 60);
        button.Margin = new Padding(8);
        return button;
    }

    private void Pick(Card card)
    {
        _picked = card;
        Close();
    }

    /// <summary>Megmutatja a lapokat, és visszaadja a kiválasztottat.</summary>
    public static Card Pick(IWin32Window? owner, string title, IReadOnlyList<Card> cards)
    {
        using var form = new CardPickerForm(title, cards);
        form.ShowDialog(owner);
        return form._picked ?? cards[0];
    }
}
using Unmatched.Core.Battles;
using Unmatched.Core.Cards;

namespace Unmatched.UI.Ui;

/// <summary>
/// A harc megjelenítése a pálya fölött: balra a támadó, jobbra a védő lapja, alatta az értékek, majd a sebzés.
/// Automatikusan továbblép (néhány másodperc), vagy a "Tovább" gombra / a panelre kattintva azonnal.
/// A panel csak megjelenít és vár, a játék állapotát nem változtatja.
/// </summary>
public class CombatOverlay : Panel
{
    private const int PanelWidth = 640;
    private const int CardWidth = 200;
    private const int CardHeight = 279;

    private readonly Label _title;
    private readonly Label _attackLabel;
    private readonly Label _defenseLabel;
    private readonly Label _result;
    private readonly PictureBox _attackPicture;
    private readonly PictureBox _defensePicture;
    private TaskCompletionSource? _wait;

    public CombatOverlay()
    {
        Size = new Size(PanelWidth, 470);
        BackColor = Theme.Surface;
        BorderStyle = BorderStyle.FixedSingle;
        Visible = false;

        _title = AddLabel(new Rectangle(0, 8, PanelWidth, 34), 13f, FontStyle.Bold, Theme.TextPrimary);
        _attackPicture = AddPicture(new Point(60, 50));
        _defensePicture = AddPicture(new Point(PanelWidth - 60 - CardWidth, 50));
        AddLabel(new Rectangle(PanelWidth / 2 - 40, 160, 80, 40), 18f, FontStyle.Bold, Theme.TextMuted).Text = "VS";
        _attackLabel = AddLabel(new Rectangle(30, 334, 260, 44), 10f, FontStyle.Regular, Theme.TextPrimary);
        _defenseLabel = AddLabel(new Rectangle(PanelWidth - 290, 334, 260, 44), 10f, FontStyle.Regular, Theme.TextPrimary);
        _result = AddLabel(new Rectangle(0, 382, PanelWidth, 32), 12f, FontStyle.Bold, Theme.Accent);

        var next = Theme.PrimaryButton("Tovább", ContinueNow);
        next.Size = new Size(140, 36);
        next.Location = new Point((PanelWidth - 140) / 2, 422);
        next.Margin = Padding.Empty;
        Controls.Add(next);

        Click += (_, _) => ContinueNow();
    }

    private Label AddLabel(Rectangle bounds, float size, FontStyle style, Color color)
    {
        var label = new Label
        {
            Bounds = bounds,
            Font = new Font("Segoe UI", size, style),
            ForeColor = color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleCenter,
            AutoEllipsis = true
        };
        label.Click += (_, _) => ContinueNow();
        Controls.Add(label);
        return label;
    }

    private PictureBox AddPicture(Point location)
    {
        var picture = new PictureBox
        {
            Location = location,
            Size = new Size(CardWidth, CardHeight),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Theme.Surface
        };
        picture.Click += (_, _) => ContinueNow();
        Controls.Add(picture);
        return picture;
    }

    /// <summary>A panel a szülő közepére kerül.</summary>
    public void CenterIn(Control parent)
    {
        Location = new Point(
            Math.Max(0, (parent.ClientSize.Width - Width) / 2),
            Math.Max(0, (parent.ClientSize.Height - Height) / 2 - 30));
    }

    /// <summary>A két felfordított lap (a lapok alap értékével). Akkor ér véget, ha tovább kell lépni.</summary>
    public Task ShowRevealAsync(Combat c, int autoContinueMs)
    {
        _title.Text = $"{c.Attacker.Name} támad → {c.Defender.Name}";
        SetCards(c);
        _result.Text = "";
        return ShowAndWaitAsync(autoContinueMs);
    }

    /// <summary>A végleges értékek és a sebzés.</summary>
    public Task ShowDamageAsync(Combat c, int autoContinueMs)
    {
        SetCards(c);   // most már a hatások utáni, végleges értékekkel

        _result.Text = c.DamagePrevented
            ? "A sebzés megelőzve."
            : c.DamageDealt > 0
                ? $"{c.DamageDealt} sebzés → {c.Defender.Name} ({c.Defender.CurrentHealth}/{c.Defender.MaxHealth})"
                : "Nincs sebzés: a védő kivédte a támadást.";
        return ShowAndWaitAsync(autoContinueMs);
    }

    private void SetCards(Combat c)
    {
        _attackPicture.Image = c.AttackCard == null ? null : CardImages.Load(c.AttackCard);   // közös kép, nem szabad felszabadítani
        _defensePicture.Image = c.DefenseCard == null ? null : CardImages.Load(c.DefenseCard);

        _attackLabel.Text = c.AttackCard == null ? "" : $"Támadó: {c.AttackCard.Name}\nérték: {c.AttackValue}";
        _defenseLabel.Text = c.DefenseCard == null ? "Nem véd\nérték: 0" : $"Védő: {c.DefenseCard.Name}\nérték: {c.DefenseValue}";
    }

    private async Task ShowAndWaitAsync(int autoContinueMs)
    {
        if (IsDisposed) return;

        Visible = true;
        BringToFront();
        _wait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await Task.WhenAny(_wait.Task, Task.Delay(autoContinueMs));

        if (!IsDisposed) Visible = false;
    }

    private void ContinueNow() => _wait?.TrySetResult();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _attackPicture.Image = null;
            _defensePicture.Image = null;
            _wait?.TrySetResult();
        }
        base.Dispose(disposing);
    }
}

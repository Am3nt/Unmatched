namespace Unmatched.UI.Ui;

/// <summary>
/// A pálya és a kéz között álló sáv: bal oldalon a kérdés ("Válassz akciót"), jobb oldalon a válaszgombok.
/// Csak megjelenít: a gombok megnyomását a UiPlayerInput kezeli.
/// </summary>
public class PromptBar : TableLayoutPanel
{
    private readonly Label _label = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(12, 0, 0, 0),
        ForeColor = Theme.TextPrimary,
        Font = new Font("Segoe UI", 11f, FontStyle.Bold),
        AutoEllipsis = true,
        BackColor = Color.Transparent
    };

    private readonly FlowLayoutPanel _buttons = new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        WrapContents = false,
        FlowDirection = FlowDirection.LeftToRight,
        Anchor = AnchorStyles.Right,
        Margin = new Padding(0, 0, 8, 0),
        BackColor = Color.Transparent
    };

    public PromptBar()
    {
        ColumnCount = 2;
        RowCount = 1;
        BackColor = Theme.Surface;

        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        Controls.Add(_label, 0, 0);
        Controls.Add(_buttons, 1, 0);
    }

    /// <summary>Kérdés és hozzá tartozó gombok megjelenítése (a korábbiak helyett).</summary>
    public void Show(string prompt, params (string Text, Action OnClick)[] buttons)
    {
        _label.Text = prompt;
        ClearButtons();
        foreach (var (text, onClick) in buttons)
            AddButton(text, onClick);
    }

    /// <summary>Nincs függő kérdés: csak egy tájékoztató szöveg (vagy üres), gombok nélkül.</summary>
    public void Idle(string text = "")
    {
        _label.Text = text;
        ClearButtons();
    }

    private void AddButton(string text, Action onClick)
    {
        var button = Theme.PrimaryButton(text, onClick);
        button.Size = new Size(Math.Max(110, TextRenderer.MeasureText(text, button.Font).Width + 32), 38);
        button.Margin = new Padding(6, 0, 0, 0);
        _buttons.Controls.Add(button);
    }

    private void ClearButtons()
    {
        var old = _buttons.Controls.Cast<Control>().ToList();
        foreach (var button in old) _buttons.Controls.Remove(button);

        // A gombot nem szabad a saját kattintáskezelőjében felszabadítani, ezért a felszabadítás később történik.
        if (old.Count == 0) return;
        if (IsHandleCreated) BeginInvoke(new Action(() => old.ForEach(b => b.Dispose())));
        else old.ForEach(b => b.Dispose());
    }
}

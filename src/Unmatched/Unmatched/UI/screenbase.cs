using Unmatched.UI.Ui;

namespace Unmatched.UI.Screens;

/// <summary>
/// A full-window screen whose content column stays centered. Add controls to Content.
/// Call SetBackgroundImage in a screen's constructor to show a picture instead of the plain colour.
/// </summary>
public abstract class ScreenBase : UserControl
{
    private Image? _backgroundImage;
    private int _dimAlpha;

    protected FlowLayoutPanel Content { get; } = new()
    {
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        BackColor = Color.Transparent
    };

    protected ScreenBase()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.Background;
        DoubleBuffered = true;                       // no flicker while resizing
        SetStyle(ControlStyles.ResizeRedraw, true);  // repaint the picture when the window size changes
        Controls.Add(Content);

        Content.SizeChanged += (_, _) => CenterContent();
    }

    /// <summary>
    /// Shows a picture as the screen background. If the file is missing, the plain Theme.Background colour stays.
    /// </summary>
    /// <param name="relativePath">Path relative to the project folder, e.g. @"Unmatched-Character-Object\card_images\Maps\x.jpg".</param>
    /// <param name="dimAlpha">0-255: how strongly the picture is darkened so the text stays readable (0 = not at all).</param>
    protected void SetBackgroundImage(string relativePath, int dimAlpha = 110)
    {
        var path = ProjectFiles.Find(relativePath);
        if (path == null) return;

        try
        {
            using var stream = File.OpenRead(path);
            using var image = Image.FromStream(stream);
            _backgroundImage?.Dispose();
            _backgroundImage = new Bitmap(image);   // a copy, so the file is not locked
            _dimAlpha = Math.Clamp(dimAlpha, 0, 255);
            Invalidate();
        }
        catch (Exception)
        {
            // unreadable picture: keep the plain colour
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);   // plain colour first (also the fallback)
        if (_backgroundImage == null || ClientSize.Width == 0 || ClientSize.Height == 0) return;

        // "Cover": fills the whole screen, keeps the aspect ratio, crops what sticks out.
        float scale = Math.Max((float)ClientSize.Width / _backgroundImage.Width,
                               (float)ClientSize.Height / _backgroundImage.Height);
        float w = _backgroundImage.Width * scale;
        float h = _backgroundImage.Height * scale;
        e.Graphics.DrawImage(_backgroundImage, (ClientSize.Width - w) / 2f, (ClientSize.Height - h) / 2f, w, h);

        if (_dimAlpha > 0)
        {
            using var dim = new SolidBrush(Color.FromArgb(_dimAlpha, Theme.Background));
            e.Graphics.FillRectangle(dim, ClientRectangle);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _backgroundImage?.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        CenterContent();
    }

    private void CenterContent()
    {
        Content.Location = new Point(
            Math.Max(0, (ClientSize.Width - Content.Width) / 2),
            Math.Max(0, (ClientSize.Height - Content.Height) / 2));
    }
}
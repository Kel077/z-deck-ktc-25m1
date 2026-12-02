using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace KtcZowiePanel.App;

internal sealed class HudOverlayForm : Form
{
    private static readonly Color Surface = Color.FromArgb(247, 249, 252);
    private static readonly Color BorderColor = Color.FromArgb(214, 220, 230);
    private static readonly Color AccentBlue = Color.FromArgb(0, 122, 255);
    private static readonly Color InkPrimary = Color.FromArgb(28, 30, 35);
    private static readonly Color InkSecondary = Color.FromArgb(98, 107, 120);
    private static readonly Color TrackColor = Color.FromArgb(224, 230, 238);

    private readonly System.Windows.Forms.Timer timer = new();
    private readonly Stopwatch elapsed = new();
    private readonly Font titleFont = new("Segoe UI", 16, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font bodyFont = new("Microsoft YaHei UI", 12.5f, GraphicsUnit.Pixel);
    private string title = "", subtitle = "";
    private double? progress;
    private int lifetime, fade;
    private bool shown;
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var value = base.CreateParams;
            value.ExStyle |= 0x20 | 0x80 | 0x08000000 | 0x08; // TRANSPARENT, TOOLWINDOW, NOACTIVATE, TOPMOST
            return value;
        }
    }

    public HudOverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Surface;
        Opacity = 0.95;
        DoubleBuffered = true;
        timer.Tick += (_, _) =>
        {
            long left = lifetime - elapsed.ElapsedMilliseconds;
            if (left <= 0)
            {
                timer.Stop();
                if (shown && IsHandleCreated) ShowWindow(Handle, 0); // SW_HIDE without touching foreground focus
                shown = false;
                return;
            }
            timer.Interval = 20;
            Opacity = 0.95 * Math.Clamp(left / (double)fade, 0, 1);
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 0, corner = 2, border = 0x00E6DCD6; // Light Win11 rounded corners + soft cool gray border
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        DwmSetWindowAttribute(Handle, 33, ref corner, 4);
        DwmSetWindowAttribute(Handle, 34, ref border, 4);
    }

    public void Toast(string heading, string detail, AppPreferences preferences, double? fraction = null)
    {
        timer.Stop();
        title = heading;
        subtitle = detail;
        progress = fraction;
        var screen = Screen.FromHandle(AutoGameModeService.GetForegroundWindow());
        var area = screen.WorkingArea;
        // Move the hidden HWND to its target monitor before measuring its per-monitor DPI.
        if (!shown || Screen.FromHandle(Handle).DeviceName != screen.DeviceName) Location = area.Location;
        _ = Handle;
        int ScalePx(int px) => (int)Math.Round(px * DeviceDpi / 96.0);
        var size = new Size(ScalePx(336), ScalePx(80));
        int margin = ScalePx(22);
        int x = preferences.HudToastPosition == "top-center" ? area.Left + (area.Width - size.Width) / 2 : area.Right - size.Width - margin;
        int y = preferences.HudToastPosition == "bottom-right" ? area.Bottom - size.Height - margin : area.Top + margin;
        Bounds = new Rectangle(new Point(x, y), size);
        Opacity = 0.95;
        // Never call Form.Show() on a topmost HUD overlay — Win32 SW_SHOWNA + SWP_NOACTIVATE prevents any focus steal from Z-Deck or games.
        SetWindowPos(Handle, new IntPtr(-1), x, y, size.Width, size.Height, 0x0010 | 0x0040); // SWP_NOACTIVATE | SWP_SHOWWINDOW
        if (!shown) { ShowWindow(Handle, 8); shown = true; } // SW_SHOWNA
        Invalidate();
        lifetime = Math.Max(1, preferences.HudToastDurationMs);
        fade = Math.Min(220, Math.Max(1, lifetime / 3));
        timer.Interval = Math.Max(1, lifetime - fade);
        elapsed.Restart();
        timer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        float scale = DeviceDpi / 96f;
        g.ScaleTransform(scale, scale);
        float width = ClientSize.Width / scale, height = ClientSize.Height / scale;
        g.Clear(Surface);
        using var border = new Pen(BorderColor, 1f);
        using var accent = new SolidBrush(AccentBlue);
        using var primary = new SolidBrush(InkPrimary);
        using var secondary = new SolidBrush(InkSecondary);
        using var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawRectangle(border, 0.5f, 0.5f, width - 1f, height - 1f);
        // Subtle macOS-style blue pill accent bar on the left.
        using (var pill = RoundedRect(10, 14, 3.5f, height - 28, 2))
            g.FillPath(accent, pill);
        g.DrawString(title, titleFont, primary, new RectangleF(24, 13, width - 40, 24), format);
        g.DrawString(subtitle, bodyFont, secondary, new RectangleF(24, 39, width - 40, 22), format);
        if (progress is double value)
        {
            float length = width - 48;
            using var trackBrush = new SolidBrush(TrackColor);
            using var trackPath = RoundedRect(24, height - 13, length, 4, 2);
            g.FillPath(trackBrush, trackPath);
            float fillW = Math.Max(4, length * (float)Math.Clamp(value, 0, 1));
            using var fillPath = RoundedRect(24, height - 13, fillW, 4, 2);
            g.FillPath(accent, fillPath);
        }
    }

    private static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
    {
        float d = Math.Min(r * 2, Math.Min(w, h));
        var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084) { m.Result = new IntPtr(-1); return; } // HTTRANSPARENT
        if (m.Msg == 0x0021) { m.Result = new IntPtr(3); return; }  // MA_NOACTIVATE
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            titleFont.Dispose();
            bodyFont.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int nCmdShow);
}

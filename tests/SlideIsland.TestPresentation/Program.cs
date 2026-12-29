using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace SlideIsland.TestPresentation;

/// <summary>
/// Mimics a borderless, topmost, fullscreen presentation window using an Office
/// process name. This lets us verify the detector and overlay without changing
/// any real presentation or installing WPS. It closes itself after a few seconds.
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        var seconds = 15;
        var subtitle = "模拟全屏放映 · 用于验证自动启动与自动复位";
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--seconds" && int.TryParse(args[i + 1], out var parsed) && parsed is >= 1 and <= 120)
            {
                seconds = parsed;
            }
            else if (args[i] == "--subtitle")
            {
                subtitle = args[i + 1];
            }
        }

        var screen = Screen.PrimaryScreen ?? throw new InvalidOperationException("No primary screen.");
        var form = new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Bounds = screen.Bounds,
            BackColor = Color.FromArgb(13, 20, 30),
            TopMost = true,
            ShowInTaskbar = false,
            Text = "SlideIsland Test Presentation",
        };
        form.Paint += (_, e) => PaintSlide(e.Graphics, form.ClientSize, subtitle);
        var closeTimer = new System.Windows.Forms.Timer { Interval = seconds * 1000 };
        closeTimer.Tick += (_, _) =>
        {
            closeTimer.Stop();
            form.Close();
        };
        form.Shown += (_, _) => closeTimer.Start();
        Application.Run(form);
    }

    private static void PaintSlide(Graphics graphics, Size size, string subtitle)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var background = new LinearGradientBrush(
            new Point(0, 0),
            new Point(size.Width, size.Height),
            Color.FromArgb(16, 38, 48),
            Color.FromArgb(42, 28, 57));
        graphics.FillRectangle(background, new Rectangle(Point.Empty, size));

        var scale = Math.Max(size.Width / 1920f, size.Height / 1080f);
        using var accent = new SolidBrush(Color.FromArgb(101, 227, 210));
        using var white = new SolidBrush(Color.FromArgb(240, 247, 250));
        using var muted = new SolidBrush(Color.FromArgb(163, 182, 198));
        using var card = new SolidBrush(Color.FromArgb(30, 48, 66));
        using var titleFont = new Font("Segoe UI", 64 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        using var bodyFont = new Font("Microsoft YaHei UI", 26 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        using var smallFont = new Font("Segoe UI", 20 * scale, FontStyle.Regular, GraphicsUnit.Pixel);

        var left = size.Width * 0.14f;
        var top = size.Height * 0.30f;
        graphics.DrawString("TEST PRESENTATION", smallFont, accent, left, top - 70 * scale);
        graphics.DrawString("SlideIsland", titleFont, white, left - 4, top);
        graphics.DrawString(subtitle, bodyFont, muted, left, top + 96 * scale);
        graphics.FillRoundedRectangle(card, new RectangleF(left, top + 180 * scale, size.Width * 0.48f, 16 * scale), 8 * scale);
        graphics.FillRoundedRectangle(accent, new RectangleF(left, top + 180 * scale, size.Width * 0.22f, 16 * scale), 8 * scale);
        graphics.DrawString("模拟窗口关闭后，悬浮岛应自动隐藏并把下一轮恢复到完整时长。", smallFont, muted, left, top + 225 * scale);
    }

    private static void FillRoundedRectangle(this Graphics graphics, Brush brush, RectangleF rect, float radius)
    {
        using var path = new GraphicsPath();
        var diameter = radius * 2;
        path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        graphics.FillPath(brush, path);
    }
}

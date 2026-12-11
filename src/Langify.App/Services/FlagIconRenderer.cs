using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Langify.App.Interop;

namespace Langify.App.Services;

public static class FlagIconRenderer
{
    public static Icon CreateTrayIcon(string langCode, bool showFlag, bool activeColor)
    {
        using var bmp = CreateLayoutBitmap(32, langCode, showFlag, activeColor);
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(hIcon);
            return (Icon)tmp.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    public static ImageSource CreateWpfImage(int size, string langCode, bool showFlag, bool activeColor)
    {
        using var bmp = CreateLayoutBitmap(size, langCode, showFlag, activeColor);
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        ms.Position = 0;
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.StreamSource = ms;
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    public static Bitmap CreateLayoutBitmap(int size, string langCode, bool showFlag, bool activeColor)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(System.Drawing.Color.Transparent);

        string code = (langCode ?? "??").ToUpperInvariant();
        if (showFlag)
        {
            DrawFlag(g, size, code);
        }
        else
        {
            DrawTextBadge(g, size, code, activeColor);
        }

        if (!activeColor)
        {
            ApplyGrayscaleDim(bmp);
        }
        return bmp;
    }

    private static void DrawFlag(Graphics g, int size, string code)
    {
        int pad = Math.Max(1, size / 16);
        var rect = new Rectangle(pad, pad + size / 8, size - pad * 2, size - pad * 2 - size / 4);

        using var clipPath = RoundedRect(rect, Math.Max(2, size / 10));
        g.SetClip(clipPath);

        if (code == "RU")
        {
            int h = rect.Height / 3;
            g.FillRectangle(System.Drawing.Brushes.White, rect.X, rect.Y, rect.Width, h);
            using var blue = new SolidBrush(System.Drawing.Color.FromArgb(0, 57, 166));
            g.FillRectangle(blue, rect.X, rect.Y + h, rect.Width, h);
            using var red = new SolidBrush(System.Drawing.Color.FromArgb(213, 43, 30));
            g.FillRectangle(red, rect.X, rect.Y + h * 2, rect.Width, rect.Height - h * 2);
        }
        else if (code == "EN")
        {
            // Clean US-inspired stripes + blue canton
            using var red = new SolidBrush(System.Drawing.Color.FromArgb(178, 34, 52));
            using var blue = new SolidBrush(System.Drawing.Color.FromArgb(60, 59, 110));
            g.FillRectangle(System.Drawing.Brushes.White, rect);
            int stripes = 7;
            float sh = (float)rect.Height / stripes;
            for (int i = 0; i < stripes; i += 2)
            {
                g.FillRectangle(red, rect.X, rect.Y + i * sh, rect.Width, sh);
            }
            var canton = new RectangleF(rect.X, rect.Y, rect.Width * 0.48f, rect.Height * 0.55f);
            g.FillRectangle(blue, canton);
            // Small white star dots
            for (int r = 0; r < 2; r++)
                for (int c = 0; c < 3; c++)
                    g.FillEllipse(System.Drawing.Brushes.White,
                        canton.X + 2 + c * (canton.Width / 3.2f),
                        canton.Y + 2 + r * (canton.Height / 2.3f),
                        Math.Max(1.5f, size / 16f), Math.Max(1.5f, size / 16f));
        }
        else if (code == "UK")
        {
            using var blue = new SolidBrush(System.Drawing.Color.FromArgb(0, 87, 183));
            using var yellow = new SolidBrush(System.Drawing.Color.FromArgb(255, 215, 0));
            g.FillRectangle(blue, rect.X, rect.Y, rect.Width, rect.Height / 2);
            g.FillRectangle(yellow, rect.X, rect.Y + rect.Height / 2, rect.Width, rect.Height - rect.Height / 2);
        }
        else if (code == "DE")
        {
            int h = rect.Height / 3;
            g.FillRectangle(System.Drawing.Brushes.Black, rect.X, rect.Y, rect.Width, h);
            using var red = new SolidBrush(System.Drawing.Color.FromArgb(221, 0, 0));
            g.FillRectangle(red, rect.X, rect.Y + h, rect.Width, h);
            using var gold = new SolidBrush(System.Drawing.Color.FromArgb(255, 206, 0));
            g.FillRectangle(gold, rect.X, rect.Y + h * 2, rect.Width, rect.Height - h * 2);
        }
        else if (code == "FR")
        {
            int w = rect.Width / 3;
            using var blue = new SolidBrush(System.Drawing.Color.FromArgb(0, 85, 164));
            using var red = new SolidBrush(System.Drawing.Color.FromArgb(239, 65, 53));
            g.FillRectangle(blue, rect.X, rect.Y, w, rect.Height);
            g.FillRectangle(System.Drawing.Brushes.White, rect.X + w, rect.Y, w, rect.Height);
            g.FillRectangle(red, rect.X + w * 2, rect.Y, rect.Width - w * 2, rect.Height);
        }
        else
        {
            DrawTextBadge(g, size, code, true);
            g.ResetClip();
            return;
        }

        g.ResetClip();
        using var borderPen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(140, 40, 40, 40), 1f);
        g.DrawPath(borderPen, clipPath);
    }

    private static void DrawTextBadge(Graphics g, int size, string code, bool activeColor)
    {
        int pad = Math.Max(1, size / 16);
        var rect = new Rectangle(pad, pad, size - pad * 2, size - pad * 2);
        var bg = code == "RU"
            ? System.Drawing.Color.FromArgb(31, 95, 191)
            : code == "EN"
                ? System.Drawing.Color.FromArgb(196, 49, 49)
                : System.Drawing.Color.FromArgb(65, 85, 105);

        using var path = RoundedRect(rect, Math.Max(4, size / 6));
        using var brush = new SolidBrush(bg);
        g.FillPath(brush, path);

        string txt = code.Length > 2 ? code[..2] : code;
        using var font = new Font("Segoe UI", size * 0.42f, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(txt, font, System.Drawing.Brushes.White, rect, sf);
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void ApplyGrayscaleDim(Bitmap bmp)
    {
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                var p = bmp.GetPixel(x, y);
                if (p.A == 0) continue;
                int gray = (int)(p.R * 0.3 + p.G * 0.59 + p.B * 0.11);
                bmp.SetPixel(x, y, System.Drawing.Color.FromArgb((int)(p.A * 0.72), gray, gray, gray));
            }
        }
    }
}

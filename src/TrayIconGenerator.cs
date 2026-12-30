using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace TraySweep
{
    internal static class TrayIconGenerator
    {
        public static Icon CreateMemoryBadgeIcon(int memoryPercent)
        {
            int pct = memoryPercent;
            if (pct < 0) pct = 0;
            if (pct > 99) pct = 99;

            Color barColor;
            if (pct < 65)
            {
                barColor = Color.FromArgb(74, 222, 128);    // Bright Emerald
            }
            else if (pct < 83)
            {
                barColor = Color.FromArgb(251, 191, 36);    // Bright Amber
            }
            else
            {
                barColor = Color.FromArgb(248, 113, 113);   // Bright Coral Red
            }

            Bitmap bmp = new Bitmap(32, 32);
            try
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);

                    Rectangle rect = new Rectangle(1, 1, 29, 29);
                    using (GraphicsPath path = CreateRoundedRect(rect, 7))
                    {
                        using (LinearGradientBrush bg = new LinearGradientBrush(
                            new Rectangle(0, 0, 32, 32),
                            Color.FromArgb(14, 165, 233),
                            Color.FromArgb(2, 132, 199),
                            LinearGradientMode.Vertical))
                        {
                            g.FillPath(bg, path);
                        }
                        using (Pen border = new Pen(Color.FromArgb(125, 211, 252), 1.5f))
                        {
                            g.DrawPath(border, path);
                        }
                    }

                    // Bottom memory pressure bar (4px tall)
                    int barMargin = 4;
                    int barMaxW = 32 - barMargin * 2;
                    int barW = Math.Max(3, (int)Math.Round(barMaxW * (pct / 100.0)));
                    using (SolidBrush track = new SolidBrush(Color.FromArgb(120, 12, 74, 110)))
                    {
                        g.FillRectangle(track, barMargin, 24, barMaxW, 4);
                    }
                    using (SolidBrush fill = new SolidBrush(barColor))
                    {
                        g.FillRectangle(fill, barMargin, 24, barW, 4);
                    }

                    // Crisp white "清" character centered in upper area
                    string text = "清";
                    using (Font font = new Font("Microsoft YaHei UI", 13.5f, FontStyle.Bold, GraphicsUnit.Point))
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        using (SolidBrush textBrush = new SolidBrush(Color.White))
                        {
                            g.DrawString(text, font, textBrush, new RectangleF(0f, -0.5f, 32f, 25f), sf);
                        }
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
            finally
            {
                bmp.Dispose();
            }
        }

        private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}

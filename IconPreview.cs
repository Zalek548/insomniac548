using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

class IconPreview
{
    static string[] names = { "My Computer", "Control Panel", "Folder", "Network Places", "Help", "Window",
        "Recycle Bin", "Help Document", "Warning", "My Documents", "User Accounts", "Information",
        "My Music", "Internet", "Critical", "My Pictures", "Network Group", "Security", "Insomniac (cruz)" };

    [STAThread]
    static void Main()
    {
        int cols = 3, rows = 7, cw = 220, ch = 88, pad = 20, ico = 56;
        int W = cols * cw + pad * 2, H = rows * ch + pad * 2 + 30;
        using (var bmp = new Bitmap(W, H))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(245, 247, 250));
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (var ft = new Font("Segoe UI", 12, FontStyle.Bold)) g.DrawString("Icones de sistema (originais, estilo gloss)", ft, Brushes.Black, pad, 10);
            using (var fn = new Font("Segoe UI", 10))
            for (int i = 0; i < WinIcons.Count; i++)
            {
                int c = i % cols, r = i / cols;
                float x = pad + c * cw, y = pad + 30 + r * ch;
                WinIcons.Draw(g, i, x + 6, y + (ch - ico) / 2f, ico);
                g.DrawString(names[i], fn, Brushes.Black, x + ico + 18, y + ch / 2f - 8);
            }
            bmp.Save("icons_preview.png", ImageFormat.Png);
        }
        Console.WriteLine("ok");
    }
}

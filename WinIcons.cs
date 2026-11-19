using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// Icones de sistema ORIGINAIS, desenhados em GDI num estilo brilhante (gloss/aqua).
// Sao representacoes genericas dos simbolos (monitor, pasta, aviso, cadeado, etc.),
// NAO copias da arte registrada do Windows. Vetoriais e escalaveis.
public static class WinIcons
{
    // indices
    public const int Computer = 0, ControlPanel = 1, Folder = 2, Network = 3, Help = 4, Window = 5,
        Recycle = 6, HelpDoc = 7, Warning = 8, Documents = 9, Users = 10, Info = 11,
        Music = 12, Internet = 13, Critical = 14, Pictures = 15, NetGroup = 16, Security = 17,
        Cross = 18;
    public const int Count = 19;

    public static void Draw(Graphics g, int type, float X, float Y, float S)
    {
        var old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        switch (type)
        {
            case Computer: Monitor(g, X, Y, S, false); break;
            case ControlPanel: ControlPanelI(g, X, Y, S); break;
            case Folder: FolderI(g, X, Y, S, 0); break;
            case Network: Monitor(g, X, Y, S, true); break;
            case Help: GlossOrb(g, X + S * .08f, Y + S * .08f, S * .84f, C(60, 150, 230), C(20, 80, 170)); Glyph(g, "?", X, Y, S, S * .44f, false); break;
            case Window: WindowI(g, X, Y, S); break;
            case Recycle: RecycleI(g, X, Y, S); break;
            case HelpDoc: PageI(g, X, Y, S); GlossOrb(g, X + S * .4f, Y + S * .42f, S * .5f, C(60, 150, 230), C(20, 80, 170)); Glyph(g, "?", X + S * .32f, Y + S * .34f, S * .5f, S * .26f, false); break;
            case Warning: WarningI(g, X, Y, S); break;
            case Documents: FolderI(g, X, Y, S, 1); break;
            case Users: UsersI(g, X, Y, S, 2); break;
            case Info: GlossOrb(g, X + S * .08f, Y + S * .08f, S * .84f, C(60, 150, 230), C(20, 80, 170)); Glyph(g, "i", X, Y - S * .02f, S, S * .46f, true); break;
            case Music: MusicI(g, X, Y, S); break;
            case Internet: GlobeI(g, X + S * .1f, Y + S * .1f, S * .8f); break;
            case Critical: GlossOrb(g, X + S * .08f, Y + S * .08f, S * .84f, C(235, 70, 60), C(170, 20, 20)); XMark(g, X + S * .5f, Y + S * .5f, S * .2f); break;
            case Pictures: PictureI(g, X, Y, S); break;
            case NetGroup: NetGroupI(g, X, Y, S); break;
            case Cross: CrossI(g, X, Y, S); break;
            default: LockI(g, X, Y, S); break;
        }
        g.SmoothingMode = old;
    }

    static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    static void VGrad(Graphics g, RectangleF r, Color top, Color bot)
    { using (var br = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), top, bot, 90f)) g.FillRectangle(br, r); }

    static void VGradPath(Graphics g, GraphicsPath path, RectangleF bounds, Color top, Color bot)
    { using (var br = new LinearGradientBrush(new RectangleF(bounds.X, bounds.Y - 1, bounds.Width, bounds.Height + 2), top, bot, 90f)) g.FillPath(br, path); }

    static void Gloss(Graphics g, float x, float y, float w, float h)
    { using (var b = new SolidBrush(Color.FromArgb(120, 255, 255, 255))) g.FillEllipse(b, x, y, w, h); }

    static void GlossOrb(Graphics g, float x, float y, float s, Color top, Color bot)
    {
        var r = new RectangleF(x, y, s, s);
        using (var pth = new GraphicsPath())
        {
            pth.AddEllipse(r);
            using (var br = new PathGradientBrush(pth))
            { br.CenterColor = top; br.SurroundColors = new[] { bot }; br.CenterPoint = new PointF(x + s * .4f, y + s * .35f); g.FillEllipse(br, r); }
        }
        using (var p = new Pen(Color.FromArgb(120, 0, 0, 0), Math.Max(1, s * .03f))) g.DrawEllipse(p, r);
        Gloss(g, x + s * .16f, y + s * .07f, s * .68f, s * .42f);
    }

    static void Glyph(Graphics g, string t, float x, float y, float s, float size, bool italic)
    {
        var fs = italic ? (FontStyle.Bold | FontStyle.Italic) : FontStyle.Bold;
        using (var f = new Font(italic ? "Georgia" : "Segoe UI", size, fs))
        using (var sf = new StringFormat())
        {
            sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
            using (var sh = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.DrawString(t, f, sh, new RectangleF(x + 1, y + 2, s, s), sf);
            g.DrawString(t, f, Brushes.White, new RectangleF(x, y, s, s), sf);
        }
    }

    static void XMark(Graphics g, float cx, float cy, float o)
    {
        using (var sh = new Pen(Color.FromArgb(90, 0, 0, 0), o * .9f)) { g.DrawLine(sh, cx - o + 1, cy - o + 2, cx + o + 1, cy + o + 2); g.DrawLine(sh, cx - o + 1, cy + o + 2, cx + o + 1, cy - o + 2); }
        using (var p = new Pen(Color.White, o * .8f)) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; g.DrawLine(p, cx - o, cy - o, cx + o, cy + o); g.DrawLine(p, cx - o, cy + o, cx + o, cy - o); }
    }

    // ---- icones ----
    static void Monitor(Graphics g, float X, float Y, float S, bool net)
    {
        var body = new RectangleF(X + S * .06f, Y + S * .05f, S * .88f, S * .6f);
        using (var pth = Round(body, S * .06f)) VGradPath(g, pth, body, C(236, 240, 245), C(150, 160, 172));
        using (var p = new Pen(C(90, 98, 110), Math.Max(1, S * .02f))) using (var pth = Round(body, S * .06f)) g.DrawPath(p, pth);
        var scr = new RectangleF(X + S * .13f, Y + S * .12f, S * .74f, S * .44f);
        VGrad(g, scr, C(120, 200, 255), C(20, 70, 160));
        Gloss(g, scr.X + S * .03f, scr.Y + S * .03f, scr.Width * .9f, scr.Height * .45f);
        using (var b = new SolidBrush(C(150, 158, 168))) g.FillRectangle(b, X + S * .42f, Y + S * .65f, S * .16f, S * .1f);
        var baseR = new RectangleF(X + S * .28f, Y + S * .76f, S * .44f, S * .1f);
        using (var pth = Round(baseR, S * .04f)) VGradPath(g, pth, baseR, C(220, 226, 232), C(140, 150, 160));
        if (net) GlobeI(g, X + S * .5f, Y + S * .46f, S * .4f);
    }

    static void ControlPanelI(Graphics g, float X, float Y, float S)
    {
        var w = new RectangleF(X + S * .1f, Y + S * .12f, S * .8f, S * .72f);
        using (var pth = Round(w, S * .05f)) { using (var b = new SolidBrush(Color.White)) g.FillPath(b, pth); using (var p = new Pen(C(120, 130, 140), Math.Max(1, S * .02f))) g.DrawPath(p, pth); }
        var tb = new RectangleF(X + S * .1f, Y + S * .12f, S * .8f, S * .16f);
        VGrad(g, tb, C(90, 160, 240), C(30, 90, 190));
        // check verde
        using (var p = new Pen(C(40, 170, 60), Math.Max(2, S * .08f))) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; g.DrawLine(p, X + S * .3f, Y + S * .52f, X + S * .42f, Y + S * .64f); g.DrawLine(p, X + S * .42f, Y + S * .64f, X + S * .66f, Y + S * .38f); }
        using (var b = new SolidBrush(C(170, 180, 190))) { g.FillRectangle(b, X + S * .3f, Y + S * .7f, S * .4f, S * .05f); }
    }

    static void FolderI(Graphics g, float X, float Y, float S, int variant)
    {
        if (variant == 1) { using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, X + S * .3f, Y + S * .14f, S * .4f, S * .3f); using (var p = new Pen(C(150, 150, 150))) g.DrawRectangle(p, X + S * .3f, Y + S * .14f, S * .4f, S * .3f); }
        var tab = new RectangleF(X + S * .08f, Y + S * .24f, S * .4f, S * .12f);
        using (var pth = Round(tab, S * .03f)) VGradPath(g, pth, tab, C(255, 210, 120), C(225, 170, 60));
        var body = new RectangleF(X + S * .06f, Y + S * .3f, S * .88f, S * .52f);
        using (var pth = Round(body, S * .05f)) VGradPath(g, pth, body, C(255, 220, 130), C(222, 165, 50));
        using (var p = new Pen(C(190, 140, 40), Math.Max(1, S * .02f))) using (var pth = Round(body, S * .05f)) g.DrawPath(p, pth);
        Gloss(g, body.X + S * .05f, body.Y + S * .04f, body.Width * .9f, body.Height * .35f);
    }

    static void WindowI(Graphics g, float X, float Y, float S)
    {
        var w = new RectangleF(X + S * .08f, Y + S * .14f, S * .84f, S * .68f);
        using (var pth = Round(w, S * .05f)) { using (var b = new SolidBrush(Color.White)) g.FillPath(b, pth); using (var p = new Pen(C(120, 130, 140), Math.Max(1, S * .02f))) g.DrawPath(p, pth); }
        var tb = new RectangleF(X + S * .08f, Y + S * .14f, S * .84f, S * .16f);
        VGrad(g, tb, C(90, 160, 240), C(30, 90, 190));
        Gloss(g, tb.X + S * .03f, tb.Y + S * .02f, tb.Width * .9f, tb.Height * .5f);
        using (var b = new SolidBrush(C(170, 180, 195))) { g.FillRectangle(b, X + S * .16f, Y + S * .42f, S * .5f, S * .05f); g.FillRectangle(b, X + S * .16f, Y + S * .54f, S * .6f, S * .05f); g.FillRectangle(b, X + S * .16f, Y + S * .66f, S * .4f, S * .05f); }
    }

    static void RecycleI(Graphics g, float X, float Y, float S)
    {
        var top = new PointF[] { new PointF(X + S * .2f, Y + S * .28f), new PointF(X + S * .8f, Y + S * .28f), new PointF(X + S * .7f, Y + S * .86f), new PointF(X + S * .3f, Y + S * .86f) };
        using (var br = new LinearGradientBrush(new RectangleF(X, Y + S * .2f, S, S * .7f), C(170, 210, 245), C(90, 150, 210), 90f)) g.FillPolygon(br, top);
        using (var b = new SolidBrush(C(120, 175, 225))) g.FillRectangle(b, X + S * .16f, Y + S * .2f, S * .68f, S * .09f);
        // setas de reciclagem (verde)
        using (var b = new SolidBrush(C(60, 190, 90)))
        {
            for (int i = 0; i < 3; i++)
            {
                var st = g.Save(); g.TranslateTransform(X + S * .5f, Y + S * .52f); g.RotateTransform(i * 120);
                g.FillPolygon(b, new[] { new PointF(-S * .05f, -S * .18f), new PointF(S * .05f, -S * .18f), new PointF(S * .05f, -S * .08f), new PointF(S * .12f, -S * .08f), new PointF(0, S * .02f), new PointF(-S * .12f, -S * .08f), new PointF(-S * .05f, -S * .08f) });
                g.Restore(st);
            }
        }
    }

    static void PageI(Graphics g, float X, float Y, float S)
    {
        var p = new GraphicsPath();
        float lx = X + S * .22f, rx = X + S * .78f, ty = Y + S * .1f, by = Y + S * .9f, fold = S * .18f;
        p.AddLine(lx, ty, rx - fold, ty); p.AddLine(rx - fold, ty, rx, ty + fold); p.AddLine(rx, ty + fold, rx, by); p.AddLine(rx, by, lx, by); p.CloseFigure();
        using (var b = new SolidBrush(Color.White)) g.FillPath(b, p);
        using (var pen = new Pen(C(140, 150, 160), Math.Max(1, S * .02f))) g.DrawPath(pen, p);
        using (var b = new SolidBrush(C(225, 230, 236))) g.FillPolygon(b, new[] { new PointF(rx - fold, ty), new PointF(rx - fold, ty + fold), new PointF(rx, ty + fold) });
    }

    static void WarningI(Graphics g, float X, float Y, float S)
    {
        var tri = new PointF[] { new PointF(X + S * .5f, Y + S * .08f), new PointF(X + S * .93f, Y + S * .88f), new PointF(X + S * .07f, Y + S * .88f) };
        using (var br = new LinearGradientBrush(new RectangleF(X, Y, S, S), C(255, 210, 60), C(230, 160, 10), 90f)) g.FillPolygon(br, tri);
        using (var p = new Pen(C(180, 130, 0), Math.Max(2, S * .04f))) { p.LineJoin = LineJoin.Round; g.DrawPolygon(p, tri); }
        using (var f = new Font("Segoe UI", S * .42f, FontStyle.Bold)) using (var sf = new StringFormat())
        { sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center; g.DrawString("!", f, Brushes.Black, new RectangleF(X, Y + S * .12f, S, S * .8f), sf); }
    }

    static void UsersI(Graphics g, float X, float Y, float S, int n)
    {
        for (int i = n - 1; i >= 0; i--)
        {
            float ox = X + i * S * .18f, oy = Y + i * S * .02f;
            using (var br = new LinearGradientBrush(new RectangleF(ox, oy, S, S), C(120, 180, 240), C(40, 110, 200), 90f))
            {
                g.FillEllipse(br, ox + S * .3f, oy + S * .14f, S * .34f, S * .34f);
                g.FillPie(br, ox + S * .16f, oy + S * .48f, S * .62f, S * .62f, 180, 180);
            }
        }
    }

    static void MusicI(Graphics g, float X, float Y, float S)
    {
        var r = new RectangleF(X + S * .1f, Y + S * .1f, S * .8f, S * .8f);
        using (var pth = Round(r, S * .14f)) VGradPath(g, pth, r, C(150, 110, 220), C(80, 50, 160));
        Gloss(g, r.X + S * .06f, r.Y + S * .05f, r.Width * .88f, r.Height * .4f);
        using (var b = new SolidBrush(Color.White))
        {
            g.FillEllipse(b, X + S * .3f, Y + S * .58f, S * .16f, S * .12f);
            g.FillEllipse(b, X + S * .56f, Y + S * .5f, S * .16f, S * .12f);
            using (var p = new Pen(Color.White, Math.Max(2, S * .05f))) { g.DrawLine(p, X + S * .44f, Y + S * .64f, X + S * .44f, Y + S * .3f); g.DrawLine(p, X + S * .7f, Y + S * .56f, X + S * .7f, Y + S * .26f); g.DrawLine(p, X + S * .44f, Y + S * .3f, X + S * .7f, Y + S * .26f); }
        }
    }

    static void GlobeI(Graphics g, float x, float y, float s)
    {
        var r = new RectangleF(x, y, s, s);
        using (var pth = new GraphicsPath())
        {
            pth.AddEllipse(r);
            using (var br = new PathGradientBrush(pth)) { br.CenterColor = C(140, 210, 255); br.SurroundColors = new[] { C(20, 90, 180) }; br.CenterPoint = new PointF(x + s * .38f, y + s * .34f); g.FillEllipse(br, r); }
        }
        using (var p = new Pen(Color.FromArgb(200, 255, 255, 255), Math.Max(1, s * .03f)))
        {
            g.DrawEllipse(p, r);
            g.DrawEllipse(p, x + s * .32f, y, s * .36f, s);
            g.DrawEllipse(p, x + s * .12f, y, s * .76f, s);
            g.DrawLine(p, x, y + s * .5f, x + s, y + s * .5f);
            g.DrawLine(p, x + s * .08f, y + s * .25f, x + s * .92f, y + s * .25f);
            g.DrawLine(p, x + s * .08f, y + s * .75f, x + s * .92f, y + s * .75f);
        }
        Gloss(g, x + s * .16f, y + s * .07f, s * .5f, s * .3f);
    }

    static void PictureI(Graphics g, float X, float Y, float S)
    {
        var r = new RectangleF(X + S * .1f, Y + S * .16f, S * .8f, S * .68f);
        using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, r);
        using (var p = new Pen(C(150, 150, 150), Math.Max(1, S * .02f))) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
        var sky = new RectangleF(r.X + S * .04f, r.Y + S * .04f, r.Width - S * .08f, r.Height - S * .08f);
        VGrad(g, sky, C(140, 205, 255), C(90, 160, 230));
        using (var b = new SolidBrush(C(255, 220, 80))) g.FillEllipse(b, r.X + S * .12f, r.Y + S * .1f, S * .16f, S * .16f);
        using (var b = new SolidBrush(C(60, 170, 90))) g.FillPolygon(b, new[] { new PointF(r.X + S * .06f, r.Bottom - S * .06f), new PointF(r.X + S * .4f, r.Y + S * .3f), new PointF(r.Right - S * .2f, r.Bottom - S * .06f) });
        using (var b = new SolidBrush(C(45, 140, 75))) g.FillPolygon(b, new[] { new PointF(r.X + S * .34f, r.Bottom - S * .06f), new PointF(r.Right - S * .06f, r.Y + S * .36f), new PointF(r.Right - S * .04f, r.Bottom - S * .06f) });
    }

    static void NetGroupI(Graphics g, float X, float Y, float S)
    {
        GlobeI(g, X + S * .28f, Y + S * .06f, S * .44f);
        for (int i = 0; i < 3; i++)
        {
            float ax = X + (i == 0 ? S * .1f : i == 1 ? S * .42f : S * .74f), ay = Y + S * .62f;
            using (var b = new SolidBrush(C(190, 196, 205))) g.FillRectangle(b, ax, ay, S * .18f, S * .14f);
            using (var b = new SolidBrush(C(70, 140, 210))) g.FillRectangle(b, ax + S * .02f, ay + S * .02f, S * .14f, S * .1f);
            using (var p = new Pen(C(120, 130, 140), Math.Max(1, S * .02f))) g.DrawLine(p, ax + S * .09f, ay, X + S * .5f, Y + S * .5f);
        }
    }

    // Cruz com manto drapeado (simbolo generico) - logo do Insomniac
    static void CrossI(Graphics g, float X, float Y, float S)
    {
        Color light = C(242, 182, 182), rose = C(222, 120, 120), bright = C(214, 28, 28), dark = C(122, 20, 20);
        float ow = Math.Max(1.5f, S * .035f);
        var vb = new RectangleF(X + S * .40f, Y + S * .03f, S * .20f, S * .94f);
        var hb = new RectangleF(X + S * .14f, Y + S * .26f, S * .72f, S * .19f);
        // vigas da cruz
        using (var pth = Round(vb, S * .03f)) { VGradPath(g, pth, vb, light, rose); using (var p = new Pen(dark, ow)) g.DrawPath(p, pth); }
        using (var pth = Round(hb, S * .03f)) { VGradPath(g, pth, hb, light, rose); using (var p = new Pen(dark, ow)) g.DrawPath(p, pth); }
        // tiras vermelhas que descem nas pontas da viga
        float ty = Y + S * .42f, tb = Y + S * .66f;
        using (var b = new SolidBrush(bright))
        {
            var lt = new[] { new PointF(X + S * .15f, ty), new PointF(X + S * .27f, ty), new PointF(X + S * .27f, tb), new PointF(X + S * .21f, tb - S * .06f), new PointF(X + S * .15f, tb) };
            var rt = new[] { new PointF(X + S * .73f, ty), new PointF(X + S * .85f, ty), new PointF(X + S * .85f, tb), new PointF(X + S * .79f, tb - S * .06f), new PointF(X + S * .73f, tb) };
            g.FillPolygon(b, lt); g.FillPolygon(b, rt);
            using (var p = new Pen(dark, ow)) { g.DrawPolygon(p, lt); g.DrawPolygon(p, rt); }
        }
        // manto drapeado por cima da viga, descendo em arco no centro
        using (var pth = new GraphicsPath())
        {
            pth.AddBezier(X + S * .22f, Y + S * .30f, X + S * .34f, Y + S * .62f, X + S * .66f, Y + S * .62f, X + S * .78f, Y + S * .30f);
            pth.AddBezier(X + S * .78f, Y + S * .30f, X + S * .66f, Y + S * .50f, X + S * .34f, Y + S * .50f, X + S * .22f, Y + S * .30f);
            pth.CloseFigure();
            using (var br = new LinearGradientBrush(new RectangleF(X, Y + S * .28f, S, S * .4f), light, rose, 90f)) g.FillPath(br, pth);
            using (var p = new Pen(dark, ow)) g.DrawPath(p, pth);
        }
        Gloss(g, vb.X + S * .02f, vb.Y + S * .03f, vb.Width * .8f, S * .2f);
    }

    static void LockI(Graphics g, float X, float Y, float S)
    {
        using (var p = new Pen(C(210, 175, 40), Math.Max(3, S * .1f))) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; g.DrawArc(p, X + S * .28f, Y + S * .14f, S * .44f, S * .5f, 180, 180); }
        var body = new RectangleF(X + S * .2f, Y + S * .42f, S * .6f, S * .44f);
        using (var pth = Round(body, S * .06f)) VGradPath(g, pth, body, C(255, 220, 90), C(220, 170, 20));
        using (var p = new Pen(C(170, 130, 10), Math.Max(1, S * .02f))) using (var pth = Round(body, S * .06f)) g.DrawPath(p, pth);
        Gloss(g, body.X + S * .05f, body.Y + S * .03f, body.Width * .9f, body.Height * .35f);
        using (var b = new SolidBrush(C(120, 85, 5))) { g.FillEllipse(b, X + S * .44f, Y + S * .54f, S * .12f, S * .12f); g.FillRectangle(b, X + S * .48f, Y + S * .62f, S * .04f, S * .12f); }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Media;
using System.Threading;
using System.Windows.Forms;

// GdiPrank - susto visual INOFENSIVO em estilo GDI (look de "screen-destroyer" trojan).
// SEGURO POR DESIGN:
//  - Tira um PRINT da area de trabalho no inicio; TODOS os efeitos sao sobre essa IMAGEM.
//    Desktop real, arquivos, registro, MBR e boot NUNCA sao tocados. So desenho + som.
//  - Tela cheia. Fecha sozinho em 180s. ESC fecha a qualquer momento (saida de seguranca).
//  - O logo do Windows e os icones sao DESENHADOS em GDI (nao usam arquivos de marca).
class GdiPrank
{
    [STAThread]
    static void Main() { Application.EnableVisualStyles(); Application.Run(new PrankForm()); }
}

class PrankForm : Form
{
    readonly Random rnd = new Random();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly DateTime start = DateTime.Now;
    const int DurationSeconds = 180;

    Bitmap original, work, trail;
    Graphics workG, trailG;
    int frame = 0;

    double angleXW = 0, angleYZ = 0, angleXY = 0;
    double cubeCX, cubeCY, cubeVX = 9.0, cubeVY = 6.5;
    const int CubeHalf = 160;

    // enxame de X em cacho (estilo do video)
    double swCX, swCY, swVX = 5.5, swVY = -4.5;
    PointF[] swOff;
    // onda de distorcao (meltdown)
    bool warpOn = false; int warpFrame = 0;

    readonly List<FakeError> errors = new List<FakeError>();
    readonly List<int[]> ripples = new List<int[]>();
    volatile bool running = true;
    bool bsodOn = false; int bsodFrame = 0; int bsodPct = 0;

    bool fxScan, fxMatrix, fxSpiral, fxCursors, fxBars, fxBanner, fxWheel, fxRipple;
    int cols; int[] my; int[] mspd;
    static readonly string GLYPHS = "01<>[]{}#@$%&XZ548AsH3ITWN*/\\|";
    PointF[] cur; PointF[] curV;
    // icones de desktop flutuando
    PointF[] ico; PointF[] icoV; int[] icoT;
    int bannerX; int bannerIdx = 0;
    readonly string[] banners = { "ZALEK548", "INSOMINIAC.EXE", "SYSTEM CORRUPTED", "AsH3", "NO ESCAPE", "GOTCHA" };

    readonly string[] titles = { "Erro Critico do Sistema", "System32", "KERNEL FAULT",
        "Windows", "Insominiac.exe", "ntoskrnl.exe", "Zalek548", "explorer.exe" };
    readonly string[] bodies = {
        "Um erro inesperado ocorreu.\n0x000000CE (0xFADED, 0xDEAD)",
        "O sistema encontrou um problema e\nprecisa ser reiniciado.",
        "Insominiac.exe parou de funcionar.",
        "Zalek548 injetou-se em explorer.exe.\nNao foi possivel continuar.",
        "A instancia de Zalek548 nao pode\nser finalizada pelo usuario.",
        "STOP: C0000221\nImagem corrompida." };

    public PrankForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = Screen.PrimaryScreen.Bounds;
        TopMost = true; ShowInTaskbar = false; BackColor = Color.Black;
        DoubleBuffered = true; KeyPreview = true; Cursor.Hide();

        original = new Bitmap(Bounds.Width, Bounds.Height);
        using (var g = Graphics.FromImage(original))
            g.CopyFromScreen(Bounds.Location, Point.Empty, original.Size);
        work = (Bitmap)original.Clone();
        workG = Graphics.FromImage(work); workG.SmoothingMode = SmoothingMode.HighSpeed;
        trail = new Bitmap(Bounds.Width, Bounds.Height, PixelFormat.Format32bppArgb);
        trailG = Graphics.FromImage(trail);

        cubeCX = Width / 2.0; cubeCY = Height / 2.0;

        cols = Width / 16; my = new int[cols]; mspd = new int[cols];
        for (int i = 0; i < cols; i++) { my[i] = rnd.Next(Height); mspd[i] = rnd.Next(16, 44); }
        cur = new PointF[30]; curV = new PointF[30];
        for (int i = 0; i < cur.Length; i++)
        { cur[i] = new PointF(rnd.Next(Width), rnd.Next(Height)); curV[i] = new PointF(rnd.Next(-12, 12), rnd.Next(-12, 12)); }
        ico = new PointF[18]; icoV = new PointF[18]; icoT = new int[18];
        for (int i = 0; i < ico.Length; i++)
        { ico[i] = new PointF(rnd.Next(Width), rnd.Next(Height)); icoV[i] = new PointF(rnd.Next(-6, 7), rnd.Next(-6, 7)); icoT[i] = rnd.Next(WinIcons.Count); }
        swCX = Width / 3.0; swCY = Height / 3.0;
        swOff = new PointF[24];
        for (int i = 0; i < swOff.Length; i++) swOff[i] = new PointF(rnd.Next(-70, 70), rnd.Next(-70, 70));
        Rescene();

        timer.Interval = 30; timer.Tick += (s, e) => OnTick(); timer.Start();
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        FormClosing += (s, e) => { running = false; };
        new Thread(SoundLoop) { IsBackground = true }.Start();
        new Thread(DroneLoop) { IsBackground = true }.Start();
    }

    void Rescene()
    {
        fxScan = rnd.Next(100) < 55; fxMatrix = rnd.Next(100) < 55; fxSpiral = rnd.Next(100) < 45;
        fxCursors = rnd.Next(100) < 50; fxBars = rnd.Next(100) < 60; fxBanner = rnd.Next(100) < 55;
        fxWheel = rnd.Next(100) < 45; fxRipple = rnd.Next(100) < 60;
        bannerIdx = rnd.Next(banners.Length); bannerX = Width;
    }

    static Color Hue(double h, int alpha)
    {
        h = ((h % 360) + 360) % 360; double x = 1 - Math.Abs((h / 60) % 2 - 1); double r, g, b;
        switch ((int)(h / 60) % 6)
        {
            case 0: r = 1; g = x; b = 0; break; case 1: r = x; g = 1; b = 0; break;
            case 2: r = 0; g = 1; b = x; break; case 3: r = 0; g = x; b = 1; break;
            case 4: r = x; g = 0; b = 1; break; default: r = 1; g = 0; b = x; break;
        }
        return Color.FromArgb(alpha, (int)(r * 255), (int)(g * 255), (int)(b * 255));
    }

    // ---------- AUDIO ----------
    void SoundLoop()
    {
        var r = new Random();
        while (running)
        {
            try
            {
                if (bsodOn) { Console.Beep(r.Next(90, 150), 500); Thread.Sleep(120); continue; }
                switch (r.Next(6))
                {
                    case 0: for (int f = 400; f < 1900 && running; f += 120) Console.Beep(f, 28); break;
                    case 1: for (int f = 1900; f > 400 && running; f -= 120) Console.Beep(f, 28); break;
                    case 2: for (int i = 0; i < 8 && running; i++) Console.Beep(r.Next(150, 3400), 22); break;
                    case 3: Console.Beep(r.Next(110, 260), 300); SystemSounds.Hand.Play(); break;
                    case 4: SystemSounds.Exclamation.Play(); Thread.Sleep(60); SystemSounds.Asterisk.Play(); break;
                    case 5: for (int i = 0; i < 4 && running; i++) { Console.Beep(2200, 35); Console.Beep(900, 35); } break;
                }
                Thread.Sleep(r.Next(70, 320));
            }
            catch { Thread.Sleep(200); }
        }
    }

    void DroneLoop()
    {
        var r = new Random();
        while (running)
        { try { if (!bsodOn) Console.Beep(r.Next(70, 120), 260); Thread.Sleep(r.Next(260, 620)); } catch { Thread.Sleep(300); } }
    }

    // ---------- UPDATE ----------
    void OnTick()
    {
        if (!running) return;
        if ((DateTime.Now - start).TotalSeconds >= DurationSeconds) { running = false; timer.Stop(); Close(); return; }
        frame++;
        angleXW += 0.05; angleYZ += 0.038; angleXY += 0.028;
        if (frame % 180 == 0) Rescene();

        cubeCX += cubeVX; cubeCY += cubeVY;
        if (cubeCX < CubeHalf) { cubeCX = CubeHalf; cubeVX = -cubeVX; }
        if (cubeCX > Width - CubeHalf) { cubeCX = Width - CubeHalf; cubeVX = -cubeVX; }
        if (cubeCY < CubeHalf) { cubeCY = CubeHalf; cubeVY = -cubeVY; }
        if (cubeCY > Height - CubeHalf) { cubeCY = Height - CubeHalf; cubeVY = -cubeVY; }
        StampInvert((int)cubeCX, (int)cubeCY, 95);
        CorrodeAt((int)cubeCX, (int)cubeCY, 85, 12);

        // enxame de X em cacho, quicando
        swCX += swVX; swCY += swVY;
        if (swCX < 90) { swCX = 90; swVX = -swVX; }
        if (swCX > Width - 90) { swCX = Width - 90; swVX = -swVX; }
        if (swCY < 90) { swCY = 90; swVY = -swVY; }
        if (swCY > Height - 90) { swCY = Height - 90; swVY = -swVY; }
        CorrodeAt((int)swCX, (int)swCY, 75, 8);

        // onda de distorcao (meltdown) a cada ~13s por ~4s
        if (!bsodOn && !warpOn && frame % 390 == 230) { warpOn = true; warpFrame = 0; }
        if (warpOn) { warpFrame++; if (warpFrame > 120) warpOn = false; }

        if (!bsodOn && frame % 430 == 0) { bsodOn = true; bsodFrame = 0; bsodPct = 0; }
        if (bsodOn)
        {
            bsodFrame++;
            if (bsodFrame % 5 == 0 && bsodPct < 100) bsodPct += rnd.Next(1, 5);
            if (bsodFrame > 100) bsodOn = false;
        }
        else
        {
            Corrode(14 + frame / 15); MeltStep();
            if (frame % 4 == 0) BlockGlitch(3);
            if (fxRipple && frame % 14 == 0) ripples.Add(new int[] { rnd.Next(Width), rnd.Next(Height), frame });
            while (ripples.Count > 0 && frame - ripples[0][2] > 55) ripples.RemoveAt(0);
            if (frame % 20 == 0 && errors.Count < 16)
                errors.Add(new FakeError(
                    new PointF(rnd.Next(Math.Max(1, Width - 400)), rnd.Next(Math.Max(1, Height - 180))),
                    new PointF(rnd.Next(-3, 4) + 0.5f, rnd.Next(-3, 4) + 0.5f),
                    titles[rnd.Next(titles.Length)], bodies[rnd.Next(bodies.Length)], rnd.Next(3)));
            foreach (var er in errors) er.Update(Width, Height);
            // icones flutuando
            for (int i = 0; i < ico.Length; i++)
            {
                ico[i].X += icoV[i].X; ico[i].Y += icoV[i].Y;
                if (ico[i].X < 0 || ico[i].X > Width - 44) icoV[i].X = -icoV[i].X;
                if (ico[i].Y < 0 || ico[i].Y > Height - 44) icoV[i].Y = -icoV[i].Y;
            }
            if (frame % 45 == 0) DragSmear();
        }
        if (fxBanner) { bannerX -= 16; if (bannerX < -700) bannerX = Width; }
        Invalidate();
    }

    void StampInvert(int cx, int cy, int r)
    {
        int x = Math.Max(0, cx - r), y = Math.Max(0, cy - r);
        int w = Math.Min(Width - x, 2 * r), h = Math.Min(Height - y, 2 * r);
        if (w <= 0 || h <= 0) return;
        var cm = new ColorMatrix(new float[][] {
            new float[]{-1,0,0,0,0}, new float[]{0,-1,0,0,0}, new float[]{0,0,-1,0,0},
            new float[]{0,0,0,1,0},  new float[]{1,1,1,0,1} });
        using (var ia = new ImageAttributes())
        { ia.SetColorMatrix(cm); var dst = new Rectangle(x, y, w, h); trailG.DrawImage(original, dst, x, y, w, h, GraphicsUnit.Pixel, ia); }
    }

    void CorrodeAt(int cx, int cy, int r, int n)
    {
        for (int i = 0; i < n; i++)
        {
            int x = cx + rnd.Next(-r, r), y = cy + rnd.Next(-r, r), t = rnd.Next(3);
            if (t == 0) using (var b = new SolidBrush(Color.FromArgb(rnd.Next(140, 255), 0, 0, 0))) workG.FillEllipse(b, x, y, rnd.Next(8, 36), rnd.Next(8, 36));
            else if (t == 1) using (var b = new SolidBrush(Color.FromArgb(rnd.Next(100, 200), rnd.Next(30, 90), rnd.Next(90, 150), rnd.Next(10, 50)))) workG.FillRectangle(b, x, y, rnd.Next(10, 40), rnd.Next(10, 40));
            else using (var b = new SolidBrush(Color.FromArgb(90, rnd.Next(256), rnd.Next(256), rnd.Next(256)))) workG.FillRectangle(b, x, y, rnd.Next(2, 7), rnd.Next(20, 90));
        }
    }

    void Corrode(int n)
    {
        for (int i = 0; i < n; i++)
        {
            int x = rnd.Next(Width), y = rnd.Next(Height), t = rnd.Next(5);
            if (t == 0) using (var b = new SolidBrush(Color.FromArgb(rnd.Next(120, 255), 0, 0, 0))) workG.FillEllipse(b, x, y, rnd.Next(10, 70), rnd.Next(10, 70));
            else if (t == 1) using (var b = new SolidBrush(Color.FromArgb(rnd.Next(80, 190), rnd.Next(30, 90), rnd.Next(90, 150), rnd.Next(10, 50)))) workG.FillRectangle(b, x, y, rnd.Next(8, 50), rnd.Next(8, 50));
            else if (t == 2) using (var b = new SolidBrush(Color.FromArgb(70, rnd.Next(256), rnd.Next(256), rnd.Next(256)))) workG.FillRectangle(b, x, y, rnd.Next(2, 8), rnd.Next(30, 160));
            else if (t == 3) using (var b = new SolidBrush(Hue(frame * 5 + x, 200))) workG.FillRectangle(b, x, y, rnd.Next(2, 7), rnd.Next(2, 7));
            else workG.DrawImage(work, new Rectangle(x, y, rnd.Next(40, 220), rnd.Next(2, 12)), x - rnd.Next(-30, 30), y, rnd.Next(40, 220), rnd.Next(2, 12), GraphicsUnit.Pixel);
        }
    }

    void MeltStep()
    {
        for (int i = 0; i < 12; i++)
        { int x = rnd.Next(Width - 6), w = rnd.Next(3, 7), drop = rnd.Next(4, 24); workG.DrawImage(work, new Rectangle(x, drop, w, Height - drop), x, 0, w, Height - drop, GraphicsUnit.Pixel); }
    }

    void DragSmear()
    {
        int x = rnd.Next(Width - 200), y = rnd.Next(Height - 150), w = rnd.Next(120, 300), h = rnd.Next(80, 200);
        int dx = rnd.Next(-14, 14), dy = rnd.Next(-6, 16);
        for (int i = 0; i < 30; i++) workG.DrawImage(work, new Rectangle(x + dx * i, y + dy * i, w, h), x, y, w, h, GraphicsUnit.Pixel);
    }

    // corrupcao em blocos (checkerboard / datamosh)
    void BlockGlitch(int n)
    {
        for (int i = 0; i < n; i++)
        {
            int bw = rnd.Next(30, 150), bh = rnd.Next(20, 120);
            int sx = rnd.Next(Width - bw), sy = rnd.Next(Height - bh);
            int dx = rnd.Next(Width - bw), dy = rnd.Next(Height - bh);
            workG.DrawImage(work, new Rectangle(dx, dy, bw, bh), sx, sy, bw, bh, GraphicsUnit.Pixel);
        }
    }

    // ---------- PAINT ----------
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        if (bsodOn) { DrawBsod(g); return; }
        if (warpOn) { DrawWarp(g); return; }
        g.DrawImageUnscaled(work, 0, 0);
        g.DrawImageUnscaled(trail, 0, 0);

        using (var b = new SolidBrush(Hue(frame * 4, 46))) g.FillRectangle(b, 0, 0, Width, Height);

        if (fxWheel) DrawWheel(g);
        if (fxRipple) DrawRipples(g);
        if (fxSpiral) DrawSpiral(g);
        if (fxMatrix) DrawMatrix(g);
        if (fxBars) DrawGlitchBars(g);
        DrawColorStreaks(g);
        if (fxScan) DrawScanlines(g);
        DrawIcons(g);
        if (fxCursors) DrawCursors(g);
        foreach (var er in errors) er.Draw(g);
        if (fxBanner) DrawBanner(g);
        DrawSwarm(g);
        DrawXCube(g);
    }

    // onda liquida de distorcao (meltdown) - tela inteira ondulando
    void DrawWarp(Graphics g)
    {
        double ramp = Math.Min(1.0, warpFrame / 25.0) * Math.Min(1.0, (120 - warpFrame) / 25.0);
        double amp = 95 * ramp + 8;
        const int strip = 4;
        for (int y = 0; y < Height; y += strip)
        {
            double off = amp * Math.Sin(y * 0.028 + frame * 0.35) + 0.4 * amp * Math.Sin(y * 0.11 - frame * 0.2);
            g.DrawImage(work, new Rectangle((int)off, y, Width, strip), 0, y, Width, strip, GraphicsUnit.Pixel);
        }
        using (var b = new SolidBrush(Hue(frame * 7, 60))) g.FillRectangle(b, 0, 0, Width, Height);
        // aneis concentricos
        float cx = Width / 2f, cy = Height / 2f;
        for (int i = 0; i < 26; i++)
        {
            float rad = (float)((frame * 10 + i * 55) % (Math.Max(Width, Height)));
            using (var p = new Pen(Hue(i * 14 + frame * 5, 90), 3)) g.DrawEllipse(p, cx - rad, cy - rad, rad * 2, rad * 2);
        }
        DrawSwarm(g);
        DrawXCube(g);
    }

    // enxame de X de erro em cacho
    void DrawSwarm(Graphics g)
    {
        float breath = 1f + 0.25f * (float)Math.Sin(frame * 0.12);
        using (var halo = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillEllipse(halo, (float)swCX - 110, (float)swCY - 110, 220, 220);
        for (int i = 0; i < swOff.Length; i++)
        {
            float jx = (float)(6 * Math.Sin(frame * 0.2 + i));
            float jy = (float)(6 * Math.Cos(frame * 0.18 + i));
            DrawErrorX(g, (float)swCX + swOff[i].X * breath + jx, (float)swCY + swOff[i].Y * breath + jy, 24);
        }
    }

    // barras coloridas horizontais (glitch de linha)
    void DrawColorStreaks(Graphics g)
    {
        for (int i = 0; i < 7; i++)
        {
            int y = rnd.Next(Height), h = rnd.Next(2, 9), x0 = rnd.Next(0, Width / 3);
            using (var b = new SolidBrush(Hue(rnd.Next(360), 235))) g.FillRectangle(b, x0, y, rnd.Next(Width / 2, Width), h);
        }
    }

    void DrawIcons(Graphics g)
    {
        for (int i = 0; i < ico.Length; i++) WinIcons.Draw(g, icoT[i], ico[i].X, ico[i].Y, 44);
    }

    void DrawScanlines(Graphics g)
    {
        using (var p = new Pen(Color.FromArgb(55, 0, 0, 0))) for (int y = 0; y < Height; y += 3) g.DrawLine(p, 0, y, Width, y);
        int by = (frame * 12) % (Height + 120) - 60;
        using (var b = new SolidBrush(Color.FromArgb(45, 255, 255, 255))) g.FillRectangle(b, 0, by, Width, 60);
    }

    void DrawRipples(Graphics g)
    {
        foreach (var r in ripples)
        {
            int age = frame - r[2]; float rad = age * 14;
            using (var p = new Pen(Hue(age * 12, Math.Max(0, 200 - age * 3)), 3)) g.DrawEllipse(p, r[0] - rad, r[1] - rad, rad * 2, rad * 2);
        }
    }

    void DrawSpiral(Graphics g)
    {
        float cx = Width / 2f, cy = Height / 2f; var pts = new List<PointF>();
        for (double a = 0; a < 40; a += 0.22)
        { double rr = a * 8; pts.Add(new PointF(cx + (float)(Math.Cos(a + frame * 0.08) * rr), cy + (float)(Math.Sin(a + frame * 0.08) * rr))); }
        using (var p = new Pen(Hue(frame * 8, 150), 2)) if (pts.Count > 1) g.DrawLines(p, pts.ToArray());
    }

    void DrawWheel(Graphics g)
    {
        float cx = Width / 2f, cy = Height / 2f, rad = Math.Max(Width, Height);
        for (int i = 0; i < 24; i++)
            using (var b = new SolidBrush(Hue(i * 15 + frame * 6, 30))) g.FillPie(b, cx - rad, cy - rad, rad * 2, rad * 2, i * 15 + frame * 3, 15);
    }

    void DrawMatrix(Graphics g)
    {
        using (var f = new Font("Consolas", 14, FontStyle.Bold))
        for (int i = 0; i < cols; i++)
        {
            int x = i * 16;
            for (int k = 0; k < 10; k++)
            {
                int yy = my[i] - k * 16; if (yy < 0) continue;
                int alpha = k == 0 ? 255 : Math.Max(0, 200 - k * 22);
                using (var b = new SolidBrush(Color.FromArgb(alpha, k == 0 ? 200 : 0, 255, k == 0 ? 180 : 70)))
                    g.DrawString(GLYPHS[rnd.Next(GLYPHS.Length)].ToString(), f, b, x, yy);
            }
            my[i] += mspd[i]; if (my[i] > Height + 160) my[i] = rnd.Next(-200, 0);
        }
    }

    void DrawGlitchBars(Graphics g)
    {
        var cm = new ColorMatrix(new float[][] {
            new float[]{-1,0,0,0,0}, new float[]{0,-1,0,0,0}, new float[]{0,0,-1,0,0},
            new float[]{0,0,0,1,0},  new float[]{1,1,1,0,1} });
        using (var ia = new ImageAttributes())
        {
            ia.SetColorMatrix(cm);
            for (int i = 0; i < 12; i++)
            {
                int y = rnd.Next(Height), h = rnd.Next(6, 40), off = rnd.Next(-50, 50);
                int sy = Math.Max(0, Math.Min(Height - h, y));
                g.DrawImage(work, new Rectangle(off, y, Width, h), 0, sy, Width, h, GraphicsUnit.Pixel, ia);
            }
        }
    }

    void DrawCursors(Graphics g)
    {
        var arrow = new PointF[] { new PointF(0,0), new PointF(0,17), new PointF(4,13), new PointF(7,19), new PointF(10,18), new PointF(6,12), new PointF(12,12) };
        for (int i = 0; i < cur.Length; i++)
        {
            cur[i].X += curV[i].X; cur[i].Y += curV[i].Y;
            if (cur[i].X < 0 || cur[i].X > Width) curV[i].X = -curV[i].X;
            if (cur[i].Y < 0 || cur[i].Y > Height) curV[i].Y = -curV[i].Y;
            var pts = new PointF[arrow.Length];
            for (int k = 0; k < arrow.Length; k++) pts[k] = new PointF(cur[i].X + arrow[k].X, cur[i].Y + arrow[k].Y);
            g.FillPolygon(Brushes.White, pts); using (var p = new Pen(Color.Black)) g.DrawPolygon(p, pts);
        }
    }

    void DrawBanner(Graphics g)
    {
        using (var f = new Font("Impact", 90, FontStyle.Bold))
        {
            string s = banners[bannerIdx];
            using (var b2 = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.DrawString(s, f, b2, bannerX + 5, Height / 2 - 64);
            using (var b = new SolidBrush(Hue(frame * 10, 220))) g.DrawString(s, f, b, bannerX, Height / 2 - 70);
        }
    }

    void DrawBsod(Graphics g)
    {
        g.Clear(Color.FromArgb(0, 120, 215));
        int lx = Width / 2 - 440;
        using (var fFace = new Font("Segoe UI", 100)) g.DrawString(":(", fFace, Brushes.White, lx, 90);
        using (var fMsg = new Font("Segoe UI Semilight", 20))
        {
            g.DrawString("O seu PC encontrou um problema e precisa ser", fMsg, Brushes.White, lx + 6, 270);
            g.DrawString("reiniciado. Estamos apenas coletando algumas", fMsg, Brushes.White, lx + 6, 302);
            g.DrawString("informacoes de erro e depois reiniciaremos por voce.", fMsg, Brushes.White, lx + 6, 334);
        }
        using (var fPct = new Font("Segoe UI", 30, FontStyle.Bold)) g.DrawString(bsodPct + "% concluido", fPct, Brushes.White, lx + 6, 400);
        using (var fSm = new Font("Segoe UI", 13))
        {
            g.DrawString("Para mais informacoes sobre este problema, procure por:", fSm, Brushes.White, lx + 6, 470);
            g.DrawString("Codigo de parada: ZALEK548_KERNEL_FAULT", fSm, Brushes.White, lx + 6, 494);
        }
        int qx = Width / 2 + 230, qy = 300;
        g.FillRectangle(Brushes.White, qx - 6, qy - 6, 12 * 10 + 12, 12 * 10 + 12);
        for (int yy = 0; yy < 12; yy++) for (int xx = 0; xx < 12; xx++)
            if (rnd.Next(2) == 0) g.FillRectangle(Brushes.Black, qx + xx * 10, qy + yy * 10, 9, 9);
    }

    void DrawXCube(Graphics g)
    {
        var v4 = new double[16][]; int idx = 0;
        for (int a = -1; a <= 1; a += 2) for (int b = -1; b <= 1; b += 2)
        for (int c = -1; c <= 1; c += 2) for (int d = -1; d <= 1; d += 2) v4[idx++] = new double[] { a, b, c, d };
        var p2 = new PointF[16]; float scale = Math.Min(Width, Height) * 0.12f;
        for (int i = 0; i < 16; i++)
        {
            double[] p = (double[])v4[i].Clone(); RotXW(p, angleXW); RotYZ(p, angleYZ); RotXY(p, angleXY);
            double w4 = 2.2 + p[3], zz = 2.5 + p[2] / w4;
            p2[i] = new PointF((float)(cubeCX + p[0] / w4 / zz * scale * 4), (float)(cubeCY + p[1] / w4 / zz * scale * 4));
        }
        using (var halo = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
            g.FillEllipse(halo, (float)cubeCX - 150, (float)cubeCY - 150, 300, 300);
        int edge = 0;
        for (int i = 0; i < 16; i++) for (int j = i + 1; j < 16; j++)
            if (Diff(v4[i], v4[j]) == 1)
            { using (var pen = new Pen(Hue(frame * 6 + edge * 18, 235), 3)) g.DrawLine(pen, p2[i], p2[j]); edge++; }
        for (int i = 0; i < 16; i++) DrawErrorX(g, p2[i].X, p2[i].Y, 32);
    }

    static void DrawErrorX(Graphics g, float x, float y, float s)
    {
        using (var glow = new SolidBrush(Color.FromArgb(90, 255, 255, 255))) g.FillEllipse(glow, x - s / 2 - 4, y - s / 2 - 4, s + 8, s + 8);
        using (var b = new SolidBrush(Color.FromArgb(232, 17, 35))) g.FillEllipse(b, x - s / 2, y - s / 2, s, s);
        using (var p = new Pen(Color.White, Math.Max(2, s / 7f)))
        { float o = s * 0.26f; g.DrawLine(p, x - o, y - o, x + o, y + o); g.DrawLine(p, x - o, y + o, x + o, y - o); }
    }

    // ---- Icones classicos do Windows, DESENHADOS em GDI (sem usar assets de marca) ----
    // 0 Computer, 1 Folder, 2 Recycle, 3 Warning, 4 Critical, 5 Information, 6 Help, 7 Security
    public static void DrawClassicIcon(Graphics g, int type, float x, float y, float s)
    {
        switch (type)
        {
            case 0: // Meu Computador (monitor)
                using (var b = new SolidBrush(Color.FromArgb(205, 210, 216))) g.FillRectangle(b, x + s * 0.06f, y + s * 0.05f, s * 0.88f, s * 0.62f);
                using (var b = new SolidBrush(Color.FromArgb(70, 120, 205))) g.FillRectangle(b, x + s * 0.14f, y + s * 0.12f, s * 0.72f, s * 0.44f);
                using (var b = new SolidBrush(Color.FromArgb(160, 165, 172))) g.FillRectangle(b, x + s * 0.4f, y + s * 0.67f, s * 0.2f, s * 0.12f);
                using (var b = new SolidBrush(Color.FromArgb(140, 145, 152))) g.FillRectangle(b, x + s * 0.22f, y + s * 0.78f, s * 0.56f, s * 0.12f);
                break;
            case 1: // Pasta
                using (var b = new SolidBrush(Color.FromArgb(214, 170, 70)))
                { g.FillRectangle(b, x + s * 0.06f, y + s * 0.22f, s * 0.42f, s * 0.14f); g.FillRectangle(b, x + s * 0.06f, y + s * 0.3f, s * 0.88f, s * 0.5f); }
                using (var b = new SolidBrush(Color.FromArgb(255, 218, 120))) g.FillRectangle(b, x + s * 0.1f, y + s * 0.36f, s * 0.8f, s * 0.4f);
                break;
            case 2: // Lixeira (cesto)
                using (var b = new SolidBrush(Color.FromArgb(120, 170, 220)))
                    g.FillPolygon(b, new[] { new PointF(x + s * 0.24f, y + s * 0.26f), new PointF(x + s * 0.76f, y + s * 0.26f), new PointF(x + s * 0.68f, y + s * 0.88f), new PointF(x + s * 0.32f, y + s * 0.88f) });
                using (var b = new SolidBrush(Color.FromArgb(90, 140, 195))) g.FillRectangle(b, x + s * 0.18f, y + s * 0.18f, s * 0.64f, s * 0.1f);
                using (var p = new Pen(Color.FromArgb(230, 240, 255), 2))
                { g.DrawLine(p, x + s * 0.4f, y + s * 0.34f, x + s * 0.44f, y + s * 0.8f); g.DrawLine(p, x + s * 0.5f, y + s * 0.34f, x + s * 0.5f, y + s * 0.8f); g.DrawLine(p, x + s * 0.6f, y + s * 0.34f, x + s * 0.56f, y + s * 0.8f); }
                break;
            case 3: // Aviso (triangulo ambar)
                using (var b = new SolidBrush(Color.FromArgb(245, 190, 25)))
                    g.FillPolygon(b, new[] { new PointF(x + s / 2, y + s * 0.06f), new PointF(x + s * 0.94f, y + s * 0.9f), new PointF(x + s * 0.06f, y + s * 0.9f) });
                using (var p = new Pen(Color.FromArgb(185, 140, 0), 2))
                    g.DrawPolygon(p, new[] { new PointF(x + s / 2, y + s * 0.06f), new PointF(x + s * 0.94f, y + s * 0.9f), new PointF(x + s * 0.06f, y + s * 0.9f) });
                using (var f = new Font("Segoe UI", s * 0.42f, FontStyle.Bold)) g.DrawString("!", f, Brushes.Black, x + s * 0.4f, y + s * 0.34f);
                break;
            case 4: // Critico (circulo vermelho X)
                GlossCircle(g, x + s * 0.08f, y + s * 0.08f, s * 0.84f, Color.FromArgb(214, 40, 40));
                using (var p = new Pen(Color.White, Math.Max(2, s / 8f)))
                { float o = s * 0.2f, cx = x + s / 2, cy = y + s / 2; g.DrawLine(p, cx - o, cy - o, cx + o, cy + o); g.DrawLine(p, cx - o, cy + o, cx + o, cy - o); }
                break;
            case 5: // Informacao (circulo azul i)
                GlossCircle(g, x + s * 0.08f, y + s * 0.08f, s * 0.84f, Color.FromArgb(40, 120, 210));
                using (var f = new Font("Georgia", s * 0.44f, FontStyle.Bold | FontStyle.Italic)) g.DrawString("i", f, Brushes.White, x + s * 0.4f, y + s * 0.26f);
                break;
            case 6: // Ajuda (circulo azul ?)
                GlossCircle(g, x + s * 0.08f, y + s * 0.08f, s * 0.84f, Color.FromArgb(40, 120, 210));
                using (var f = new Font("Segoe UI", s * 0.4f, FontStyle.Bold)) g.DrawString("?", f, Brushes.White, x + s * 0.3f, y + s * 0.26f);
                break;
            default: // 7 Seguranca (cadeado)
                using (var p = new Pen(Color.FromArgb(200, 170, 40), Math.Max(3, s / 10f))) g.DrawArc(p, x + s * 0.28f, y + s * 0.16f, s * 0.44f, s * 0.44f, 180, 180);
                using (var b = new SolidBrush(Color.FromArgb(240, 205, 70))) g.FillRectangle(b, x + s * 0.22f, y + s * 0.42f, s * 0.56f, s * 0.44f);
                using (var b = new SolidBrush(Color.FromArgb(120, 90, 10))) g.FillEllipse(b, x + s * 0.44f, y + s * 0.56f, s * 0.12f, s * 0.12f);
                break;
        }
    }

    static void GlossCircle(Graphics g, float x, float y, float s, Color c)
    {
        using (var b = new SolidBrush(c)) g.FillEllipse(b, x, y, s, s);
        using (var hl = new SolidBrush(Color.FromArgb(120, 255, 255, 255))) g.FillEllipse(hl, x + s * 0.16f, y + s * 0.08f, s * 0.68f, s * 0.42f);
    }

    static int Diff(double[] a, double[] b) { int n = 0; for (int i = 0; i < 4; i++) if (a[i] != b[i]) n++; return n; }
    static void RotXW(double[] p, double t) { double c = Math.Cos(t), s = Math.Sin(t); double x = p[0], w = p[3]; p[0] = x*c - w*s; p[3] = x*s + w*c; }
    static void RotYZ(double[] p, double t) { double c = Math.Cos(t), s = Math.Sin(t); double y = p[1], z = p[2]; p[1] = y*c - z*s; p[2] = y*s + z*c; }
    static void RotXY(double[] p, double t) { double c = Math.Cos(t), s = Math.Sin(t); double x = p[0], y = p[1]; p[0] = x*c - y*s; p[1] = x*s + y*c; }
}

// Dialogo estilo Windows 10/11 em MOVIMENTO, com logo do Windows e icone classico (GDI). So desenho.
class FakeError
{
    PointF pos, vel; string title, body; int icon; // 0 critico, 1 aviso, 2 info
    const int W = 400, H = 168;
    static readonly Font fTitle = new Font("Segoe UI", 9);
    static readonly Font fBody = new Font("Segoe UI", 9);
    static readonly Color cBorder = Color.FromArgb(118, 118, 118);
    static readonly Color cFooter = Color.FromArgb(240, 240, 240);
    static readonly Color cFootLine = Color.FromArgb(223, 223, 223);
    static readonly Color cBlue = Color.FromArgb(0, 120, 215);
    static readonly Color cText = Color.FromArgb(32, 32, 32);

    public FakeError(PointF p, PointF v, string t, string b, int ic) { pos = p; vel = v; title = t; body = b; icon = ic; }

    public void Update(int sw, int sh)
    {
        pos.X += vel.X; pos.Y += vel.Y;
        if (pos.X < 0 || pos.X > sw - W) vel.X = -vel.X;
        if (pos.Y < 0 || pos.Y > sh - H) vel.Y = -vel.Y;
        pos.X = Math.Max(0, Math.Min(sw - W, pos.X)); pos.Y = Math.Max(0, Math.Min(sh - H, pos.Y));
    }

    static void DrawWinLogo(Graphics g, float x, float y, float s)
    {
        float gap = s * 0.14f, c = (s - gap) / 2;
        using (var b = new SolidBrush(cBlue))
        {
            g.FillRectangle(b, x, y, c, c); g.FillRectangle(b, x + c + gap, y, c, c);
            g.FillRectangle(b, x, y + c + gap, c, c); g.FillRectangle(b, x + c + gap, y + c + gap, c, c);
        }
    }

    public void Draw(Graphics g)
    {
        int x = (int)pos.X, y = (int)pos.Y;
        for (int i = 6; i >= 1; i--) using (var sh = new SolidBrush(Color.FromArgb(10, 0, 0, 0))) g.FillRectangle(sh, x - i, y - i + 3, W + i * 2, H + i * 2);
        using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, x, y, W, H);
        using (var p = new Pen(cBorder)) g.DrawRectangle(p, x, y, W - 1, H - 1);
        if (title.IndexOf("Insom", StringComparison.OrdinalIgnoreCase) >= 0)
            WinIcons.Draw(g, WinIcons.Cross, x + 8, y + 5, 18);
        else
            DrawWinLogo(g, x + 10, y + 8, 15);
        g.DrawString(title, fTitle, new SolidBrush(cText), x + 34, y + 8);
        using (var p = new Pen(Color.FromArgb(90, 90, 90), 1.3f)) { float bx = x + W - 26, by = y + 12; g.DrawLine(p, bx, by, bx + 11, by + 11); g.DrawLine(p, bx, by + 11, bx + 11, by); }
        int itype = icon == 0 ? WinIcons.Critical : icon == 1 ? WinIcons.Warning : WinIcons.Info;
        WinIcons.Draw(g, itype, x + 22, y + 52, 46);
        g.DrawString(body, fBody, new SolidBrush(cText), x + 86, y + 54);
        using (var b = new SolidBrush(cFooter)) g.FillRectangle(b, x + 1, y + H - 44, W - 2, 43);
        using (var p = new Pen(cFootLine)) g.DrawLine(p, x + 1, y + H - 44, x + W - 1, y + H - 44);
        var ok = new Rectangle(x + W - 104, y + H - 34, 90, 26);
        using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, ok);
        using (var p = new Pen(cBlue, 1.4f)) g.DrawRectangle(p, ok);
        g.DrawString("OK", fBody, new SolidBrush(cText), ok.X + 34, ok.Y + 5);
    }
}

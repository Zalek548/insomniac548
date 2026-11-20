using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Insomniac548 - susto visual INOFENSIVO em estilo GDI (look de "screen-destroyer").
// SEGURO POR DESIGN:
//  - Camada TRANSPARENTE que deixa o clique passar: voce continua usando o PC enquanto roda.
//  - Desenha os efeitos POR CIMA; captura um print so pra fazer o "fantasma" de derretimento.
//    Nao toca em arquivos, registro, MBR nem boot. So desenho, som e um leve tremor do mouse.
//  - Comeca FRACO e sobe a intensidade ao longo de 600s (10 min); fecha sozinho no fim.
//  - ESC fecha a qualquer momento (lido globalmente, pois a janela fica sem foco).
class GdiPrank
{
    [STAThread]
    static void Main() { Application.EnableVisualStyles(); Application.Run(new PrankForm()); }
}

class PrankForm : Form
{
    // ---- interop (overlay por-pixel + mouse + ESC global) ----
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; public POINT(int a, int b) { X = a; Y = b; } }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; public SIZE(int a, int b) { cx = a; cy = b; } }
    [StructLayout(LayoutKind.Sequential)] struct BLENDFUNCTION { public byte Op, Flags, Alpha, AlphaFormat; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT pdst, ref SIZE ps, IntPtr src, ref POINT psrc, int key, ref BLENDFUNCTION bf, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);

    readonly Random rnd = new Random();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly DateTime start = DateTime.Now;
    const int DurationSeconds = 600;

    Bitmap original;          // print inicial (opaco) - fonte do derretimento/interferencia
    Bitmap frameBmp, damage;  // frame por-pixel; damage acumula a destruicao (ARGB)
    Graphics frameG, damageG;
    int W, H, frame = 0;
    double intensity = 0;     // 0 (fraco) -> 1 (caos)

    double angleXW, angleYZ, angleXY;
    double cubeCX, cubeCY, cubeVX = 18.0, cubeVY = 13.0;
    const int CubeHalf = 150;
    double swCX, swCY, swVX = 5.5, swVY = -4.5; PointF[] swOff;
    bool warpOn = false; int warpFrame = 0;
    double meltGrow = 0;      // o derretimento desliza mais pra baixo com o tempo
    float[] meltFactor;

    readonly List<FakeError> errors = new List<FakeError>();
    readonly List<int[]> ripples = new List<int[]>();
    volatile bool running = true;
    bool bsodOn = false; int bsodFrame = 0; int bsodPct = 0;

    bool fxScan, fxMatrix, fxSpiral, fxBanner, fxWheel;
    int cols; int[] my; int[] mspd;
    static readonly string GLYPHS = "01<>[]{}#@$%&XZ548AsH3ITWN*/\\|";
    PointF[] ico; PointF[] icoV; int[] icoT;
    int bannerX; int bannerIdx = 0;
    readonly string[] banners = { "ZALEK548", "INSOMNIAC.EXE", "SYSTEM CORRUPTED", "AsH3", "NO ESCAPE" };

    readonly string[] titles = { "Erro Critico do Sistema", "System32", "KERNEL FAULT",
        "Windows", "Insomniac.exe", "ntoskrnl.exe", "Zalek548", "explorer.exe" };
    readonly string[] bodies = {
        "Um erro inesperado ocorreu.\n0x000000CE (0xFADED, 0xDEAD)",
        "O sistema encontrou um problema e\nprecisa ser reiniciado.",
        "Insomniac.exe parou de funcionar.",
        "Zalek548 injetou-se em explorer.exe.\nNao foi possivel continuar.",
        "A instancia de Zalek548 nao pode\nser finalizada pelo usuario.",
        "STOP: C0000221\nImagem corrompida." };

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80; // LAYERED | TRANSPARENT | NOACTIVATE | TOOLWINDOW
            return cp;
        }
    }
    protected override bool ShowWithoutActivation { get { return true; } }

    public PrankForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = Screen.PrimaryScreen.Bounds;
        W = Bounds.Width; H = Bounds.Height;
        TopMost = true; ShowInTaskbar = false;

        original = new Bitmap(W, H);
        using (var g = Graphics.FromImage(original)) g.CopyFromScreen(Bounds.Location, Point.Empty, original.Size);
        frameBmp = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        frameG = Graphics.FromImage(frameBmp); frameG.SmoothingMode = SmoothingMode.HighSpeed;
        damage = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        damageG = Graphics.FromImage(damage); damageG.SmoothingMode = SmoothingMode.HighSpeed;

        cubeCX = W / 2.0; cubeCY = H / 2.0;
        meltFactor = new float[W / 5 + 2];
        for (int i = 0; i < meltFactor.Length; i++) meltFactor[i] = 0.4f + (float)rnd.NextDouble() * 0.6f;
        cols = W / 16; my = new int[cols]; mspd = new int[cols];
        for (int i = 0; i < cols; i++) { my[i] = rnd.Next(H); mspd[i] = rnd.Next(16, 44); }
        ico = new PointF[18]; icoV = new PointF[18]; icoT = new int[18];
        for (int i = 0; i < ico.Length; i++) { ico[i] = new PointF(rnd.Next(W), rnd.Next(H)); icoV[i] = new PointF(rnd.Next(-6, 7), rnd.Next(-6, 7)); icoT[i] = rnd.Next(WinIcons.Count); }
        swCX = W / 3.0; swCY = H / 3.0; swOff = new PointF[24];
        for (int i = 0; i < swOff.Length; i++) swOff[i] = new PointF(rnd.Next(-70, 70), rnd.Next(-70, 70));
        Rescene();

        timer.Interval = 33; timer.Tick += (s, e) => OnTick(); timer.Start();
        FormClosing += (s, e) => { running = false; };
        new Thread(SoundLoop) { IsBackground = true }.Start();
        new Thread(DroneLoop) { IsBackground = true }.Start();
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Push(); }

    void Rescene()
    {
        fxScan = rnd.Next(100) < 60; fxMatrix = rnd.Next(100) < 55; fxSpiral = rnd.Next(100) < 45;
        fxBanner = rnd.Next(100) < 55; fxWheel = rnd.Next(100) < 40;
        bannerIdx = rnd.Next(banners.Length); bannerX = W;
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

    // ================= AUDIO (em fases) =================
    void SoundLoop()
    {
        var r = new Random();
        while (running)
        {
            try
            {
                if (bsodOn) { Console.Beep(r.Next(90, 150), 500); Thread.Sleep(120); continue; }
                double t = intensity;
                if (t < 0.15) { if (r.Next(3) == 0) Console.Beep(r.Next(70, 130), r.Next(160, 320)); Thread.Sleep(r.Next(600, 1400)); }
                else if (t < 0.4) { if (r.Next(2) == 0) Console.Beep(r.Next(150, 900), r.Next(20, 45)); else SystemSounds.Asterisk.Play(); Thread.Sleep(r.Next(300, 800)); }
                else if (t < 0.7)
                {
                    switch (r.Next(4))
                    {
                        case 0: for (int f = 500; f < 1500 && running; f += 160) Console.Beep(f, 28); break;
                        case 1: for (int i = 0; i < 6 && running; i++) Console.Beep(r.Next(180, 2200), 22); break;
                        case 2: Console.Beep(r.Next(110, 260), 280); SystemSounds.Hand.Play(); break;
                        default: SystemSounds.Exclamation.Play(); break;
                    }
                    Thread.Sleep(r.Next(150, 450));
                }
                else
                {
                    switch (r.Next(6))
                    {
                        case 0: for (int f = 400; f < 1900 && running; f += 110) Console.Beep(f, 26); break;
                        case 1: for (int f = 1900; f > 400 && running; f -= 110) Console.Beep(f, 26); break;
                        case 2: for (int i = 0; i < 9 && running; i++) Console.Beep(r.Next(150, 3400), 20); break;
                        case 3: Console.Beep(r.Next(100, 240), 300); SystemSounds.Hand.Play(); break;
                        case 4: SystemSounds.Exclamation.Play(); Thread.Sleep(50); SystemSounds.Asterisk.Play(); break;
                        default: for (int i = 0; i < 5 && running; i++) { Console.Beep(2300, 32); Console.Beep(880, 32); } break;
                    }
                    Thread.Sleep(r.Next(50, 200));
                }
            }
            catch { Thread.Sleep(200); }
        }
    }

    void DroneLoop()
    {
        var r = new Random();
        while (running)
        { try { double t = intensity; if (!bsodOn && t > 0.1) Console.Beep(r.Next(55, 105), (int)(200 + 130 * t)); Thread.Sleep((int)(r.Next(300, 700) * (1.3 - 0.8 * t))); } catch { Thread.Sleep(300); } }
    }

    // ================= UPDATE =================
    void OnTick()
    {
        if (!running) return;
        if ((GetAsyncKeyState(0x1B) & 0x8000) != 0) { running = false; timer.Stop(); Close(); return; } // ESC global
        double elapsed = (DateTime.Now - start).TotalSeconds;
        if (elapsed >= DurationSeconds) { running = false; timer.Stop(); Close(); return; }
        frame++;
        double lin = elapsed / DurationSeconds; if (lin > 1) lin = 1;
        double t = Math.Pow(lin, 0.55); // sobe bem mais rapido (ritmo acelerado)
        intensity = t;

        // mouse treme (fraco cedo, forte tarde) - sem travar: so um empurraozinho
        if (frame % 2 == 0)
        {
            POINT p; if (GetCursorPos(out p)) { int j = (int)(2 + 8 * t); SetCursorPos(p.X + rnd.Next(-j, j + 1), p.Y + rnd.Next(-j, j + 1)); }
        }

        // derretimento desliza mais pra baixo
        meltGrow += 0.25 + 1.6 * t; double meltCap = H * 0.6; if (meltGrow > meltCap) meltGrow = meltCap;

        double rspeed = 1.1 + 2.2 * t;
        angleXW += 0.06 * rspeed; angleYZ += 0.045 * rspeed; angleXY += 0.033 * rspeed;
        if (frame % 180 == 0) Rescene();

        double cspd = 1.0 + 2.2 * t;
        cubeCX += cubeVX * cspd; cubeCY += cubeVY * cspd;
        if (cubeCX < CubeHalf) { cubeCX = CubeHalf; cubeVX = -cubeVX; }
        if (cubeCX > W - CubeHalf) { cubeCX = W - CubeHalf; cubeVX = -cubeVX; }
        if (cubeCY < CubeHalf) { cubeCY = CubeHalf; cubeVY = -cubeVY; }
        if (cubeCY > H - CubeHalf) { cubeCY = H - CubeHalf; cubeVY = -cubeVY; }
        // rastro do cubo: efeitos aleatorios (so quando o cubo ja apareceu)
        if (t > 0.2) CubeTrail((int)cubeCX, (int)cubeCY, t);

        if (t > 0.4)
        {
            swCX += swVX; swCY += swVY;
            if (swCX < 90) { swCX = 90; swVX = -swVX; } if (swCX > W - 90) { swCX = W - 90; swVX = -swVX; }
            if (swCY < 90) { swCY = 90; swVY = -swVY; } if (swCY > H - 90) { swCY = H - 90; swVY = -swVY; }
            DamageCorrode((int)swCX, (int)swCY, 75, (int)(8 * t));
        }

        int warpEvery = (int)(700 - 560 * t); if (warpEvery < 120) warpEvery = 120;
        if (!bsodOn && !warpOn && t > 0.08 && frame % warpEvery == 40) { warpOn = true; warpFrame = 0; }
        if (warpOn) { warpFrame++; if (warpFrame > 110) warpOn = false; }

        if (!bsodOn && t > 0.45 && frame % 470 == 0) { bsodOn = true; bsodFrame = 0; bsodPct = 0; }
        if (bsodOn) { bsodFrame++; if (bsodFrame % 5 == 0 && bsodPct < 100) bsodPct += rnd.Next(1, 5); if (bsodFrame > 95) bsodOn = false; }
        else
        {
            // destruicao acumulada cresce com t (bem fraca no inicio)
            int cor = (int)(65 * t * t); if (cor > 0) DamageCorrodeRand(cor, t);
            int eat = (int)(55 * t * t); if (eat > 0) NoiseEat(eat);                 // tela virando ruido
            if (t > 0.08 && frame % 2 == 0) DamageMeltDrip(1 + (int)(9 * t));
            if (t > 0.15 && frame % 12 == 0) ripples.Add(new int[] { rnd.Next(W), rnd.Next(H), frame });
            while (ripples.Count > 0 && frame - ripples[0][2] > 50) ripples.RemoveAt(0);
            int maxErr = 2 + (int)(22 * t);
            int spawnEvery = (int)(68 - 56 * t); if (spawnEvery < 8) spawnEvery = 8;
            if (frame % spawnEvery == 0 && errors.Count < maxErr)
                errors.Add(new FakeError(new PointF(rnd.Next(Math.Max(1, W - 400)), rnd.Next(Math.Max(1, H - 180))),
                    new PointF(rnd.Next(-3, 4) + 0.5f, rnd.Next(-3, 4) + 0.5f), titles[rnd.Next(titles.Length)], bodies[rnd.Next(bodies.Length)], rnd.Next(3)));
            foreach (var er in errors) er.Update(W, H);
            if (t > 0.4) for (int i = 0; i < ico.Length; i++)
            { ico[i].X += icoV[i].X; ico[i].Y += icoV[i].Y; if (ico[i].X < 0 || ico[i].X > W - 44) icoV[i].X = -icoV[i].X; if (ico[i].Y < 0 || ico[i].Y > H - 44) icoV[i].Y = -icoV[i].Y; }
        }
        if (fxBanner && t > 0.35) { bannerX -= (int)(10 + 12 * t); if (bannerX < -700) bannerX = W; }

        RenderFrame(t);
        Push();
    }

    // ---- escrita de dano acumulado (ARGB semi-transparente) ----
    void DamageCorrodeRand(int n, double t)
    {
        for (int i = 0; i < n; i++) DamageMark(rnd.Next(W), rnd.Next(H), t);
    }
    void DamageCorrode(int cx, int cy, int r, int n)
    {
        for (int i = 0; i < n; i++) DamageMark(cx + rnd.Next(-r, r), cy + rnd.Next(-r, r), intensity);
    }
    void DamageMark(int x, int y, double t)
    {
        int tp = rnd.Next(4);
        if (tp == 0) using (var b = new SolidBrush(Color.FromArgb(rnd.Next(60, 150), 0, 0, 0))) damageG.FillEllipse(b, x, y, rnd.Next(8, 46), rnd.Next(8, 46));                 // buraco
        else if (tp == 1) using (var b = new SolidBrush(Color.FromArgb(rnd.Next(50, 130), rnd.Next(40, 110), rnd.Next(80, 150), 20))) damageG.FillRectangle(b, x, y, rnd.Next(10, 44), rnd.Next(10, 44)); // ferrugem/arsina
        else if (tp == 2) using (var b = new SolidBrush(Hue(frame * 5 + x, 150))) damageG.FillRectangle(b, x, y, rnd.Next(2, 6), rnd.Next(2, 6));                                 // ruido colorido
        else using (var b = new SolidBrush(Color.FromArgb(120, rnd.Next(256), rnd.Next(256), rnd.Next(256)))) damageG.FillRectangle(b, x, y, rnd.Next(30, 140), rnd.Next(2, 6)); // interferencia horizontal
    }
    void DamageMeltDrip(int n)
    {
        for (int i = 0; i < n; i++)
        { int x = rnd.Next(W), y = rnd.Next(H); using (var b = new SolidBrush(Color.FromArgb(rnd.Next(40, 90), rnd.Next(30, 90), rnd.Next(60, 120), 30))) damageG.FillRectangle(b, x, y, rnd.Next(2, 7), rnd.Next(30, 140)); }
    }
    // a tela vai sendo "comida" ate virar um campo de ruido (fase final do SalineWin)
    void NoiseEat(int n)
    {
        for (int i = 0; i < n; i++)
        { int x = rnd.Next(W), y = rnd.Next(H); using (var b = new SolidBrush(Color.FromArgb(rnd.Next(45, 120), rnd.Next(256), rnd.Next(256), rnd.Next(256)))) damageG.FillRectangle(b, x, y, rnd.Next(2, 9), rnd.Next(2, 9)); }
    }
    void CubeTrail(int cx, int cy, double t)
    {
        int n = 3 + (int)(9 * t);
        for (int i = 0; i < n; i++)
        {
            int x = cx + rnd.Next(-70, 70), y = cy + rnd.Next(-70, 70), tp = rnd.Next(3);
            if (tp == 0) using (var b = new SolidBrush(Color.FromArgb(rnd.Next(70, 150), 0, 0, 0))) damageG.FillEllipse(b, x, y, rnd.Next(10, 40), rnd.Next(10, 40));            // derretimento/buraco
            else if (tp == 1) using (var b = new SolidBrush(Hue(frame * 8 + x, 170))) damageG.FillRectangle(b, x - 40, y, rnd.Next(60, 180), rnd.Next(2, 7));                     // interferencia
            else using (var b = new SolidBrush(Color.FromArgb(70, rnd.Next(256), rnd.Next(256), rnd.Next(256)))) damageG.FillRectangle(b, x, y, rnd.Next(2, 6), rnd.Next(30, 120)); // escorrido
        }
    }

    // ================= RENDER (frame ARGB por-pixel) =================
    void RenderFrame(double t)
    {
        frameG.Clear(Color.Transparent);
        if (bsodOn) { DrawBsod(frameG); return; }
        if (warpOn) { DrawMeltGhost(frameG, t, 60 + 90 * warpSin()); DrawInterference(frameG, t, true); }
        else DrawMeltGhost(frameG, t, 0);

        frameG.DrawImageUnscaled(damage, 0, 0);               // destruicao acumulada
        DrawInterference(frameG, t, false);
        if (fxWheel && t > 0.5) DrawWheel(frameG);
        if (t > 0.18) DrawRipples(frameG);
        if (fxSpiral && t > 0.45) DrawSpiral(frameG);
        if (fxMatrix && t > 0.3) DrawMatrix(frameG);
        if (fxScan && t > 0.15) DrawScanlines(frameG);
        if (t > 0.4) for (int i = 0; i < ico.Length; i++) WinIcons.Draw(frameG, icoT[i], ico[i].X, ico[i].Y, 44);
        foreach (var er in errors) er.Draw(frameG);
        if (fxBanner && t > 0.35) DrawBanner(frameG);
        if (t > 0.4) DrawSwarm(frameG);
        if (t > 0.2) DrawXCube(frameG);                        // o cubo so aparece depois
    }

    double warpSin() { double r = Math.Min(1.0, warpFrame / 25.0) * Math.Min(1.0, (110 - warpFrame) / 25.0); return r; }

    // fantasma de derretimento: tiras do print inicial deslizando pra baixo, semi-transparentes
    void DrawMeltGhost(Graphics g, double t, double extraAmp)
    {
        int a = (int)(45 + 95 * t); if (a > 175) a = 175;
        var cm = new ColorMatrix(); cm.Matrix33 = a / 255f;
        using (var ia = new ImageAttributes())
        {
            ia.SetColorMatrix(cm);
            const int sw = 5;
            for (int x = 0; x < W; x += sw)
            {
                int fi = x / sw;
                double off = meltGrow * meltFactor[fi] + extraAmp * Math.Sin(x * 0.03 + frame * 0.3);
                int oy = (int)off; if (oy < 0) oy = 0; if (oy >= H) continue;
                g.DrawImage(original, new Rectangle(x, oy, sw, H - oy), x, 0, sw, H - oy, GraphicsUnit.Pixel, ia);
            }
        }
    }

    // barras/listas de interferencia (invertidas do print) + estrias coloridas
    void DrawInterference(Graphics g, double t, bool strong)
    {
        int bars = strong ? 14 : (int)(2 + 10 * t);
        var cm = new ColorMatrix(new float[][] {
            new float[]{-1,0,0,0,0}, new float[]{0,-1,0,0,0}, new float[]{0,0,-1,0,0},
            new float[]{0,0,0, strong?0.7f:0.5f,0}, new float[]{1,1,1,0,1} });
        using (var ia = new ImageAttributes())
        {
            ia.SetColorMatrix(cm);
            for (int i = 0; i < bars; i++)
            {
                int y = rnd.Next(H), h = rnd.Next(4, 26), off = rnd.Next(-40, 40), sy = Math.Max(0, Math.Min(H - h, y));
                g.DrawImage(original, new Rectangle(off, y, W, h), 0, sy, W, h, GraphicsUnit.Pixel, ia);
            }
        }
        int streaks = (int)(1 + 7 * t);
        for (int i = 0; i < streaks; i++)
        { int y = rnd.Next(H), h = rnd.Next(2, 7); using (var b = new SolidBrush(Hue(rnd.Next(360), 150))) g.FillRectangle(b, rnd.Next(0, W / 3), y, rnd.Next(W / 2, W), h); }
    }

    void DrawRipples(Graphics g)
    { foreach (var r in ripples) { int age = frame - r[2]; float rad = age * 14; using (var p = new Pen(Hue(age * 12, Math.Max(0, 160 - age * 3)), 3)) g.DrawEllipse(p, r[0] - rad, r[1] - rad, rad * 2, rad * 2); } }

    void DrawSpiral(Graphics g)
    {
        float cx = W / 2f, cy = H / 2f; var pts = new List<PointF>();
        for (double a = 0; a < 40; a += 0.22) { double rr = a * 8; pts.Add(new PointF(cx + (float)(Math.Cos(a + frame * 0.08) * rr), cy + (float)(Math.Sin(a + frame * 0.08) * rr))); }
        using (var p = new Pen(Hue(frame * 8, 130), 2)) if (pts.Count > 1) g.DrawLines(p, pts.ToArray());
    }

    void DrawWheel(Graphics g)
    { float cx = W / 2f, cy = H / 2f, rad = Math.Max(W, H); for (int i = 0; i < 24; i++) using (var b = new SolidBrush(Hue(i * 15 + frame * 6, 22))) g.FillPie(b, cx - rad, cy - rad, rad * 2, rad * 2, i * 15 + frame * 3, 15); }

    void DrawMatrix(Graphics g)
    {
        using (var f = new Font("Consolas", 14, FontStyle.Bold))
        for (int i = 0; i < cols; i++)
        {
            int x = i * 16;
            for (int k = 0; k < 9; k++)
            { int yy = my[i] - k * 16; if (yy < 0) continue; int al = k == 0 ? 230 : Math.Max(0, 170 - k * 22); using (var b = new SolidBrush(Color.FromArgb(al, k == 0 ? 200 : 0, 255, k == 0 ? 180 : 70))) g.DrawString(GLYPHS[rnd.Next(GLYPHS.Length)].ToString(), f, b, x, yy); }
            my[i] += mspd[i]; if (my[i] > H + 160) my[i] = rnd.Next(-200, 0);
        }
    }

    void DrawScanlines(Graphics g)
    { using (var p = new Pen(Color.FromArgb(40, 0, 0, 0))) for (int y = 0; y < H; y += 3) g.DrawLine(p, 0, y, W, y); int by = (frame * 12) % (H + 120) - 60; using (var b = new SolidBrush(Color.FromArgb(35, 255, 255, 255))) g.FillRectangle(b, 0, by, W, 60); }

    void DrawBanner(Graphics g)
    { using (var f = new Font("Impact", 90, FontStyle.Bold)) { string s = banners[bannerIdx]; using (var b2 = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.DrawString(s, f, b2, bannerX + 5, H / 2 - 64); using (var b = new SolidBrush(Hue(frame * 10, 220))) g.DrawString(s, f, b, bannerX, H / 2 - 70); } }

    void DrawSwarm(Graphics g)
    {
        float breath = 1f + 0.25f * (float)Math.Sin(frame * 0.12);
        using (var halo = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillEllipse(halo, (float)swCX - 110, (float)swCY - 110, 220, 220);
        for (int i = 0; i < swOff.Length; i++) { float jx = (float)(6 * Math.Sin(frame * 0.2 + i)), jy = (float)(6 * Math.Cos(frame * 0.18 + i)); DrawErrorX(g, (float)swCX + swOff[i].X * breath + jx, (float)swCY + swOff[i].Y * breath + jy, 24); }
    }

    void DrawBsod(Graphics g)
    {
        g.Clear(Color.FromArgb(255, 0, 120, 215));
        int lx = W / 2 - 440;
        using (var fFace = new Font("Segoe UI", 100)) g.DrawString(":(", fFace, Brushes.White, lx, 90);
        using (var fMsg = new Font("Segoe UI Semilight", 20))
        { g.DrawString("O seu PC encontrou um problema e precisa ser", fMsg, Brushes.White, lx + 6, 270); g.DrawString("reiniciado. Estamos apenas coletando algumas", fMsg, Brushes.White, lx + 6, 302); g.DrawString("informacoes de erro e depois reiniciaremos por voce.", fMsg, Brushes.White, lx + 6, 334); }
        using (var fPct = new Font("Segoe UI", 30, FontStyle.Bold)) g.DrawString(bsodPct + "% concluido", fPct, Brushes.White, lx + 6, 400);
        using (var fSm = new Font("Segoe UI", 13)) { g.DrawString("Para mais informacoes sobre este problema, procure por:", fSm, Brushes.White, lx + 6, 470); g.DrawString("Codigo de parada: ZALEK548_KERNEL_FAULT", fSm, Brushes.White, lx + 6, 494); }
        int qx = W / 2 + 230, qy = 300; g.FillRectangle(Brushes.White, qx - 6, qy - 6, 132, 132);
        for (int yy = 0; yy < 12; yy++) for (int xx = 0; xx < 12; xx++) if (rnd.Next(2) == 0) g.FillRectangle(Brushes.Black, qx + xx * 10, qy + yy * 10, 9, 9);
    }

    void DrawXCube(Graphics g)
    {
        var v4 = new double[16][]; int idx = 0;
        for (int a = -1; a <= 1; a += 2) for (int b = -1; b <= 1; b += 2) for (int c = -1; c <= 1; c += 2) for (int d = -1; d <= 1; d += 2) v4[idx++] = new double[] { a, b, c, d };
        var p2 = new PointF[16]; float scale = Math.Min(W, H) * 0.12f;
        for (int i = 0; i < 16; i++)
        { double[] p = (double[])v4[i].Clone(); RotXW(p, angleXW); RotYZ(p, angleYZ); RotXY(p, angleXY); double w4 = 2.2 + p[3], zz = 2.5 + p[2] / w4; p2[i] = new PointF((float)(cubeCX + p[0] / w4 / zz * scale * 4), (float)(cubeCY + p[1] / w4 / zz * scale * 4)); }
        using (var halo = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillEllipse(halo, (float)cubeCX - 150, (float)cubeCY - 150, 300, 300);
        int edge = 0;
        for (int i = 0; i < 16; i++) for (int j = i + 1; j < 16; j++) if (Diff(v4[i], v4[j]) == 1) { using (var pen = new Pen(Hue(frame * 6 + edge * 18, 235), 3)) g.DrawLine(pen, p2[i], p2[j]); edge++; }
        for (int i = 0; i < 16; i++) DrawErrorX(g, p2[i].X, p2[i].Y, 32);
    }

    static void DrawErrorX(Graphics g, float x, float y, float s)
    {
        using (var glow = new SolidBrush(Color.FromArgb(90, 255, 255, 255))) g.FillEllipse(glow, x - s / 2 - 4, y - s / 2 - 4, s + 8, s + 8);
        using (var b = new SolidBrush(Color.FromArgb(232, 17, 35))) g.FillEllipse(b, x - s / 2, y - s / 2, s, s);
        using (var p = new Pen(Color.White, Math.Max(2, s / 7f))) { float o = s * 0.26f; g.DrawLine(p, x - o, y - o, x + o, y + o); g.DrawLine(p, x - o, y + o, x + o, y - o); }
    }

    static int Diff(double[] a, double[] b) { int n = 0; for (int i = 0; i < 4; i++) if (a[i] != b[i]) n++; return n; }
    static void RotXW(double[] p, double t) { double c = Math.Cos(t), s = Math.Sin(t); double x = p[0], w = p[3]; p[0] = x*c - w*s; p[3] = x*s + w*c; }
    static void RotYZ(double[] p, double t) { double c = Math.Cos(t), s = Math.Sin(t); double y = p[1], z = p[2]; p[1] = y*c - z*s; p[2] = y*s + z*c; }
    static void RotXY(double[] p, double t) { double c = Math.Cos(t), s = Math.Sin(t); double x = p[0], y = p[1]; p[0] = x*c - y*s; p[1] = x*s + y*c; }

    // ---- empurra o frame ARGB pra janela (overlay por-pixel) ----
    void Push()
    {
        if (!IsHandleCreated) return;
        IntPtr screenDc = GetDC(IntPtr.Zero), memDc = CreateCompatibleDC(screenDc), hBmp = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            hBmp = frameBmp.GetHbitmap(Color.FromArgb(0));
            old = SelectObject(memDc, hBmp);
            var size = new SIZE(W, H); var src = new POINT(0, 0); var dst = new POINT(Left, Top);
            var bf = new BLENDFUNCTION { Op = 0, Flags = 0, Alpha = 255, AlphaFormat = 1 }; // AC_SRC_ALPHA
            UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref bf, 2); // ULW_ALPHA
        }
        catch { }
        finally { if (hBmp != IntPtr.Zero) { SelectObject(memDc, old); DeleteObject(hBmp); } DeleteDC(memDc); ReleaseDC(IntPtr.Zero, screenDc); }
    }
}

// Dialogo estilo Windows 10/11 em MOVIMENTO, com logo/icone (GDI). So desenho.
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
        using (var b = new SolidBrush(cBlue)) { g.FillRectangle(b, x, y, c, c); g.FillRectangle(b, x + c + gap, y, c, c); g.FillRectangle(b, x, y + c + gap, c, c); g.FillRectangle(b, x + c + gap, y + c + gap, c, c); }
    }

    public void Draw(Graphics g)
    {
        int x = (int)pos.X, y = (int)pos.Y;
        for (int i = 6; i >= 1; i--) using (var sh = new SolidBrush(Color.FromArgb(10, 0, 0, 0))) g.FillRectangle(sh, x - i, y - i + 3, W + i * 2, H + i * 2);
        using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, x, y, W, H);
        using (var p = new Pen(cBorder)) g.DrawRectangle(p, x, y, W - 1, H - 1);
        if (title.IndexOf("Insom", StringComparison.OrdinalIgnoreCase) >= 0) WinIcons.Draw(g, WinIcons.Cross, x + 8, y + 5, 18);
        else DrawWinLogo(g, x + 10, y + 8, 15);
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

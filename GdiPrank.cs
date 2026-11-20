using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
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
//  - "--bench" roda 12s em intensidade alta e grava o FPS em bench.txt (teste).
class GdiPrank
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread]
    static void Main(string[] args)
    {
        try { SetProcessDPIAware(); } catch { }
        Application.EnableVisualStyles();
        bool bench = args.Length > 0 && args[0] == "--bench";
        Application.Run(new PrankForm(bench));
    }
}

class PrankForm : Form
{
    // ---- interop (overlay por-pixel + mouse + ESC global + topmost) ----
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; public POINT(int a, int b) { X = a; Y = b; } }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; public SIZE(int a, int b) { cx = a; cy = b; } }
    [StructLayout(LayoutKind.Sequential)] struct BLENDFUNCTION { public byte Op, Flags, Alpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT pdst, ref SIZE ps, IntPtr src, ref POINT psrc, int key, ref BLENDFUNCTION bf, int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

    readonly Random rnd = new Random();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly DateTime start = DateTime.Now;
    const int DurationSeconds = 600;
    readonly bool bench; double benchOffset = 0; double benchMs = 0; int benchFrames = 0;
    readonly Stopwatch sw = new Stopwatch();

    // frame: DIB fixo (sem GetHbitmap por frame) embrulhado num Bitmap GDI+ PArgb
    IntPtr memDc, hDib, oldObj, dibBits;
    Bitmap frameBmp; Graphics frameG;
    Bitmap original, ghost, inverted, damage; Graphics damageG;
    int[] origPx; int ghostAlpha = -1;
    int W, H, frame = 0;
    double intensity = 0;     // 0 (fraco) -> 1 (caos)

    double angleXW, angleYZ, angleXY;
    double cubeCX, cubeCY, cubeVX = 18.0, cubeVY = 13.0;
    const int CubeHalf = 150;
    double swCX, swCY, swVX = 7.5, swVY = -6.0; PointF[] swOff;
    bool warpOn = false; int warpFrame = 0;
    double meltGrow = 0;
    float[] meltFactor;
    const int StripW = 6;

    readonly List<FakeError> errors = new List<FakeError>();
    readonly List<int[]> ripples = new List<int[]>();
    volatile bool running = true;
    volatile bool bsodOn = false; int bsodFrame = 0; int bsodPct = 0;

    bool fxScan, fxMatrix, fxSpiral, fxBanner, fxWheel;
    int cols; int[] my; int[] mspd;
    static readonly string GLYPHS = "01<>[]{}#@$%&XZ548AsH3ITWN*/\\|";
    Bitmap[,] glyph;          // cache: [glifo, nivel de brilho]
    Bitmap[] iconBmp;         // cache dos icones do sistema (44px)
    Bitmap x32, x24;          // cache do X vermelho
    PointF[] ico; PointF[] icoV; int[] icoT;
    int bannerX; int bannerIdx = 0;
    readonly string[] banners = { "ZALEK548", "INSOMNIAC.EXE", "SYSTEM CORRUPTED", "AsH3", "NO ESCAPE" };
    static readonly Font fBanner = new Font("Impact", 90, FontStyle.Bold);
    static readonly Font fFace = new Font("Segoe UI", 100), fMsg = new Font("Segoe UI Semilight", 20), fPct = new Font("Segoe UI", 30, FontStyle.Bold), fSm = new Font("Segoe UI", 13);

    readonly string[] titles = { "Erro Critico do Sistema", "System32", "KERNEL FAULT",
        "Windows", "Insomniac.exe", "ntoskrnl.exe", "Zalek548", "explorer.exe" };
    readonly string[] bodies = {
        "Um erro inesperado ocorreu.\n0x000000CE (0xFADED, 0xDEAD)",
        "O sistema encontrou um problema e\nprecisa ser reiniciado.",
        "Insomniac.exe parou de funcionar.",
        "Zalek548 injetou-se em explorer.exe.\nNao foi possivel continuar.",
        "A instancia de Zalek548 nao pode\nser finalizada pelo usuario.",
        "STOP: C0000221\nImagem corrompida." };

    // audio
    SoundPlayer curPlayer; readonly object sndLock = new object();

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80 | 0x8; // LAYERED | TRANSPARENT | NOACTIVATE | TOOLWINDOW | TOPMOST
            return cp;
        }
    }
    protected override bool ShowWithoutActivation { get { return true; } }

    public PrankForm(bool benchMode)
    {
        bench = benchMode; if (bench) benchOffset = 450; // testa ja em intensidade alta
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = Screen.PrimaryScreen.Bounds;   // tela inteira, inclusive a barra de tarefas
        W = Bounds.Width; H = Bounds.Height;
        TopMost = true; ShowInTaskbar = false;

        original = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(original)) g.CopyFromScreen(Bounds.Location, Point.Empty, original.Size);
        origPx = new int[W * H];
        var od = original.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(od.Scan0, origPx, 0, origPx.Length); original.UnlockBits(od);
        ghost = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
        inverted = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
        FillTinted(inverted, 150, true);

        // DIB de 32 bits top-down: desenhamos direto nele e mandamos pra janela
        var bih = new BITMAPINFOHEADER { biSize = 40, biWidth = W, biHeight = -H, biPlanes = 1, biBitCount = 32 };
        memDc = CreateCompatibleDC(IntPtr.Zero);
        hDib = CreateDIBSection(memDc, ref bih, 0, out dibBits, IntPtr.Zero, 0);
        oldObj = SelectObject(memDc, hDib);
        frameBmp = new Bitmap(W, H, W * 4, PixelFormat.Format32bppPArgb, dibBits);
        frameG = Graphics.FromImage(frameBmp); Fast(frameG);
        damage = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
        damageG = Graphics.FromImage(damage); Fast(damageG);

        BuildCaches();

        cubeCX = W / 2.0; cubeCY = H / 2.0;
        meltFactor = new float[W / StripW + 2];
        for (int i = 0; i < meltFactor.Length; i++) meltFactor[i] = 0.4f + (float)rnd.NextDouble() * 0.6f;
        cols = W / 16; my = new int[cols]; mspd = new int[cols];
        for (int i = 0; i < cols; i++) { my[i] = rnd.Next(H); mspd[i] = rnd.Next(16, 44); }
        ico = new PointF[18]; icoV = new PointF[18]; icoT = new int[18];
        for (int i = 0; i < ico.Length; i++) { ico[i] = new PointF(rnd.Next(W), rnd.Next(H)); icoV[i] = new PointF(rnd.Next(-9, 10), rnd.Next(-9, 10)); icoT[i] = rnd.Next(WinIcons.Count); }
        swCX = W / 3.0; swCY = H / 3.0; swOff = new PointF[24];
        for (int i = 0; i < swOff.Length; i++) swOff[i] = new PointF(rnd.Next(-70, 70), rnd.Next(-70, 70));
        Rescene();

        timer.Interval = 30; timer.Tick += (s, e) => OnTick(); timer.Start();
        FormClosing += (s, e) => StopAll();
        if (!bench) new Thread(AudioLoop) { IsBackground = true }.Start();
    }

    static void Fast(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.HighSpeed; g.CompositingQuality = CompositingQuality.HighSpeed;
        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.HighSpeed;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
    }

    void StopAll()
    {
        running = false; timer.Stop();
        lock (sndLock) { if (curPlayer != null) try { curPlayer.Stop(); } catch { } }
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Push(); }

    // copia do print com alfa fixo (pre-multiplicado), opcionalmente invertida
    void FillTinted(Bitmap dst, int alpha, bool invert)
    {
        int[] px = new int[origPx.Length];
        for (int i = 0; i < px.Length; i++)
        {
            int c = origPx[i], r = (c >> 16) & 255, g = (c >> 8) & 255, b = c & 255;
            if (invert) { r = 255 - r; g = 255 - g; b = 255 - b; }
            px[i] = (alpha << 24) | ((r * alpha / 255) << 16) | ((g * alpha / 255) << 8) | (b * alpha / 255);
        }
        var d = dst.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(px, 0, d.Scan0, px.Length); dst.UnlockBits(d);
    }

    void BuildCaches()
    {
        // glifos da chuva "matrix" em 4 niveis de brilho
        glyph = new Bitmap[GLYPHS.Length, 4];
        int[] al = { 235, 170, 110, 50 };
        using (var f = new Font("Consolas", 14, FontStyle.Bold))
            for (int c = 0; c < GLYPHS.Length; c++)
                for (int l = 0; l < 4; l++)
                {
                    var bmp = new Bitmap(18, 22, PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(bmp))
                    using (var b = new SolidBrush(Color.FromArgb(al[l], l == 0 ? 200 : 0, 255, l == 0 ? 180 : 70)))
                    { g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.DrawString(GLYPHS[c].ToString(), f, b, 0, 0); }
                    glyph[c, l] = bmp;
                }
        iconBmp = new Bitmap[WinIcons.Count];
        for (int i = 0; i < WinIcons.Count; i++)
        {
            var bmp = new Bitmap(50, 50, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = SmoothingMode.AntiAlias; WinIcons.Draw(g, i, 3, 3, 44); }
            iconBmp[i] = bmp;
        }
        x32 = MakeX(32); x24 = MakeX(24);
    }

    static Bitmap MakeX(int s)
    {
        var bmp = new Bitmap(s + 12, s + 12, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = SmoothingMode.AntiAlias; DrawErrorX(g, (s + 12) / 2f, (s + 12) / 2f, s); }
        return bmp;
    }
    void BlitX(Graphics g, Bitmap b, float cx, float cy) { g.DrawImageUnscaled(b, (int)cx - b.Width / 2, (int)cy - b.Height / 2); }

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

    // ================= AUDIO: bytebeat sintetizado (estilo dos GDI malwares) =================
    // Gera trechos curtos de PCM 8 bits em memoria e toca em sequencia. A formula muda
    // conforme a intensidade sobe: comeca num zumbido grave e baixo e vira caos no fim.
    void AudioLoop()
    {
        const int SR = 8000, SEG = SR * 2;  // trechos de 2s -> troca rapido com a intensidade
        long T = 0; var r = new Random(); double lp = 128;
        while (running)
        {
            double t = intensity; bool bs = bsodOn;
            int phase = bs ? -1 : Math.Min(5, (int)(t * 6.5));
            if (!bs && phase > 1 && r.Next(4) == 0) phase -= 1 + r.Next(Math.Min(2, phase)); // variacao
            double vol = bs ? 0.55 : 0.22 + 0.78 * t;
            double cut = phase <= 1 ? 0.3 : phase <= 3 ? 0.55 : 0.85;   // filtro: suave no inicio, cru no fim
            var data = new byte[SEG];
            for (int i = 0; i < SEG; i++, T++)
            {
                double v = Beat(phase, T, r) & 255;
                lp += (v - lp) * cut;
                double env = Math.Min(1.0, Math.Min(i, SEG - i) / 160.0);      // sem estalos entre trechos
                double o = 128 + (lp - 128) * vol * (0.85 + 0.15 * env);
                data[i] = (byte)Math.Max(0, Math.Min(255, o));
            }
            var p = new SoundPlayer(new MemoryStream(MakeWav(data, SR)));
            lock (sndLock) { if (!running) break; curPlayer = p; }
            try { p.PlaySync(); } catch { Thread.Sleep(200); }
        }
    }

    static int Beat(int phase, long t, Random r)
    {
        switch (phase)
        {
            case -1: return (int)((t * 3 & t >> 6 & 64) + r.Next(60));                         // zumbido da tela azul
            case 0:  return (int)((((t * 2) & 255) + ((t * 203 / 100) & 255)) / 2               // drone grave desafinado
                                   * (0.55 + 0.45 * Math.Sin(t / 2600.0)));
            case 1:  return (int)(t * ((t >> 12 | t >> 8) & 63 & t >> 4));
            case 2:  return (int)(t * (t >> 5 | t >> 8)) >> (int)((t >> 15) & 1);
            case 3:  return (int)(t * ((t >> 9 | t >> 13) & 25 & t >> 6));
            case 4:  return (int)((t * 5 & t >> 7) | (t * 3 & t >> 10)) ^ (int)(t >> 6 & t >> 9);
            default: return (int)(((t * (t >> 8 | t >> 9) & 46 & t >> 8) ^ (t & t >> 13 | t >> 6))
                                   + ((t >> 11 & 7) == 5 ? r.Next(90) : 0));                    // caos + estouros de ruido
        }
    }

    static byte[] MakeWav(byte[] pcm, int sr)
    {
        var ms = new MemoryStream(); var w = new BinaryWriter(ms);
        w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + pcm.Length); w.Write(new[] { 'W', 'A', 'V', 'E' });
        w.Write(new[] { 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(sr); w.Write(sr); w.Write((short)1); w.Write((short)8);
        w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(pcm.Length); w.Write(pcm); w.Flush();
        return ms.ToArray();
    }

    // ================= UPDATE =================
    void OnTick()
    {
        if (!running) return;
        if ((GetAsyncKeyState(0x1B) & 0x8000) != 0) { StopAll(); Close(); return; } // ESC global
        double elapsed = (DateTime.Now - start).TotalSeconds;
        if (bench && elapsed > 12) { WriteBench(); StopAll(); Close(); return; }
        elapsed += benchOffset;
        if (elapsed >= DurationSeconds) { StopAll(); Close(); return; }
        frame++;
        double lin = elapsed / DurationSeconds; if (lin > 1) lin = 1;
        double t = Math.Pow(lin, 0.55);
        intensity = t;

        // fica por cima da barra de tarefas mesmo depois de clicarem nela
        if (frame % 10 == 0) SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x200);

        // mouse treme (fraco cedo, forte tarde)
        if (!bench && frame % 2 == 0)
        {
            POINT p; if (GetCursorPos(out p)) { int j = (int)(2 + 8 * t); SetCursorPos(p.X + rnd.Next(-j, j + 1), p.Y + rnd.Next(-j, j + 1)); }
        }

        meltGrow += 0.4 + 2.2 * t; double meltCap = H * 0.6; if (meltGrow > meltCap) meltGrow = meltCap;

        double rspeed = 1.3 + 2.4 * t;
        angleXW += 0.06 * rspeed; angleYZ += 0.045 * rspeed; angleXY += 0.033 * rspeed;
        if (frame % 150 == 0) Rescene();

        double cspd = 1.0 + 2.2 * t;
        cubeCX += cubeVX * cspd; cubeCY += cubeVY * cspd;
        if (cubeCX < CubeHalf) { cubeCX = CubeHalf; cubeVX = -cubeVX; }
        if (cubeCX > W - CubeHalf) { cubeCX = W - CubeHalf; cubeVX = -cubeVX; }
        if (cubeCY < CubeHalf) { cubeCY = CubeHalf; cubeVY = -cubeVY; }
        if (cubeCY > H - CubeHalf) { cubeCY = H - CubeHalf; cubeVY = -cubeVY; }
        if (t > 0.2) CubeTrail((int)cubeCX, (int)cubeCY, t);

        if (t > 0.4)
        {
            swCX += swVX; swCY += swVY;
            if (swCX < 90) { swCX = 90; swVX = -swVX; } if (swCX > W - 90) { swCX = W - 90; swVX = -swVX; }
            if (swCY < 90) { swCY = 90; swVY = -swVY; } if (swCY > H - 90) { swCY = H - 90; swVY = -swVY; }
            DamageCorrode((int)swCX, (int)swCY, 75, (int)(8 * t));
        }

        int warpEvery = (int)(600 - 480 * t); if (warpEvery < 110) warpEvery = 110;
        if (!bsodOn && !warpOn && t > 0.08 && frame % warpEvery == 40) { warpOn = true; warpFrame = 0; }
        if (warpOn) { warpFrame++; if (warpFrame > 90) warpOn = false; }

        if (!bsodOn && t > 0.45 && frame % 470 == 0) { bsodOn = true; bsodFrame = 0; bsodPct = 0; }
        if (bsodOn) { bsodFrame++; if (bsodFrame % 5 == 0 && bsodPct < 100) bsodPct += rnd.Next(1, 5); if (bsodFrame > 95) bsodOn = false; }
        else
        {
            int cor = (int)(65 * t * t); if (cor > 0) DamageCorrodeRand(cor, t);
            int eat = (int)(55 * t * t); if (eat > 0) NoiseEat(eat);
            if (t > 0.05) DamageMeltDrip(1 + (int)(9 * t));
            if (t > 0.15 && frame % 10 == 0) ripples.Add(new int[] { rnd.Next(W), rnd.Next(H), frame });
            while (ripples.Count > 0 && frame - ripples[0][2] > 50) ripples.RemoveAt(0);
            int maxErr = 2 + (int)(22 * t);
            int spawnEvery = (int)(60 - 50 * t); if (spawnEvery < 8) spawnEvery = 8;
            if (frame % spawnEvery == 0 && errors.Count < maxErr)
                errors.Add(new FakeError(new PointF(rnd.Next(Math.Max(1, W - 400)), rnd.Next(Math.Max(1, H - 180))),
                    new PointF(rnd.Next(-5, 6) + 0.5f, rnd.Next(-5, 6) + 0.5f), titles[rnd.Next(titles.Length)], bodies[rnd.Next(bodies.Length)], rnd.Next(3)));
            foreach (var er in errors) er.Update(W, H);
            if (t > 0.4) for (int i = 0; i < ico.Length; i++)
            { ico[i].X += icoV[i].X; ico[i].Y += icoV[i].Y; if (ico[i].X < 0 || ico[i].X > W - 44) icoV[i].X = -icoV[i].X; if (ico[i].Y < 0 || ico[i].Y > H - 44) icoV[i].Y = -icoV[i].Y; }
        }
        if (fxBanner && t > 0.35) { bannerX -= (int)(14 + 16 * t); if (bannerX < -900) bannerX = W; }

        sw.Restart();
        RenderFrame(t);
        Push();
        sw.Stop();
        if (frame > 5) { benchMs += sw.Elapsed.TotalMilliseconds; benchFrames++; }
    }

    void WriteBench()
    {
        try
        {
            double avg = benchFrames > 0 ? benchMs / benchFrames : 0;
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bench.txt"),
                "tela " + W + "x" + H + "\nframes " + benchFrames + "\nms/frame " + avg.ToString("0.0") + "\nfps_max " + (avg > 0 ? (1000 / avg).ToString("0") : "-") + "\nfps_real " + (benchFrames / 12.0).ToString("0.0") + "\n");
        }
        catch { }
    }

    // ---- escrita de dano acumulado ----
    void DamageCorrodeRand(int n, double t) { for (int i = 0; i < n; i++) DamageMark(rnd.Next(W), rnd.Next(H), t); }
    void DamageCorrode(int cx, int cy, int r, int n) { for (int i = 0; i < n; i++) DamageMark(cx + rnd.Next(-r, r), cy + rnd.Next(-r, r), intensity); }
    void DamageMark(int x, int y, double t)
    {
        int tp = rnd.Next(4);
        if (tp == 0) using (var b = new SolidBrush(Color.FromArgb(rnd.Next(60, 150), 0, 0, 0))) damageG.FillEllipse(b, x, y, rnd.Next(8, 46), rnd.Next(8, 46));
        else if (tp == 1) using (var b = new SolidBrush(Color.FromArgb(rnd.Next(50, 130), rnd.Next(40, 110), rnd.Next(80, 150), 20))) damageG.FillRectangle(b, x, y, rnd.Next(10, 44), rnd.Next(10, 44));
        else if (tp == 2) using (var b = new SolidBrush(Hue(frame * 5 + x, 150))) damageG.FillRectangle(b, x, y, rnd.Next(2, 6), rnd.Next(2, 6));
        else using (var b = new SolidBrush(Color.FromArgb(120, rnd.Next(256), rnd.Next(256), rnd.Next(256)))) damageG.FillRectangle(b, x, y, rnd.Next(30, 140), rnd.Next(2, 6));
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
            if (tp == 0) using (var b = new SolidBrush(Color.FromArgb(rnd.Next(70, 150), 0, 0, 0))) damageG.FillEllipse(b, x, y, rnd.Next(10, 40), rnd.Next(10, 40));
            else if (tp == 1) using (var b = new SolidBrush(Hue(frame * 8 + x, 170))) damageG.FillRectangle(b, x - 40, y, rnd.Next(60, 180), rnd.Next(2, 7));
            else using (var b = new SolidBrush(Color.FromArgb(70, rnd.Next(256), rnd.Next(256), rnd.Next(256)))) damageG.FillRectangle(b, x, y, rnd.Next(2, 6), rnd.Next(30, 120));
        }
    }

    // ================= RENDER =================
    void RenderFrame(double t)
    {
        frameG.Clear(Color.Transparent);
        if (bsodOn) { DrawBsod(frameG); return; }
        if (warpOn) { DrawMeltGhost(frameG, t, 60 + 90 * warpSin()); DrawInterference(frameG, t, true); }
        else DrawMeltGhost(frameG, t, 6 + 10 * t);

        frameG.DrawImageUnscaled(damage, 0, 0);
        DrawInterference(frameG, t, false);
        if (fxWheel && t > 0.5) DrawWheel(frameG);
        if (t > 0.18) DrawRipples(frameG);
        if (fxSpiral && t > 0.45) DrawSpiral(frameG);
        if (fxMatrix && t > 0.3) DrawMatrix(frameG);
        if (fxScan && t > 0.15) DrawScanlines(frameG);
        if (t > 0.4) for (int i = 0; i < ico.Length; i++) frameG.DrawImageUnscaled(iconBmp[icoT[i]], (int)ico[i].X - 3, (int)ico[i].Y - 3);
        foreach (var er in errors) er.Draw(frameG);
        if (fxBanner && t > 0.35) DrawBanner(frameG);
        if (t > 0.4) DrawSwarm(frameG);
        if (t > 0.2) DrawXCube(frameG);
    }

    double warpSin() { return Math.Min(1.0, warpFrame / 20.0) * Math.Min(1.0, (90 - warpFrame) / 20.0); }

    // fantasma de derretimento: tiras do print deslizando pra baixo e ondulando
    void DrawMeltGhost(Graphics g, double t, double amp)
    {
        int a = (int)(45 + 95 * t); if (a > 175) a = 175;
        if (Math.Abs(a - ghostAlpha) >= 8) { FillTinted(ghost, a, false); ghostAlpha = a; }
        for (int x = 0, fi = 0; x < W; x += StripW, fi++)
        {
            double off = meltGrow * meltFactor[fi] + amp * (1 + Math.Sin(x * 0.03 + frame * 0.35));
            int oy = (int)off; if (oy < 0) oy = 0; if (oy >= H) continue;
            int w = Math.Min(StripW, W - x);
            g.DrawImage(ghost, new Rectangle(x, oy, w, H - oy), x, 0, w, H - oy, GraphicsUnit.Pixel);
        }
    }

    // faixas invertidas deslocadas + estrias coloridas
    void DrawInterference(Graphics g, double t, bool strong)
    {
        int bars = strong ? 16 : (int)(2 + 12 * t);
        for (int i = 0; i < bars; i++)
        {
            int h = rnd.Next(4, strong ? 40 : 26), y = rnd.Next(H - h), off = rnd.Next(-60, 60);
            g.DrawImage(inverted, new Rectangle(off, y, W, h), 0, y, W, h, GraphicsUnit.Pixel);
        }
        int streaks = (int)(1 + 8 * t);
        for (int i = 0; i < streaks; i++)
        { int y = rnd.Next(H), h = rnd.Next(2, 7); using (var b = new SolidBrush(Hue(rnd.Next(360), 150))) g.FillRectangle(b, rnd.Next(0, W / 3), y, rnd.Next(W / 2, W), h); }
    }

    void DrawRipples(Graphics g)
    { foreach (var r in ripples) { int age = frame - r[2]; float rad = age * 18; using (var p = new Pen(Hue(age * 12, Math.Max(0, 160 - age * 3)), 3)) g.DrawEllipse(p, r[0] - rad, r[1] - rad, rad * 2, rad * 2); } }

    void DrawSpiral(Graphics g)
    {
        float cx = W / 2f, cy = H / 2f; var pts = new List<PointF>();
        for (double a = 0; a < 40; a += 0.22) { double rr = a * 8; pts.Add(new PointF(cx + (float)(Math.Cos(a + frame * 0.12) * rr), cy + (float)(Math.Sin(a + frame * 0.12) * rr))); }
        using (var p = new Pen(Hue(frame * 8, 130), 2)) if (pts.Count > 1) g.DrawLines(p, pts.ToArray());
    }

    void DrawWheel(Graphics g)
    {
        float cx = W / 2f, cy = H / 2f, rad = (float)Math.Sqrt(W * W + H * H) / 2;
        for (int i = 0; i < 12; i++) using (var b = new SolidBrush(Hue(i * 30 + frame * 6, 26))) g.FillPie(b, cx - rad, cy - rad, rad * 2, rad * 2, i * 30 + frame * 4, 15);
    }

    void DrawMatrix(Graphics g)
    {
        for (int i = 0; i < cols; i++)
        {
            int x = i * 16;
            for (int k = 0; k < 9; k++)
            {
                int yy = my[i] - k * 16; if (yy < 0 || yy > H) continue;
                int lvl = k == 0 ? 0 : k <= 2 ? 1 : k <= 5 ? 2 : 3;
                g.DrawImageUnscaled(glyph[rnd.Next(GLYPHS.Length), lvl], x, yy);
            }
            my[i] += mspd[i]; if (my[i] > H + 160) my[i] = rnd.Next(-200, 0);
        }
    }

    void DrawScanlines(Graphics g)
    { using (var p = new Pen(Color.FromArgb(40, 0, 0, 0))) for (int y = 0; y < H; y += 3) g.DrawLine(p, 0, y, W, y); int by = (frame * 16) % (H + 120) - 60; using (var b = new SolidBrush(Color.FromArgb(35, 255, 255, 255))) g.FillRectangle(b, 0, by, W, 60); }

    void DrawBanner(Graphics g)
    { string s = banners[bannerIdx]; using (var b2 = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.DrawString(s, fBanner, b2, bannerX + 5, H / 2 - 64); using (var b = new SolidBrush(Hue(frame * 10, 220))) g.DrawString(s, fBanner, b, bannerX, H / 2 - 70); }

    void DrawSwarm(Graphics g)
    {
        float breath = 1f + 0.25f * (float)Math.Sin(frame * 0.15);
        using (var halo = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillEllipse(halo, (float)swCX - 110, (float)swCY - 110, 220, 220);
        for (int i = 0; i < swOff.Length; i++) { float jx = (float)(6 * Math.Sin(frame * 0.25 + i)), jy = (float)(6 * Math.Cos(frame * 0.22 + i)); BlitX(g, x24, (float)swCX + swOff[i].X * breath + jx, (float)swCY + swOff[i].Y * breath + jy); }
    }

    void DrawBsod(Graphics g)
    {
        g.Clear(Color.FromArgb(255, 0, 120, 215));
        int lx = W / 2 - 440;
        g.DrawString(":(", fFace, Brushes.White, lx, 90);
        g.DrawString("O seu PC encontrou um problema e precisa ser", fMsg, Brushes.White, lx + 6, 270);
        g.DrawString("reiniciado. Estamos apenas coletando algumas", fMsg, Brushes.White, lx + 6, 302);
        g.DrawString("informacoes de erro e depois reiniciaremos por voce.", fMsg, Brushes.White, lx + 6, 334);
        g.DrawString(bsodPct + "% concluido", fPct, Brushes.White, lx + 6, 400);
        g.DrawString("Para mais informacoes sobre este problema, procure por:", fSm, Brushes.White, lx + 6, 470);
        g.DrawString("Codigo de parada: ZALEK548_KERNEL_FAULT", fSm, Brushes.White, lx + 6, 494);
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
        for (int i = 0; i < 16; i++) BlitX(g, x32, p2[i].X, p2[i].Y);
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

    // ---- manda o DIB direto pra janela (sem copiar/alocar nada por frame) ----
    void Push()
    {
        if (!IsHandleCreated) return;
        frameG.Flush(FlushIntention.Sync);
        var size = new SIZE(W, H); var src = new POINT(0, 0); var dst = new POINT(Left, Top);
        var bf = new BLENDFUNCTION { Op = 0, Flags = 0, Alpha = 255, AlphaFormat = 1 }; // AC_SRC_ALPHA
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, memDc, ref src, 0, ref bf, 2); // ULW_ALPHA
    }
}

// Dialogo estilo Windows 10/11 em MOVIMENTO. Renderizado UMA vez num bitmap (rapido).
class FakeError
{
    PointF pos, vel; readonly Bitmap img;
    const int W = 400, H = 168;
    static readonly Font fTitle = new Font("Segoe UI", 9);
    static readonly Font fBody = new Font("Segoe UI", 9);
    static readonly Color cBorder = Color.FromArgb(118, 118, 118);
    static readonly Color cFooter = Color.FromArgb(240, 240, 240);
    static readonly Color cFootLine = Color.FromArgb(223, 223, 223);
    static readonly Color cBlue = Color.FromArgb(0, 120, 215);
    static readonly Color cText = Color.FromArgb(32, 32, 32);

    public FakeError(PointF p, PointF v, string title, string body, int icon)
    {
        pos = p; vel = v;
        img = new Bitmap(W + 12, H + 12, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(img)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; Render(g, 6, 3, title, body, icon); }
    }

    public void Update(int sw, int sh)
    {
        pos.X += vel.X; pos.Y += vel.Y;
        if (pos.X < 0 || pos.X > sw - W) vel.X = -vel.X;
        if (pos.Y < 0 || pos.Y > sh - H) vel.Y = -vel.Y;
        pos.X = Math.Max(0, Math.Min(sw - W, pos.X)); pos.Y = Math.Max(0, Math.Min(sh - H, pos.Y));
    }

    public void Draw(Graphics g) { g.DrawImageUnscaled(img, (int)pos.X - 6, (int)pos.Y - 3); }

    static void DrawWinLogo(Graphics g, float x, float y, float s)
    {
        float gap = s * 0.14f, c = (s - gap) / 2;
        using (var b = new SolidBrush(cBlue)) { g.FillRectangle(b, x, y, c, c); g.FillRectangle(b, x + c + gap, y, c, c); g.FillRectangle(b, x, y + c + gap, c, c); g.FillRectangle(b, x + c + gap, y + c + gap, c, c); }
    }

    static void Render(Graphics g, int x, int y, string title, string body, int icon)
    {
        for (int i = 6; i >= 1; i--) using (var sh = new SolidBrush(Color.FromArgb(10, 0, 0, 0))) g.FillRectangle(sh, x - i, y - i + 3, W + i * 2, H + i * 2);
        g.FillRectangle(Brushes.White, x, y, W, H);
        using (var p = new Pen(cBorder)) g.DrawRectangle(p, x, y, W - 1, H - 1);
        if (title.IndexOf("Insom", StringComparison.OrdinalIgnoreCase) >= 0) WinIcons.Draw(g, WinIcons.Cross, x + 8, y + 5, 18);
        else DrawWinLogo(g, x + 10, y + 8, 15);
        using (var tb = new SolidBrush(cText))
        {
            g.DrawString(title, fTitle, tb, x + 34, y + 8);
            using (var p = new Pen(Color.FromArgb(90, 90, 90), 1.3f)) { float bx = x + W - 26, by = y + 12; g.DrawLine(p, bx, by, bx + 11, by + 11); g.DrawLine(p, bx, by + 11, bx + 11, by); }
            int itype = icon == 0 ? WinIcons.Critical : icon == 1 ? WinIcons.Warning : WinIcons.Info;
            WinIcons.Draw(g, itype, x + 22, y + 52, 46);
            g.DrawString(body, fBody, tb, x + 86, y + 54);
            using (var b = new SolidBrush(cFooter)) g.FillRectangle(b, x + 1, y + H - 44, W - 2, 43);
            using (var p = new Pen(cFootLine)) g.DrawLine(p, x + 1, y + H - 44, x + W - 1, y + H - 44);
            var ok = new Rectangle(x + W - 104, y + H - 34, 90, 26);
            g.FillRectangle(Brushes.White, ok);
            using (var p = new Pen(cBlue, 1.4f)) g.DrawRectangle(p, ok);
            g.DrawString("OK", fBody, tb, ok.X + 34, ok.Y + 5);
        }
    }
}

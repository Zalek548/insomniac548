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
static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int a, int b) { X = a; Y = b; } }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; public SIZE(int a, int b) { cx = a; cy = b; } }
    [StructLayout(LayoutKind.Sequential)] public struct BLENDFUNCTION { public byte Op, Flags, Alpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }
    [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT pdst, ref SIZE ps, IntPtr src, ref POINT psrc, int key, ref BLENDFUNCTION bf, int flags);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    public const int EX_LAYERED = 0x80000, EX_TRANSPARENT = 0x20, EX_NOACTIVATE = 0x08000000, EX_TOOLWINDOW = 0x80, EX_TOPMOST = 0x8;
}

// audio direto no waveOut (winmm): fila de buffers tocando sem parar
static class Wave
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct WAVEFORMATEX { public short wFormatTag, nChannels; public int nSamplesPerSec, nAvgBytesPerSec; public short nBlockAlign, wBitsPerSample, cbSize; }
    [StructLayout(LayoutKind.Sequential)]
    public struct WAVEHDR { public IntPtr lpData; public int dwBufferLength, dwBytesRecorded; public IntPtr dwUser; public int dwFlags, dwLoops; public IntPtr lpNext, reserved; }
    [DllImport("winmm.dll")] public static extern int waveOutOpen(out IntPtr h, int dev, ref WAVEFORMATEX fmt, IntPtr cb, IntPtr inst, int flags);
    [DllImport("winmm.dll")] public static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] public static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] public static extern int waveOutWrite(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] public static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] public static extern int waveOutClose(IntPtr h);
}

class GdiPrank
{
    [STAThread]
    static void Main(string[] args)
    {
        try { Native.SetProcessDPIAware(); } catch { }
        Application.EnableVisualStyles();
        bool bench = args.Length > 0 && args[0] == "--bench";
        bool parts = Array.IndexOf(args, "--parts") >= 0;   // preview so do cubo 4D + cruz/pentagrama
        bool pnum = Array.IndexOf(args, "--548") >= 0;       // preview so do 548
        int startMin = 0;   // "--min=9" comeca direto no minuto 9 (pra testar o final)
        foreach (var ar in args) if (ar.StartsWith("--min=")) int.TryParse(ar.Substring(6), out startMin);
        Application.Run(new PrankForm(bench, Math.Max(0, Math.Min(9, startMin)), parts, pnum));
    }
}

class Flash { public string s; public int x, y, f, life; public Color c; }

class PrankForm : Form
{
    readonly Random rnd = new Random();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly DateTime start = DateTime.Now;
    const int DurationSeconds = 600;
    readonly bool bench; double benchOffset = 0; double benchMs = 0; int benchFrames = 0;
    readonly Stopwatch sw = new Stopwatch(); const int BenchSecs = 25;

    // frame: DIB fixo embrulhado num Bitmap GDI+ PArgb
    IntPtr memDc, hDib, oldObj, dibBits;
    Bitmap frameBmp; Graphics frameG;
    Bitmap original, ghost, inverted, invFull, damage; Graphics damageG;
    Bitmap[] invLevels;                 // print invertido em niveis de alfa (pulso psicodelico)
    Bitmap[] staticHard, staticSoft;    // ladrilhos de estatica de TV
    TextureBrush invBrush;
    int[] origPx; int ghostAlpha = -1;
    int W, H, frame = 0;
    double intensity = 0;
    double elapsedNow = 0;

    // cubo 4D (menor e mais lento) e enxame
    double angleXW, angleYZ, angleXY;
    double cubeCX, cubeCY, cubeVX = 9.0, cubeVY = 6.5;
    const int CubeHalf = 110;
    double swCX, swCY, swVX = 6.0, swVY = -4.8; PointF[] swOff;
    double meltGrow = 0; float[] meltFactor;
    const int StripW = 6;

    // janelas de erro (janelas reais, fechaveis)
    readonly List<ErrorWindow> errors = new List<ErrorWindow>();
    const int ErrorHardCap = 40;
    readonly List<int[]> ripples = new List<int[]>();
    volatile bool running = true;

    // telas de erro falsas (azul / vermelha / QR preta)
    volatile bool bsodOn = false; int bsodFrame = 0, bsodVariant = 0; double bsodPct = 0, nextBsod = -1, bsodStart = 0;
    Bitmap bsodBmp; Graphics bsodG;
    const int QN = 33; readonly bool[,] qr = new bool[QN, QN];

    // atos: cada um = um efeito psicodelico + um som proprio
    // 0 DERRETER  1 RODA  2 TUNEL  3 MATRIX  4 ESPELHO  5 ONDA  6 ESTATICA  7 INVERSAO  8 SPAM-X  9 ONDAS
    // ROTEIRO: cada minuto tem o seu efeito (e o seu som). 10 minutos = 10 atos.
    // 0 derreter | 5 onda | 6 estatica | 4 espelho | 2 tunel | 3 matrix | 1 roda | 7 inversao | 10 mosaico | 8 tomada por X
    static readonly int[] PLAN = { 0, 5, 6, 4, 2, 3, 1, 7, 10, 8 };
    // payloads extras na segunda metade (30s-60s) dos minutos 1 a 8
    static readonly int[] PLAN2 = { 11, 13, 12, 16, 14, 15, 18, 17 };
    static readonly int[] BENCH_PLAN = { 0, 5, 6, 4, 2, 3, 1, 7, 10, 8, 11, 12, 13, 14, 15, 16, 17, 18 };
    volatile int act = 0; volatile bool intro = true;
    int transFrames = 0;                  // estouro de interferencia na troca de minuto
    double finalProg = 0;                 // progresso do ultimo minuto (tela tomada por X)
    TextureBrush interfBrush; TextureBrush[] interfBrushes; int[][] interfPx;   // interferencia animada
    Bitmap maskBmp; Graphics maskG; int[] rowShift;                            // rastro antigo do cubo (mascara)
    int maskMinY = int.MaxValue, maskMaxY = -1;
    readonly List<Point> mouseTrail = new List<Point>();
    PointF lastCube; bool hasLastCube = false;
    PointF[] mosOff; PointF[] mosTarget; int mosCols, mosRows; const int MosSize = 96;

    int cols; int[] my; int[] mspd;
    static readonly string GLYPHS = "01<>[]{}#@$%&XZ548AsH3ITWN*/\\|";
    Bitmap[,] glyph; Bitmap[] iconBmp;
    static readonly int[] XS = { 12, 16, 20, 24, 28, 32, 40, 48 };
    Bitmap[] xBmp;
    PointF[] ico; PointF[] icoV; int[] icoT;

    readonly List<Flash> flashes = new List<Flash>();
    static readonly string[] WORDS = { "MISANTROPIA", "548", "ZALEK", "ONIPRESENTE", "INSOMNIAC", "ZALEK548",
        "AsH3", "ACORDADO", "SEM SAIDA", "OMNIPRESENT", "VOCE VE?", "548548548", "INSONIA", "ELE ESTA AQUI" };
    Font[] flashFonts;
    static readonly Font fFace = new Font("Segoe UI", 100), fMsg = new Font("Segoe UI Semilight", 20), fPct = new Font("Segoe UI", 30, FontStyle.Bold), fSm = new Font("Segoe UI", 13);
    static readonly Font fRedBig = new Font("Consolas", 34, FontStyle.Bold), fRed = new Font("Consolas", 17, FontStyle.Bold);

    readonly string[] titles = { "Erro Critico do Sistema", "System32", "KERNEL FAULT",
        "Windows", "Insomniac.exe", "ntoskrnl.exe", "Zalek548", "explorer.exe" };
    readonly string[] bodies = {
        "Um erro inesperado ocorreu.\n0x000000CE (0xFADED, 0xDEAD)",
        "O sistema encontrou um problema e\nprecisa ser reiniciado.",
        "Insomniac.exe parou de funcionar.",
        "Zalek548 injetou-se em explorer.exe.\nNao foi possivel continuar.",
        "A instancia de Zalek548 nao pode\nser finalizada pelo usuario.",
        "Fechar esta janela nao vai ajudar.",
        "STOP: C0000221\nImagem corrompida." };

    IntPtr hWave; readonly object sndLock = new object();

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.EX_LAYERED | Native.EX_TRANSPARENT | Native.EX_NOACTIVATE | Native.EX_TOOLWINDOW | Native.EX_TOPMOST;
            return cp;
        }
    }
    protected override bool ShowWithoutActivation { get { return true; } }

    readonly bool partsOnly, partsNum;
    public PrankForm(bool benchMode, int startMin, bool parts = false, bool pnum = false)
    {
        bench = benchMode; partsOnly = parts; partsNum = pnum; benchOffset = bench ? 450 : startMin * 60;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = Screen.PrimaryScreen.Bounds;
        W = Bounds.Width; H = Bounds.Height;
        TopMost = true; ShowInTaskbar = false;

        original = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(original)) g.CopyFromScreen(Bounds.Location, Point.Empty, original.Size);
        origPx = new int[W * H];
        var od = original.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(od.Scan0, origPx, 0, origPx.Length); original.UnlockBits(od);
        ghost = NewP(W, H);
        inverted = NewP(W, H); FillTinted(inverted, 150, true);
        invFull = NewP(W, H); FillTinted(invFull, 255, true);
        invBrush = new TextureBrush(invFull);

        var bih = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = W, biHeight = -H, biPlanes = 1, biBitCount = 32 };
        memDc = Native.CreateCompatibleDC(IntPtr.Zero);
        hDib = Native.CreateDIBSection(memDc, ref bih, 0, out dibBits, IntPtr.Zero, 0);
        oldObj = Native.SelectObject(memDc, hDib);
        frameBmp = new Bitmap(W, H, W * 4, PixelFormat.Format32bppPArgb, dibBits);
        frameG = Graphics.FromImage(frameBmp); Fast(frameG);
        damage = NewP(W, H); damageG = Graphics.FromImage(damage); Fast(damageG);
        bsodBmp = NewP(W, H); bsodG = Graphics.FromImage(bsodBmp); Fast(bsodG);

        BuildCaches();

        cubeCX = W / 2.0; cubeCY = H / 2.0;
        meltFactor = new float[W / StripW + 2];
        for (int i = 0; i < meltFactor.Length; i++) meltFactor[i] = 0.4f + (float)rnd.NextDouble() * 0.6f;
        cols = W / 16; my = new int[cols]; mspd = new int[cols];
        for (int i = 0; i < cols; i++) { my[i] = rnd.Next(H); mspd[i] = rnd.Next(16, 44); }
        ico = new PointF[18]; icoV = new PointF[18]; icoT = new int[18];
        for (int i = 0; i < ico.Length; i++) { ico[i] = new PointF(rnd.Next(W), rnd.Next(H)); icoV[i] = new PointF(rnd.Next(-9, 10), rnd.Next(-9, 10)); icoT[i] = rnd.Next(WinIcons.Count); }
        swCX = W / 3.0; swCY = H / 3.0; swOff = new PointF[22];
        for (int i = 0; i < swOff.Length; i++) swOff[i] = new PointF(rnd.Next(-60, 60), rnd.Next(-60, 60));
        RandomizeQr();

        timer.Interval = 30; timer.Tick += (s, e) => OnTick(); timer.Start();
        FormClosing += (s, e) => StopAll();
        if (!bench) new Thread(AudioLoop) { IsBackground = true }.Start();
    }

    static Bitmap NewP(int w, int h) { return new Bitmap(w, h, PixelFormat.Format32bppPArgb); }

    static void Fast(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.HighSpeed; g.CompositingQuality = CompositingQuality.HighSpeed;
        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.HighSpeed;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
    }

    void StopAll()
    {
        running = false; timer.Stop();
        lock (sndLock) { if (hWave != IntPtr.Zero) try { Wave.waveOutReset(hWave); } catch { } }
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Push(); }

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

    // estatica de TV: pontos claros/escuros em tracinhos horizontais
    Bitmap MakeStatic(int sz, int alpha)
    {
        int[] px = new int[sz * sz];
        for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; )
            {
                int v = rnd.Next(100) < 50 ? rnd.Next(0, 60) : rnd.Next(150, 256), run = rnd.Next(1, 4);
                int pv = v * alpha / 255, c = (alpha << 24) | (pv << 16) | (pv << 8) | pv;
                for (int k = 0; k < run && x < sz; k++, x++) px[y * sz + x] = c;
            }
        var bmp = NewP(sz, sz);
        var d = bmp.LockBits(new Rectangle(0, 0, sz, sz), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(px, 0, d.Scan0, px.Length); bmp.UnlockBits(d);
        return bmp;
    }

    // textura de interferencia: faixas horizontais de estatica, linhas de cor e linhas escuras
    Bitmap MakeInterference(int sz, int a, out int[] px)
    {
        px = new int[sz * sz];
        for (int y = 0; y < sz; )
        {
            int h = rnd.Next(1, 5), mode = rnd.Next(10);
            Color hc = Hue(y * 2.8, 255);
            for (int yy = y; yy < Math.Min(sz, y + h); yy++)
                for (int x = 0; x < sz; x++)
                {
                    int r, g, b;
                    if (mode < 5) { int v = rnd.Next(100) < 50 ? rnd.Next(0, 70) : rnd.Next(160, 256); r = g = b = v; }   // estatica
                    else if (mode < 8) { r = hc.R; g = hc.G; b = hc.B; }                                                 // linha de cor
                    else if (mode == 8) { r = g = b = 10; }                                                              // linha escura
                    else { r = g = b = 245; }                                                                            // linha clara
                    px[yy * sz + x] = (a << 24) | ((r * a / 255) << 16) | ((g * a / 255) << 8) | (b * a / 255);
                }
            y += h;
        }
        var bmp = NewP(sz, sz);
        var d = bmp.LockBits(new Rectangle(0, 0, sz, sz), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(px, 0, d.Scan0, px.Length); bmp.UnlockBits(d);
        return bmp;
    }

    void BuildCaches()
    {
        glyph = new Bitmap[GLYPHS.Length, 4];
        int[] al = { 235, 170, 110, 50 };
        using (var f = new Font("Consolas", 14, FontStyle.Bold))
            for (int c = 0; c < GLYPHS.Length; c++)
                for (int l = 0; l < 4; l++)
                {
                    var bmp = NewP(18, 22);
                    using (var g = Graphics.FromImage(bmp))
                    using (var b = new SolidBrush(Color.FromArgb(al[l], l == 0 ? 200 : 0, 255, l == 0 ? 180 : 70)))
                    { g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.DrawString(GLYPHS[c].ToString(), f, b, 0, 0); }
                    glyph[c, l] = bmp;
                }
        iconBmp = new Bitmap[WinIcons.Count];
        for (int i = 0; i < WinIcons.Count; i++)
        {
            var bmp = NewP(50, 50);
            using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = SmoothingMode.AntiAlias; WinIcons.Draw(g, i, 3, 3, 44); }
            iconBmp[i] = bmp;
        }
        xBmp = new Bitmap[XS.Length];
        for (int i = 0; i < XS.Length; i++) xBmp[i] = MakeX3D(XS[i]);
        warnBmp = new Bitmap[WS.Length];
        for (int i = 0; i < WS.Length; i++)
        {
            var bmp = NewP(WS[i] + 4, WS[i] + 4);
            using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = SmoothingMode.AntiAlias; WinIcons.Draw(g, WinIcons.Warning, 2, 2, WS[i]); }
            warnBmp[i] = bmp;
        }
        // 4 quadros de interferencia: alternam a cada frame + rolam/rasgam = estatica viva
        interfBrushes = new TextureBrush[4]; interfPx = new int[4][];
        for (int i = 0; i < 4; i++) interfBrushes[i] = new TextureBrush(MakeInterference(256, 225, out interfPx[i]));
        interfBrush = interfBrushes[0];
        maskBmp = NewP(W, H); maskG = Graphics.FromImage(maskBmp); Fast(maskG); rowShift = new int[H];
        mosCols = W / MosSize + 1; mosRows = H / MosSize + 1;
        mosOff = new PointF[mosCols * mosRows]; mosTarget = new PointF[mosCols * mosRows];
        staticHard = new Bitmap[4]; staticSoft = new Bitmap[4];
        for (int i = 0; i < 4; i++) { staticHard[i] = MakeStatic(256, 240); staticSoft[i] = MakeStatic(256, 95); }
        flashFonts = new Font[] { new Font("Impact", 26), new Font("Impact", 40), new Font("Impact", 64), new Font("Impact", 96), new Font("Impact", 130), new Font("Consolas", 48, FontStyle.Bold) };
    }

    // X de erro com cara de 3D: esfera brilhante, borda escura, sombra e reflexo
    static Bitmap MakeX3D(int s)
    {
        int sz = s + s / 2 + 6;
        var bmp = NewP(sz, sz);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = sz / 2f - s * 0.04f, cy = sz / 2f - s * 0.06f;
            var rect = new RectangleF(cx - s / 2f, cy - s / 2f, s, s);
            for (int i = 3; i >= 1; i--)
                using (var sh = new SolidBrush(Color.FromArgb(38, 0, 0, 0))) g.FillEllipse(sh, rect.X + s * 0.07f, rect.Y + s * 0.12f, s + i * 1.5f, s + i * 1.5f);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(rect);
                using (var pgb = new PathGradientBrush(path))
                {
                    pgb.CenterPoint = new PointF(cx - s * 0.17f, cy - s * 0.2f);
                    pgb.CenterColor = Color.FromArgb(255, 255, 125, 120);
                    pgb.SurroundColors = new[] { Color.FromArgb(255, 105, 0, 8) };
                    pgb.FocusScales = new PointF(0.15f, 0.15f);
                    g.FillEllipse(pgb, rect);
                }
            }
            using (var rim = new Pen(Color.FromArgb(200, 70, 0, 0), Math.Max(1f, s / 22f))) g.DrawEllipse(rim, rect);
            float o = s * 0.24f, pw = Math.Max(2f, s / 6.5f);
            using (var p = new Pen(Color.FromArgb(150, 60, 0, 0), pw)) { p.StartCap = p.EndCap = LineCap.Round; float d = s * 0.04f + 0.8f; g.DrawLine(p, cx - o + d, cy - o + d, cx + o + d, cy + o + d); g.DrawLine(p, cx - o + d, cy + o + d, cx + o + d, cy - o + d); }
            using (var p = new Pen(Color.White, pw)) { p.StartCap = p.EndCap = LineCap.Round; g.DrawLine(p, cx - o, cy - o, cx + o, cy + o); g.DrawLine(p, cx - o, cy + o, cx + o, cy - o); }
            var hl = new RectangleF(cx - s * 0.33f, cy - s * 0.45f, s * 0.66f, s * 0.42f);
            using (var lg = new LinearGradientBrush(new PointF(0, hl.Top), new PointF(0, hl.Bottom + 1), Color.FromArgb(175, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                g.FillEllipse(lg, hl);
        }
        return bmp;
    }
    Bitmap XFor(float size)
    {
        int best = 0; for (int i = 1; i < XS.Length; i++) if (Math.Abs(XS[i] - size) < Math.Abs(XS[best] - size)) best = i;
        return xBmp[best];
    }
    void BlitX(Graphics g, Bitmap b, float cx, float cy) { g.DrawImageUnscaled(b, (int)cx - b.Width / 2, (int)cy - b.Height / 2); }

    static Color Hue(double h, int alpha)
    {
        h = ((h % 360) + 360) % 360; double x = 1 - Math.Abs((h / 60) % 2 - 1); double r, g, b;
        switch ((int)(h / 60) % 6)
        {
            case 0: r = 1; g = x; b = 0; break; case 1: r = x; g = 1; b = 0; break;
            case 2: r = 0; g = 1; b = x; break; case 3: r = 0; g = x; b = 1; break;
            case 4: r = x; g = 0; b = 1; break; default: r = 1; g = 0; b = x; break;
        }
        if (alpha < 0) alpha = 0; if (alpha > 255) alpha = 255;
        return Color.FromArgb(alpha, (int)(r * 255), (int)(g * 255), (int)(b * 255));
    }

    // ================= AUDIO: bytebeat proprio de cada ato =================
    // streaming continuo: 4 buffers de 0,1s sempre na fila do waveOut, um e reabastecido enquanto
    // os outros tocam -> nunca tem silencio entre os trechos (antes era um SoundPlayer por segundo,
    // e o tempo de gerar/abrir o proximo deixava um buraco de ~0,5s)
    const int SR = 22050, CHUNK = SR / 10, NBUF = 4;
    long sT = 0; double sLp = 128, sVol = 0.2; int sLastKey = -99; readonly Random sRnd = new Random();

    void FillAudio(byte[] data)
    {
        double t = intensity; bool bs = bsodOn; int a = act;
        int key = bs ? -1 : (intro ? -2 : a);
        if (key != sLastKey) { sT = key == 8 ? 0 : sRnd.Next(0, 1 << 19); sLastKey = key; }  // mudou o ato -> recomeca o padrao
        double vol = bs ? 0.55 : key == -2 ? 0.18 : key == 8 ? 0.95 : (a == 0 ? 0.35 + 0.4 * t : 0.3 + 0.7 * t);
        double cut = bs ? 0.4 : key == 8 ? 0.55 : (a == 6 ? 0.5 : 0.18 + 0.35 * t);
        double fp = finalProg;
        for (int i = 0; i < data.Length; i++, sT++)
        {
            double v = key == 8 ? Melody(sT, SR, fp) : (Beat(key < -1 ? 0 : key, sT * 8000 / SR, sRnd) & 255);
            sLp += (v - sLp) * cut;
            sVol += (vol - sVol) * 0.002;                 // volume desliza, sem estalo na troca
            data[i] = (byte)Math.Max(0, Math.Min(255, 128 + (sLp - 128) * sVol));
        }
    }

    void AudioLoop()
    {
        var fmt = new Wave.WAVEFORMATEX { wFormatTag = 1, nChannels = 1, nSamplesPerSec = SR, nAvgBytesPerSec = SR, nBlockAlign = 1, wBitsPerSample = 8 };
        IntPtr h;
        if (Wave.waveOutOpen(out h, -1, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0) return;
        lock (sndLock) hWave = h;
        int hdrSize = Marshal.SizeOf(typeof(Wave.WAVEHDR));
        int flagsOff = (int)Marshal.OffsetOf(typeof(Wave.WAVEHDR), "dwFlags");
        var hdrs = new IntPtr[NBUF]; var bufs = new IntPtr[NBUF]; var data = new byte[CHUNK];
        try
        {
            for (int i = 0; i < NBUF; i++)
            {
                bufs[i] = Marshal.AllocHGlobal(CHUNK); hdrs[i] = Marshal.AllocHGlobal(hdrSize);
                FillAudio(data); Marshal.Copy(data, 0, bufs[i], CHUNK);
                Marshal.StructureToPtr(new Wave.WAVEHDR { lpData = bufs[i], dwBufferLength = CHUNK }, hdrs[i], false);
                Wave.waveOutPrepareHeader(h, hdrs[i], hdrSize); Wave.waveOutWrite(h, hdrs[i], hdrSize);
            }
            int idx = 0;
            while (running)
            {
                if ((Marshal.ReadInt32(hdrs[idx], flagsOff) & 1) == 0) { Thread.Sleep(5); continue; }   // WHDR_DONE
                Wave.waveOutUnprepareHeader(h, hdrs[idx], hdrSize);
                FillAudio(data); Marshal.Copy(data, 0, bufs[idx], CHUNK);
                Marshal.StructureToPtr(new Wave.WAVEHDR { lpData = bufs[idx], dwBufferLength = CHUNK }, hdrs[idx], false);
                Wave.waveOutPrepareHeader(h, hdrs[idx], hdrSize);
                if (!running) break;
                Wave.waveOutWrite(h, hdrs[idx], hdrSize);
                idx = (idx + 1) % NBUF;
            }
        }
        finally
        {
            lock (sndLock) { Wave.waveOutReset(h); hWave = IntPtr.Zero; }
            for (int i = 0; i < NBUF; i++) if (hdrs[i] != IntPtr.Zero) Wave.waveOutUnprepareHeader(h, hdrs[i], hdrSize);
            Wave.waveOutClose(h);
            for (int i = 0; i < NBUF; i++) { if (hdrs[i] != IntPtr.Zero) Marshal.FreeHGlobal(hdrs[i]); if (bufs[i] != IntPtr.Zero) Marshal.FreeHGlobal(bufs[i]); }
        }
    }

    static int Beat(int key, long t, Random r)
    {
        switch (key)
        {
            case -1: return (int)((t * 3 & t >> 6 & 64) + r.Next(60));                                            // tela de erro: zumbido
            case 0:  return (int)((((t * 2) & 255) + ((t * 203 / 100) & 255)) / 2 * (0.55 + 0.45 * Math.Sin(t / 2600.0))); // drone grave
            case 1:  return (int)(t * ((t >> 12 | t >> 8) & 63 & t >> 4));                                      // roda
            case 2:  { double ph = 2 * Math.PI / 8000.0 * (300.0 * t - 1200000.0 * Math.Cos(t / 6000.0));      // tunel: sirene
                       return (int)(128 + 90 * Math.Sin(ph) + ((t >> 2) & 24)); }
            case 3:  return (int)(t * ((t >> 9 | t >> 13) & 25 & t >> 6));                                      // matrix
            case 4:  return (int)(t * ((t >> 10 & 3) + 2) ^ t >> 5);                                             // espelho
            case 5:  return (int)(t * (t >> 5 | t >> 8)) >> (int)((t >> 15) & 1);                                // onda
            case 6:  { double gate = ((t >> 11) & 3) == 0 ? 0.35 : 1.0;                                         // estatica de TV
                       return (int)(128 + (r.Next(256) - 128) * gate * 0.85 + ((t >> 3) & 32) - 16); }
            case 7:  return (int)((t * 5 & t >> 7) | (t * 3 & t >> 10)) ^ (int)(t >> 6 & t >> 9);                // inversao
            case 10: return (int)((t * 9 & t >> 4) | (t * 5 & t >> 7) | (t * 3 & t >> 10)) - 1;                 // mosaico
            // ---- sons dos payloads extras (todos originais) ----
            case 11: return (int)((t * ((t >> 8 & 5) + 3) & t >> 3) | (t >> 6 & 48)) ^ (int)(t >> 11 & 31);     // 4 cores: degraus chiclete
            case 12: { double sw = 2 * Math.PI / 8000.0 * (120.0 * t + 4000.0 * Math.Sin(t / 9000.0) * (t & 0x3FFF) / 16384.0); // redemoinho: ralo descendo
                       return (int)(128 + 70 * Math.Sin(sw) + 40 * Math.Sin(sw * 1.5 + t / 3000.0) + ((t >> 4) & 12)); }
            case 13: { int gate = (int)((t >> 10) % 6); return gate < 4 ? (int)(r.Next(170) + ((t * 3 >> 2) & 64)) : (int)((t * 2 & t >> 5) & 120); } // estatica vermelha
            case 14: return (int)(t * ((t >> 11 & t >> 7) % 6 + 1) >> 1) ^ (int)(t >> 4 & t >> 9);             // contornos: arpejo quebrado
            case 15: return (int)((t * (t >> 6 & 11) & 200) + (t >> 2 & t >> 8 & 55));                           // riscos diagonais
            case 16: return (int)(t * ((t >> 7 & 6) + 1) ^ (t >> 3 | t >> 9)) & (int)((t >> 12 & 1) == 0 ? 255 : 127); // linhas rasgadas
            case 17: return (int)(((t >> 5) * (t >> 5 & 7 | 2)) & 96) + (int)((t >> 13 & 3) == 3 ? (t * 4 & 63) : 0) + 64; // xadrez: bip de fliperama
            case 18: return (int)(128 + (r.Next(120) - 60) * (0.4 + 0.6 * ((t >> 9) & 1)) + ((t >> 1 & t >> 7) & 30)); // estatica cinza
            default: return (int)((t & t >> 8) * (t >> 4 & 7));                                                 // ondas
        }
    }

    // som do final (tela tomada por X): arpejo melodico original, "entre o caotico e o lindo".
    // Am - F - C - G em triangulo com eco, baixo pulsando e uma camada de bytebeat que cresce.
    static readonly int[][] CHORDS = { new[] { 57, 60, 64, 69 }, new[] { 53, 57, 60, 65 }, new[] { 48, 52, 55, 60 }, new[] { 55, 59, 62, 67 } };
    static readonly int[] ARP = { 0, 1, 2, 3, 2, 1, 0, 2, 1, 3, 2, 0, 3, 1, 2, 3 };
    static double Tri(double x) { double ph = x - Math.Floor(x); return 1 - 4 * Math.Abs(ph - 0.5); }
    static double NoteF(int n) { return 440.0 * Math.Pow(2, (n - 69) / 12.0); }
    static int ArpNote(int step) { return CHORDS[(step / 16) % 4][ARP[step % 16]] + 12; }
    static double Melody(long T, int sr, double prog)
    {
        double sec = (double)T / sr, stepLen = 0.115;
        int step = (int)(sec / stepLen); double pos = sec - step * stepLen;
        double mel = Tri(sec * NoteF(ArpNote(step))) * Math.Exp(-pos * 11);
        double echo = 0;
        if (step >= 3) { int ps = step - 3; echo = Tri(sec * NoteF(ArpNote(ps))) * Math.Exp(-(sec - ps * stepLen) * 4.5) * 0.4; }
        int root = CHORDS[(step / 16) % 4][0] - 12;
        double beatPos = sec % (stepLen * 4);
        double bass = Tri(sec * NoteF(root)) * (1 - Math.Exp(-beatPos * 9)) * 0.8;
        double pad = (Tri(sec * NoteF(CHORDS[(step / 16) % 4][1])) + Tri(sec * NoteF(CHORDS[(step / 16) % 4][2]) * 1.003)) * 0.12;
        long tb = T * 8000 / sr;
        double glitch = (((tb * ((tb >> 9 | tb >> 13) & 25 & tb >> 6)) & 255) / 255.0 - 0.5) * (0.06 + 0.22 * prog);
        double sparkle = (step % 8 == 7) ? Tri(sec * NoteF(ArpNote(step) + 12)) * Math.Exp(-pos * 20) * 0.3 : 0;
        double v = 0.42 * mel + echo * 0.5 + 0.3 * bass + pad + glitch + sparkle;
        return 128 + 118 * Math.Max(-1, Math.Min(1, v));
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
        if ((Native.GetAsyncKeyState(0x1B) & 0x8000) != 0) { StopAll(); Close(); return; }
        double elapsed = (DateTime.Now - start).TotalSeconds;
        if (bench && elapsed > BenchSecs) { WriteBench(); StopAll(); Close(); return; }
        elapsed += benchOffset; elapsedNow = elapsed;
        if (elapsed >= DurationSeconds) { StopAll(); Close(); return; }
        frame++;
        double lin = elapsed / DurationSeconds; if (lin > 1) lin = 1;
        double t = Math.Pow(lin, 0.55);
        intensity = t;

        // por cima da barra de tarefas (as janelas de erro sao "donas" desta e vem junto)
        if (frame % 10 == 0) Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x200);

        // rastro de interferencia do mouse (posicao real) + tremor
        Native.POINT mp;
        if (Native.GetCursorPos(out mp))
        {
            mouseTrail.Add(new Point(mp.X - Bounds.X, mp.Y - Bounds.Y));
            if (mouseTrail.Count > 26) mouseTrail.RemoveAt(0);
            if (!bench && !partsOnly && frame % 2 == 0) { int j = (int)(2 + 8 * t); Native.SetCursorPos(mp.X + rnd.Next(-j, j + 1), mp.Y + rnd.Next(-j, j + 1)); }
        }

        // os primeiros 10s: SO o rastro do mouse e o mouse tremendo
        intro = !bench && !partsOnly && elapsed < 10;
        if (intro)
        {
            frameG.Clear(Color.Transparent); AnimateInterference(); DrawMouseTrail(frameG, 0.2); Push();
            return;
        }

        // ---- roteiro: um efeito (e um som) diferente por minuto ----
        int planIdx = bench ? (int)((elapsed - benchOffset) / 1.2) % BENCH_PLAN.Length : Math.Min(PLAN.Length - 1, (int)(elapsed / 60));
        int want = bench ? BENCH_PLAN[planIdx] : PLAN[planIdx];
        // segunda metade dos minutos 1..8: payload extra (com som proprio)
        if (!bench && planIdx >= 1 && planIdx <= 8 && elapsed % 60 >= 30) want = PLAN2[planIdx - 1];
        if (want != act)
        {
            if (want >= 11) PreparePayload(want);
            act = want; transFrames = 24;
            if (act == 7 && invLevels == null) BuildInvLevels();
            if (act == 10) for (int i = 0; i < mosOff.Length; i++) mosOff[i] = mosTarget[i] = PointF.Empty;
        }
        if (transFrames > 0) transFrames--;
        finalProg = bench ? 1 : Math.Max(0, Math.Min(1, (elapsed - 540) / 60.0));

        meltGrow += 0.4 + 2.2 * t; double meltCap = H * 0.6; if (meltGrow > meltCap) meltGrow = meltCap;

        double rspeed = 0.9 + 1.7 * t;
        angleXW += 0.05 * rspeed; angleYZ += 0.038 * rspeed; angleXY += 0.027 * rspeed;

        double cspd = 0.8 + 1.4 * t;                 // ~50% mais lento que antes
        cubeCX += cubeVX * cspd; cubeCY += cubeVY * cspd;
        if (cubeCX < CubeHalf) { cubeCX = CubeHalf; cubeVX = -cubeVX; }
        if (cubeCX > W - CubeHalf) { cubeCX = W - CubeHalf; cubeVX = -cubeVX; }
        if (cubeCY < CubeHalf) { cubeCY = CubeHalf; cubeVY = -cubeVY; }
        if (cubeCY > H - CubeHalf) { cubeCY = H - CubeHalf; cubeVY = -cubeVY; }
        if (CubeVisible() && !bsodOn) CubeTrail(t); else { hasLastCube = false; ClearTrail(); }

        if (t > 0.4)
        {
            swCX += swVX; swCY += swVY;
            if (swCX < 80) { swCX = 80; swVX = -swVX; } if (swCX > W - 80) { swCX = W - 80; swVX = -swVX; }
            if (swCY < 80) { swCY = 80; swVY = -swVY; } if (swCY > H - 80) { swCY = H - 80; swVY = -swVY; }
            if (!bsodOn) SwarmTrail(t);
        }

        // ---- telas de erro: a cada ~30s, continuando a % de onde parou ----
        if (nextBsod < 0 && t > 0.4) nextBsod = elapsed + 4;
        if (!bsodOn && nextBsod > 0 && elapsed >= nextBsod)
        { bsodOn = true; bsodFrame = 0; bsodVariant = rnd.Next(3); bsodStart = elapsed; if (bsodVariant == 2) BuildPanic(elapsed); }
        if (bsodOn)
        {
            bsodFrame++;
            // fica 10s na tela; a % sobe devagar (~8% por aparicao) pra chegar perto de 100 no fim
            if (bsodFrame % 10 == 0 && bsodPct < 100) bsodPct = Math.Min(100, bsodPct + 0.15 + rnd.NextDouble() * 0.25);
            if (bsodFrame % 3 == 0) MutateQr(0.12);
            if (elapsed - bsodStart >= (bench ? 2 : 10)) { bsodOn = false; nextBsod = elapsed + (bench ? 3 : 30); }
        }
        else
        {
            int cor = (int)(55 * t * t); if (cor > 0) DamageCorrodeRand(cor, t);
            int eat = (int)(50 * t * t); if (eat > 0) NoiseEat(eat);
            if (t > 0.05) DamageMeltDrip(1 + (int)(8 * t));
            int ripEvery = act == 10 ? 8 : 30;
            if (act == 8 && frame % 3 == 0)      // final: os X vao tomando a tela de verdade
                for (int i = 0; i < 1 + (int)(4 * finalProg); i++) BlitX(damageG, XFor(16 + rnd.Next(30)), rnd.Next(W), rnd.Next(H));
            if (t > 0.15 && frame % ripEvery == 0) ripples.Add(new int[] { rnd.Next(W), rnd.Next(H), frame });
            while (ripples.Count > 0 && frame - ripples[0][2] > 50) ripples.RemoveAt(0);

            int maxErr = 2 + (int)(18 * t);
            int spawnEvery = (int)(70 - 55 * t); if (spawnEvery < 10) spawnEvery = 10;
            if (frame % spawnEvery == 0 && errors.Count < maxErr) SpawnError();
            if (t > 0.4) for (int i = 0; i < ico.Length; i++)
            { ico[i].X += icoV[i].X; ico[i].Y += icoV[i].Y; if (ico[i].X < 0 || ico[i].X > W - 44) icoV[i].X = -icoV[i].X; if (ico[i].Y < 0 || ico[i].Y > H - 44) icoV[i].Y = -icoV[i].Y; }

            // palavras piscando rapido em lugares aleatorios
            if (t > 0.25 && rnd.NextDouble() < 0.25 + 0.6 * t)
            {
                int k = 1 + (t > 0.6 ? rnd.Next(3) : 0);
                for (int i = 0; i < k; i++)
                {
                    var fl = new Flash { s = WORDS[rnd.Next(WORDS.Length)], f = rnd.Next(flashFonts.Length), life = rnd.Next(2, 6), c = Hue(rnd.Next(360), 235) };
                    fl.x = rnd.Next(-60, Math.Max(10, W - 300)); fl.y = rnd.Next(-20, Math.Max(10, H - 120));
                    flashes.Add(fl);
                    // a palavra deixa marca: um "queimado" que escorre um pouco
                    var font = flashFonts[fl.f];
                    using (var m1 = new SolidBrush(Color.FromArgb(60, fl.c.R, fl.c.G, fl.c.B))) damageG.DrawString(fl.s, font, m1, fl.x, fl.y);
                    using (var m2 = new SolidBrush(Color.FromArgb(26, fl.c.R, fl.c.G, fl.c.B))) { damageG.DrawString(fl.s, font, m2, fl.x, fl.y + 6); damageG.DrawString(fl.s, font, m2, fl.x + 2, fl.y + 14); }
                }
            }
        }
        foreach (var er in errors) er.Step(W, H);
        for (int i = flashes.Count - 1; i >= 0; i--) if (--flashes[i].life <= 0) flashes.RemoveAt(i);

        sw.Restart();
        RenderFrame(t);
        Push();
        sw.Stop();
        if (frame > 5) { benchMs += sw.Elapsed.TotalMilliseconds; benchFrames++; }
    }

    void SpawnError()
    {
        if (errors.Count >= ErrorHardCap) return;
        var ew = new ErrorWindow(this,
            new PointF(rnd.Next(Math.Max(1, W - 420)), rnd.Next(Math.Max(1, H - 190))),
            new PointF(rnd.Next(-5, 6) + 0.5f, rnd.Next(-5, 6) + 0.5f),
            titles[rnd.Next(titles.Length)], bodies[rnd.Next(bodies.Length)], rnd.Next(3));
        errors.Add(ew);
        ew.Show(this);
    }

    // fechou uma janela? abrem duas no lugar
    public void ErrorClosed(ErrorWindow ew)
    {
        BeginInvoke((Action)(() =>
        {
            if (!running || !errors.Contains(ew)) return;
            errors.Remove(ew); ew.Close(); ew.Dispose();
            SpawnError(); SpawnError();
        }));
    }

    void WriteBench()
    {
        try
        {
            double avg = benchFrames > 0 ? benchMs / benchFrames : 0;
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bench.txt"),
                "tela " + W + "x" + H + "\nframes " + benchFrames + "\nms/frame " + avg.ToString("0.0") + "\nfps_max " + (avg > 0 ? (1000 / avg).ToString("0") : "-") + "\nfps_real " + (benchFrames / (double)BenchSecs).ToString("0.0") + "\n");
        }
        catch { }
    }

    void BuildInvLevels()
    {
        invLevels = new Bitmap[5]; int[] al = { 45, 90, 135, 180, 225 };
        for (int i = 0; i < 5; i++) { invLevels[i] = NewP(W, H); FillTinted(invLevels[i], al[i], true); }
    }

    // ---- dano acumulado ----
    void DamageCorrodeRand(int n, double t) { for (int i = 0; i < n; i++) DamageMark(rnd.Next(W), rnd.Next(H), t); }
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
    void NoiseEat(int n)
    {
        for (int i = 0; i < n; i++)
        { int x = rnd.Next(W), y = rnd.Next(H); using (var b = new SolidBrush(Color.FromArgb(rnd.Next(45, 120), rnd.Next(256), rnd.Next(256), rnd.Next(256)))) damageG.FillRectangle(b, x, y, rnd.Next(2, 9), rnd.Next(2, 9)); }
    }

    // rastro do cubo: cada trecho NASCE FINO e vai ENGORDANDO com o tempo, entao a ponta mais antiga
    // e sempre a mais grossa e a que acabou de sair do cubo e a mais fina.
    // Faixa continua de interferencia (textura fixa no mundo = sem emendas) com miolo invertido.
    const float TrailW0 = 3f, TrailGrow = 1.1f, TrailMaxW = 260f;   // espalha bem mais rapido e bem mais largo
    readonly List<float[]> cubeSegs = new List<float[]>();          // x1,y1,x2,y2,frameNascimento,hue

    void CubeTrail(double t)
    {
        if (frame % 3 != 0) return;
        var cur = new PointF((float)cubeCX, (float)cubeCY);
        if (hasLastCube) cubeSegs.Add(new float[] { lastCube.X, lastCube.Y, cur.X, cur.Y, frame, (frame * 3) % 360 });
        lastCube = cur; hasLastCube = true;
        // trechos que chegaram na largura maxima vao pra MASCARA: continuam animados, mas sem custo de desenho
        while (cubeSegs.Count > 0 && SegW(cubeSegs[0]) >= TrailMaxW) { BakeSeg(cubeSegs[0]); cubeSegs.RemoveAt(0); }
    }
    float SegW(float[] s) { return TrailW0 + (frame - s[4]) * TrailGrow; }

    // tudo vermelho = interferencia solida (sem miolo): fica na mascara e NAO apaga com o tempo
    void BakeSeg(float[] s)
    {
        using (var p = new Pen(Color.FromArgb(255, 255, 0, 0), TrailMaxW)) { p.StartCap = p.EndCap = LineCap.Round; maskG.DrawLine(p, s[0], s[1], s[2], s[3]); }
        int r = (int)TrailMaxW / 2 + 2;
        maskMinY = Math.Max(0, Math.Min(maskMinY, (int)Math.Min(s[1], s[3]) - r));
        maskMaxY = Math.Min(H - 1, Math.Max(maskMaxY, (int)Math.Max(s[1], s[3]) + r));
    }

    // a cada frame: textura de interferencia nova + rolagem + rasgos horizontais
    void AnimateInterference()
    {
        interfBrush = interfBrushes[frame & 3];
        interfBrush.ResetTransform();
        interfBrush.TranslateTransform((frame * 11) & 255, (frame * 5) & 255);
        int baseShift = frame * 11;
        for (int y = 0; y < H; )
        {
            int h = rnd.Next(2, 14), sh = baseShift + (rnd.Next(100) < 18 ? rnd.Next(-70, 70) : 0);
            for (int k = 0; k < h && y < H; k++, y++) rowShift[y] = sh;
        }
    }

    // pinta o rastro antigo direto nos pixels do frame (estatica viva + miolo invertido)
    unsafe void ApplyTrailMask()
    {
        if (maskMaxY < 0) return;
        frameG.Flush(FlushIntention.Sync); maskG.Flush(FlushIntention.Sync);
        var md = maskBmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            int* m = (int*)md.Scan0; int* f = (int*)dibBits; int scrollY = frame * 5;
            fixed (int* tp = interfPx[frame & 3]) fixed (int* op = origPx)
                for (int y = maskMinY; y <= maskMaxY; y++)
                {
                    int ty = ((y - scrollY) & 255) << 8, sh = rowShift[y], row = y * W;
                    for (int x = 0; x < W; x++)
                    {
                        if (m[row + x] == 0) continue;
                        f[row + x] = tp[ty + ((x + sh) & 255)];       // interferencia solida (sem miolo colorido)
                    }
                }
        }
        finally { maskBmp.UnlockBits(md); }
    }

    // desenha o rastro vivo do mais velho (grosso) pro mais novo (fino), em blocos continuos
    // (polilinhas com juncao arredondada: bem mais leve que centenas de tracos com ponta redonda)
    void DrawCubeTrail(Graphics g)
    {
        const int K = 6;
        var pts = new List<PointF>(K + 1);
        int i = 0, n = cubeSegs.Count;
        while (i < n)
        {
            pts.Clear(); pts.Add(new PointF(cubeSegs[i][0], cubeSegs[i][1]));
            int startI = i;
            while (i < n && i - startI < K)
            {
                var s = cubeSegs[i];
                if (i > startI) { var pv = cubeSegs[i - 1]; if (pv[2] != s[0] || pv[3] != s[1]) break; } // buraco (tela de erro)
                pts.Add(new PointF(s[2], s[3])); i++;
            }
            if (i == startI) { i++; continue; }
            var mid = cubeSegs[(startI + i - 1) / 2];
            float w = SegW(mid);                       // sem teto: cresce o quanto for
            var arr = pts.ToArray();
            // interferencia solida de ponta a ponta, sem miolo invertido nem linha colorida no meio
            using (var p = new Pen(interfBrush, w)) { p.LineJoin = LineJoin.Round; p.StartCap = p.EndCap = LineCap.Round; g.DrawLines(p, arr); }
        }
    }

    // rastro do mouse: faixa de interferencia que afina e some (nao fica marcada pra sempre)
    void DrawMouseTrail(Graphics g, double t)
    {
        int n = mouseTrail.Count; if (n < 2) return;
        for (int i = 1; i < n; i++)
        {
            Point a = mouseTrail[i - 1], b = mouseTrail[i];
            float k = (float)i / n;
            using (var p = new Pen(interfBrush, 3 + 34 * k)) { p.StartCap = p.EndCap = LineCap.Round; g.DrawLine(p, a, b); }
            using (var p = new Pen(Hue(frame * 6 + i * 12, (int)(60 + 160 * k)), 1.5f + 2 * k)) { p.StartCap = p.EndCap = LineCap.Round; g.DrawLine(p, a, b); }
        }
        // rasgos horizontais na altura do mouse quando ele se mexe
        Point last = mouseTrail[n - 1], prev = mouseTrail[Math.Max(0, n - 4)];
        int dist = Math.Abs(last.X - prev.X) + Math.Abs(last.Y - prev.Y);
        if (dist > 12)
            for (int i = 0; i < 3; i++)
            {
                int h = rnd.Next(2, 7), y = Math.Max(0, Math.Min(H - h, last.Y + rnd.Next(-30, 30))), w = rnd.Next(120, 320), x = Math.Max(0, Math.Min(W - w, last.X - w / 2));
                g.DrawImage(invFull, new Rectangle(x + rnd.Next(-30, 30), y, w, h), x, y, w, h, GraphicsUnit.Pixel);
            }
    }

    // rastro do enxame: sempre deixa as cores invertidas por onde passa (+ um pouco de corrosao)
    void SwarmTrail(double t)
    {
        damageG.FillEllipse(invBrush, (float)swCX - 62, (float)swCY - 62, 124, 124);
        for (int i = 0; i < (int)(3 * t); i++) DamageMark((int)swCX + rnd.Next(-70, 70), (int)swCY + rnd.Next(-70, 70), t);
    }

    // ================= RENDER =================
    void RenderFrame(double t)
    {
        frameG.Clear(Color.Transparent);
        if (partsOnly || partsNum)                  // preview num fundo escuro
        {
            using (var b = new SolidBrush(Color.FromArgb(240, 6, 0, 10))) frameG.FillRectangle(b, 0, 0, W, H);
            if (partsNum) Draw548(frameG, true);
            else { DrawSigil(frameG); DrawXCube(frameG); }
            return;
        }
        if (bsodOn) { DrawBsodCorrupt(frameG); return; }
        DrawMeltGhost(frameG, t, 6 + 10 * t);
        frameG.DrawImageUnscaled(damage, 0, 0);
        AnimateInterference();
        DrawAct(frameG, t);
        DrawInterference(frameG, t, transFrames > 0);
        ApplyTrailMask();                              // rastro por cima dos efeitos: nao fica escondido (nao "apaga")
        DrawCubeTrail(frameG);
        DrawMouseTrail(frameG, t);
        if (t > 0.15) DrawRipples(frameG);
        if (t > 0.4) for (int i = 0; i < ico.Length; i++) frameG.DrawImageUnscaled(iconBmp[icoT[i]], (int)ico[i].X - 3, (int)ico[i].Y - 3);
        DrawFlashes(frameG);
        if (SigilVisible()) DrawSigil(frameG);
        else if (GearVisible()) DrawGear(frameG);
        else if (Num548Visible()) Draw548(frameG, false);
        if (!Num548Visible()) n548Start = -1;
        if (t > 0.4) DrawSwarm(frameG);
        if (CubeVisible()) DrawXCube(frameG);
    }

    // ---------- cubo 4D: tem partes proprias (minutos 4 e 8), nao fica ativo o tempo todo ----------
    bool CubeVisible()
    {
        if (bench) return true;
        int m = (int)(elapsedNow / 60); double s = elapsedNow % 60;
        return (m == 4 || m == 8) && s >= 15 && s < 45;
    }
    // quando o cubo nao esta ativo (foi "removido"), o rastro some junto
    void ClearTrail()
    {
        if (cubeSegs.Count == 0 && maskMaxY < 0) return;
        cubeSegs.Clear(); maskG.Clear(Color.Transparent);
        maskMinY = int.MaxValue; maskMaxY = -1;
    }

    // ---------- engrenagem de interferencia com sorriso parado no meio ----------
    // aparece nos minutos 2 e 6 (do segundo 15 ao 45); minutos 4 e 8 agora sao do cubo 4D
    bool GearVisible()
    {
        int m = (int)(elapsedNow / 60); double s = elapsedNow % 60;
        return (m == 2 || m == 6) && s >= 15 && s < 45;
    }

    void DrawGear(Graphics g)
    {
        float cx = W / 2f, cy = H / 2f;
        float rOut = H * 0.40f, rRoot = H * 0.33f, rHole = H * 0.25f;
        float rRing = H * 0.215f, rRingIn = H * 0.18f;
        const int N = 12;
        float rot = (float)(frame * 0.02);                 // so a engrenagem gira
        var pts = new PointF[N * 4];
        for (int i = 0; i < N; i++)
        {
            double a0 = rot + i * 2 * Math.PI / N, step = 2 * Math.PI / N;
            // dente trapezoidal: base larga na raiz, topo mais estreito
            double[] ang = { a0, a0 + step * 0.14, a0 + step * 0.42, a0 + step * 0.56 };
            float[] rad = { rRoot, rOut, rOut, rRoot };
            for (int k = 0; k < 4; k++)
                pts[i * 4 + k] = new PointF(cx + rad[k] * (float)Math.Cos(ang[k]), cy + rad[k] * (float)Math.Sin(ang[k]));
        }
        using (var gp = new GraphicsPath(FillMode.Alternate))
        {
            gp.AddPolygon(pts);
            gp.AddEllipse(cx - rHole, cy - rHole, rHole * 2, rHole * 2);   // furo no meio
            // brilho vermelho pulsando em volta, corpo de interferencia animada
            float glow = 8 + 5 * (float)Math.Sin(frame * 0.17);
            using (var p = new Pen(Color.FromArgb(60, 255, 20, 30), glow * 3)) g.DrawPath(p, gp);
            g.FillPath(interfBrush, gp);
            using (var p = new Pen(Color.FromArgb(230, 255, 255, 255), 3)) g.DrawPath(p, gp);
        }
        // furo preto, anel de interferencia, disco preto
        using (var b = new SolidBrush(Color.FromArgb(240, 0, 0, 0))) g.FillEllipse(b, cx - rHole, cy - rHole, rHole * 2, rHole * 2);
        using (var gp = new GraphicsPath(FillMode.Alternate))
        {
            gp.AddEllipse(cx - rRing, cy - rRing, rRing * 2, rRing * 2);
            gp.AddEllipse(cx - rRingIn, cy - rRingIn, rRingIn * 2, rRingIn * 2);
            g.FillPath(interfBrush, gp);
            using (var p = new Pen(Color.FromArgb(200, 255, 255, 255), 2)) g.DrawPath(p, gp);
        }

        // sorriso: parado, so com um tremor leve de sinal ruim
        float jx = rnd.Next(100) < 12 ? rnd.Next(-3, 4) : 0;
        float fx = cx + jx, fr = H * 0.135f;
        using (var p = new Pen(Color.FromArgb(235, 235, 235, 235), Math.Max(3f, H * 0.006f)))
        {
            p.StartCap = p.EndCap = LineCap.Round;
            g.DrawEllipse(p, fx - fr, cy - fr, fr * 2, fr * 2);
            float sw = fr * 1.1f;
            g.DrawArc(p, fx - sw / 2, cy - sw * 0.38f, sw, sw * 0.78f, 25, 130);
        }
        using (var b = new SolidBrush(Color.FromArgb(235, 235, 235, 235)))
        {
            float ew = fr * 0.16f, eh = fr * 0.42f;
            g.FillEllipse(b, fx - fr * 0.36f - ew / 2, cy - fr * 0.52f, ew, eh);
            g.FillEllipse(b, fx + fr * 0.36f - ew / 2, cy - fr * 0.52f, ew, eh);
        }
    }

    // ---------- cruz de X com pentagrama de alertas (fixa no centro, sempre animada) ----------
    // aparece em trechos de alguns minutos: 3, 5 e 7 (do segundo 15 ao 45) e no final (minuto 9, a partir dos 25s)
    bool SigilVisible()
    {
        if (bench) return true;
        int m = (int)(elapsedNow / 60); double s = elapsedNow % 60;
        return ((m == 3 || m == 5 || m == 7) && s >= 15 && s < 45) || (m == 9 && s >= 25);
    }

    void DrawSigil(Graphics g)
    {
        float cx = W / 2f, sp = 36;                          // maior que antes
        // a cruz flutua: nao toca mais as bordas e baloteia de leve pra cima e pra baixo
        float bob = (float)(Math.Sin(frame * 0.035) * (H * 0.016));
        float top = H * 0.07f + bob, bottom = H * 0.93f + bob, len = bottom - top;
        // proporcao de cruz latina: braco curto e alto, haste de baixo bem mais longa
        float armY = top + len * 0.30f, armHalf = len * 0.42f;   // braco passa do pentagrama, sem tocar as laterais
        float bw = sp * 3;                                   // 3 X de largura
        var vRect = new RectangleF(cx - bw / 2 - 4, top - sp / 2, bw + 8, len + sp);
        var hRect = new RectangleF(cx - armHalf - sp / 2, armY - bw / 2 - 4, armHalf * 2 + sp, bw + 8);

        // destaque: brilho vermelho pulsando em volta + corpo escuro preenchido
        float glow = 10 + 6 * (float)Math.Sin(frame * 0.15);
        using (var gp = new GraphicsPath { FillMode = FillMode.Winding })
        {
            gp.AddRectangle(vRect); gp.AddRectangle(hRect);
            using (var p = new Pen(Color.FromArgb(70, 255, 20, 30), glow * 3)) g.DrawPath(p, gp);
            using (var p = new Pen(Color.FromArgb(130, 255, 40, 40), glow)) g.DrawPath(p, gp);
            using (var b = new SolidBrush(Color.FromArgb(185, 8, 0, 0))) g.FillPath(b, gp);
            // recheio baguncado: estatica viva por dentro
            using (var tb = new TextureBrush(staticSoft[frame & 3])) { tb.TranslateTransform(rnd.Next(256), rnd.Next(256)); g.FillPath(tb, gp); }
            using (var p = new Pen(Color.FromArgb(220, 255, 255, 255), 2)) g.DrawPath(p, gp);

            // tudo que vai DENTRO da cruz e recortado no formato dela: o emaranhado nunca deforma a cruz
            var oldClip = g.Clip; g.SetClip(gp, CombineMode.Replace);

            // cruz: barras com 3 X de largura; cada X tem desvio/tamanho proprio e pulsa em onda
            for (float y = top; y <= bottom; y += sp)
                for (int c = -1; c <= 1; c++)
                    SigilX(g, cx + c * sp, y, cx, armY);
            for (float x = cx - armHalf; x <= cx + armHalf; x += sp)
            {
                if (Math.Abs(x - cx) < sp * 1.5f) continue;
                for (int c = -1; c <= 1; c++) SigilX(g, x, armY + c * sp, cx, armY);
            }

            // emaranhado: "minhocas" de X serpenteando de um lado a outro dentro de cada barra
            float half = bw / 2 - 6;
            for (int w = 0; w < 8; w++)
            {
                float speed = 1.6f + (w % 3) * 0.9f, ph = w * 1.3f;
                for (int j = 0; j < 13; j++)
                {
                    float along = (j * sp * 0.55f + frame * speed + w * 97) % len;
                    float y = top + along, x = cx + half * (float)Math.Sin(along * 0.035f + ph + frame * 0.05f);
                    BlitX(g, XFor(14 + ((j + w) % 4) * 6), x, y);
                    float along2 = (j * sp * 0.55f + frame * speed * 1.2f + w * 131) % (armHalf * 2);
                    float hx = cx - armHalf + along2, hy = armY + half * (float)Math.Sin(along2 * 0.04f + ph - frame * 0.06f);
                    BlitX(g, XFor(14 + ((j + w + 2) % 4) * 6), hx, hy);
                }
            }
            // e X soltos piscando pelo recheio
            for (int i = 0; i < 20; i++)
            {
                var r = rnd.Next(5) < 3 ? vRect : hRect;
                BlitX(g, XFor(12 + rnd.Next(30)), r.X + (float)rnd.NextDouble() * r.Width, r.Y + (float)rnd.NextDouble() * r.Height);
            }
            g.Clip = oldClip; oldClip.Dispose();
        }

        // pentagrama de alertas amarelos no cruzamento (bem maior): gira devagar e os alertas "correm" pelas linhas
        float R = H * 0.28f, rot = (float)(frame * 0.012 - Math.PI / 2);
        var pts = new PointF[5];
        for (int i = 0; i < 5; i++) { double a = rot + i * 2 * Math.PI / 5; pts[i] = new PointF(cx + (float)Math.Cos(a) * R, armY + (float)Math.Sin(a) * R); }
        for (int i = 0; i < 5; i++)
        {
            PointF a = pts[i], b = pts[(i + 2) % 5];
            float dx = b.X - a.X, dy = b.Y - a.Y, L = (float)Math.Sqrt(dx * dx + dy * dy);
            int n = (int)(L / 15);                             // bem mais denso: a linha fica cheia de alertas
            float run = (frame % 20) / 20f;                    // alertas deslizando ao longo da linha
            for (int k = 0; k < n; k++)
            {
                float f = (k + run) / n; float px = a.X + dx * f, py = a.Y + dy * f;
                double puls = Math.Sin(frame * 0.25 + k * 0.6 + i);
                BlitWarn(g, 26 + (float)(8 * puls), px, py);
            }
        }
        // circulo de alertas em volta, girando no sentido contrario: bem cheio (anel duplo)
        float rr = R + 30;
        int ring = Math.Max(24, (int)(2 * Math.PI * rr / 18));
        for (int k = 0; k < ring; k++)
        {
            double a = -frame * 0.02 + k * 2 * Math.PI / ring;
            float pul = (float)(6 * Math.Sin(frame * 0.2 + k));
            BlitWarn(g, 24 + pul, cx + (float)Math.Cos(a) * rr, armY + (float)Math.Sin(a) * rr);
            BlitWarn(g, 20 + pul, cx + (float)Math.Cos(a + 0.09) * (rr - 22), armY + (float)Math.Sin(a + 0.09) * (rr - 22));
        }
    }

    // ---------- "548" gigante de ! e X se formando no centro (dura ~30s) ----------
    // matriz 5 colunas x 7 linhas de cada digito
    static readonly string[] D5 = { "11111", "10000", "11110", "00001", "00001", "10001", "01110" };
    static readonly string[] D4 = { "00010", "00110", "01010", "10010", "11111", "00010", "00010" };
    static readonly string[] D8 = { "01110", "10001", "10001", "01110", "10001", "10001", "01110" };
    static readonly string[][] NUM548 = { D5, D4, D8 };
    int n548Start = -1;

    // minuto 1, do segundo 15 ao 45 (fora dos minutos da cruz e da engrenagem)
    bool Num548Visible()
    {
        if (bench) return true;
        int m = (int)(elapsedNow / 60); double s = elapsedNow % 60;
        return m == 1 && s >= 15 && s < 45;
    }

    void Draw548(Graphics g, bool preview)
    {
        if (n548Start < 0) n548Start = frame;
        float age = preview ? frame / 33f : (frame - n548Start) / 33f;    // segundos desde que apareceu

        float cell = H * 0.072f;
        float totalW = 17 * cell;                                          // 3 digitos (5 col) + 2 espacos
        float x0 = W / 2f - totalW / 2f, y0 = H / 2f - cell * 7 / 2f;

        // brilho vermelho suave atras
        float gl = 30 + 12 * (float)Math.Sin(frame * 0.12);
        using (var b = new SolidBrush(Color.FromArgb(40, 120, 0, 10)))
            g.FillEllipse(b, W / 2f - totalW / 2 - gl, H / 2f - cell * 4 - gl, totalW + gl * 2, cell * 8 + gl * 2);

        for (int d = 0; d < 3; d++)
        {
            float baseX = x0 + d * 6 * cell;                               // 5 colunas + 1 de espaco
            var pat = NUM548[d];
            for (int row = 0; row < 7; row++)
                for (int col = 0; col < 5; col++)
                {
                    if (pat[row][col] != '1') continue;
                    float tx = baseX + col * cell + cell / 2, ty = y0 + row * cell + cell / 2;

                    // "personalidade" fixa de cada celula (onde ela comeca e quando se encaixa)
                    int h = (((d * 131 + row) * 92821) ^ (col * 68917)) & 0xFFFF;
                    float delay = (h & 255) / 255f * 1.4f;                 // cada peca se encaixa num tempo
                    float form = Math.Max(0, Math.Min(1, (age - delay) * 1.7f));
                    float ease = form * form * (3 - 2 * form);             // suaviza a chegada

                    // comeca espalhada longe e voa pro lugar
                    double ang = (h % 628) / 100.0; float rad = (1 - ease) * (H * 0.7f);
                    float sx = W / 2f + (float)Math.Cos(ang) * rad, sy = H / 2f + (float)Math.Sin(ang) * rad;
                    float px = sx + (tx - sx) * ease, py = sy + (ty - sy) * ease;

                    // ja encaixada: treme de leve
                    if (form >= 1) { px += (float)(Math.Sin(frame * 0.3 + h) * 1.5); py += (float)(Math.Cos(frame * 0.27 + h) * 1.5); }
                    float pulse = 1 + 0.10f * (float)Math.Sin(frame * 0.18 + h);

                    // cada celula e um punhado de simbolos minusculos (x e !) piscando cores aleatorias
                    DrawTinyCluster(g, px, py, cell * pulse * (0.35f + 0.65f * ease), h);
                }
        }
    }

    Bitmap[] x548, w548; const int N548Hues = 24;
    void Ensure548Icons()
    {
        if (x548 != null) return;
        var baseX = MakeX3D(6);                               // icone X 3D bem pequeno
        var baseW = NewP(16, 16);
        using (var g = Graphics.FromImage(baseW)) { g.SmoothingMode = SmoothingMode.AntiAlias; WinIcons.Draw(g, WinIcons.Warning, 1, 1, 13); }
        x548 = new Bitmap[N548Hues]; w548 = new Bitmap[N548Hues];
        for (int i = 0; i < N548Hues; i++)
        {
            Color c = Hue(i * 360.0 / N548Hues, 255);
            x548[i] = Recolor(baseX, c); w548[i] = Recolor(baseW, c);
        }
        baseX.Dispose(); baseW.Dispose();
    }

    // recolore um icone mantendo o brilho/sombra (silhueta colorida), em PArgb
    static Bitmap Recolor(Bitmap src, Color c)
    {
        int w = src.Width, h = src.Height; var px = new int[w * h];
        var sd = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(sd.Scan0, px, 0, px.Length); src.UnlockBits(sd);
        for (int i = 0; i < px.Length; i++)
        {
            int p = px[i], a = (p >> 24) & 255; if (a == 0) continue;
            int lum = (((p >> 16) & 255) * 3 + ((p >> 8) & 255) * 6 + (p & 255)) / 10;   // premultiplicado (0..a)
            px[i] = (a << 24) | ((c.R * lum / 255) << 16) | ((c.G * lum / 255) << 8) | (c.B * lum / 255);
        }
        var dst = NewP(w, h);
        var dd = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(px, 0, dd.Scan0, px.Length); dst.UnlockBits(dd);
        return dst;
    }

    // enche um quadrado de lado 'size' com ICONES X e ! minusculos; cada um pisca uma cor aleatoria
    void DrawTinyCluster(Graphics g, float cx, float cy, float size, int seed)
    {
        Ensure548Icons();
        int gx = 4, gy = 5; float sx = size / gx, sy = size / gy;
        int bucket = frame / 3;                               // troca de cor a cada ~0,1s
        for (int iy = 0; iy < gy; iy++)
            for (int ix = 0; ix < gx; ix++)
            {
                int hh = ((seed * 131 + ix) * 92821) ^ (iy * 68917);
                float x = cx + (ix - (gx - 1) / 2f) * sx, y = cy + (iy - (gy - 1) / 2f) * sy;
                uint rndc = (uint)(hh * 2246822519u) ^ (uint)(bucket * 3266489917u) ^ (uint)(ix * 40503 + iy * 12345);
                var b = ((hh & 1) == 0) ? x548[(int)(rndc % N548Hues)] : w548[(int)(rndc % N548Hues)];
                g.DrawImageUnscaled(b, (int)x - b.Width / 2, (int)y - b.Height / 2);
            }
    }

    void SigilX(Graphics g, float x, float y, float cx, float cy)
    {
        double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
        int h = (((int)x * 73856093) ^ ((int)y * 19349663)) & 1023;      // "personalidade" fixa de cada X
        float size = 20 + (h % 14) + 10 * (float)Math.Sin(frame * 0.22 - d * 0.03 + h);
        float amp = 3 + (h % 7);
        float jx = (float)(amp * Math.Sin(frame * (0.3 + (h % 5) * 0.08) + h)), jy = (float)(amp * Math.Cos(frame * (0.27 + (h % 3) * 0.1) + h * 0.7));
        BlitX(g, XFor(size), x + jx, y + jy);
    }

    static readonly int[] WS = { 18, 24, 30, 36 };
    Bitmap[] warnBmp;
    void BlitWarn(Graphics g, float size, float x, float y)
    {
        int best = 0; for (int i = 1; i < WS.Length; i++) if (Math.Abs(WS[i] - size) < Math.Abs(WS[best] - size)) best = i;
        var b = warnBmp[best]; g.DrawImageUnscaled(b, (int)x - b.Width / 2, (int)y - b.Height / 2);
    }

    void DrawAct(Graphics g, double t)
    {
        double s = 0.35 + 0.65 * t;
        switch (act)
        {
            case 1: DrawWheel(g, s); DrawSpiral(g); break;
            case 2: DrawTunnel(g, s); break;
            case 3: DrawMatrix(g); DrawScanlines(g); break;
            case 4: DrawMirror(g, s); break;
            case 5: DrawWave(g, s); break;
            case 6: DrawStatic(g, s); break;
            case 7: DrawInvertPulse(g, s); break;
            case 8: DrawTakeover(g, s); break;
            case 10: DrawMosaic(g, s); break;
            case 11: DrawQuadTint(g, s); break;
            case 12: DrawVortex(g, s); break;
            case 13: DrawRedStatic(g, s); break;
            case 14: DrawEdges(g, s); break;
            case 15: DrawDiagSmear(g, s); break;
            case 16: DrawShred(g, s); break;
            case 17: DrawCheckerBands(g, s); break;
            case 18: DrawGrayStairs(g, s); break;
        }
    }

    // ================= PAYLOADS DA SEGUNDA METADE DE CADA MINUTO =================
    // (todos feitos a partir do print da tela; nada mexe no PC de verdade)
    int lw, lh; int[] lowPx; Bitmap lowBmp; Bitmap normFull;
    Bitmap[] quadTint; float[] vR, vA; Bitmap edgeWhite, edgeRainbow;
    TextureBrush[] redNoise, grayNoise; TextureBrush checkerBrush;

    void EnsureLow()
    {
        if (lowPx != null) return;
        lw = W / 4; lh = H / 4; lowPx = new int[lw * lh];
        for (int y = 0; y < lh; y++) for (int x = 0; x < lw; x++) lowPx[y * lw + x] = origPx[(y * 4) * W + x * 4] | unchecked((int)0xFF000000);
        lowBmp = NewP(lw, lh);
    }

    // prepara o que o payload precisa so quando ele entra (pra nao pesar o inicio)
    void PreparePayload(int a)
    {
        EnsureLow();
        if (a == 11 && quadTint == null)
        {
            int qw = W / 16, qh = H / 16; quadTint = new Bitmap[6];
            for (int v = 0; v < 6; v++)
            {
                var px = new int[qw * qh];
                for (int y = 0; y < qh; y++) for (int x = 0; x < qw; x++)
                {
                    int c = origPx[(y * 16) * W + x * 16], r = (c >> 16) & 255, gg = (c >> 8) & 255, b = c & 255;
                    int l = (r + gg + b) / 3, n = rnd.Next(60);
                    int nr, ng, nb;
                    switch (v)
                    {
                        case 0: nr = l / 3; ng = 120 + l / 2; nb = 140 + l / 2; break;         // ciano
                        case 1: nr = 150 + l / 2; ng = l / 4; nb = 90 + l / 2; break;          // magenta
                        case 2: nr = l / 3; ng = 130 + l / 2; nb = l / 4; break;               // verde
                        case 3: nr = l / 4; ng = l / 3; nb = 120 + l / 2; break;               // azul
                        case 4: nr = 140 + l / 2; ng = l / 5; nb = l / 5; break;               // vermelho
                        default: nr = b; ng = r; nb = gg; break;                               // canais trocados
                    }
                    nr = Math.Min(255, (nr + n) & 0xF0); ng = Math.Min(255, (ng + n) & 0xF0); nb = Math.Min(255, (nb + n) & 0xF0);
                    px[y * qw + x] = unchecked((int)0xFF000000) | (nr << 16) | (ng << 8) | nb;
                }
                var bmp = NewP(qw, qh); var d = bmp.LockBits(new Rectangle(0, 0, qw, qh), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                Marshal.Copy(px, 0, d.Scan0, px.Length); bmp.UnlockBits(d); quadTint[v] = bmp;
            }
        }
        if (a == 12 && vR == null)
        {
            vR = new float[lw * lh]; vA = new float[lw * lh];
            float ax = lw / 2f, ay = lh / 2f;
            for (int y = 0; y < lh; y++) for (int x = 0; x < lw; x++)
            {
                float nx = (x - ax) / ax, ny = (y - ay) / ay;
                vR[y * lw + x] = (float)Math.Sqrt(nx * nx + ny * ny); vA[y * lw + x] = (float)Math.Atan2(ny, nx);
            }
        }
        if (a == 13 && redNoise == null)
        {
            redNoise = new TextureBrush[4];
            for (int i = 0; i < 4; i++)
            {
                var px = new int[256 * 256];
                for (int k = 0; k < px.Length; k++) { int v = rnd.Next(256), r = 90 + v * 150 / 255, gg = v / 9; px[k] = (235 << 24) | ((r * 235 / 255) << 16) | ((gg * 235 / 255) << 8) | (gg * 235 / 255); }
                redNoise[i] = new TextureBrush(FromPx(px, 256, 256));
            }
        }
        if (a == 14 && edgeWhite == null)
        {
            var pw = new int[W * H]; var pr = new int[W * H];
            for (int y = 1; y < H - 1; y++)
                for (int x = 1; x < W - 1; x++)
                {
                    int i = y * W + x;
                    int gx = Lum(origPx[i + 1]) - Lum(origPx[i - 1]), gy = Lum(origPx[i + W]) - Lum(origPx[i - W]);
                    int m = Math.Abs(gx) + Math.Abs(gy);
                    if (m < 28) { pw[i] = pr[i] = unchecked((int)0xFF000000); continue; }
                    int v = Math.Min(255, m * 2);
                    pw[i] = unchecked((int)0xFF000000) | (v << 16) | (v << 8) | v;
                    Color h = Hue(x * 0.25 + y * 0.6, 255);
                    pr[i] = unchecked((int)0xFF000000) | ((h.R * v / 255) << 16) | ((h.G * v / 255) << 8) | (h.B * v / 255);
                }
            edgeWhite = FromPx(pw, W, H); edgeRainbow = FromPx(pr, W, H);
        }
        if ((a == 16) && normFull == null) { normFull = NewP(W, H); FillTinted(normFull, 255, false); }
        if (a == 17 && checkerBrush == null)
        {
            int sq = 22, n = 12; var bmp = NewP(sq * n, sq * 2);
            Color[] pal = { Color.FromArgb(220, 30, 60), Color.FromArgb(40, 190, 80), Color.FromArgb(40, 70, 220), Color.FromArgb(240, 200, 40) };
            using (var g = Graphics.FromImage(bmp))
                for (int row = 0; row < 2; row++)
                    for (int c = 0; c < n; c++)
                        using (var b = new SolidBrush(pal[(c + row) % 4])) g.FillRectangle(b, c * sq + 1, row * sq + 1, sq - 2, sq - 2);
            checkerBrush = new TextureBrush(bmp);
        }
        if (a == 18 && grayNoise == null)
        {
            grayNoise = new TextureBrush[4];
            for (int i = 0; i < 4; i++)
            {
                int bias = i < 2 ? 40 : 150;
                var px = new int[256 * 256];
                for (int k = 0; k < px.Length; k++) { int v = Math.Min(255, bias + rnd.Next(110)); px[k] = unchecked((int)0xFF000000) | (v << 16) | (v << 8) | v; }
                grayNoise[i] = new TextureBrush(FromPx(px, 256, 256));
            }
        }
    }

    static int Lum(int c) { return (((c >> 16) & 255) * 3 + ((c >> 8) & 255) * 6 + (c & 255)) / 10; }
    static Bitmap FromPx(int[] px, int w, int h)
    {
        var bmp = NewP(w, h); var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(px, 0, d.Scan0, px.Length); bmp.UnlockBits(d); return bmp;
    }
    void PushLow(int[] px)
    {
        var d = lowBmp.LockBits(new Rectangle(0, 0, lw, lh), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(px, 0, d.Scan0, px.Length); lowBmp.UnlockBits(d);
    }
    int[] lowOut;

    // 11: a tela vira 4 copias pixeladas, cada uma de uma cor, trocando de lugar + blocos "datamosh"
    void DrawQuadTint(Graphics g, double s)
    {
        int qw = quadTint[0].Width, qh = quadTint[0].Height, hw = W / 2, hh = H / 2;
        int beat = frame / 10;
        for (int q = 0; q < 4; q++)
        {
            int jx = rnd.Next(100) < 20 ? rnd.Next(-20, 20) : 0;
            g.DrawImage(quadTint[(beat + q * 2) % 6], new Rectangle((q & 1) * hw + jx, (q >> 1) * hh, hw, hh), 0, 0, qw, qh, GraphicsUnit.Pixel);
        }
        int blocks = (int)(10 + 40 * s);
        for (int i = 0; i < blocks; i++)
        {
            int bw = rnd.Next(2, 9), bh = rnd.Next(1, 6), sx = rnd.Next(qw - bw), sy = rnd.Next(qh - bh);
            int dx = rnd.Next(W - bw * 16), dy = rnd.Next(H - bh * 16);
            g.DrawImage(quadTint[rnd.Next(6)], new Rectangle(dx, dy, bw * 16, bh * 16), sx, sy, bw, bh, GraphicsUnit.Pixel);
        }
        // faixas verticais escorrendo (como tinta pingando nas copias)
        for (int i = 0; i < 6; i++) { int x = rnd.Next(W), h = rnd.Next(20, 120); using (var b = new SolidBrush(Hue(rnd.Next(360), 160))) g.FillRectangle(b, x, rnd.Next(H - h), rnd.Next(3, 10), h); }
    }

    // 12: redemoinho: a tela gira pra dentro de um disco que vai torcendo cada vez mais
    unsafe void DrawVortex(Graphics g, double s)
    {
        if (lowOut == null || lowOut.Length != lw * lh) lowOut = new int[lw * lh];
        float ax = lw / 2f, ay = lh / 2f;
        double twist = (2.5 + 4 * s) * Math.Sin(frame * 0.025) + frame * 0.04;
        double zoom = 1 + 0.12 * Math.Sin(frame * 0.07);
        fixed (int* src = lowPx) fixed (int* dst = lowOut) fixed (float* pr = vR) fixed (float* pa = vA)
            for (int i = 0, n = lw * lh; i < n; i++)
            {
                float r = pr[i];
                if (r >= 0.94f) { dst[i] = src[i]; continue; }
                double k = 1 - r / 0.94; double a = pa[i] + twist * k * k; double rr = r * zoom;
                int sx = (int)(ax + Math.Cos(a) * rr * ax), sy = (int)(ay + Math.Sin(a) * rr * ay);
                if (sx < 0) sx = 0; if (sx >= lw) sx = lw - 1; if (sy < 0) sy = 0; if (sy >= lh) sy = lh - 1;
                dst[i] = src[sy * lw + sx];
            }
        PushLow(lowOut);
        g.DrawImage(lowBmp, new Rectangle(0, 0, W, H), 0, 0, lw, lh, GraphicsUnit.Pixel);
        float ex = W * 0.47f, ey = H * 0.47f;
        using (var p = new Pen(Color.FromArgb(230, 40, 90, 210), 14)) g.DrawEllipse(p, W / 2f - ex, H / 2f - ey, ex * 2, ey * 2);
        using (var p = new Pen(Color.FromArgb(180, 160, 200, 255), 3)) g.DrawEllipse(p, W / 2f - ex + 9, H / 2f - ey + 9, ex * 2 - 18, ey * 2 - 18);
    }

    // 13: a tela inunda de estatica vermelha e os icones de erro ficam boiando nela
    void DrawRedStatic(Graphics g, double s)
    {
        var b = redNoise[frame & 3]; b.ResetTransform(); b.TranslateTransform(rnd.Next(256), rnd.Next(256));
        g.FillRectangle(b, 0, 0, W, H);
        for (int i = 0; i < 10; i++)
        {
            float x = (float)((i * 397 + frame * (2 + i % 3)) % W), y = (float)((i * 211 + 40 * Math.Sin(frame * 0.05 + i)) % H + H) % H;
            if (i % 2 == 0) BlitX(g, XFor(26), x, y); else BlitWarn(g, 30, x, y);
        }
        if (rnd.Next(6) == 0) { int y = rnd.Next(H - 30); g.DrawImage(invFull, new Rectangle(0, y, W, 30), 0, y, W, 30, GraphicsUnit.Pixel); }
    }

    // 14: so os contornos da tela sobram, num fundo preto, rebolando em faixas
    void DrawEdges(Graphics g, double s)
    {
        var src = (frame / 12) % 2 == 0 ? edgeRainbow : edgeWhite;
        int band = 36;
        for (int y = 0; y < H; y += band)
        {
            int h = Math.Min(band, H - y);
            int off = (int)((10 + 30 * s) * Math.Sin(y * 0.02 + frame * 0.2));
            g.DrawImage(src, new Rectangle(off, y, W, h), 0, y, W, h, GraphicsUnit.Pixel);
        }
        for (int i = 0; i < 5; i++)
        {
            int y0 = rnd.Next(H);
            using (var p = new Pen(Hue(rnd.Next(3) * 120, 200), 2)) g.DrawBezier(p, 0, y0, W / 3, y0 + rnd.Next(-200, 200), W * 2 / 3, y0 + rnd.Next(-200, 200), W, y0 + rnd.Next(-100, 100));
        }
    }

    // 15: a tela escorre em riscos diagonais, cada risco puxando a imagem pra um lado
    unsafe void DrawDiagSmear(Graphics g, double s)
    {
        if (lowOut == null || lowOut.Length != lw * lh) lowOut = new int[lw * lh];
        int slow = frame / 3, amp = (int)(12 + 40 * s);
        fixed (int* src = lowPx) fixed (int* dst = lowOut)
            for (int y = 0; y < lh; y++)
                for (int x = 0; x < lw; x++)
                {
                    int line = x - y + 4096;
                    uint hh = unchecked((uint)line * 2654435761u);
                    int hsh = (int)(hh >> 7) ^ slow * 7919;
                    int d = ((hsh >> 3) & 1023) % amp + ((line + frame) & 7);
                    int sx = x + d, sy = y + d; if (sx >= lw) sx -= lw; if (sy >= lh) sy -= lh;
                    int c = src[sy * lw + sx];
                    if (((hsh >> 13) & 15) == 0) c ^= 0x00FFFFFF;         // alguns riscos invertidos
                    else if (((hsh >> 13) & 15) < 3) c = (c & unchecked((int)0xFF000000)) | ((c & 0x00FEFEFE) >> 1) | (Hue(line * 9, 255).ToArgb() & 0x007F7F7F);
                    dst[y * lw + x] = c;
                }
        PushLow(lowOut);
        g.DrawImage(lowBmp, new Rectangle(0, 0, W, H), 0, 0, lw, lh, GraphicsUnit.Pixel);
    }

    // 16: a tela rasga em linhas finas que deslizam pros lados, com riscos coloridos
    void DrawShred(Graphics g, double s)
    {
        for (int y = 0; y < H; )
        {
            int h = rnd.Next(2, 7);
            int off = (int)((60 + 200 * s) * Math.Sin(y * 0.013 + frame * 0.11)) + (rnd.Next(100) < 25 ? rnd.Next(-120, 120) : 0);
            var src = rnd.Next(100) < 30 ? invFull : normFull;
            g.DrawImage(src, new Rectangle(off, y, W, h), 0, y, W, h, GraphicsUnit.Pixel);
            if (rnd.Next(100) < 12) using (var b = new SolidBrush(Hue(rnd.Next(360), 200))) g.FillRectangle(b, rnd.Next(W / 2), y, rnd.Next(W / 4, W), Math.Max(1, h / 2));
            y += h;
        }
    }

    // 17: faixas de quadradinhos coloridos em diagonal descendo por uma tela preta
    void DrawCheckerBands(Graphics g, double s)
    {
        using (var b = new SolidBrush(Color.FromArgb(225, 0, 0, 0))) g.FillRectangle(b, 0, 0, W, H);
        int bandH = 132, gap = 260;
        for (int k = 0; k < H / gap + 2; k++)
        {
            int y = (frame * 3 + k * gap) % (H + bandH) - bandH;
            // cada linha de quadrados anda 1 quadrado pro lado: forma a diagonal
            for (int r = 0; r < bandH / 22; r++)
            {
                checkerBrush.ResetTransform();
                checkerBrush.TranslateTransform(((frame * (k % 2 == 0 ? 5 : -5)) + r * 22) % 264, y + r * 22);
                g.FillRectangle(checkerBrush, 0, y + r * 22, W, 22);
            }
        }
        // pontinho perdido piscando
        using (var b = new SolidBrush(Hue(frame * 10, 255))) g.FillRectangle(b, W / 2 + rnd.Next(-200, 200), H * 3 / 4, 6, 6);
    }

    // 18: estatica cinza que avanca em degraus pela tela (claro de um lado, escuro do outro)
    void DrawGrayStairs(Graphics g, double s)
    {
        var dark = grayNoise[frame & 1]; var light = grayNoise[2 + (frame & 1)];
        dark.ResetTransform(); dark.TranslateTransform(rnd.Next(256), rnd.Next(256));
        light.ResetTransform(); light.TranslateTransform(rnd.Next(256), rnd.Next(256));
        g.FillRectangle(light, 0, 0, W, H);
        int steps = 7, sw = W / steps;
        double prog = (frame % 240) / 240.0;
        using (var path = new GraphicsPath())
        {
            for (int i = 0; i < steps; i++)
            {
                float top = (float)(H * (1 - prog * 1.6) + i * H / (float)steps * 0.9 - H * 0.2);
                if (top < 0) top = 0; if (top >= H) continue;
                path.AddRectangle(new RectangleF(W - (i + 1) * sw, top, sw + 1, H - top));
            }
            g.FillPath(dark, path);
        }
        using (var p = new Pen(Color.FromArgb(120, 0, 0, 0), 18)) g.DrawRectangle(p, 0, 0, W, H);
    }

    // mosaico: a tela quebra em blocos que deslizam suavemente pra fora do lugar e voltam
    void DrawMosaic(Graphics g, double s)
    {
        float maxOff = (float)(MosSize * (0.5 + 1.0 * s));
        if (frame % 12 == 0)
            for (int i = 0; i < mosTarget.Length; i++)
                if (rnd.Next(100) < 30) mosTarget[i] = rnd.Next(4) == 0 ? PointF.Empty : new PointF((float)(rnd.NextDouble() * 2 - 1) * maxOff, (float)(rnd.NextDouble() * 2 - 1) * maxOff);
        for (int by = 0; by < mosRows; by++)
            for (int bx = 0; bx < mosCols; bx++)
            {
                int i = by * mosCols + bx;
                mosOff[i].X += (mosTarget[i].X - mosOff[i].X) * 0.14f; mosOff[i].Y += (mosTarget[i].Y - mosOff[i].Y) * 0.14f;
                int sx = bx * MosSize, sy = by * MosSize, w = Math.Min(MosSize, W - sx), h = Math.Min(MosSize, H - sy);
                if (w <= 0 || h <= 0) continue;
                int dx = sx + (int)mosOff[i].X, dy = sy + (int)mosOff[i].Y;
                g.DrawImage((bx + by) % 5 == 0 ? (Image)inverted : ghost, new Rectangle(dx, dy, w, h), sx, sy, w, h, GraphicsUnit.Pixel);
                if (Math.Abs(mosOff[i].X) + Math.Abs(mosOff[i].Y) > 8)
                    using (var p = new Pen(Hue(frame * 4 + (bx + by) * 25, 150), 2)) g.DrawRectangle(p, dx, dy, w, h);
            }
    }

    // final: a tela vai sendo tomada por X numa malha que ondula e pulsa a partir do centro
    void DrawTakeover(Graphics g, double s)
    {
        float cx = W / 2f, cy = H / 2f, sp = 46;
        double fill = 0.12 + 0.88 * finalProg;
        int gc = (int)(W / sp) + 2, gr = (int)(H / sp) + 2;
        for (int j = 0; j < gr; j++)
            for (int i = 0; i < gc; i++)
            {
                double hsh = (((i * 73856093) ^ (j * 19349663)) & 1023) / 1023.0;
                if (hsh > fill) continue;
                float x = i * sp + (float)(16 * Math.Sin(j * 0.45 + frame * 0.08)), y = j * sp + (float)(16 * Math.Cos(i * 0.4 + frame * 0.07));
                double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                float size = 14 + 22 * (float)((Math.Sin(d * 0.018 - frame * 0.16) + 1) / 2);
                BlitX(g, XFor(size), x, y);
            }
        // aneis de cor suaves saindo do centro
        float maxR = (float)Math.Sqrt(W * W + H * H) / 2;
        for (int k = 0; k < 5; k++)
        {
            float r = (frame * 6 + k * maxR / 5) % maxR;
            using (var p = new Pen(Hue(r * 0.4 + frame * 3, 90), 6)) g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
        }
        DrawXSpam(g, s * (0.4 + 0.6 * finalProg));
    }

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

    void DrawInterference(Graphics g, double t, bool strong)
    {
        int bars = strong ? 16 : (int)(2 + 10 * t);
        for (int i = 0; i < bars; i++)
        {
            int h = rnd.Next(4, strong ? 40 : 26), y = rnd.Next(H - h), off = rnd.Next(-60, 60);
            g.DrawImage(inverted, new Rectangle(off, y, W, h), 0, y, W, h, GraphicsUnit.Pixel);
        }
        int streaks = (int)(1 + 7 * t);
        for (int i = 0; i < streaks; i++)
        { int y = rnd.Next(H), h = rnd.Next(2, 7); using (var b = new SolidBrush(Hue(rnd.Next(360), 150))) g.FillRectangle(b, rnd.Next(0, W / 3), y, rnd.Next(W / 2, W), h); }
    }

    void DrawRipples(Graphics g)
    { foreach (var r in ripples) { int age = frame - r[2]; float rad = age * 18; using (var p = new Pen(Hue(age * 12, 160 - age * 3), 3)) g.DrawEllipse(p, r[0] - rad, r[1] - rad, rad * 2, rad * 2); } }

    void DrawSpiral(Graphics g)
    {
        float cx = W / 2f, cy = H / 2f; var pts = new List<PointF>();
        for (double a = 0; a < 40; a += 0.22) { double rr = a * 8; pts.Add(new PointF(cx + (float)(Math.Cos(a + frame * 0.12) * rr), cy + (float)(Math.Sin(a + frame * 0.12) * rr))); }
        using (var p = new Pen(Hue(frame * 8, 150), 3)) if (pts.Count > 1) g.DrawLines(p, pts.ToArray());
    }

    void DrawWheel(Graphics g, double s)
    {
        float cx = W / 2f, cy = H / 2f, rad = (float)Math.Sqrt(W * W + H * H) / 2;
        for (int i = 0; i < 12; i++) using (var b = new SolidBrush(Hue(i * 30 + frame * 6, (int)(25 + 45 * s)))) g.FillPie(b, cx - rad, cy - rad, rad * 2, rad * 2, i * 30 + frame * 4, 15);
    }

    void DrawTunnel(Graphics g, double s)
    {
        float maxR = (float)Math.Sqrt(W * W + H * H) / 2;
        float cx = W / 2f + (float)(80 * Math.Sin(frame * 0.05)), cy = H / 2f + (float)(60 * Math.Cos(frame * 0.04));
        for (int i = 0; i < 16; i++)
        {
            float r = (float)((frame * 7 * (1 + s) + i * maxR / 16) % maxR);
            using (var p = new Pen(Hue(r * 0.5 + frame * 5, (int)(45 + 90 * s)), 5 + r * 0.05f)) g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
        }
        DrawSpiral(g);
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

    // caleidoscopio: metade esquerda espelhada na direita e de cima embaixo
    void DrawMirror(Graphics g, double s)
    {
        g.DrawImage(ghost, new[] { new PointF(W, 0), new PointF(W / 2f, 0), new PointF(W, H) }, new RectangleF(0, 0, W / 2f, H), GraphicsUnit.Pixel);
        g.DrawImage(ghost, new[] { new PointF(0, H), new PointF(W, H), new PointF(0, H / 2f) }, new RectangleF(0, 0, W, H / 2f), GraphicsUnit.Pixel);
        using (var b = new SolidBrush(Hue(frame * 4, (int)(30 + 40 * s)))) g.FillRectangle(b, 0, 0, W, H);
    }

    // tela ondulando como bandeira (faixas horizontais deslocadas)
    void DrawWave(Graphics g, double s)
    {
        double amp = 30 + 90 * s;
        for (int y = 0; y < H; y += 6)
        {
            int off = (int)(Math.Sin(y * 0.02 + frame * 0.25) * amp), h = Math.Min(6, H - y);
            g.DrawImage(ghost, new Rectangle(off, y, W, h), 0, y, W, h, GraphicsUnit.Pixel);
        }
    }

    // estatica de TV na tela inteira + faixas pretas liquidas (como a TV sem sinal)
    void DrawStatic(Graphics g, double s)
    {
        using (var tb = new TextureBrush(staticSoft[frame % 4]))
        { tb.TranslateTransform(rnd.Next(256), rnd.Next(256)); g.FillRectangle(tb, 0, 0, W, H); }
        int lines = 12;
        for (int k = 0; k < lines; k++)
        {
            var pts = new PointF[10];
            for (int j = 0; j < 10; j++)
            {
                float y = j * H / 9f;
                float x = (k + 0.5f) * W / lines + (float)(110 * s * Math.Sin(j * 0.9 + frame * 0.06 + k * 1.7) + 70 * Math.Sin(frame * 0.03 + j * 0.5 + k));
                pts[j] = new PointF(x, y);
            }
            using (var pen = new Pen(Color.FromArgb((int)(150 + 90 * s), 0, 0, 0), (float)(8 + 6 * Math.Sin(frame * 0.1 + k)))) g.DrawCurve(pen, pts, 0.6f);
        }
    }

    // a tela inteira pulsa entre normal e invertida + tinta de cor girando
    void DrawInvertPulse(Graphics g, double s)
    {
        if (invLevels == null) return;
        double p = (Math.Sin(frame * 0.11) + 1) / 2 * (0.5 + 0.5 * s);
        int lvl = (int)(p * 5.99); if (lvl > 4) lvl = 4;
        if (p > 0.08) g.DrawImageUnscaled(invLevels[lvl], 0, 0);
        using (var b = new SolidBrush(Hue(frame * 5, (int)(25 + 35 * s)))) g.FillRectangle(b, 0, 0, W, H);
    }

    // spam de X se contorcendo em espiral
    void DrawXSpam(Graphics g, double s)
    {
        int n = (int)(50 + 110 * s);
        float cx = W / 2f, cy = H / 2f, maxR = (float)Math.Sqrt(W * W + H * H) / 2;
        double twist = Math.Sin(frame * 0.035) * 0.012;
        for (int i = 0; i < n; i++)
        {
            float r = (float)((i * 13 + frame * 5) % maxR);
            double ang = i * 0.5 + frame * 0.04 * (1 + i % 3) + r * twist;
            float x = cx + (float)(Math.Cos(ang) * r), y = cy + (float)(Math.Sin(ang) * r * 0.8);
            float size = 14 + r / maxR * 36 + (float)(6 * Math.Sin(frame * 0.2 + i));
            BlitX(g, XFor(size), x, y);
        }
    }

    void DrawFlashes(Graphics g)
    {
        foreach (var f in flashes)
        {
            var font = flashFonts[f.f];
            using (var sh = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.DrawString(f.s, font, sh, f.x + 5, f.y + 5);
            using (var r = new SolidBrush(Color.FromArgb(160, 255, 0, 40))) g.DrawString(f.s, font, r, f.x - 4, f.y);
            using (var c = new SolidBrush(Color.FromArgb(160, 0, 230, 255))) g.DrawString(f.s, font, c, f.x + 4, f.y);
            using (var b = new SolidBrush(f.c)) g.DrawString(f.s, font, b, f.x, f.y);
        }
    }

    void DrawSwarm(Graphics g)
    {
        float breath = 1f + 0.25f * (float)Math.Sin(frame * 0.15);
        for (int i = 0; i < swOff.Length; i++)
        {
            float jx = (float)(6 * Math.Sin(frame * 0.25 + i)), jy = (float)(6 * Math.Cos(frame * 0.22 + i));
            float sz = 18 + 8 * (float)Math.Sin(frame * 0.1 + i * 0.7);
            BlitX(g, XFor(sz), (float)swCX + swOff[i].X * breath + jx, (float)swCY + swOff[i].Y * breath + jy);
        }
    }

    // ---------- telas de erro falsas ----------
    void RandomizeQr() { for (int y = 0; y < QN; y++) for (int x = 0; x < QN; x++) qr[x, y] = rnd.Next(2) == 0; }
    void MutateQr(double frac) { int n = (int)(QN * QN * frac); for (int i = 0; i < n; i++) { int x = rnd.Next(QN), y = rnd.Next(QN); qr[x, y] = !qr[x, y]; } }
    void DrawQr(Graphics g, int qx, int qy, int cell, Brush dark, Brush light)
    {
        int total = QN * cell;
        g.FillRectangle(light, qx - cell * 2, qy - cell * 2, total + cell * 4, total + cell * 4);
        for (int y = 0; y < QN; y++)
            for (int x = 0; x < QN; x++)
            {
                bool on;
                int fx = x < 7 ? x : (x >= QN - 7 ? x - (QN - 7) : -1), fy = y < 7 ? y : (y >= QN - 7 ? y - (QN - 7) : -1);
                bool inFinder = fx >= 0 && fy >= 0 && !(x >= QN - 7 && y >= QN - 7);
                if (inFinder) on = fx == 0 || fx == 6 || fy == 0 || fy == 6 || (fx >= 2 && fx <= 4 && fy >= 2 && fy <= 4);
                else if ((x == 7 || y == 7) && (x < 8 || x >= QN - 8) && (y < 8 || y >= QN - 8)) on = false;
                else on = qr[x, y];
                if (on) g.FillRectangle(dark, qx + x * cell, qy + y * cell, cell, cell);
            }
    }

    void RenderBsodBase(Graphics g)
    {
        string pct = ((int)bsodPct).ToString();
        if (bsodVariant == 0)
        {
            g.Clear(Color.FromArgb(255, 0, 120, 215));
            int lx = W / 2 - 440;
            g.DrawString(":(", fFace, Brushes.White, lx, 90);
            g.DrawString("O seu PC encontrou um problema e precisa ser", fMsg, Brushes.White, lx + 6, 270);
            g.DrawString("reiniciado. Estamos apenas coletando algumas", fMsg, Brushes.White, lx + 6, 302);
            g.DrawString("informacoes de erro e depois reiniciaremos por voce.", fMsg, Brushes.White, lx + 6, 334);
            g.DrawString(pct + "% concluido", fPct, Brushes.White, lx + 6, 400);
            g.DrawString("Para mais informacoes sobre este problema, procure por:", fSm, Brushes.White, lx + 6, 470);
            g.DrawString("Codigo de parada: ZALEK548_KERNEL_FAULT", fSm, Brushes.White, lx + 6, 494);
            DrawQr(g, W / 2 + 240, 290, 4, Brushes.Black, Brushes.White);
        }
        else if (bsodVariant == 1)
        {
            g.Clear(Color.FromArgb(255, 150, 0, 0));
            int lx = W / 2 - 470;
            g.DrawString("X(", fFace, Brushes.White, lx, 70);
            g.DrawString("FALHA CRITICA: ESTE PC ESTA ACORDADO HA 548 HORAS", fRed, Brushes.White, lx + 6, 250);
            g.DrawString("Insomniac.exe consumiu a memoria, os sonhos e o kernel.", fRed, Brushes.White, lx + 6, 282);
            g.DrawString("Nao desligue o computador. Ele nao vai deixar.", fRed, Brushes.White, lx + 6, 314);
            g.DrawString(pct + "% RECOMPILADO", fRedBig, Brushes.White, lx + 6, 370);
            g.DrawString("MISANTROPIA_KERNEL_0x00000548", fRed, Brushes.Black, lx + 6, 450);
            g.DrawString("ZALEK548 ESTA ONIPRESENTE", fRed, Brushes.Black, lx + 6, 480);
        }
        else
        {
            // estilo kernel panic do Linux: log cinza rolando em fonte monoespacada
            g.Clear(Color.Black);
            int lh = 19, rows = H / lh - 1;
            int shown = Math.Min(panicLines.Count, 6 + bsodFrame / 3);
            int first = Math.Max(0, shown - rows);
            using (var gray = new SolidBrush(Color.FromArgb(190, 190, 190)))
                for (int i = first; i < shown; i++)
                {
                    string ln = panicLines[i].Replace("{PCT}", pct);
                    bool hot = ln.Contains("Kernel panic") || ln.Contains("BUG:");
                    g.DrawString(ln, fPanic, hot ? Brushes.White : gray, 6, 4 + (i - first) * lh);
                }
            if (shown >= panicLines.Count && (bsodFrame / 15) % 2 == 0) g.FillRectangle(Brushes.LightGray, 8, 4 + (shown - first) * lh + 3, 10, 15); // cursor piscando
            // QR code grande no canto (pontos mudando), estilo tela de panico com QR
            int cell = Math.Max(4, (int)(H * 0.5 / QN)), total = cell * QN;
            int qx = W - total - cell * 4, qy = H - total - cell * 4 - 24;
            DrawQr(g, qx, qy, cell, Brushes.Black, Brushes.White);
            g.DrawString("scan: insomniac548 crash report  [" + pct + "%]", fPanic, Brushes.White, qx - cell * 2, qy + total + cell * 2 + 4);
        }
    }

    readonly List<string> panicLines = new List<string>();
    static readonly Font fPanic = new Font("Consolas", 12);
    static readonly string[] PANIC_FN = { "insomniac_never_sleep", "zalek_omnipresent", "misantropia_wake", "ash3_inject",
        "corrupt_dreams", "sys_insomnia", "do_syscall_64", "entry_SYSCALL_64_after_hwframe", "kthread", "ret_from_fork",
        "x_icon_spawn", "melt_framebuffer", "tremble_cursor", "eat_kernel_page", "schedule_never" };
    string Hex(int digits) { var s = new System.Text.StringBuilder(); for (int i = 0; i < digits; i++) s.Append("0123456789abcdef"[rnd.Next(16)]); return s.ToString(); }

    void BuildPanic(double secs)
    {
        panicLines.Clear();
        double ts = 548 + secs;
        Func<string> T = () => { ts += rnd.NextDouble() * 0.004; return "[" + ts.ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture).PadLeft(13) + "] "; };
        panicLines.Add(T() + "insomniac548: /dev/sleep: device is not responding");
        panicLines.Add(T() + "BUG: unable to handle page fault for address: ffff9548" + Hex(8));
        panicLines.Add(T() + "#PF: supervisor write access in kernel mode");
        panicLines.Add(T() + "#PF: error_code(0x0002) - not-present page");
        panicLines.Add(T() + "PGD 548067 P4D 548067 PUD 0");
        panicLines.Add(T() + "Oops: 0002 [#1] PREEMPT SMP NOPTI");
        panicLines.Add(T() + "CPU: " + rnd.Next(8) + " PID: 548 Comm: insomniac Tainted: G      D W   6.6.548-zalek #1");
        panicLines.Add(T() + "Hardware name: Zalek548 Omnipresent Board/MISANTROPIA, BIOS 5.48 11/21/2026");
        panicLines.Add(T() + "RIP: 0010:misantropia_wake+0x" + Hex(3) + "/0x1337");
        panicLines.Add(T() + "Code: 48 89 e5 41 57 41 56 <0f> 0b 05 48 54 41 5a 41 4c 45 4b 35 34 38");
        panicLines.Add(T() + "RSP: 0018:ffffb548" + Hex(8) + " EFLAGS: 00010246");
        string[] regs = { "RAX", "RBX", "RCX", "RDX", "RSI", "RDI", "RBP", "R08", "R09", "R10", "R11", "R12", "R13", "R14", "R15" };
        for (int i = 0; i < regs.Length; i += 3)
        {
            string l = T();
            for (int k = i; k < Math.Min(regs.Length, i + 3); k++) l += regs[k] + ": " + (rnd.Next(3) == 0 ? "0000000000000548" : "ffff" + Hex(12)) + " ";
            panicLines.Add(l);
        }
        panicLines.Add(T() + "Call Trace:");
        panicLines.Add(T() + " <TASK>");
        int depth = 10 + rnd.Next(8);
        for (int i = 0; i < depth; i++) panicLines.Add(T() + "  " + (rnd.Next(4) == 0 ? "? " : "") + PANIC_FN[rnd.Next(PANIC_FN.Length)] + "+0x" + Hex(2) + "/0x" + Hex(3));
        panicLines.Add(T() + " </TASK>");
        panicLines.Add(T() + "Modules linked in: insomniac548(OE) zalek(OE) ash3 misantropia nvidia_drm snd_hda_intel");
        panicLines.Add(T() + "---[ end trace 0000000000000548 ]---");
        panicLines.Add(T() + "insomniac548: dumping memory... {PCT}% corrupted");
        panicLines.Add(T() + "Kernel panic - not syncing: Attempted to kill init! exitcode=0x00000548");
        panicLines.Add(T() + "Kernel Offset: 0x548000000 from 0xffffffff81000000");
        panicLines.Add(T() + "Rebooting in 548 seconds..");
        panicLines.Add(T() + "---[ end Kernel panic - not syncing: Attempted to kill init! exitcode=0x00000548 ]---");
    }

    // quanto maior a %, mais corrompida a tela fica
    void DrawBsodCorrupt(Graphics g)
    {
        RenderBsodBase(bsodG);
        double k = 0.08 + bsodPct / 100.0 * 0.92;
        g.Clear(Color.Black);
        for (int y = 0; y < H; )
        {
            int h = Math.Min(H - y, rnd.Next(6, 40));
            int off = rnd.NextDouble() < k * 0.7 ? rnd.Next(-(int)(k * 140) - 1, (int)(k * 140) + 1) : 0;
            g.DrawImage(bsodBmp, new Rectangle(off, y, W, h), 0, y, W, h, GraphicsUnit.Pixel);
            y += h;
        }
        int blocks = (int)(k * 30);
        for (int i = 0; i < blocks; i++)
        {
            using (var tb = new TextureBrush(staticHard[rnd.Next(4)]))
            { tb.TranslateTransform(rnd.Next(256), rnd.Next(256)); g.FillRectangle(tb, rnd.Next(W), rnd.Next(H), rnd.Next(30, 260), rnd.Next(8, 70)); }
        }
        int bars = (int)(k * 14);
        for (int i = 0; i < bars; i++) using (var b = new SolidBrush(Hue(rnd.Next(360), 170))) g.FillRectangle(b, 0, rnd.Next(H), W, rnd.Next(2, 10));
        int drips = (int)(k * 40);
        for (int i = 0; i < drips; i++) using (var b = new SolidBrush(Color.FromArgb(200, rnd.Next(256), rnd.Next(256), rnd.Next(256)))) g.FillRectangle(b, rnd.Next(W), rnd.Next(H), rnd.Next(2, 6), rnd.Next(20, 160));
        if (k > 0.5 && rnd.Next(4) == 0) { int y = rnd.Next(H - 60); g.DrawImage(invFull, new Rectangle(0, y, W, 60), 0, y, W, 60, GraphicsUnit.Pixel); }
    }

    void DrawXCube(Graphics g)
    {
        var v4 = new double[16][]; int idx = 0;
        for (int a = -1; a <= 1; a += 2) for (int b = -1; b <= 1; b += 2) for (int c = -1; c <= 1; c += 2) for (int d = -1; d <= 1; d += 2) v4[idx++] = new double[] { a, b, c, d };
        var p2 = new PointF[16]; var depth = new float[16]; float scale = Math.Min(W, H) * 0.085f;
        for (int i = 0; i < 16; i++)
        {
            double[] p = (double[])v4[i].Clone(); RotXW(p, angleXW); RotYZ(p, angleYZ); RotXY(p, angleXY);
            double w4 = 2.2 + p[3], zz = 2.5 + p[2] / w4;
            p2[i] = new PointF((float)(cubeCX + p[0] / w4 / zz * scale * 4), (float)(cubeCY + p[1] / w4 / zz * scale * 4));
            depth[i] = (float)(1.0 / (w4 * zz));
        }
        // arestas feitas de X: uma fileira de X enfileirados liga cada par de vertices
        for (int i = 0; i < 16; i++) for (int j = i + 1; j < 16; j++) if (Diff(v4[i], v4[j]) == 1)
        {
            PointF A = p2[i], B = p2[j];
            float ex = B.X - A.X, ey = B.Y - A.Y, len = (float)Math.Sqrt(ex * ex + ey * ey);
            int steps = Math.Max(1, (int)(len / 11));
            var xb = XFor(13);
            for (int k = 1; k < steps; k++) { float f = (float)k / steps; BlitX(g, xb, A.X + ex * f, A.Y + ey * f); }
        }
        var order = new int[16]; for (int i = 0; i < 16; i++) order[i] = i;
        Array.Sort((float[])depth.Clone(), order);                // longe primeiro, perto por cima
        foreach (int i in order) BlitX(g, XFor(Math.Max(12, Math.Min(40, 24 * depth[i] / 0.18f))), p2[i].X, p2[i].Y);
    }

    static int Diff(double[] a, double[] b) { int n = 0; for (int i = 0; i < 4; i++) if (a[i] != b[i]) n++; return n; }
    static void RotXW(double[] p, double t) { double c = Math.Cos(t), s = Math.Sin(t); double x = p[0], w = p[3]; p[0] = x*c - w*s; p[3] = x*s + w*c; }
    static void RotYZ(double[] p, double t) { double c = Math.Cos(t), s = Math.Sin(t); double y = p[1], z = p[2]; p[1] = y*c - z*s; p[2] = y*s + z*c; }
    static void RotXY(double[] p, double t) { double c = Math.Cos(t), s = Math.Sin(t); double x = p[0], y = p[1]; p[0] = x*c - y*s; p[1] = x*s + y*c; }

    void Push()
    {
        if (!IsHandleCreated) return;
        frameG.Flush(FlushIntention.Sync);
        var size = new Native.SIZE(W, H); var src = new Native.POINT(0, 0); var dst = new Native.POINT(Left, Top);
        var bf = new Native.BLENDFUNCTION { Op = 0, Flags = 0, Alpha = 255, AlphaFormat = 1 };
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, memDc, ref src, 0, ref bf, 2);
    }
}

// Janela de erro estilo Windows 10/11: janela REAL, em movimento, clicavel.
// Clicar no X ou no OK fecha... e abre duas no lugar.
class ErrorWindow : Form
{
    const int DW = 400, DH = 168, PADX = 6, PADY = 3;
    PointF pos, vel; readonly Bitmap img; readonly PrankForm host;
    static readonly Font fTitle = new Font("Segoe UI", 9);
    static readonly Font fBody = new Font("Segoe UI", 9);
    static readonly Color cBorder = Color.FromArgb(118, 118, 118);
    static readonly Color cFooter = Color.FromArgb(240, 240, 240);
    static readonly Color cFootLine = Color.FromArgb(223, 223, 223);
    static readonly Color cBlue = Color.FromArgb(0, 120, 215);
    static readonly Color cText = Color.FromArgb(32, 32, 32);

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= Native.EX_LAYERED | Native.EX_NOACTIVATE | Native.EX_TOOLWINDOW | Native.EX_TOPMOST; return cp; }
    }
    protected override bool ShowWithoutActivation { get { return true; } }

    public ErrorWindow(PrankForm h, PointF p, PointF v, string title, string body, int icon)
    {
        host = h; pos = p; vel = v;
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true;
        img = new Bitmap(DW + 12, DH + 12, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(img)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; Render(g, PADX, PADY, title, body, icon); }
        Bounds = new Rectangle((int)p.X - PADX, (int)p.Y - PADY, img.Width, img.Height);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); PushImg(); }

    void PushImg()
    {
        IntPtr dc = Native.CreateCompatibleDC(IntPtr.Zero), hb = img.GetHbitmap(Color.FromArgb(0)), old = Native.SelectObject(dc, hb);
        var size = new Native.SIZE(img.Width, img.Height); var src = new Native.POINT(0, 0); var dst = new Native.POINT(Left, Top);
        var bf = new Native.BLENDFUNCTION { Op = 0, Flags = 0, Alpha = 255, AlphaFormat = 1 };
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, dc, ref src, 0, ref bf, 2);
        Native.SelectObject(dc, old); Native.DeleteObject(hb); Native.DeleteDC(dc);
    }

    public void Step(int sw, int sh)
    {
        pos.X += vel.X; pos.Y += vel.Y;
        if (pos.X < 0 || pos.X > sw - DW) vel.X = -vel.X;
        if (pos.Y < 0 || pos.Y > sh - DH) vel.Y = -vel.Y;
        pos.X = Math.Max(0, Math.Min(sw - DW, pos.X)); pos.Y = Math.Max(0, Math.Min(sh - DH, pos.Y));
        if (IsHandleCreated) Native.SetWindowPos(Handle, IntPtr.Zero, (int)pos.X - PADX, (int)pos.Y - PADY, 0, 0, 0x1 | 0x4 | 0x10);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        int x = e.X - PADX, y = e.Y - PADY;
        bool closeBox = x >= DW - 40 && x <= DW && y >= 0 && y <= 34;
        bool okBtn = x >= DW - 104 && x <= DW - 14 && y >= DH - 34 && y <= DH - 8;
        if (closeBox || okBtn) host.ErrorClosed(this);
    }

    static void DrawWinLogo(Graphics g, float x, float y, float s)
    {
        float gap = s * 0.14f, c = (s - gap) / 2;
        using (var b = new SolidBrush(cBlue)) { g.FillRectangle(b, x, y, c, c); g.FillRectangle(b, x + c + gap, y, c, c); g.FillRectangle(b, x, y + c + gap, c, c); g.FillRectangle(b, x + c + gap, y + c + gap, c, c); }
    }

    static void Render(Graphics g, int x, int y, string title, string body, int icon)
    {
        for (int i = 6; i >= 1; i--) using (var sh = new SolidBrush(Color.FromArgb(10, 0, 0, 0))) g.FillRectangle(sh, x - i, y - i + 3, DW + i * 2, DH + i * 2);
        g.FillRectangle(Brushes.White, x, y, DW, DH);
        using (var p = new Pen(cBorder)) g.DrawRectangle(p, x, y, DW - 1, DH - 1);
        if (title.IndexOf("Insom", StringComparison.OrdinalIgnoreCase) >= 0) WinIcons.Draw(g, WinIcons.Cross, x + 8, y + 5, 18);
        else DrawWinLogo(g, x + 10, y + 8, 15);
        using (var tb = new SolidBrush(cText))
        {
            g.DrawString(title, fTitle, tb, x + 34, y + 8);
            using (var p = new Pen(Color.FromArgb(90, 90, 90), 1.3f)) { float bx = x + DW - 26, by = y + 12; g.DrawLine(p, bx, by, bx + 11, by + 11); g.DrawLine(p, bx, by + 11, bx + 11, by); }
            int itype = icon == 0 ? WinIcons.Critical : icon == 1 ? WinIcons.Warning : WinIcons.Info;
            WinIcons.Draw(g, itype, x + 22, y + 52, 46);
            g.DrawString(body, fBody, tb, x + 86, y + 54);
            using (var b = new SolidBrush(cFooter)) g.FillRectangle(b, x + 1, y + DH - 44, DW - 2, 43);
            using (var p = new Pen(cFootLine)) g.DrawLine(p, x + 1, y + DH - 44, x + DW - 1, y + DH - 44);
            var ok = new Rectangle(x + DW - 104, y + DH - 34, 90, 26);
            g.FillRectangle(Brushes.White, ok);
            using (var p = new Pen(cBlue, 1.4f)) g.DrawRectangle(p, ok);
            g.DrawString("OK", fBody, tb, ok.X + 34, ok.Y + 5);
        }
    }
}

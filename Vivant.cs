// Petits détails qui rendent le petit Claude plus vivant : raccourcis clavier imités, bips 8-bit,
// trésors à ramasser et icônes de la barre des tâches.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Forms;

// Raccourcis (Ctrl+S, Z, C, V), rythme de frappe et clics, lus en interrogeant quelques touches.
// Aucune touche tapée n'est enregistrée : seuls ces quatre raccourcis et un nombre d'appuis par seconde.
class InputWatch
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    bool ctrlS, ctrlZ, ctrlC, ctrlV, lmb;
    readonly bool[] wasDown = new bool[256];
    // Touches de frappe (lettres, chiffres, espace, retour arrière, entrée) : on compte les appuis, sans les retenir
    static readonly int[] TypingKeys = BuildTypingKeys();
    static int[] BuildTypingKeys()
    {
        var k = new List<int> { 0x20, 0x08, 0x0D };
        for (int v = 0x30; v <= 0x39; v++) k.Add(v);
        for (int v = 0x41; v <= 0x5A; v++) k.Add(v);
        return k.ToArray();
    }
    readonly Queue<DateTime> inputs = new Queue<DateTime>(), clicks = new Queue<DateTime>();
    public Action Save, Undo, Copy, Paste;

    static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }

    static void Edge(ref bool state, bool now, Action ev)
    {
        if (now && !state && ev != null) ev();
        state = now;
    }

    // Appelé à chaque image du petit Claude (toutes les 30 ms)
    public void Poll(bool mouseMoved)
    {
        bool ctrl = Down(0x11);
        Edge(ref ctrlS, ctrl && Down('S'), Save);
        Edge(ref ctrlZ, ctrl && Down('Z'), Undo);
        Edge(ref ctrlC, ctrl && Down('C'), Copy);
        Edge(ref ctrlV, ctrl && Down('V'), Paste);
        var now = DateTime.Now;
        bool l = Down(0x01);
        if (l && !lmb) clicks.Enqueue(now);
        lmb = l;
        foreach (int vk in TypingKeys)
        {
            bool d = Down(vk);
            if (d && !wasDown[vk] && !ctrl) inputs.Enqueue(now);
            wasDown[vk] = d;
        }
        while (inputs.Count > 0 && (now - inputs.Peek()).TotalSeconds > 3) inputs.Dequeue();
        while (clicks.Count > 0 && (now - clicks.Peek()).TotalSeconds > 2) clicks.Dequeue();
    }

    public double KeysPerSecond { get { return inputs.Count / 3.0; } }
    public int RecentClicks { get { return clicks.Count; } }
}

// Petits bips 8-bit quand il parle, façon Animal Crossing
static class Beeps
{
    static readonly Random rnd = new Random();
    public static bool On = true;
    static SoundPlayer player; // gardé pour que le son ne soit pas coupé en route

    public static void Talk(int syllables)
    {
        if (!On) return;
        try
        {
            player = new SoundPlayer(new MemoryStream(Wav(Math.Max(1, Math.Min(7, syllables)))));
            player.Play();
        }
        catch { }
    }

    // Un petit « boing » qui descend, pour le mode balle
    public static void Boing()
    {
        if (!On) return;
        try
        {
            const int rate = 22050;
            var samples = new List<byte>();
            int len = rate * 90 / 1000;
            for (int k = 0; k < len; k++)
            {
                double f = 700 - 420.0 * k / len, env = 1 - (double)k / len;
                bool hi = ((int)(k * f * 2 / rate)) % 2 == 0;
                samples.Add((byte)(128 + (hi ? 1 : -1) * 14 * env));
            }
            player = new SoundPlayer(new MemoryStream(Pack(samples.ToArray(), rate)));
            player.Play();
        }
        catch { }
    }

    static byte[] Pack(byte[] data, int rate)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write("RIFF".ToCharArray()); w.Write(36 + data.Length); w.Write("WAVE".ToCharArray());
        w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate); w.Write((short)1); w.Write((short)8);
        w.Write("data".ToCharArray()); w.Write(data.Length); w.Write(data);
        return ms.ToArray();
    }

    static byte[] Wav(int n)
    {
        const int rate = 22050;
        var samples = new List<byte>();
        for (int i = 0; i < n; i++)
        {
            double f = 520 + rnd.Next(0, 9) * 55;
            int len = rate * 45 / 1000;
            for (int k = 0; k < len; k++)
            {
                double env = k < len - 220 ? 1 : (len - k) / 220.0;
                bool hi = ((int)(k * f * 2 / rate)) % 2 == 0;
                samples.Add((byte)(128 + (hi ? 1 : -1) * 16 * env));
            }
            for (int k = 0; k < rate * 18 / 1000; k++) samples.Add(128);
        }
        var data = samples.ToArray();
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write("RIFF".ToCharArray()); w.Write(36 + data.Length); w.Write("WAVE".ToCharArray());
        w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate); w.Write((short)1); w.Write((short)8);
        w.Write("data".ToCharArray()); w.Write(data.Length); w.Write(data);
        return ms.ToArray();
    }
}

// Position de l'icône d'une appli sur la barre des tâches (via l'accessibilité de Windows)
static class Taskbar
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);

    // Centre horizontal de l'icône dont le nom contient appName, ou NaN
    public static double IconX(string appName)
    {
        if (string.IsNullOrEmpty(appName)) return double.NaN;
        try
        {
            var tray = AutomationElement.FromHandle(FindWindow("Shell_TrayWnd", null));
            var buttons = tray.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            foreach (AutomationElement b in buttons)
            {
                string n = b.Current.Name ?? "";
                if (n.IndexOf(appName, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var r = b.Current.BoundingRectangle;
                if (!r.IsEmpty && r.Width > 0) return r.X + r.Width / 2;
            }
        }
        catch (Exception ex) { Settings.Log(ex); }
        return double.NaN;
    }
}

// Un petit trésor posé sur la barre des tâches, que le petit Claude court ramasser
class Treasure : Form
{
    public static readonly string[] Kinds = { "pièce", "gemme", "étoile", "clé", "trèfle" };
    public static string WithArticle(string k)
    {
        switch (k)
        {
            case "pièce": return "une pièce d'or";
            case "gemme": return "une gemme";
            case "étoile": return "une étoile filante";
            case "clé": return "une vieille clé";
            default: return "un trèfle à quatre feuilles";
        }
    }

    public readonly string Kind;
    public readonly DateTime Born = DateTime.Now;
    readonly int S;
    readonly Timer anim;
    int frame;

    public Treasure(int s, string kind, Action onClick)
    {
        S = s; Kind = kind;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        ClientSize = new Size(4 * S, 5 * S);
        MouseUp += (o, e) => { if (e.Button == MouseButtons.Left && onClick != null) onClick(); };
        anim = new Timer { Interval = 120 };
        anim.Tick += (o, e) => { frame++; Invalidate(); };
        anim.Start();
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Win.WS_EX_TOOLWINDOW | Win.WS_EX_NOACTIVATE | Win.WS_EX_TOPMOST;
            return cp;
        }
    }

    public int CenterX { get { return Left + Width / 2; } }

    protected override void OnPaint(PaintEventArgs e)
    {
        float bob = (float)Math.Abs(Math.Sin(frame / 4.0)) * 0.4f;
        Draw(e.Graphics, Kind, 0, 1 - bob, S);
        if (frame % 10 < 3) e.Graphics.FillRectangle(Brushes.White, 3.2f * S, (0.3f - bob) * S, 0.5f * S, 0.5f * S); // étincelle
    }

    // Dessin d'un trésor dans une case de 4 × 4 pixels (aussi utilisé sur l'étagère de sa maison)
    public static void Draw(Graphics g, string kind, float x, float y, float s)
    {
        Action<Color, double, double, double, double> px = (c, cc, r, w, h) =>
        {
            using (var b = new SolidBrush(c)) g.FillRectangle(b, (float)(x * s + cc * s), (float)(y * s + r * s), (float)(w * s), (float)(h * s));
        };
        Color gold = Color.FromArgb(240, 190, 50), goldDark = Color.FromArgb(190, 140, 30);
        switch (kind)
        {
            case "pièce":
                px(goldDark, 1, 0.5, 2, 3); px(goldDark, 0.5, 1, 3, 2); px(gold, 1.2, 0.8, 1.6, 2.4); px(gold, 0.8, 1.2, 2.4, 1.6); px(goldDark, 1.8, 1.2, 0.4, 1.6);
                break;
            case "gemme":
                Color blue = Color.FromArgb(70, 170, 235), blueDark = Color.FromArgb(40, 110, 190);
                px(blueDark, 1, 0.6, 2, 0.6); px(blue, 0.5, 1.2, 3, 0.8); px(blue, 1, 2, 2, 0.8); px(blueDark, 1.5, 2.8, 1, 0.6); px(Color.White, 1.2, 1.3, 0.5, 0.4);
                break;
            case "étoile":
                px(gold, 1.6, 0.4, 0.8, 3.2); px(gold, 0.4, 1.4, 3.2, 0.9); px(gold, 1.0, 1.0, 2, 1.8); px(goldDark, 0.8, 2.6, 0.7, 0.8); px(goldDark, 2.5, 2.6, 0.7, 0.8);
                break;
            case "clé":
                px(goldDark, 0.4, 0.8, 1.6, 1.6); px(Color.Magenta, 0.9, 1.3, 0.6, 0.6); px(goldDark, 2, 1.4, 1.8, 0.5); px(goldDark, 3.2, 1.9, 0.4, 0.6); px(goldDark, 2.6, 1.9, 0.4, 0.4);
                break;
            default:
                Color green = Color.FromArgb(70, 170, 80), greenDark = Color.FromArgb(40, 120, 55);
                px(green, 0.6, 0.6, 1.3, 1.3); px(green, 2.1, 0.6, 1.3, 1.3); px(green, 0.6, 2.0, 1.3, 1.3); px(green, 2.1, 2.0, 1.3, 1.3); px(greenDark, 1.8, 1.7, 0.5, 2.1);
                break;
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { anim.Stop(); anim.Dispose(); base.OnFormClosed(e); }
}

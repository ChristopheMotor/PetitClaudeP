// Ce qui rend le petit Claude vivant : ce que tu fais sur ton PC,
// sa maison qui grandit avec les fichiers rangés, et les fenêtres sur lesquelles il saute.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// ---------- Signaux de Claude Code ----------
// Claude Code lance « PetitClaude.exe --notify prompt|stop|notification » (hooks de ~/.claude/settings.json).
// Ce court processus transmet le signal au petit Claude déjà lancé, puis s'arrête.
static class ClaudeHook
{
    public static void Send(string ev)
    {
        try
        {
            // Claude Code envoie des détails en JSON (dossier du projet, session…)
            string input = "";
            try
            {
                // Lecture directe de l'entrée standard (Console.In reste vide pour une appli fenêtrée)
                var t = System.Threading.Tasks.Task.Run(() =>
                {
                    using (var sr = new System.IO.StreamReader(Console.OpenStandardInput(), Encoding.UTF8)) return sr.ReadToEnd();
                });
                if (t.Wait(1500)) input = t.Result;
            }
            catch { }
            var js = new System.Web.Script.Serialization.JavaScriptSerializer();
            Dictionary<string, object> d = null;
            try { if (input.Trim().Length > 0) d = js.Deserialize<Dictionary<string, object>>(input); } catch { }
            Func<string, string> get = k => d != null && d.ContainsKey(k) && d[k] != null ? d[k].ToString() : null;
            string cwd = get("cwd");
            string body = js.Serialize(new Dictionary<string, string> {
                { "event", ev }, { "project", cwd == null ? null : System.IO.Path.GetFileName(cwd.TrimEnd('\\', '/')) },
                { "session", get("session_id") }, { "message", get("message") ?? get("tool_name") } }); // pour un outil : son nom

            string tokenFile = System.IO.Path.Combine(Settings.Dir, "jeton.txt");
            if (!System.IO.File.Exists(tokenFile)) return;
            string token = System.IO.File.ReadAllText(tokenFile).Trim();
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            for (int port = 47123; port < 47133; port++)
            {
                try
                {
                    var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("http://localhost:" + port + "/api/notify");
                    req.Method = "POST";
                    req.Proxy = null;
                    req.Timeout = 1500;
                    req.ContentType = "application/json";
                    req.Headers["X-Petit-Claude"] = token;
                    req.ContentLength = bytes.Length;
                    using (var s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
                    using (req.GetResponse()) return;
                }
                catch (System.Net.WebException ex)
                {
                    if (ex.Response == null) return; // personne n'écoute : le petit Claude n'est pas lancé
                }
            }
        }
        catch { }
    }
}

// ---------- Ce que tu fais en ce moment ----------
static class Activity
{
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);

    static HashSet<string> Set(string s) { return new HashSet<string>(s.Split('|'), StringComparer.OrdinalIgnoreCase); }
    static readonly HashSet<string> Code = Set("code|code - insiders|devenv|idea64|pycharm64|webstorm64|rider64|clion64|phpstorm64|sublime_text|notepad++|cursor|windsurf|zed|studio64|eclipse");
    static readonly HashSet<string> Music = Set("spotify|deezer|applemusic|itunes|foobar2000|tidal|musicbee|aimp|amazon music");
    static readonly HashSet<string> Video = Set("vlc|mpc-hc|mpc-hc64|mpc-be64|potplayer|potplayermini64|mpv|kodi|plex|netflix|disneyplus|primevideo");
    static readonly HashSet<string> Games = Set("fc24|fc25|fc26|fifa23|javaw|minecraft|minecraftlauncher|robloxplayerbeta|rocketleague|league of legends|leagueclientux|valorant|valorant-win64-shipping|fortniteclient-win64-shipping|cs2|gta5|gta5_enhanced|rdr2|r5apex|dota2|overwatch|eldenring|steam|eadesktop|epicgameslauncher|battle.net|riotclientux|riotclientservices|xboxpcapp|gamingservices");
    static readonly HashSet<string> Browsers = Set("chrome|msedge|firefox|opera|brave|vivaldi|arc");
    static readonly string[] VideoSites = { "youtube", "netflix", "twitch", "prime video", "disney+", "crunchyroll", "molotov", "france.tv", "arte", "canal+", "dailymotion", "vimeo", "mycanal" };

    // Nom du programme au premier plan (ex. « claude »), ou null
    public static string ForegroundName()
    {
        IntPtr h = Win.GetForegroundWindow();
        if (h == IntPtr.Zero) return null;
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName; }
        catch { return null; }
    }

    // Nom lisible de l'appli au premier plan (« Visual Studio Code », « Claude »…), comme sur la barre des tâches
    public static string ForegroundAppName()
    {
        IntPtr h = Win.GetForegroundWindow();
        if (h == IntPtr.Zero) return null;
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        try
        {
            using (var p = Process.GetProcessById((int)pid))
            {
                string desc = null;
                try { desc = p.MainModule.FileVersionInfo.FileDescription; } catch { }
                return string.IsNullOrWhiteSpace(desc) ? p.ProcessName : desc.Trim();
            }
        }
        catch { return null; }
    }

    // « code », « film », « jeu », « musique », ou null
    public static string Current(IntPtr mine)
    {
        IntPtr h = Win.GetForegroundWindow();
        if (h == IntPtr.Zero || h == mine) return null;
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        string name;
        try { using (var p = Process.GetProcessById((int)pid)) name = p.ProcessName; }
        catch { return null; }
        var sb = new StringBuilder(512);
        GetWindowText(h, sb, 512);
        string title = sb.ToString().ToLowerInvariant();
        if (Code.Contains(name)) return "code";
        if (Games.Contains(name)) return "jeu";
        if (Music.Contains(name)) return "musique";
        if (Video.Contains(name)) return "film";
        if (Browsers.Contains(name))
        {
            if (VideoSites.Any(t => title.Contains(t))) return "film";
            if (title.Contains("spotify") || title.Contains("deezer") || title.Contains("soundcloud")) return "musique";
            if (title.Contains("github") || title.Contains("stack overflow") || title.Contains("codepen")) return "code";
        }
        return null;
    }
}

// ---------- Les fenêtres sur lesquelles il peut sauter ----------
static class WinList
{
    delegate bool EnumProc(IntPtr h, IntPtr lp);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lp);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

    // Fenêtres normales et visibles (ni réduites, ni plein écran, ni cachées par Windows)
    public static List<IntPtr> Platforms(int minWidth, Rectangle wa, IntPtr[] skip)
    {
        var list = new List<IntPtr>();
        EnumWindows((h, lp) =>
        {
            if (skip.Contains(h) || !Win.IsWindowVisible(h) || Win.IsIconic(h) || Win.IsZoomed(h) || GetWindowTextLength(h) == 0) return true;
            if ((GetWindowLong(h, -20) & 0x80) != 0) return true; // fenêtres d'outils
            int cloaked;
            if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true; // invisibles en vrai
            string cls = Win.ClassOf(h);
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return true;
            Win.RECT r;
            if (!Win.VisibleRect(h, out r)) return true;
            if (r.R - r.L < minWidth || r.T < wa.Top + 40 || r.T > wa.Bottom - 120 || r.R < wa.Left + 60 || r.L > wa.Right - 60) return true;
            list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    // Décale une fenêtre de quelques pixels sans la mettre au premier plan
    public static void Nudge(IntPtr h, int dx)
    {
        Win.RECT r;
        if (!Win.GetWindowRect(h, out r)) return;
        SetWindowPos(h, IntPtr.Zero, r.L + dx, r.T, 0, 0, 0x1 | 0x4 | 0x10); // NOSIZE | NOZORDER | NOACTIVATE
    }
}

// ---------- Sa maison, qui grandit avec les fichiers rangés ----------
class HouseForm : Form
{
    public static readonly int[] Steps = { 1, 10, 40, 120, 300, 700 };
    static readonly string[] Names = { "un terrain", "une tente", "une cabane", "une maison", "une maison avec cheminée", "une maison à étage", "un château" };
    readonly int S;
    readonly Timer anim;
    int frame, count;
    readonly SolidBrush wood = new SolidBrush(Color.FromArgb(150, 100, 60)), woodDark = new SolidBrush(Color.FromArgb(110, 72, 42)),
        wall = new SolidBrush(Color.FromArgb(236, 220, 196)), wallShade = new SolidBrush(Color.FromArgb(210, 190, 160)),
        roof = new SolidBrush(Color.FromArgb(200, 85, 60)), roofDark = new SolidBrush(Color.FromArgb(160, 62, 44)),
        tent = new SolidBrush(Color.FromArgb(217, 119, 87)), door = new SolidBrush(Color.FromArgb(90, 58, 34)),
        glassDay = new SolidBrush(Color.FromArgb(150, 200, 230)), glassNight = new SolidBrush(Color.FromArgb(250, 210, 110)),
        stone = new SolidBrush(Color.FromArgb(160, 160, 165)), stoneDark = new SolidBrush(Color.FromArgb(125, 125, 132)),
        smoke = new SolidBrush(Color.FromArgb(190, 190, 190)), flag = new SolidBrush(Color.FromArgb(217, 119, 87)),
        grass = new SolidBrush(Color.FromArgb(110, 170, 90)), flower = new SolidBrush(Color.FromArgb(240, 120, 150));

    public HouseForm(int s, Action onClick)
    {
        S = s;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;
        DoubleBuffered = true;
        Text = "Maison du petit Claude";
        Cursor = Cursors.Hand;
        ClientSize = new Size(34 * S, 24 * S); // la maison, et à droite son petit projet
        MouseUp += (o, e) => { if (e.Button == MouseButtons.Left && onClick != null) onClick(); };
        anim = new Timer { Interval = 250 };
        anim.Tick += (o, e) => { frame++; if (Level >= 4 || ProjectProgress >= 100) Invalidate(); };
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

    public static int LevelOf(int n) { return Steps.Count(st => n >= st); }
    public int Level { get { return LevelOf(count); } }
    public string Title { get { return Names[Level]; } }
    public int NextStep { get { return Level < Steps.Length ? Steps[Level] : -1; } }
    public int Count { get { return count; } set { if (value != count) { count = value; Invalidate(); } } }
    public int CenterX { get { return Left + 11 * S; } }
    public int ProjectX { get { return Left + 28 * S; } }

    // Son projet en cours (ou le dernier fini), dessiné à côté de la maison
    public string ProjectKind;
    public int ProjectProgress;
    public void SetProject(string kind, int progress) { ProjectKind = kind; ProjectProgress = progress; Invalidate(); }

    // Trésors ramassés, exposés devant la maison
    public Dictionary<string, int> Treasures = new Dictionary<string, int>();

    public void Place()
    {
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(wa.Left + (int)(wa.Width * 0.04), wa.Bottom - Height);
    }

    void Px(Graphics g, Brush b, double c, double r, double w, double h)
    {
        g.FillRectangle(b, (float)(c * S), (float)(r * S), (float)(w * S), (float)(h * S));
    }

    void Roof(Graphics g, double left, double right, double top, double bottom)
    {
        double mid = (left + right) / 2, rows = bottom - top;
        for (int i = 0; i < rows; i++)
        {
            double half = (right - left) / 2 * (i + 1) / rows;
            Px(g, i % 2 == 0 ? roof : roofDark, mid - half, top + i, half * 2, 1);
        }
    }

    readonly SolidBrush soil = new SolidBrush(Color.FromArgb(120, 80, 50)), leaf = new SolidBrush(Color.FromArgb(80, 160, 70)),
        tomato = new SolidBrush(Color.FromArgb(220, 60, 50)), water = new SolidBrush(Color.FromArgb(90, 160, 220)),
        waterLight = new SolidBrush(Color.FromArgb(160, 210, 240)), card = new SolidBrush(Color.FromArgb(205, 170, 120)),
        cardDark = new SolidBrush(Color.FromArgb(170, 135, 90)), flame = new SolidBrush(Color.FromArgb(250, 180, 60)),
        bird = new SolidBrush(Color.FromArgb(90, 130, 200)), pebble = new SolidBrush(Color.FromArgb(150, 150, 155)), pebbleLight = new SolidBrush(Color.FromArgb(185, 185, 190));

    // Petit à petit, selon l'avancement (0 à 100)
    void DrawProject(Graphics g)
    {
        if (ProjectKind == null) return;
        int p = ProjectProgress;
        if (p <= 0) { Px(g, wood, 27.5, 21.5, 1, 2); Px(g, woodDark, 26.5, 20.5, 3, 1.2); return; } // un piquet : il va commencer ici
        switch (ProjectKind)
        {
            case "potager":
                Px(g, soil, 23.5, 22.6, 9, 0.9);
                for (int i = 0; i < 4; i++)
                {
                    double h = Math.Max(0, Math.Min(3.5, (p - i * 15) / 12.0));
                    if (h <= 0) continue;
                    double c = 24.3 + i * 2.2;
                    Px(g, leaf, c + 0.3, 22.6 - h, 0.4, h);
                    if (h > 1) { Px(g, leaf, c - 0.3, 22.6 - h + 0.4, 0.7, 0.5); Px(g, leaf, c + 0.7, 22.6 - h + 0.9, 0.7, 0.5); }
                    if (p >= 100) Px(g, tomato, c + 0.1, 22.6 - h + 1.4, 0.8, 0.8);
                }
                break;
            case "tour":
                int n = Math.Max(1, p / 11);
                for (int i = 0; i < n; i++)
                {
                    double w = 3.4 - (i % 3) * 0.5 - i * 0.12;
                    Px(g, i % 2 == 0 ? pebble : pebbleLight, 28 - w / 2 + ((i * 7) % 3 - 1) * 0.2, 22.8 - (i + 1) * 1.1, w, 1.1);
                }
                break;
            case "nichoir":
                double pole = Math.Min(1, p / 40.0) * 7;
                Px(g, wood, 27.6, 23.5 - pole, 0.8, pole);
                if (p >= 40)
                {
                    double b = Math.Min(1, (p - 40) / 40.0);
                    Px(g, wood, 26.2, 23.5 - pole - 3 * b, 3.6, 3 * b);
                    if (p >= 80) { Px(g, roofDark, 25.8, 23.5 - pole - 3.8, 4.4, 0.9); Px(g, door, 27.5, 23.5 - pole - 2.2, 1, 1); }
                    if (p >= 100 && frame % 8 < 6) Px(g, bird, 29.6, 23.5 - pole - 4.4, 1.2, 0.8);
                }
                break;
            case "fusee":
                double hgt = Math.Min(1, p / 70.0) * 8;
                Px(g, card, 26.6, 23.5 - hgt, 2.8, hgt);
                Px(g, cardDark, 26.6, 23.5 - hgt, 0.5, hgt);
                if (p >= 70) { Px(g, card, 27.2, 23.5 - hgt - 1, 1.6, 1); Px(g, cardDark, 27.6, 23.5 - hgt - 1.6, 0.8, 0.6); Px(g, cardDark, 25.8, 21.5, 0.8, 2); Px(g, cardDark, 29.4, 21.5, 0.8, 2); }
                if (p >= 85) Px(g, waterLight, 27.4, 23.5 - hgt + 1.5, 1.2, 1.2);
                if (p >= 100 && frame % 4 < 2) Px(g, flame, 27.3, 23.5, 1.4, 0.5);
                break;
            case "eolienne":
                double mat = Math.Min(1, p / 45.0) * 8;
                Px(g, woodDark, 26.4, 22.9, 3.2, 0.6); // le socle
                Px(g, wood, 27.6, 23.5 - mat, 0.8, mat);
                if (p >= 45)
                {
                    double hy = 23.5 - mat; // le moyeu en haut du mât
                    Px(g, cardDark, 27.3, hy - 0.7, 1.4, 1.2);
                    int pales = p >= 100 ? 4 : Math.Max(0, Math.Min(3, (p - 45) / 15));
                    // une fois finie, elle tourne (un peu plus vite de temps en temps, quand le vent souffle)
                    double ang = p >= 100 ? frame * (frame % 40 < 12 ? 0.9 : 0.45) : 0.3;
                    for (int k = 0; k < pales; k++)
                    {
                        double a = ang + k * Math.PI / 2;
                        for (int d = 1; d <= 4; d++)
                        {
                            double w3 = d >= 3 ? 1.0 : 0.8;
                            Px(g, d == 4 ? tomato : card, 28 + Math.Cos(a) * d * 0.75 - w3 / 2, hy - 0.1 + Math.Sin(a) * d * 0.75 - w3 / 2, w3, w3);
                        }
                    }
                    Px(g, pebble, 27.7, hy - 0.4, 0.6, 0.6);
                }
                break;
            default: // la mare
                double w2 = 2 + Math.Min(1, p / 80.0) * 7;
                Px(g, water, 28 - w2 / 2, 22.9, w2, 0.7);
                Px(g, waterLight, 28 - w2 / 2 + 0.6, 22.9, w2 * 0.4, 0.25);
                if (p >= 100) { Px(g, leaf, 25.8, 22.6, 1.2, 0.4); Px(g, tomato, 29.5, 22.4, 0.6, 0.5); }
                break;
        }
    }

    void Window(Graphics g, double c, double r, bool night)
    {
        Px(g, woodDark, c - 0.2, r - 0.2, 2.4, 2.4);
        Px(g, night ? glassNight : glassDay, c, r, 2, 2);
        Px(g, woodDark, c + 0.9, r, 0.2, 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int lv = Level, h = DateTime.Now.Hour;
        bool night = h >= 19 || h < 7;
        Px(g, grass, 1, 23.3, 20, 0.7);
        switch (lv)
        {
            case 0: // un panneau planté sur le terrain
                Px(g, wood, 10, 18, 1, 5.5);
                Px(g, wood, 7, 16, 7, 3);
                Px(g, woodDark, 8, 17, 5, 0.4);
                Px(g, woodDark, 8, 18, 3.5, 0.4);
                break;
            case 1: // une tente
                for (int i = 0; i < 8; i++) Px(g, i % 2 == 0 ? tent : roofDark, 11 - (i + 1), 15.5 + i, (i + 1) * 2, 1);
                Px(g, door, 10, 19.5, 2, 4);
                break;
            case 2: // une cabane en bois
                Px(g, wood, 5, 17, 12, 6.5);
                for (int i = 0; i < 6; i++) Px(g, woodDark, 5, 17.8 + i, 12, 0.2);
                Roof(g, 4, 18, 12, 17);
                Px(g, door, 10, 19.5, 2, 4);
                break;
            default: // maison, puis cheminée, étage et tour
                bool floor2 = lv >= 5;
                double wallTop = floor2 ? 9 : 15;
                Px(g, wall, 3, wallTop, 16, 23.5 - wallTop);
                Px(g, wallShade, 3, wallTop, 0.6, 23.5 - wallTop);
                Roof(g, 2, 20, wallTop - 6, wallTop);
                Px(g, door, 9.8, 19, 2.4, 4.5);
                Px(g, glassNight, 11.6, 21, 0.4, 0.4);
                Window(g, 5, 17.5, night);
                Window(g, 15, 17.5, night);
                if (floor2) { Window(g, 5, 11.5, night); Window(g, 10, 11.5, night); Window(g, 15, 11.5, night); }
                if (lv >= 4)
                {
                    double chTop = wallTop - 7.5;
                    Px(g, stone, 15, chTop, 2, 4);
                    Px(g, stoneDark, 15, chTop, 2, 0.6);
                    for (int i = 0; i < 3; i++)
                    {
                        double t = ((frame + i * 4) % 12) / 12.0;
                        Px(g, smoke, 15.4 + Math.Sin(t * 6 + i) * 0.6, chTop - 1 - t * 4, 1.2 - t * 0.6, 1.2 - t * 0.6);
                    }
                    Px(g, flower, 5.2, 19.8, 0.5, 0.5); Px(g, flower, 6.4, 19.8, 0.5, 0.5); Px(g, grass, 5, 20.2, 2, 0.4);
                }
                if (lv >= 6)
                {
                    Px(g, stone, 18, 4, 3.5, 19.5);
                    for (int i = 0; i < 4; i++) Px(g, stoneDark, 18 + i * 0.9, 3.3, 0.6, 0.7);
                    Window(g, 18.7, 8, night);
                    Px(g, woodDark, 19.6, 0, 0.3, 3.3);
                    Px(g, flag, 19.9, 0.2 + (frame % 4 < 2 ? 0 : 0.2), 1.8, 1.1);
                }
                break;
        }
        DrawProject(g);
        // Son étagère à trésors, devant la maison
        int slot = 0;
        foreach (var k in Treasure.Kinds)
        {
            int n;
            if (!Treasures.TryGetValue(k, out n) || n <= 0) continue;
            Px(g, woodDark, 0.6 + slot * 2.2, 23.1, 2.0, 0.3);
            Treasure.Draw(g, k, (0.6f + slot * 2.2f) * 2, 21.2f * 2, S * 0.5f); // demi-taille : positions × 2
            slot++;
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { anim.Stop(); anim.Dispose(); base.OnFormClosed(e); }
}

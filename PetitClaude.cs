// Petit Claude : un compagnon qui se balade sur la barre des tâches, rappelle de boire et de bouger,
// ouvre Claude au clic, tient tes dépenses et range tes fichiers.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Program
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    // --depenses ouvre l'appli des dépenses au lancement
    public static bool OpenExpenses;

    [STAThread]
    static void Main(string[] args)
    {
        // Signal envoyé par Claude Code : on le transmet au petit Claude lancé et on s'arrête
        int ni = Array.IndexOf(args, "--notify");
        if (ni >= 0) { ClaudeHook.Send(ni + 1 < args.Length ? args[ni + 1] : "stop"); return; }
        OpenExpenses = Array.IndexOf(args, "--depenses") >= 0;
        bool created;
        using (var m = new Mutex(true, "PetitClaude_Mutex_v1", out created))
        {
            if (!created) return; // déjà lancé
            try { SetProcessDPIAware(); } catch { }
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Settings.Log(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Settings.Log(e.ExceptionObject as Exception);
            Application.EnableVisualStyles();
            Store.Load();
            Rangement.Load();
            Application.Run(new Pet());
        }
    }
}

static class Win
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO p);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);

    public const int WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

    public static double IdleSeconds()
    {
        var li = new LASTINPUTINFO();
        li.cbSize = (uint)Marshal.SizeOf(li);
        if (!GetLastInputInfo(ref li)) return 0;
        return unchecked((uint)Environment.TickCount - li.dwTime) / 1000.0;
    }

    public static uint LastInputTick()
    {
        var li = new LASTINPUTINFO();
        li.cbSize = (uint)Marshal.SizeOf(li);
        return GetLastInputInfo(ref li) ? li.dwTime : 0;
    }

    public static void KeepOnTop(IntPtr h)
    {
        SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10); // HWND_TOPMOST, sans bouger ni activer
    }

    // Ce que Windows sait du plein écran : 2 = appli en plein écran, 3 = jeu (Direct3D), 4 = présentation
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    public static bool WindowsSaysFullscreen()
    {
        int q;
        try { if (SHQueryUserNotificationState(out q) == 0) return q == 2 || q == 3 || q == 4; } catch { }
        return false;
    }

    // Contour visible d'une fenêtre (sans les bordures invisibles de Windows 11)
    public static bool VisibleRect(IntPtr h, out RECT r)
    {
        if (DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(RECT))) == 0) return true;
        return GetWindowRect(h, out r);
    }

    // ---------- Sélecteur de dossier moderne de Windows ----------
    [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialogCo { }

    [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr parent);
        void SetFileTypes(uint c, IntPtr f);
        void SetFileTypeIndex(uint i);
        void GetFileTypeIndex(out uint i);
        void Advise(IntPtr e, out uint c);
        void Unadvise(uint c);
        void SetOptions(uint fos);
        void GetOptions(out uint fos);
        void SetDefaultFolder(IShellItem si);
        void SetFolder(IShellItem si);
        void GetFolder(out IShellItem si);
        void GetCurrentSelection(out IShellItem si);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string n);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string n);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string t);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string t);
        void GetResult(out IShellItem si);
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem si);
        void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem item);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    // Renvoie le dossier choisi, ou null si tu as annulé
    public static string PickFolder(IntPtr owner, string startIn)
    {
        try
        {
            var dlg = (IFileDialog)new FileOpenDialogCo();
            dlg.SetOptions(0x20 | 0x40); // choisir un dossier, du disque uniquement
            dlg.SetTitle("Quel dossier le petit Claude doit-il ranger ?");
            dlg.SetOkButtonLabel("Ranger ce dossier");
            if (startIn != null && Directory.Exists(startIn))
            {
                IShellItem si;
                SHCreateItemFromParsingName(startIn, IntPtr.Zero, typeof(IShellItem).GUID, out si);
                dlg.SetFolder(si);
            }
            // Petite touche Alt simulée : permet au dialogue de passer devant les autres fenêtres
            keybd_event(0x12, 0, 0, UIntPtr.Zero);
            keybd_event(0x12, 0, 2, UIntPtr.Zero);
            SetForegroundWindow(owner);
            if (dlg.Show(owner) != 0) return null;
            IShellItem res;
            dlg.GetResult(out res);
            string path;
            res.GetDisplayName(0x80058000, out path); // chemin sur le disque
            return path;
        }
        catch (Exception ex)
        {
            Settings.Log(ex);
            using (var fb = new FolderBrowserDialog { Description = "Quel dossier le petit Claude doit-il ranger ?", SelectedPath = startIn ?? "" })
                return fb.ShowDialog() == DialogResult.OK ? fb.SelectedPath : null;
        }
    }

    // Fenêtre de l'explorateur qui affiche ce dossier (ou rien)
    public static IntPtr FindExplorer(string folder)
    {
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            string want = Path.GetFullPath(folder).TrimEnd('\\');
            foreach (dynamic w in shell.Windows())
            {
                try
                {
                    string full = w.FullName;
                    if (full == null || !full.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    string path = w.Document.Folder.Self.Path;
                    if (string.Equals(Path.GetFullPath(path).TrimEnd('\\'), want, StringComparison.OrdinalIgnoreCase))
                    {
                        var h = new IntPtr((long)w.HWND);
                        if (IsWindowVisible(h) && !IsIconic(h)) return h;
                    }
                }
                catch { }
            }
        }
        catch (Exception ex) { Settings.Log(ex); }
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    // Le haut de la fenêtre est-il vraiment visible (pas caché par une autre) entre left et right ?
    public static bool EdgeVisible(IntPtr h, double left, double right, int y)
    {
        uint mine = (uint)Process.GetCurrentProcess().Id;
        foreach (double px in new[] { left, (left + right) / 2, right })
        {
            IntPtr root = GetAncestor(WindowFromPoint(new POINT { X = (int)px, Y = y }), 2);
            if (root == h) continue;
            uint pid;
            GetWindowThreadProcessId(root, out pid);
            if (pid == mine) continue; // ses propres fenêtres (lui, sa bulle, sa maison) ne comptent pas
            return false;
        }
        return true;
    }

    public static string ClassOf(IntPtr h)
    {
        var sb = new StringBuilder(256);
        GetClassName(h, sb, 256);
        return sb.ToString();
    }
}

static class Settings
{
    // PETITCLAUDE_DATA permet d'essayer avec un autre dossier sans toucher aux vraies données
    public static readonly string Dir = Environment.GetEnvironmentVariable("PETITCLAUDE_DATA")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PetitClaude");
    static string FilePath { get { return Path.Combine(Dir, "reglages.ini"); } }

    public static Dictionary<string, string> Load()
    {
        var d = new Dictionary<string, string>();
        try
        {
            if (File.Exists(FilePath))
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
        }
        catch { }
        return d;
    }

    public static void Log(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.AppendAllText(Path.Combine(Dir, "erreurs.log"), DateTime.Now + " " + ex + Environment.NewLine);
        }
        catch { }
    }

    public static void Save(Dictionary<string, string> d)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var lines = new List<string>();
            foreach (var kv in d) lines.Add(kv.Key + "=" + kv.Value);
            File.WriteAllLines(FilePath, lines.ToArray());
        }
        catch { }
    }
}

class Reminder
{
    public string Key, Label;
    public int Minutes;
    public string[] Lines;
    public bool On = true;
    public DateTime Next;

    public Reminder(string key, string label, int minutes, string[] lines)
    {
        Key = key; Label = label; Minutes = minutes; Lines = lines;
        Next = DateTime.Now.AddMinutes(minutes);
    }
}

partial class Pet : Form
{
    enum St { Idle, Walk, Jump, Fall, Drag, Sleep, Sit, Cheer, Yawn, Climb, Perch, Carry, Eat, Sweep, Cling, Sulk, Push, Juggle, Pushups, YoYo, Read, Stamp, Wave, Rummage, Cake, Hang, Trick, Build, Ceiling, Leave, Away, Peek, Monitor, Dance, Bubbles, Balloon, Plane }

    const string ClaudeAppId = "Claude_pzs8sxrjxfjjc!Claude";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly string[] BODY = { "..XXXXXXX..", "..XXXXXXX..", "..XXXXXXX..", "XXXXXXXXXXX", "..XXXXXXX..", "..XXXXXXX.." };
    const int Side = 4; // colonnes libres de chaque côté pour les accessoires (dossier, balai…)

    static readonly string[] LinesOpen = { "J'ouvre Claude !", "C'est parti, j'appelle le grand frère.", "Une question ? Je t'ouvre Claude." };
    static readonly string[] LinesDrag = { "Hé ! Où on va ?", "Wiii !", "Doucement, j'ai le vertige !" };
    static readonly string[] LinesOuch = { "Aïe ! Encore !", "Atterrissage réussi… presque.", "Wouah ! On recommence ?" };
    static readonly string[] LinesChat = {
        "Je fais ma ronde, tout est calme.", "Psst : clic droit pour mes réglages.",
        "Tu peux m'attraper et me lancer, j'adore voler.", "Je surveille la barre des tâches. Rien à signaler.",
        "Si tu bloques sur un truc, clique-moi !", "Tu peux lâcher un fichier sur moi, je m'en occupe."
    };
    static readonly string[] LinesBravo = { "Bravo !", "Parfait, merci de prendre soin de toi.", "Top, je note !" };
    static readonly string[] LinesBack = { "Re ! Tu m'as manqué.", "Ah, te revoilà !", "Oh ! Je dormais pas, hein." };
    static readonly string[] LinesClimb = { "La vue est belle d'ici !", "Je grimpe, je grimpe…", "Personne ne me voit, là ?" };
    static readonly string[] LinesPerch = { "Je m'installe ici un moment.", "Belle fenêtre, je squatte.", "Vue imprenable." };
    static readonly string[] LinesMessy = { "Il y a {0} fichiers en vrac… ça me gratte.", "{0} fichiers qui traînent. Je range ?", "C'est un peu le bazar ({0} fichiers)." };

    readonly Random rnd = new Random();
    readonly System.Windows.Forms.Timer timer;
    readonly List<Reminder> rem;
    readonly SolidBrush bOrange = new SolidBrush(Color.FromArgb(217, 119, 87));
    readonly SolidBrush bEye = new SolidBrush(Color.FromArgb(26, 23, 22));
    readonly SolidBrush bZ = new SolidBrush(Color.FromArgb(140, 150, 170));
    readonly SolidBrush bAlert = new SolidBrush(Color.FromArgb(234, 182, 76));
    readonly SolidBrush bPaper = new SolidBrush(Color.FromArgb(245, 242, 236));
    readonly SolidBrush bLine = new SolidBrush(Color.FromArgb(140, 145, 152));
    readonly SolidBrush bFolder = new SolidBrush(Color.FromArgb(233, 185, 73));
    readonly SolidBrush bFolderDark = new SolidBrush(Color.FromArgb(196, 146, 44));
    readonly SolidBrush bWood = new SolidBrush(Color.FromArgb(150, 100, 60));
    readonly SolidBrush bStraw = new SolidBrush(Color.FromArgb(222, 186, 110));
    readonly SolidBrush bDust = new SolidBrush(Color.FromArgb(170, 170, 170));
    readonly SolidBrush bBlush = new SolidBrush(Color.FromArgb(240, 140, 150));
    readonly SolidBrush bSweat = new SolidBrush(Color.FromArgb(110, 170, 225));

    int S, W, H;
    double x, y, vx, vy, lookX;
    int dir = 1, frame, stTicks = 60, blink, slowTick, slowCount, alertTicks, worriedTicks;
    St st = St.Idle;
    bool mouseDown, dragging, hover, hiddenFs, away, bavard = true, dropHover;
    Point downScreen, grabOffset, prevCursor;
    Bubble bubble;
    DateTime silenceUntil = DateTime.MinValue, nextChat, nextMoodTalk, nextDisk, nextCleanCheck, consentAskAt = DateTime.MinValue;
    Dictionary<string, string> cfg;
    Companion buddy;       // sa personnalité
    string emotion; DateTime emotionUntil;          // ce qu'il ressent en ce moment
    double spin, spinTarget, spinSpeed; bool spinFail; // salto en l'air
    string trickKind, pendingTrick, trickAfterCheer; int trickT;
    DateTime nextProject = DateTime.Now.AddMinutes(8), nextSwallow = DateTime.Now.AddMinutes(2);
    Dictionary<IntPtr, Rectangle> lastWins;
    ScreenReact screen;
    DateTime nextUpdateCheck = DateTime.Now.AddSeconds(90); bool restartPending;
    DateTime hoverSince; double lastX = double.NaN;
    DateTime awaySince;
    int verres, recHour = -1, yawnThen;
    string verresDate = "", nightSaid = "";
    ToolStripMenuItem waterItem, undoItem, diskItem, houseItem;
    bool houseOn = true;

    // Animations de rangement
    int phase, phaseTicks;
    double targetX, dropT;
    Action pending;
    bool carrying, showFolder, tidyBusy;
    // Escalade et fenêtres
    int climbSide, climbHold;
    bool climbCeiling; // il grimpe jusqu'au plafond
    double climbTop;
    IntPtr perchHwnd = IntPtr.Zero;
    bool perched, perchInside;
    int hangT; // descente progressive quand il se suspend
    bool hangBottom, hangMove, droppedFromHang; int hangDir = 1; // sous le bas d'une fenêtre, main après main
    double perchOff;
    // Rangement en direct dans une fenêtre de l'explorateur
    bool working;
    List<PlannedMove> workQueue = new List<PlannedMove>(), workAll = new List<PlannedMove>();
    List<MoveRecord> workDone = new List<MoveRecord>();
    string workBatch;
    // Humeur : « content » quand c'est rangé, « grognon » quand ça traîne
    string mood = "normal";
    int looseCount;
    // Ce que tu fais (code, film, jeu, musique) et ses réactions
    string activity;
    DateTime activityTalkAt = DateTime.MinValue, lastTouch = DateTime.Now, clingCooldown = DateTime.MinValue, pushCooldown = DateTime.Now.AddMinutes(10);
    readonly List<DateTime> hardThrows = new List<DateTime>();
    bool sulkPending;
    bool jealousSulk; string jealousDay; // il boude un instant quand tu parles à une autre IA
    // Aller quelque part (sa maison, l'icône de ton appli, l'horloge, un trésor) puis faire quelque chose
    double walkTarget = double.NaN;
    Action onArrive;
    // Corps vivant : écrasé à l'atterrissage, étiré au décollage, poussière, regards
    double squash;
    int hiccupLeft, hicNext, hicFlash, hicCount; bool hicScared; // le hoquet après avoir avalé une fenêtre
    int bfPhase, bfT, bfStay, bfSide, bfColor; bool bfOnHead; double bfX, bfY, bfCross; DateTime bfNext = DateTime.Now.AddMinutes(25); // le papillon
    readonly List<double[]> soap = new List<double[]>(); int soapT, soapPopped; bool soapWas; string soapDay; // les bulles de savon
    readonly List<double[]> blBits = new List<double[]>(); int blT, blKind, blPhase = -1, blColor, blRecoil; bool blWas; double blC, blR, blRad, blVc, blVr; string blDay; // le ballon
    int snzT, snzWait = -1; // l'éternuement (le papillon sur le nez, la poussière de la poubelle)
    int trpT; DateTime trpNext = DateTime.Now.AddMinutes(20); string trpDay; // il trébuche en marchant
    int tmT; bool tmOpen, tmScared; string tmDay; // il a peur du Gestionnaire des tâches
    int snpT; bool snpOpen; DateTime snpNext; string snpDay; // il prend la pose après une capture d'écran (trop tard)
    int ccT; bool ccOpen; DateTime ccNext; string ccDay; // il compte sur ses pattes quand tu ouvres la Calculatrice
    bool wasAir;
    readonly List<double[]> dust = new List<double[]>(); // colonne, ligne, vitesse, vie
    int lookAroundTicks, undoTicks, stampMarkTicks, copyFlash, scratchTicks, rummageItem;
    double lookAroundX;
    // Ce que fait Claude en ce moment (loupe, marteau, terminal, jumelles)
    string claudeTool;
    DateTime toolUntil = DateTime.MinValue;
    // Tes raccourcis, ta frappe, tes clics
    readonly InputWatch input = new InputWatch();
    Point lastPollCursor;
    bool holdingCopy;
    DateTime copyUntil, saveTalkAt, undoTalkAt, typingTalkAt, clickTalkAt;
    // Corbeille et trésors
    long lastBinItems = -1;
    Treasure treasure;
    DateTime nextTreasure = DateTime.Now.AddMinutes(new Random().Next(10, 25));
    static readonly string[] RummageFinds = { "une peau de banane", "une vieille chaussette", "un papier tout froissé" };
    Point lastCursor;
    double cursorSpeed;
    int pushLeft, pushDir, pushAt = -1;
    HouseForm house;
    int houseLevel = -1;
    // Sessions Claude Code en train de réfléchir (id → début), et avis gardé pendant un plein écran
    readonly Dictionary<string, DateTime> thinking = new Dictionary<string, DateTime>();
    readonly Dictionary<string, DateTime> lastSeen = new Dictionary<string, DateTime>(), stoppedAt = new Dictionary<string, DateTime>();
    string pendingNotice;
    Action pendingNoticeClick;
    readonly SolidBrush bGlass = new SolidBrush(Color.FromArgb(30, 30, 34));
    readonly SolidBrush bShine = new SolidBrush(Color.FromArgb(230, 230, 240));
    readonly SolidBrush bHeadset = new SolidBrush(Color.FromArgb(55, 58, 66));
    readonly SolidBrush bPopRed = new SolidBrush(Color.FromArgb(210, 50, 50));
    readonly SolidBrush bPop = new SolidBrush(Color.FromArgb(255, 240, 190));
    readonly SolidBrush bBook = new SolidBrush(Color.FromArgb(70, 110, 170));
    readonly SolidBrush bCloud = new SolidBrush(Color.FromArgb(90, 90, 100));
    readonly SolidBrush[] bBalls = { new SolidBrush(Color.FromArgb(230, 80, 80)), new SolidBrush(Color.FromArgb(80, 150, 230)), new SolidBrush(Color.FromArgb(240, 200, 60)) };
    readonly SolidBrush[] bRgb = { new SolidBrush(Color.FromArgb(255, 60, 90)), new SolidBrush(Color.FromArgb(60, 220, 120)), new SolidBrush(Color.FromArgb(70, 140, 255)) };

    public Pet()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;
        DoubleBuffered = true;
        AllowDrop = true;
        Text = "Petit Claude";

        float dpi;
        using (var g = CreateGraphics()) dpi = g.DpiX;
        S = Math.Max(3, (int)Math.Round(4 * dpi / 96.0));
        W = (11 + 2 * Side) * S; H = 12 * S;
        ClientSize = new Size(W, H);

        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        x = wa.Left + wa.Width * 0.75; y = wa.Bottom - H;
        Location = new Point((int)x, (int)y);

        rem = new List<Reminder> {
            new Reminder("eau", "Boire de l'eau", 45, new[] {
                "Hop, un verre d'eau !", "Petite gorgée ? Ton cerveau te dira merci.", "C'est l'heure de l'hydratation !" }),
            new Reminder("yeux", "Reposer les yeux", 30, new[] {
                "Regarde au loin pendant 20 secondes. Tes yeux te diront merci.", "Pause écran : fixe un point loin de toi quelques secondes.", "Cligne des yeux 10 fois, ça les hydrate !" }),
            new Reminder("bouger", "Bouger", 60, new[] {
                "Lève-toi et étire-toi une minute !", "Petit tour de la pièce ? Je garde l'écran.", "Debout ! Tes jambes s'ennuient." }),
            new Reminder("posture", "Posture", 80, new[] {
                "Dos droit, épaules relâchées.", "Vérification posture : tu es avachi ? Moi aussi un peu.", "Décrispe la mâchoire et baisse les épaules." })
        };
        LoadCfg();
        buddy = new Companion(cfg, rnd);
        InitMusique();
        BuildMenu();
        Store.Added += AfterExpense;
        PetHooks.TidyNow = TidyNow;
        PetHooks.ChooseFolder = ChooseFolder;
        PetHooks.ClaudeEvent = OnClaudeEvent;
        input.Save = OnSave;
        input.Undo = OnUndo;
        input.Copy = OnCopy;
        input.Paste = OnPaste;
        PetHooks.Sweep = () => { if (OnFloor()) SetState(St.Sweep, 220); };
        PetHooks.Recycled = (n, freed) =>
        {
            worriedTicks = 150;
            Say("À la corbeille : " + n + " fichier" + (n > 1 ? "s" : "") + ", " + FormatSize(freed) + " libérés.\nTu peux encore les récupérer dans la corbeille.", 8, null, null);
        };

        MouseDown += OnDown;
        MouseMove += OnMove;
        MouseUp += OnUp;
        MouseEnter += (s, e) => { hover = true; hoverSince = DateTime.Now; lastTouch = DateTime.Now; };
        lastCursor = Cursor.Position;
        house = new HouseForm(S, OnHouseClick);
        house.Place();
        house.Count = Rangement.TotalTidied();
        houseLevel = house.Level;
        LoadTreasures();
        screen = new ScreenReact(rnd);
        string adopt;
        cfg.TryGetValue("adoption", out adopt);
        Life.Memory("rencontre", "🐣", "Le jour où on s'est rencontrés", "Tu m'as lancé pour la première fois. J'ai tout de suite su qu'on allait bien s'entendre.", adopt ?? DateTime.Today.ToString("yyyy-MM-dd"));
        RefreshProject();
        PetHooks.NoteAdded = t =>
        {
            Feel("content", 5);
            Say(Pick(new[] { "C'est noté. Je m'en souviendrai, promis.", "Merci de me l'avoir confié. Je garde ça précieusement.", "Compris ! Je t'en reparlerai." }), 5, null, null);
            Life.Event("Tu m'as confié quelque chose. Je garde ça précieusement.");
            Life.Memory("confidence", "🤫", "Ta première confidence", "Tu m'as fait assez confiance pour me raconter quelque chose.");
        };
        var houseMenu = new ContextMenuStrip();
        houseMenu.Items.Add("Ma maison…", null, (s, e) => OnHouseClick());
        houseMenu.Items.Add("Masquer la maison", null, (s, e) => SetHouse(false));
        house.ContextMenuStrip = houseMenu;
        Shown += (s, e) => { if (houseOn) house.Show(); };
        // Démo : PETITCLAUDE_DEMO=Juggle (ou Read, YoYo, Pushups, Sulk…) pour voir une pose
        St demo;
        if (Enum.TryParse(Environment.GetEnvironmentVariable("PETITCLAUDE_DEMO") ?? "", true, out demo))
            Shown += (s, e) => SetState(demo, int.MaxValue);
        // Démo : PETITCLAUDE_OUTIL=loupe, marteau, terminal ou jumelles pour voir l'outil de Claude
        string demoTool = Environment.GetEnvironmentVariable("PETITCLAUDE_OUTIL");
        if (demoTool != null) Shown += (s, e) => { thinking["demo"] = DateTime.Now; claudeTool = demoTool; toolUntil = DateTime.MaxValue; };
        // Démo : PETITCLAUDE_BULLE=Parle, Pense ou Enerve pour voir un style de bulle
        BubbleKind demoBubble;
        if (Enum.TryParse(Environment.GetEnvironmentVariable("PETITCLAUDE_BULLE") ?? "", true, out demoBubble))
            Shown += (s, e) => BeginInvoke(new Action(() => Say(demoBubble == BubbleKind.Pense ? "Hmm… et si je rangeais ce bureau ?" : demoBubble == BubbleKind.Enerve ? "Hé ! Tu me lances trop fort !" : "Claude a fini de répondre !", 60, demoBubble == BubbleKind.Parle ? "Clique pour y retourner" : null, null, demoBubble)));
        MouseLeave += (s, e) => hover = false;
        DragEnter += (s, e) =>
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Effect = DragDropEffects.Copy;
            dropHover = true;
        };
        DragLeave += (s, e) => dropHover = false;
        DragDrop += OnDrop;

        var now = DateTime.Now;
        nextChat = now.AddMinutes(rnd.Next(15, 30));
        nextMoodTalk = now.AddMinutes(rnd.Next(10, 20));
        nextDisk = now.AddMinutes(2);
        nextCleanCheck = now.AddMinutes(10);
        timer = new System.Windows.Forms.Timer { Interval = 30 };
        timer.Tick += Tick;
        timer.Start();
        Load += (s, e) => { LocalServer.Start(this); Store.Tick(); };
        if (Program.OpenExpenses) Shown += (s, e) => OpenExpenses(null);
        string fresh;
        if (cfg.TryGetValue("majNouvelle", out fresh) && fresh == "1")
        {
            cfg.Remove("majNouvelle"); Settings.Save(cfg);
            Shown += (s, e) =>
            {
                string what = Maj.LastImprovement();
                Feel("fier", 12);
                Life.Event("Je me suis mis à jour" + (what != null ? " : " + what : "."));
                Say("Je me suis amélioré !" + (what != null ? "\nNouveau : " + what : ""), 12, "Clique pour voir toutes mes améliorations",
                    () => { try { System.Diagnostics.Process.Start(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.ExecutablePath), "AMELIORATIONS.md")); } catch { } });
            };
        }
        else
        Shown += (s, e) => Say("Coucou ! Je suis ton petit Claude.\nClique-moi pour ouvrir Claude, clic droit pour tes dépenses, tes fichiers et mes réglages.", 10, null, null);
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

    // ---------- Réglages ----------
    void LoadCfg()
    {
        cfg = Settings.Load();
        foreach (var r in rem)
        {
            string v;
            if (cfg.TryGetValue(r.Key, out v)) r.On = v != "0";
        }
        string b;
        if (cfg.TryGetValue("bavard", out b)) bavard = b != "0";
        if (cfg.TryGetValue("maj", out b)) Maj.On = b != "0";
        LoadMacCfg();
        if (cfg.TryGetValue("maison", out b)) houseOn = b != "0";
        if (cfg.TryGetValue("bips", out b)) Beeps.On = b != "0";
        cfg.TryGetValue("verresDate", out verresDate);
        string n;
        if (cfg.TryGetValue("verres", out n)) int.TryParse(n, out verres);
        if (verresDate != Today()) { verresDate = Today(); verres = 0; }
    }

    void SaveCfg()
    {
        foreach (var r in rem) cfg[r.Key] = r.On ? "1" : "0";
        cfg["bavard"] = bavard ? "1" : "0";
        cfg["maj"] = Maj.On ? "1" : "0";
        SaveMacCfg();
        cfg["maison"] = houseOn ? "1" : "0";
        cfg["bips"] = Beeps.On ? "1" : "0";
        cfg["verresDate"] = verresDate;
        cfg["verres"] = verres.ToString();
        Settings.Save(cfg);
    }

    static string Today() { return DateTime.Now.ToString("yyyy-MM-dd"); }

    static string FormatSize(long bytes)
    {
        if (bytes >= 1e9) return (bytes / 1e9).ToString("0.0") + " Go";
        if (bytes >= 1e6) return (bytes / 1e6).ToString("0") + " Mo";
        return Math.Max(1, bytes / 1000) + " Ko";
    }

    bool IsAutostart()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
            return k != null && k.GetValue("PetitClaude") != null;
    }

    void SetAutostart(bool on)
    {
        try
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue("PetitClaude", "\"" + Application.ExecutablePath + "\"");
                else k.DeleteValue("PetitClaude", false);
            }
            Say(on ? "Je serai là à chaque démarrage de Windows !" : "D'accord, je ne me lancerai plus tout seul.", 4, null, null);
        }
        catch (Exception ex) { Say("Impossible de changer le démarrage : " + ex.Message, 6, null, null); }
    }

    ToolStripMenuItem Check(string text, bool on, Action<bool> changed)
    {
        var it = new ToolStripMenuItem(text) { Checked = on, CheckOnClick = true };
        it.CheckedChanged += (s, e) => changed(it.Checked);
        return it;
    }

    void BuildMenu()
    {
        // L'essentiel en haut ; tout le reste rangé dans « Lui » et « Réglages »
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Ouvrir Claude", null, (s, e) => OpenClaude()) { Font = new Font(menu.Font, FontStyle.Bold) });
        var chat = new ToolStripMenuItem("Discuter avec mes amis…", null, (s, e) => OpenChat(null));
        menu.Items.Add(chat);
        menu.Items.Add(new ToolStripSeparator());

        var money = new ToolStripMenuItem("Mes dépenses");
        money.DropDownItems.Add("Ajouter une dépense…", null, (s, e) => OpenExpenses("ajouter"));
        money.DropDownItems.Add("Mes dépenses et budget", null, (s, e) => OpenExpenses(null));
        menu.Items.Add(money);

        var files = new ToolStripMenuItem("Mes fichiers");
        files.DropDownItems.Add("Chercher un fichier…", null, (s, e) => OpenFiles("chercher"));
        files.DropDownItems.Add("Ranger maintenant", null, (s, e) => TidyNow());
        files.DropDownItems.Add("Ranger un dossier…", null, (s, e) => ChooseFolder());
        undoItem = new ToolStripMenuItem("Annuler le dernier rangement");
        undoItem.Click += (s, e) => UndoLast();
        files.DropDownItems.Add(undoItem);
        files.DropDownItems.Add("Faire le ménage (doublons, vieux fichiers)…", null, (s, e) => OpenFiles("nettoyage"));
        files.DropDownItems.Add("Historique des rangements", null, (s, e) => OpenFiles("historique"));
        files.DropDownItems.Add(new ToolStripSeparator());
        files.DropDownItems.Add(Check("Ranger les Téléchargements", Rangement.Prefs.downloads, v => { Rangement.Prefs.downloads = v; Rangement.SavePrefs(); }));
        files.DropDownItems.Add(Check("Ranger le Bureau (dans « Bureau rangé »)", Rangement.Prefs.desktop, v => { Rangement.Prefs.desktop = v; Rangement.SavePrefs(); }));
        files.DropDownItems.Add(Check("Renommer captures et « Sans titre »", Rangement.Prefs.rename, v => { Rangement.Prefs.rename = v; Rangement.SavePrefs(); }));
        files.DropDownItems.Add(new ToolStripSeparator());
        diskItem = new ToolStripMenuItem("Espace disque…");
        diskItem.Click += (s, e) => OpenFiles("disque");
        files.DropDownItems.Add(diskItem);
        menu.Items.Add(files);

        waterItem = new ToolStripMenuItem("J'ai bu un verre d'eau");
        waterItem.Click += (s, e) => Drink();
        menu.Items.Add(waterItem);
        menu.Items.Add(new ToolStripSeparator());

        // ----- Lui : sa vie, ses amis, son look -----
        var lui = new ToolStripMenuItem("Lui");
        lui.DropDownItems.Add("Son carnet : journal et souvenirs", null, (s, e) => { if (LocalServer.Open("/journal", null)) Hop(); });
        lui.DropDownItems.Add("Lui confier quelque chose…", null, (s, e) => AskNote());
        lui.DropDownItems.Add("Raconte-moi ma journée", null, (s, e) => Say(buddy.DaySummary(DateTime.Now), 15, null, null));
        lui.DropDownItems.Add(new ToolStripSeparator());
        var who = new ToolStripMenuItem("Sa personnalité");
        who.DropDownItems.Add("Comment je t'appelle ?", null, (s, e) => AskName());
        who.DropDownItems.Add(new ToolStripSeparator());
        var nice = new ToolStripMenuItem("Gentil") { Checked = !buddy.Taquin };
        var teasing = new ToolStripMenuItem("Taquin") { Checked = buddy.Taquin };
        nice.Click += (s, e) => { buddy.Taquin = false; nice.Checked = true; teasing.Checked = false; Say("D'accord, je serai tout doux.", 4, null, null); };
        teasing.Click += (s, e) => { buddy.Taquin = true; teasing.Checked = true; nice.Checked = false; Say("Hé hé. Tu vas voir ce que tu vas voir.", 4, null, null); };
        who.DropDownItems.Add(nice);
        who.DropDownItems.Add(teasing);
        lui.DropDownItems.Add(who);

        // ----- Réglages -----
        var reg = new ToolStripMenuItem("Réglages");
        var sil = new ToolStripMenuItem("Silence pendant 1 h");
        sil.Click += (s, e) => { silenceUntil = DateTime.Now.AddHours(1); Say("D'accord, je me tais pendant une heure.", 4, null, null); };
        reg.DropDownItems.Add(sil);
        reg.DropDownItems.Add(Check("Bavard", bavard, v => { bavard = v; SaveCfg(); }));
        reg.DropDownItems.Add(Check("Petits bips quand il parle", Beeps.On, v => { Beeps.On = v; SaveCfg(); }));
        var remMenu = new ToolStripMenuItem("Rappels");
        foreach (var r in rem)
        {
            var rr = r;
            remMenu.DropDownItems.Add(Check(r.Label + " (toutes les " + r.Minutes + " min)", r.On, v =>
            {
                rr.On = v;
                if (v) rr.Next = DateTime.Now.AddMinutes(rr.Minutes);
                SaveCfg();
            }));
        }
        reg.DropDownItems.Add(remMenu);
        reg.DropDownItems.Add(new ToolStripSeparator());
        houseItem = Check("Afficher sa maison", houseOn, SetHouse);
        reg.DropDownItems.Add(houseItem);
        AddMacMenu(lui.DropDownItems, reg.DropDownItems);
        reg.DropDownItems.Add(new ToolStripSeparator());
        var majMenu = new ToolStripMenuItem("Mises à jour");
        majMenu.DropDownItems.Add(Check("Me mettre à jour tout seul", Maj.On, v => { Maj.On = v; SaveCfg(); }));
        majMenu.DropDownItems.Add("Chercher une mise à jour maintenant", null, (s, e) => { Say("Je regarde s'il y a du nouveau…", 3, null, null, BubbleKind.Pense); Maj.Check(this, true, OnUpdate); });
        majMenu.DropDownItems.Add("Voir mes améliorations", null, (s, e) => { try { System.Diagnostics.Process.Start(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.ExecutablePath), "AMELIORATIONS.md")); } catch { } });
        reg.DropDownItems.Add(majMenu);
        reg.DropDownItems.Add(Check("Lancer au démarrage de Windows", IsAutostart(), SetAutostart));
        menu.Items.Add(lui);
        menu.Items.Add(reg);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Au revoir (quitter)", null, (s, e) => Application.Exit());
        menu.Opening += (s, e) =>
        {
            if (verresDate != Today()) { verresDate = Today(); verres = 0; }
            waterItem.Text = "J'ai bu un verre d'eau (" + verres + " aujourd'hui)";
            undoItem.Enabled = Rangement.LastBatch() != null;
            // « Discuter avec Tym » s'il n'y a qu'un ami ; caché s'il n'y en a pas
            var amis = Visits.Friends;
            chat.Visible = Visits.On && amis.Count > 0;
            chat.Text = amis.Count == 1 ? "Discuter avec " + amis[0].Nom + (amis[0].EnLigne ? "" : " (absent)") + "…" : "Discuter avec mes amis…";
            try
            {
                double free;
                bool low = Rangement.DiskLow(out free);
                diskItem.Text = "Disque : " + free.ToString("0") + " Go libres" + (low ? " (presque plein)" : "");
            }
            catch { diskItem.Text = "Espace disque…"; }
        };
        ContextMenuStrip = menu;
    }

    // ---------- Actions ----------
    void AskNote()
    {
        string n = Microsoft.VisualBasic.Interaction.InputBox("Qu'est-ce que tu veux me confier ?\nJe m'en souviendrai et je t'en reparlerai un prochain jour.", "Petit Claude", "");
        if (n == null || n.Trim().Length == 0) return;
        var note = Life.AddNote(n);
        if (note != null && PetHooks.NoteAdded != null) PetHooks.NoteAdded(note.text);
    }

    // ---------- Mise à jour automatique ----------
    void OnUpdate(string msg, bool restart)
    {
        if (restart) { restartPending = true; return; }
        if (msg != null) Say(msg, 6, null, null, BubbleKind.Pense);
    }

    void RestartNow()
    {
        restartPending = false;
        cfg["majNouvelle"] = "1";
        SaveCfg();
        Settings.Save(cfg);
        Say("Une nouvelle version de moi est prête… je reviens tout de suite !", 3, null, null);
        var t = new System.Windows.Forms.Timer { Interval = 2500 };
        t.Tick += (o, e) => { t.Stop(); Maj.Apply(); };
        t.Start();
    }

    // ---------- Ses émotions ----------
    void Feel(string e, int seconds)
    {
        emotion = e;
        emotionUntil = DateTime.Now.AddSeconds(seconds);
    }
    string EmotionNow() { return emotion != null && DateTime.Now < emotionUntil ? emotion : null; }
    double WalkMul()
    {
        string e = EmotionNow();
        return e == "triste" ? 0.55 : e == "excite" ? 1.5 : e == "peur" ? 1.8 : e == "bof" ? 0.8 : 1;
    }

    void DrawEmotion(Graphics g, int ox, int oy, string emo, double look)
    {
        foreach (int ec in new[] { 3, 7 })
        {
            double c = ec + look;
            switch (emo)
            {
                case "fier":
                case "content": // yeux en croissants, heureux
                    Px(g, bEye, ox, oy, ec - 0.2, 1.7, 0.5, 0.5); Px(g, bEye, ox, oy, ec + 0.25, 1.25, 0.5, 0.5); Px(g, bEye, ox, oy, ec + 0.7, 1.7, 0.5, 0.5);
                    break;
                case "excite": // grands yeux brillants
                    Px(g, bEye, ox, oy, c - 0.1, 0.7, 1.2, 2.2); Px(g, bShine, ox, oy, c + 0.2, 0.9, 0.4, 0.4);
                    break;
                case "vexe": // yeux plissés, sourcils froncés
                    Px(g, bEye, ox, oy, c, 1.5, 1, 1.1);
                    break;
                case "triste": // yeux tombants
                    Px(g, bEye, ox, oy, c, 1.9, 1, 0.9);
                    break;
                case "peur": // yeux écarquillés
                    Px(g, bShine, ox, oy, ec - 0.3, 0.5, 1.6, 2.4); Px(g, bEye, ox, oy, ec + 0.2 + look * 0.3, 1.1, 0.7, 1.0);
                    break;
                default: // bof : paupières mi-closes
                    Px(g, bEye, ox, oy, c, 1.8, 1, 0.5);
                    break;
            }
        }
        switch (emo)
        {
            case "fier":
                Px(g, bBlush, ox, oy, 2.2, 3.2, 0.9, 0.5); Px(g, bBlush, ox, oy, 7.9, 3.2, 0.9, 0.5);
                if (frame % 24 < 12) { Px(g, bAlert, ox, oy, 10.4, -1.4, 0.5, 0.5); Px(g, bAlert, ox, oy, -0.6, -0.8, 0.4, 0.4); }
                break;
            case "content":
                Px(g, bBlush, ox, oy, 2.2, 3.2, 0.9, 0.5); Px(g, bBlush, ox, oy, 7.9, 3.2, 0.9, 0.5);
                break;
            case "excite":
                if (frame % 10 < 5) { Px(g, bAlert, ox, oy, -0.9, 0.2, 0.5, 0.5); Px(g, bAlert, ox, oy, 11.3, -0.5, 0.5, 0.5); }
                else { Px(g, bAlert, ox, oy, -0.5, -1.0, 0.4, 0.4); Px(g, bAlert, ox, oy, 11.0, 0.6, 0.4, 0.4); }
                break;
            case "vexe":
                Px(g, bEye, ox, oy, 2.6, 0.55, 0.8, 0.4); Px(g, bEye, ox, oy, 3.3, 0.85, 0.8, 0.4);
                Px(g, bEye, ox, oy, 6.9, 0.85, 0.8, 0.4); Px(g, bEye, ox, oy, 7.6, 0.55, 0.8, 0.4);
                Px(g, bBlush, ox, oy, 2.0, 3.0, 1.2, 0.7); Px(g, bBlush, ox, oy, 7.8, 3.0, 1.2, 0.7);
                break;
            case "triste":
                Px(g, bEye, ox, oy, 2.5, 1.2, 0.8, 0.35); Px(g, bEye, ox, oy, 3.2, 0.9, 0.8, 0.35);
                Px(g, bEye, ox, oy, 6.9, 0.9, 0.8, 0.35); Px(g, bEye, ox, oy, 7.6, 1.2, 0.8, 0.35);
                Px(g, bSweat, ox, oy, 3.3, 2.9 + (frame % 30) / 15.0, 0.4, 0.6);
                break;
            case "peur":
                Px(g, bSweat, ox, oy, 9.2, 0.3, 0.6, 0.9);
                break;
            case "bof":
                Px(g, bEye, ox, oy, 4.6, 3.7, 1.8, 0.3);
                break;
        }
    }

    // ---------- Ce qu'il apprend ----------
    void GainXp(int n)
    {
        string k = Life.AddXp(n);
        if (k != null) pendingTrick = k;
    }

    // Salto, roue, marcher sur les mains, moonwalk, double salto (ou un essai raté)
    void DoTrick(string kind, bool fail)
    {
        if (!OnFloor() || dragging) return;
        if (kind == "salto" || kind == "double" || fail)
        {
            SetState(St.Jump, 0);
            bool dbl = kind == "double" && !fail;
            vy = -S * (dbl ? 3.4 : 2.8);
            vx = dir * S * 0.2;
            spin = 0;
            spinTarget = fail ? 200 : dbl ? 720 : 360;
            spinSpeed = dbl ? 24 : 15;
            spinFail = fail;
        }
        else
        {
            trickKind = kind; trickT = 0;
            SetState(St.Trick, kind == "roue" ? 40 : kind == "mains" ? 150 : 120);
        }
        GainXp(1);
    }

    void EndSpin()
    {
        if (spinTarget <= 0) return;
        bool failed = spinFail;
        spin = 0; spinTarget = 0; spinFail = false;
        if (!failed) return;
        squash = 1;
        Feel("vexe", 3);
        if (bavard && !BubbleBusy && rnd.Next(2) == 0) Say(Pick(new[] { "Raté… je m'entraîne !", "Presque ! La prochaine fois.", "Aïe. On n'a rien vu, d'accord ?" }), 3, null, null);
    }

    // Il glisse du bord (au début, il est encore maladroit)
    void Slip()
    {
        LeavePerch(false);
        vx = dir * S * 0.3;
        Feel("vexe", 3);
        GainXp(1);
        if (bavard && !BubbleBusy && rnd.Next(2) == 0) Say(Pick(new[] { "Oups ! J'ai glissé.", "Ouh là, raté !", "Je n'ai pas encore le coup de main." }), 2, null, null);
    }

    // ---------- Son petit projet ----------
    void RefreshProject()
    {
        var p = Life.Project;
        string last = Life.LastDone;
        if (p.progress == 0 && last != null) house.SetProject(last, 100);
        else house.SetProject(p.kind, p.progress);
    }

    void FinishBuild()
    {
        var before = Life.Project;
        string name = Life.ProjectName(before.kind);
        if (Life.WorkOnProject(rnd.Next(7, 15)))
        {
            house.SetProject(before.kind, 100);
            Feel("fier", 12);
            Life.Memory("projet_" + before.kind + "_" + DateTime.Today.ToString("yyyyMMdd"), "🛠️", "J'ai fini " + name, "Je l'ai construit tout seul, à côté de ma maison.");
            Life.Event("J'ai fini " + name + " !");
            SetState(St.Cheer, 40);
            Say("J'ai fini " + name + " ! Viens voir à côté de ma maison.", 8, null, null);
            return;
        }
        var now = Life.Project;
        house.SetProject(now.kind, now.progress);
        Feel("content", 4);
        if (now.progress <= 15) Life.Event("J'ai commencé " + name + " à côté de ma maison.");
        SetState(St.Idle, 40);
    }

    // ---------- Ce qui se passe à l'écran ----------
    void WatchScreen(DateTime now)
    {
        IntPtr fg = Win.GetForegroundWindow();
        var wins = Windows2.Visible();
        var me = new Rectangle((int)x + Side * S, (int)y, 11 * S, H);
        if (lastWins != null)
        {
            // Une fenêtre vient d'être fermée : parfois il devient géant et il l'avale
            foreach (var kv in lastWins)
            {
                if (wins.ContainsKey(kv.Key) || Windows2.IsWindow(kv.Key)) continue;
                var r = kv.Value;
                if (now >= nextSwallow && !Busy() && r.Width >= 75 * S && r.Height >= 50 * S && rnd.Next(3) == 0)
                {
                    nextSwallow = now.AddMinutes(rnd.Next(5, 12));
                    Swallow(r);
                    break;
                }
            }
            // Tu traînes une fenêtre sur lui : il a peur et s'écarte
            Rectangle before, after;
            if (fg != perchHwnd && lastWins.TryGetValue(fg, out before) && wins.TryGetValue(fg, out after) && before.Size == after.Size
                && Math.Abs(after.X - before.X) + Math.Abs(after.Y - before.Y) > 40 * S / 4)
            {
                var near = Rectangle.Inflate(me, 4 * S, 4 * S);
                if (after.IntersectsWith(near) && !before.IntersectsWith(near))
                {
                    Feel("peur", 3);
                    if (OnFloor() && !Busy())
                    {
                        st = St.Jump; vy = -S * 2.2;
                        vx = (me.X + me.Width / 2 < after.X + after.Width / 2 ? -1 : 1) * S * 0.9;
                    }
                    if (bavard && !BubbleBusy && rnd.Next(3) == 0) Say(Pick(new[] { "Hé ! Attention !", "Ouh là, tu m'as fait peur !", "Pas sur moi !" }), 2, null, null, BubbleKind.Enerve);
                }
            }
            // Une nouvelle fenêtre s'ouvre : il tourne la tête vers elle
            Rectangle nw;
            if (fg != IntPtr.Zero && !lastWins.ContainsKey(fg) && wins.TryGetValue(fg, out nw) && (st == St.Idle || st == St.Sit) && OnFloor())
            {
                dir = nw.X + nw.Width / 2 > me.X + me.Width / 2 ? 1 : -1;
                alertTicks = Math.Max(alertTicks, 15);
            }
        }
        lastWins = wins;

        // Ce qui est affiché dans la fenêtre au premier plan : musique, vidéo, fichier, shopping…
        string fgProc = Activity.ForegroundName(), fgCls = Win.ClassOf(fg);
        WatchTaskManager(fgProc, fgCls, now);
        WatchCalc(fgProc, Windows2.Title(fg), now);
        var re = screen.Check(fgProc, Windows2.Title(fg), fgCls, buddy.Taquin, now);
        if (re == null) return;
        if (re.Emotion != null) Feel(re.Emotion, 6);
        if (bavard && !BubbleBusy && now >= silenceUntil && !Busy())
        {
            bool shop = re.Click == "depense";
            Say(re.Text, 5, shop ? "Clique pour noter une dépense" : null, shop ? (Action)(() => OpenExpenses("ajouter")) : null, re.Kind);
        }
        if (re.Rival != null) Jealous(re.Rival);
    }

    // Tu parles à une autre IA juste devant lui : il te tourne le dos quelques secondes, petit nuage noir compris
    void Jealous(string rival)
    {
        Life.Memory("jaloux", "😤", "Ma première crise de jalousie", "Tu parlais à " + rival + ", juste devant moi. Je t'ai tourné le dos. Un peu.");
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (jealousDay != today)
        {
            jealousDay = today;
            Life.Event("Je t'ai vu parler à " + rival + ". Je t'ai tourné le dos un petit moment.");
        }
        if (Busy() || hover || bouncy || trpT > 0 || snzT > 0 || hiccupLeft > 0 || bfPhase != 0) return;
        if (st != St.Idle && st != St.Walk && st != St.Sit) return;
        jealousSulk = true;
        SetState(St.Sulk, buddy.Taquin ? 220 : 150); // 5 à 7 secondes, pas plus : il n'est pas rancunier
    }

    // Il devient énorme à la place de la fenêtre fermée, et il l'avale
    void Swallow(Rectangle r)
    {
        Hide();
        if (BubbleBusy) bubble.Hide();
        var giant = new GiantForm(r, BODY, () =>
        {
            if (!hiddenFs) Show();
            Feel("content", 6);
            buddy.Count("fenetres");
            Life.Event("J'ai avalé une fenêtre que tu venais de fermer. Miam.");
            Life.Memory("avale", "😋", "La première fenêtre que j'ai avalée", "Tu l'as fermée, je l'ai mangée. Logique.");
            if (bavard && !BubbleBusy) Say(Pick(new[] { "Miam ! Fenêtre avalée.", "Burp ! Pardon.", "Délicieux, cette fenêtre.", "Une de moins à ranger !" }), 3, null, null);
            if (rnd.Next(2) == 0) StartHiccups(); // une fois sur deux, ça passe mal
        });
        giant.Show();
    }

    void AskName()
    {
        string n = Microsoft.VisualBasic.Interaction.InputBox("Comment veux-tu que je t'appelle ?", "Petit Claude", buddy.Name);
        if (n == null || n.Trim().Length == 0) return;
        buddy.Name = n.Trim().Length > 20 ? n.Trim().Substring(0, 20) : n.Trim();
        Life.Memory("prenom", "📛", "Tu m'as dit ton prénom", "Maintenant je sais que tu t'appelles " + buddy.Name + ".");
        Feel("content", 5);
        Say("Enchanté, " + buddy.Name + " ! Je m'en souviendrai.", 5, null, null);
    }

    string Pick(string[] a) { return a[rnd.Next(a.Length)]; }

    bool BubbleBusy { get { return bubble != null && !bubble.IsDisposed; } }

    void Say(string text, int seconds, string hint, Action onClick, BubbleKind kind = BubbleKind.Parle)
    {
        if (Hiding) return; // caché : il ne dit rien
        if (BubbleBusy) bubble.Close();
        bubble = new Bubble(text, hint, seconds, S, onClick, kind);
        bubble.Follow(this);
        if (BubbleAllowed()) bubble.Show();
        if (!hiddenFs) Beeps.Talk(2 + text.Length / 25); // il « parle » en petits bips
    }

    // Sa bulle ne se montre que quand il marche sur la barre des tâches (ou travaille dans une fenêtre)
    bool BubbleAllowed()
    {
        if (hiddenFs || dragging) return false;
        if (st == St.Jump || st == St.Fall || st == St.Cling || st == St.Climb || st == St.Ceiling || Hiding) return false;
        return !perched || (perchInside && working);
    }

    // Pour un message important : il redescend sur la barre des tâches pour qu'on voie sa bulle
    void ComeDown()
    {
        if (working) return;
        if (perched) LeavePerch(false);
        else if (st == St.Climb || st == St.Cling || st == St.Ceiling) { st = St.Fall; vx = 0; vy = 0; } // il lâche le mur ou le plafond
    }

    void OpenClaude()
    {
        try
        {
            Process.Start("explorer.exe", "shell:AppsFolder\\" + ClaudeAppId);
            Say(Pick(LinesOpen), 3, null, null);
            Hop();
        }
        catch (Exception ex) { Say("Je n'arrive pas à ouvrir Claude : " + ex.Message, 6, null, null); }
    }

    void Drink()
    {
        stats.Add("eau");
        if (verresDate != Today()) { verresDate = Today(); verres = 0; }
        verres++;
        SaveCfg();
        buddy.Touch(1);
        Say(verres == 1 ? "Premier verre de la journée, bravo !" : "Bravo ! Ça fait " + verres + " verres aujourd'hui.", 4, null, null);
        Hop();
    }

    void OpenExpenses(string view)
    {
        if (LocalServer.Open(view)) Hop();
        else Say("Je n'arrive pas à ouvrir tes dépenses. Relance-moi et réessaie.", 6, null, null);
    }

    void OpenFiles(string view)
    {
        if (LocalServer.Open("/fichiers", view)) Hop();
        else Say("Je n'arrive pas à ouvrir la page des fichiers. Relance-moi et réessaie.", 6, null, null);
    }

    // Commentaire du petit Claude après chaque dépense, avec alertes de budget
    void AfterExpense(Expense e)
    {
        DateTime now = DateTime.Today;
        string catName = Store.CatName(e.cat);
        string msg = e.rec != null
            ? "Prélèvement du mois : " + e.note + ", " + Store.Money(e.amount) + "."
            : "Noté : " + Store.Money(e.amount) + " en " + catName + ".";
        if (e.Day.Year != now.Year || e.Day.Month != now.Month)
        {
            Say(msg + "\nRangé dans " + Store.MonthName(e.Day.Year, e.Day.Month) + ".", 5, null, null);
            return;
        }
        decimal spent = Store.Spent(now.Year, now.Month, null), b = Store.BudgetTotal;
        bool alert = false;
        if (b > 0)
        {
            decimal left = b - spent;
            if (left < 0) { msg += "\nAïe, budget du mois dépassé de " + Store.Money(-left) + "."; alert = true; }
            else
            {
                msg += "\nIl te reste " + Store.Money(left) + " ce mois-ci.";
                if (spent >= b * 0.8m && spent - e.amount < b * 0.8m) { msg += "\nAttention, tu as passé 80 % de ton budget."; alert = true; }
            }
        }
        decimal cb = Store.CatBudget(e.cat);
        if (cb > 0)
        {
            decimal cs = Store.Spent(now.Year, now.Month, e.cat);
            if (cs > cb) { msg += "\nBudget " + catName + " dépassé (" + Store.Money(cs) + " sur " + Store.Money(cb) + ")."; alert = true; }
            else if (cs >= cb * 0.8m) msg += "\n" + Math.Round(cs / cb * 100) + " % du budget " + catName + " utilisé.";
        }
        Say(msg, alert ? 10 : 6, null, null, alert ? BubbleKind.Enerve : BubbleKind.Parle);
        if (alert) { alertTicks = 90; worriedTicks = 90; } else Hop();
    }

    // ---------- Rangement ----------
    // Lance l'animation (porter ou manger), puis fait vraiment le rangement au bon moment
    void Animate(Action doIt, bool eat)
    {
        if (hiddenFs || away || dragging || !OnFloor()) { doIt(); return; }
        FlushPending();
        pending = doIt;
        phase = 0;
        if (eat) { SetState(St.Eat, int.MaxValue); phaseTicks = 25; }
        else
        {
            SetState(St.Carry, int.MaxValue);
            Rectangle wa = CurrentArea();
            targetX = x + (rnd.Next(2) == 0 ? -1 : 1) * (60 + rnd.Next(240)) * S / 4.0;
            targetX = Math.Max(MinX(wa), Math.Min(MaxX(wa), targetX));
            dir = targetX >= x ? 1 : -1;
        }
    }

    void FlushPending()
    {
        if (pending == null) return;
        var p = pending;
        pending = null;
        p();
    }

    void DoMoves(List<PlannedMove> plan)
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            var done = Rangement.Execute(plan);
            BeginInvoke(new Action(() => AfterTidy(plan, done)));
        });
    }

    void AfterTidy(List<PlannedMove> plan, List<MoveRecord> done)
    {
        tidyBusy = false;
        if (done.Count == 0) { Say("Je n'ai rien pu ranger : les fichiers sont peut-être ouverts.", 5, null, null); return; }
        var moved = new HashSet<string>(done.Select(d => d.from), StringComparer.OrdinalIgnoreCase);
        string batch = done[0].batch;
        Say("Rangé : " + Rangement.Summary(plan.Where(p => moved.Contains(p.From))) + ".", 9, "Clique ici pour annuler",
            () => { int n = Rangement.Undo(batch); Say(n + " fichier" + (n > 1 ? "s" : "") + " remis à leur place.", 4, null, null); });
        looseCount = Math.Max(0, looseCount - done.Count);
        UpdateMood();
    }

    // Toutes les minutes : y a-t-il des fichiers à ranger ?
    void AutoTidy(bool forced)
    {
        if (tidyBusy) return;
        tidyBusy = true;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            List<PlannedMove> plan;
            int loose;
            try { plan = Rangement.Plan(); loose = Rangement.LooseCount(); }
            catch (Exception ex) { Settings.Log(ex); plan = new List<PlannedMove>(); loose = 0; }
            BeginInvoke(new Action(() =>
            {
                looseCount = loose;
                UpdateMood();
                if (plan.Count == 0)
                {
                    tidyBusy = false;
                    if (forced) Say(loose > 0 ? "Rien à ranger de mon côté : les fichiers qui restent sont récents, ouverts ou de type inconnu." : "Tout est déjà rangé !", 5, null, null);
                    return;
                }
                if (!Rangement.Prefs.consent && !forced)
                {
                    tidyBusy = false;
                    if (DateTime.Now < consentAskAt || BubbleBusy || hiddenFs) return;
                    consentAskAt = DateTime.Now.AddHours(2);
                    Say("J'ai trouvé " + plan.Count + " fichier" + (plan.Count > 1 ? "s" : "") + " en vrac (Bureau, Téléchargements).\nJe les range par type ?", 25,
                        "Clique ici pour que je range (tu pourras annuler)", TidyNow);
                    return;
                }
                if (forced && !Rangement.Prefs.consent) { Rangement.Prefs.consent = true; Rangement.SavePrefs(); }
                StartWork(plan, forced);
            }));
        });
    }

    void TidyNow() { AutoTidy(true); }

    void UndoLast()
    {
        string b = Rangement.LastBatch();
        if (b == null) return;
        int n = Rangement.Undo(b);
        Say(n + " fichier" + (n > 1 ? "s" : "") + " remis à leur place.", 4, null, null);
    }

    void UpdateMood()
    {
        mood = looseCount > 15 ? "grognon" : looseCount <= 3 ? "content" : "normal";
    }

    // Une fois par semaine : proposer de faire le ménage
    void CleanupSuggestion()
    {
        string last;
        cfg.TryGetValue("nettoyageDit", out last);
        if (last == null) { cfg["nettoyageDit"] = DateTime.Today.AddDays(-4).ToString("yyyy-MM-dd"); Settings.Save(cfg); return; }
        DateTime d;
        if (DateTime.TryParse(last, out d) && (DateTime.Today - d).TotalDays < 7) return;
        if (OnFloor() && !hiddenFs) SetState(St.Sweep, 220);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            List<FileItem> items;
            try { items = Rangement.ScanCleanup(); } catch (Exception ex) { Settings.Log(ex); return; }
            long total = items.Sum(i => i.size);
            BeginInvoke(new Action(() =>
            {
                if (items.Count < 3 || BubbleBusy || hiddenFs) return;
                cfg["nettoyageDit"] = Today();
                Settings.Save(cfg);
                Say("Je peux libérer " + FormatSize(total) + " : " + items.Count + " fichiers inutiles (doublons, vieux installateurs…).\nJe te montre ?", 20,
                    "Clique pour voir (rien n'est supprimé sans ton accord)", () => OpenFiles("nettoyage"));
            }));
        });
    }

    void CheckDisk()
    {
        double free;
        bool low;
        try { low = Rangement.DiskLow(out free); } catch { return; }
        string said;
        cfg.TryGetValue("disqueDit", out said);
        if (!low || said == Today()) return;
        if (BubbleBusy || hiddenFs) { nextDisk = DateTime.Now.AddMinutes(1); return; }
        cfg["disqueDit"] = Today();
        Settings.Save(cfg);
        worriedTicks = 150;
        Say("Ton disque est presque plein : plus que " + free.ToString("0") + " Go libres.", 15, "Clique pour faire de la place", () => OpenFiles("nettoyage"), BubbleKind.Enerve);
    }

    // ---------- Ranger un dossier au choix ----------
    string lastChosen;

    void ChooseFolder()
    {
        if (tidyBusy || working) { Say("Je suis déjà en train de ranger, réessaie dans un instant.", 5, null, null); return; }
        string folder = Win.PickFolder(Handle, lastChosen ?? Rangement.Downloads);
        if (folder != null) TidyFolder(folder);
    }

    void TidyFolder(string folder)
    {
        string why = Rangement.Forbidden(folder);
        if (why != null) { worriedTicks = 90; Say(why, 8, null, null); return; }
        if (tidyBusy || working) { Say("Je suis déjà en train de ranger, réessaie dans un instant.", 5, null, null); return; }
        lastChosen = folder;
        string name = Path.GetFileName(folder.TrimEnd('\\'));
        var plan = Rangement.PlanChosen(folder);
        if (plan.Count == 0) { Say("Rien à ranger dans « " + name + " » : pas de fichier en vrac (ou ils sont tous ouverts).", 6, null, null); return; }
        // On montre ce qui va être créé avant de toucher à quoi que ce soit
        var folders = plan.GroupBy(p => p.Cat).OrderByDescending(g => g.Count()).Select(g => "• " + g.Key + " (" + g.Count() + ")");
        int renamed = plan.Count(p => !string.Equals(Path.GetFileName(p.From), Path.GetFileName(p.To), StringComparison.OrdinalIgnoreCase));
        string msg = "Je range " + plan.Count + " fichier" + (plan.Count > 1 ? "s" : "") + " de « " + name + " » dans ces dossiers :\n\n"
                   + string.Join("\n", folders)
                   + (renamed > 0 ? "\n\nJe renomme aussi " + renamed + " fichier" + (renamed > 1 ? "s" : "") + " au nom peu clair (« Sans titre », captures…)." : "")
                   + "\n\nLes dossiers qui existent déjà ne bougent pas. Tu pourras tout annuler.";
        DialogResult answer;
        // Fenêtre invisible au premier plan pour que la question ne se cache pas derrière les autres
        using (var top = new Form { TopMost = true, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), Size = new Size(1, 1) })
        {
            top.Show();
            top.Activate();
            answer = MessageBox.Show(top, msg, "Petit Claude range « " + name + " »", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        }
        if (answer != DialogResult.Yes) return;
        tidyBusy = true;
        StartWork(plan, true);
    }

    // ---------- Fichiers lâchés sur lui ----------
    void OnDrop(object s, DragEventArgs e)
    {
        dropHover = false;
        var all = e.Data.GetData(DataFormats.FileDrop) as string[];
        if (all == null) return;
        var files = all.Where(File.Exists).ToArray();
        var dirs = all.Where(Directory.Exists).ToArray();
        alertTicks = 30;
        Hop();
        if (files.Length == 0 && dirs.Length == 1)
        {
            // Un dossier lâché sur lui : il le range
            string dir = dirs[0];
            BeginInvoke(new Action(() => TidyFolder(dir)));
            return;
        }
        if (files.Length == 0) { Say("Lâche-moi un seul dossier à la fois, ou des fichiers.", 4, null, null); return; }
        string count = files.Length == 1 ? "ce fichier" : "ces " + files.Length + " fichiers";
        var m = new ContextMenuStrip();
        m.Items.Add(new ToolStripLabel("Que faire de " + count + " ?") { ForeColor = Color.Gray });
        m.Items.Add("Ranger par type", null, (o, a) => Animate(() => DoMoves(Rangement.PlanDropped(files)), false));
        if (Rangement.AllImages(files))
            m.Items.Add(files.Length == 1 ? "Convertir en PDF" : "Assembler en un PDF", null, (o, a) => MakePdf(files));
        m.Items.Add("Envoyer dans mon dossier claude", null, (o, a) => SendToClaude(files));
        m.Items.Add("Annuler", null, (o, a) => { });
        m.Show(Cursor.Position);
    }

    void MakePdf(string[] files)
    {
        Say("Je fabrique le PDF…", 10, null, null);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            string path = null, err = null;
            try { path = Rangement.ImagesToPdf(files); } catch (Exception ex) { Settings.Log(ex); err = ex.Message; }
            BeginInvoke(new Action(() =>
            {
                if (path == null) { worriedTicks = 90; Say("Je n'ai pas réussi le PDF : " + err, 6, null, null); return; }
                alertTicks = 40;
                Say("PDF prêt : " + Path.GetFileName(path), 10, "Clique pour l'afficher", () => Rangement.Reveal(path));
            }));
        });
    }

    void SendToClaude(string[] files)
    {
        var done = Rangement.CopyToClaude(files);
        if (done.Count == 0) { Say("Je n'ai pas pu copier les fichiers.", 5, null, null); return; }
        Animate(() => Say("Copié dans ton dossier claude : " + done.Count + " fichier" + (done.Count > 1 ? "s" : "") + ".", 8,
            "Clique pour l'afficher", () => Rangement.Reveal(done[0])), false);
    }

    // ---------- Déplacements ----------
    void Hop()
    {
        if (dragging || !OnFloor()) return;
        st = St.Jump; vy = -S * 2.3; vx = 0;
    }

    double Ground() { return CurrentArea().Bottom - H; }
    bool OnFloor() { return !perched && st != St.Climb && st != St.Ceiling && !Hiding && y >= Ground() - 1; }
    double MinX(Rectangle wa) { return wa.Left - Side * S; }
    double MaxX(Rectangle wa) { return wa.Right - (11 + Side) * S; }

    Rectangle CurrentArea() { return Screen.FromPoint(new Point((int)x + W / 2, (int)y + H / 2)).WorkingArea; }

    void SetState(St s, int ticks)
    {
        if (s != St.Walk) { walkTarget = double.NaN; onArrive = null; } // un autre projet remplace la promenade
        st = s; stTicks = ticks;
    }

    // Marche jusqu'à un point de la barre des tâches, puis fait quelque chose
    void GoTo(double centerX, Action arrive)
    {
        dir = centerX > x + W / 2.0 ? 1 : -1;
        SetState(St.Walk, 3000);
        walkTarget = centerX;
        onArrive = arrive;
    }

    // Petit nuage de poussière sous ses pattes
    void SpawnDust()
    {
        for (int i = 0; i < 6; i++)
            dust.Add(new[] { 2.5 + rnd.NextDouble() * 6, 7.4, (rnd.NextDouble() - 0.5) * 0.35, 14 + rnd.Next(8) });
    }

    // ---------- Il imite tes raccourcis ----------
    void OnSave()
    {
        if (Busy()) return;
        SetState(St.Stamp, 40);
        if (bavard && DateTime.Now >= saveTalkAt) { saveTalkAt = DateTime.Now.AddMinutes(5); Say("Sauvegardé !", 2, null, null); }
    }

    void OnUndo()
    {
        if (Busy()) return;
        undoTicks = 12;
        if (bavard && DateTime.Now >= undoTalkAt) { undoTalkAt = DateTime.Now.AddMinutes(5); Say("Retour en arrière !", 2, null, null); }
    }

    void OnCopy() { holdingCopy = true; copyUntil = DateTime.Now.AddSeconds(15); }

    void OnPaste()
    {
        if (!holdingCopy || DateTime.Now > copyUntil || Busy()) return;
        holdingCopy = false;
        copyFlash = 40; // la photocopie sort
    }

    // ---------- Ce que fait Claude ----------
    static string ToolProp(string tool)
    {
        if (string.IsNullOrEmpty(tool)) return null;
        string t = tool.ToLowerInvariant();
        if (t == "read" || t == "grep" || t == "glob" || t == "ls" || t.StartsWith("notebookread")) return "loupe";
        if (t == "edit" || t == "write" || t == "multiedit" || t == "notebookedit") return "marteau";
        if (t == "bash" || t == "powershell" || t == "monitor") return "terminal";
        if (t.Contains("web") || t.Contains("browser") || t.Contains("chrome") || t.Contains("navigate")) return "jumelles";
        return null;
    }

    // ---------- Ses endroits préférés ----------
    // S'asseoir au-dessus de l'icône de l'appli que tu utilises
    void SitOnActiveIcon()
    {
        string app = Activity.ForegroundAppName();
        ThreadPool.QueueUserWorkItem(_ =>
        {
            double ix = Taskbar.IconX(app);
            BeginInvoke(new Action(() =>
            {
                if (double.IsNaN(ix) || Busy() || st != St.Idle) return;
                GoTo(ix, () => SetState(St.Sit, rnd.Next(300, 700)));
            }));
        });
    }

    // Une petite sieste contre l'horloge, au bout de la barre des tâches
    void NapByClock()
    {
        Rectangle wa = CurrentArea();
        GoTo(wa.Right - 7 * S, () =>
        {
            GoSleep(rnd.Next(300, 700));
            if (bavard && !BubbleBusy) Say("Petite sieste contre l'horloge…", 3, null, null, BubbleKind.Pense);
        });
    }

    // ---------- Trésors ----------
    void LoadTreasures()
    {
        foreach (var k in Treasure.Kinds)
        {
            string v;
            int n;
            if (cfg.TryGetValue("tresor_" + k, out v) && int.TryParse(v, out n)) house.Treasures[k] = n;
        }
        house.Invalidate();
    }

    void SpawnTreasure()
    {
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        string kind = Treasure.Kinds[rnd.Next(Treasure.Kinds.Length)];
        treasure = new Treasure(S, kind, () => CollectTreasure(true));
        int tx = wa.Left + (int)(wa.Width * (0.2 + 0.7 * rnd.NextDouble()));
        treasure.Location = new Point(tx, wa.Bottom - treasure.Height);
        if (!hiddenFs) treasure.Show();
        // Il le repère et court le chercher
        if (!Busy()) GoTo(treasure.CenterX, () => CollectTreasure(false));
    }

    void CollectTreasure(bool byYou)
    {
        if (treasure == null || treasure.IsDisposed) { treasure = null; return; }
        string kind = treasure.Kind;
        treasure.Close();
        treasure = null;
        int n;
        house.Treasures.TryGetValue(kind, out n);
        house.Treasures[kind] = n + 1;
        cfg["tresor_" + kind] = (n + 1).ToString();
        Settings.Save(cfg);
        house.Invalidate();
        alertTicks = 40;
        if (OnFloor() && !working) SetState(St.Cheer, 30);
        Feel("excite", 6);
        Life.Event("J'ai trouvé " + Treasure.WithArticle(kind) + (byYou ? " (c'est toi qui l'as ramassé)." : " !"));
        Life.Memory("tresor_" + kind, "✨", "Mon premier trésor : " + Treasure.WithArticle(kind), "Je l'ai rangé sur l'étagère de ma maison.");
        Say((byYou ? "Merci ! " : "Oh ! ") + char.ToUpper(Treasure.WithArticle(kind)[0]) + Treasure.WithArticle(kind).Substring(1)
            + " ! Je " + (kind == "trèfle" ? "le" : "la") + " range dans ma maison (" + (n + 1) + ").", 5, null, null);
    }

    // ---------- Sa mémoire : tes horaires, vos anniversaires ----------
    void DailyMemory(DateTime now)
    {
        string today = Today();
        string seen;
        cfg.TryGetValue("jourVu", out seen);
        if (seen == today || now.Hour < 5 || slowCount < 15 || BubbleBusy || hiddenFs) return;
        cfg["jourVu"] = today;

        // Heure d'arrivée comparée à tes habitudes des 2 dernières semaines
        string list;
        cfg.TryGetValue("arrivees", out list);
        var arrivals = (list ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(v => { int m; return int.TryParse(v, out m) ? m : -1; }).Where(m => m >= 0).ToList();
        int minutes = now.Hour * 60 + now.Minute;
        string msg = null;
        if (arrivals.Count >= 4)
        {
            double avg = arrivals.Average();
            if (minutes < avg - 45) msg = "Tu es en avance aujourd'hui !";
            else if (minutes > avg + 60) msg = "Grasse matinée, on dirait !";
        }
        arrivals.Add(minutes);
        cfg["arrivees"] = string.Join(",", arrivals.Skip(Math.Max(0, arrivals.Count - 14)));

        // Le jour de son adoption, et ses anniversaires
        string adopt;
        DateTime ad;
        if (!cfg.TryGetValue("adoption", out adopt) || !DateTime.TryParse(adopt, out ad)) { cfg["adoption"] = today; ad = DateTime.Today; }
        int days = (int)(DateTime.Today - ad.Date).TotalDays;
        if (new[] { 7, 30, 50, 100, 200, 365, 500, 730, 1000 }.Contains(days))
        {
            SetState(St.Cake, 450);
            Life.Memory("anniv" + days, "🎂", days + " jours ensemble", "On a fêté ça avec un gâteau et une bougie.");
            Feel("excite", 15);
            msg = "Ça fait " + days + " jours qu'on est ensemble ! Gâteau !";
        }
        // Son bonjour, avec ce dont il se souvient d'hier
        if (st != St.Cake) { string y = stats.YesterdayLine(); msg = buddy.Greeting(now) + (y != null ? "\n" + y : "") + (msg != null ? "\n" + msg : ""); }
        Settings.Save(cfg);
        if (msg != null) { ComeDown(); Say(msg, 12, null, null); alertTicks = 40; }
    }

    // Les soirs où tu travailles tard, d'affilée
    int LateStreak(DateTime now)
    {
        DateTime logical = now.Hour < 5 ? now.Date.AddDays(-1) : now.Date;
        string list;
        cfg.TryGetValue("tard", out list);
        var days = new HashSet<string>((list ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
        days.Add(logical.ToString("yyyy-MM-dd"));
        cfg["tard"] = string.Join(",", days.OrderBy(d => d).Skip(Math.Max(0, days.Count - 10)));
        Settings.Save(cfg);
        int streak = 0;
        while (days.Contains(logical.AddDays(-streak).ToString("yyyy-MM-dd"))) streak++;
        return streak;
    }

    // Occupé à autre chose : pas d'imitation de raccourcis ni de détour
    bool Busy()
    {
        return dragging || working || hiddenFs || !OnFloor() || st == St.Carry || st == St.Eat || st == St.Sleep || st == St.Yawn
            || st == St.Sulk || st == St.Sweep || st == St.Cake || st == St.Rummage || st == St.Trick || st == St.Build || Hiding || st == St.Ceiling || st == St.Monitor;
    }

    // S'endormir passe toujours par un bâillement
    void GoSleep(int ticks)
    {
        if (st == St.Sleep || st == St.Yawn) return;
        stats.Add("siestes");
        yawnThen = ticks;
        SetState(St.Yawn, 55);
    }

    void NextState()
    {
        if (st == St.Yawn) { SetState(St.Sleep, yawnThen); return; }
        if (thinking.Count >= 2 && OnFloor()) { SetState(St.Monitor, 90); return; } // plusieurs sessions : il les surveille
        if (MusicOn && OnFloor() && rnd.Next(100) < (musicFront ? 80 : 12)) { SetState(St.Dance, rnd.Next(250, 500)); return; } // il danse sur ta musique
        if (st == St.Trick) { trickKind = null; spin = 0; }
        if (st == St.Build) { FinishBuild(); return; }
        // Il vient d'apprendre un tour : il l'annonce, puis il le montre
        if (trickAfterCheer != null && OnFloor()) { var k = trickAfterCheer; trickAfterCheer = null; DoTrick(k, false); return; }
        if (pendingTrick != null && OnFloor() && !dragging)
        {
            var k = pendingTrick; pendingTrick = null;
            string nm = Life.TrickName(k);
            Feel("fier", 14);
            Life.Memory("tour_" + k, "🤸", "J'ai appris " + nm, "À force de sauter et de grimper partout.");
            Life.Event("J'ai appris " + nm + " !");
            ComeDown();
            Say("Regarde ! J'ai appris " + nm + " !", 5, null, null);
            trickAfterCheer = k;
            SetState(St.Cheer, 45);
            return;
        }
        if (st == St.Sulk && jealousSulk)
        {
            // Fin de la petite crise de jalousie : il se retourne, l'air de rien
            jealousSulk = false;
            Feel("bof", 3);
            SetState(St.Idle, 40);
            return;
        }
        if (st == St.Sulk) { Say(Pick(new[] { "Bon… je te pardonne.", "C'est bon, je ne boude plus.", "Allez, on fait la paix ?" }), 4, null, null); SetState(St.Cheer, 20); return; }
        if (alertTicks > 0) { SetState(St.Cheer, 30); return; }
        int h = DateTime.Now.Hour;
        bool night = h >= 23 || h < 6;
        int r = rnd.Next(100);
        if (night && r < 45)
        {
            // Le soir, il rentre dormir à la maison
            if (house.Visible) GoTo(house.CenterX, () => GoSleep(rnd.Next(600, 1500))); else GoSleep(rnd.Next(400, 1200));
            return;
        }
        // Personne ne s'occupe de lui depuis un moment : il s'occupe tout seul
        if ((DateTime.Now - lastTouch).TotalMinutes > 10 && !away && r < 35)
        {
            var bored = new[] { St.Juggle, St.Pushups, St.YoYo, St.Read, St.Bubbles, St.Balloon, St.Plane };
            SetState(bored[rnd.Next(bored.Length)], rnd.Next(250, 450));
            if (bavard && !BubbleBusy && rnd.Next(4) == 0)
                Say(st == St.Juggle ? "Regarde, je jongle !" : st == St.Pushups ? "Une, deux… je garde la forme." : st == St.YoYo ? "Le yo-yo, c'est mon truc." : st == St.Bubbles ? "Des bulles de savon !" : st == St.Balloon ? "Et si je gonflais un ballon ?" : st == St.Plane ? "Je vais plier un avion en papier." : "Je bouquine un peu.", 3, null, null, BubbleKind.Pense);
            return;
        }
        if (r < 14 && (TryPerch() || HopWindow())) { GainXp(1); return; }
        if (r < 26 && HangUnderWindow()) { GainXp(2); return; } // balade suspendu sous une fenêtre
        // Son petit projet, à côté de sa maison (pas trop souvent, et sans rien dire)
        if (DateTime.Now >= nextProject && house.Visible && !night && OnFloor())
        {
            nextProject = DateTime.Now.AddMinutes(rnd.Next(35, 75));
            GoTo(house.ProjectX, () => { dir = 1; SetState(St.Build, rnd.Next(200, 320)); });
            return;
        }
        // Ses endroits préférés, et parfois il fouille la corbeille
        int r2 = rnd.Next(100);
        if (r2 < 6) { SetState(St.Idle, 80); SitOnActiveIcon(); return; }
        if (r2 < 9) { NapByClock(); return; }
        if (r2 < 12 && lastBinItems > 0) { rummageItem = rnd.Next(RummageFinds.Length); SetState(St.Rummage, 170); return; }
        // Ses tours : ceux qu'il sait faire, et ceux qu'il s'entraîne à faire (et rate)
        var learned = Life.Learned;
        if (r2 >= 12 && r2 < 19 && learned.Count > 0) { DoTrick(learned[rnd.Next(learned.Count)], false); return; }
        int miss;
        if (r2 >= 19 && r2 < 23 && Life.NextTrick(out miss) != null && miss <= 20) { DoTrick("salto", true); return; }
        if (r < 66) { dir = rnd.Next(2) == 0 ? -1 : 1; SetState(St.Walk, rnd.Next(120, 420)); }
        else if (r < 78) SetState(St.Idle, rnd.Next(30, 100));
        else if (r < 86) { SetState(St.Jump, 0); vy = -S * 2.4; vx = dir * S * 0.4; GainXp(1); }
        else if (r < 95) SetState(St.Sit, rnd.Next(100, 260));
        else GoSleep(rnd.Next(200, 500));
    }

    void StartClimb(int side, Rectangle wa)
    {
        climbSide = side;
        stats.Add("escalades");
        climbCeiling = rnd.Next(100) < 45;
        climbTop = climbCeiling ? CeilingY(wa) : wa.Top + wa.Height * (0.15 + 0.45 * rnd.NextDouble());
        climbHold = 0;
        SetState(St.Climb, int.MaxValue);
    }

    // S'asseoir sur le haut de la fenêtre au premier plan, ou travailler en bas, dedans
    bool PerchRect(out Win.RECT r)
    {
        r = new Win.RECT();
        IntPtr h = perchHwnd;
        if (h == IntPtr.Zero || !Win.IsWindowVisible(h) || Win.IsIconic(h) || (!perchInside && Win.IsZoomed(h))) return false;
        return Win.VisibleRect(h, out r);
    }

    double PlatformY(Win.RECT r)
    {
        if (perchInside) return r.B - H - 9 * S;
        if (hangBottom) return HangY(r.B); // les mains sur le bas de la fenêtre, le corps qui pend dessous
        double sit = r.T - H + 2 * S;
        if (st != St.Hang) return sit;
        // Suspendu : les mains agrippées au bord, le corps qui pend en dessous
        return sit + (HangY(r.T) - sit) * Math.Min(1, hangT / 12.0);
    }

    // Il se laisse glisser du bord et se suspend par les mains
    void StartHang()
    {
        hangT = hangBottom ? 99 : 0;
        hangMove = rnd.Next(100) < 75;
        hangDir = rnd.Next(2) == 0 ? -1 : 1;
        dir = hangDir;
        SetState(St.Hang, rnd.Next(220, 600));
        buddy.Count("suspensions");
        GainXp(1);
        if (Life.Memory("suspension", "🧗", "Ma première suspension", "Je me suis accroché au bord d'une fenêtre, les pattes dans le vide.")) Feel("fier", 6);
        if (hangBottom) Life.Memory("dessous", "🐒", "Ma première balade sous une fenêtre", "Main après main, comme un petit singe.");
    }

    void UpdateHang(Win.RECT r)
    {
        hangT++;
        // Il avance main après main le long du bord, et fait demi-tour au bout
        if (hangMove && hangT > 14 && !hover)
        {
            double lo = -Side * S + S, hi = (r.R - r.L) - (11 + Side) * S - S;
            perchOff += hangDir * S * 0.12 * speed;
            if (perchOff < lo || perchOff > hi)
            {
                perchOff = Math.Max(lo, Math.Min(hi, perchOff));
                if (rnd.Next(3) == 0) stTicks = 0; else { hangDir = -hangDir; dir = hangDir; }
            }
        }
        if (--stTicks > 0 || hover) return;
        if (!hangBottom && rnd.Next(2) == 0) { hangT = 0; SetState(St.Perch, rnd.Next(200, 500)); } // il se hisse et se rassoit
        else { LeavePerch(false); droppedFromHang = true; } // il lâche tout
    }

    // Il saute s'accrocher sous le bas d'une fenêtre, là où le bord se voit vraiment
    bool HangUnderWindow()
    {
        Rectangle wa = CurrentArea();
        var skip = new[] { Handle, BubbleBusy ? bubble.Handle : IntPtr.Zero, house.Handle };
        var list = WinList.Platforms(26 * S, wa, skip).Where(w =>
        {
            Win.RECT rr;
            return Win.VisibleRect(w, out rr) && rr.B < wa.Bottom - 12 * S && rr.B > wa.Top + 3 * H && rr.B - rr.T > 6 * H;
        }).ToList();
        if (list.Count == 0) return false;
        IntPtr h = list[rnd.Next(list.Count)];
        Win.RECT r;
        if (!Win.VisibleRect(h, out r)) return false;
        double lo = Math.Max(r.L, wa.Left) - 2 * S, hi = Math.Min(r.R, wa.Right) - 17 * S;
        if (hi <= lo) return false;
        double tx = double.NaN;
        for (int i = 0; i < 8 && double.IsNaN(tx); i++)
        {
            double t = lo + rnd.NextDouble() * (hi - lo);
            if (Win.EdgeVisible(h, t + (Side + 1) * S, t + (Side + 10) * S, r.B - 4)) tx = t;
        }
        if (double.IsNaN(tx)) return false;
        perched = false;
        perchHwnd = h;
        perchInside = false;
        hangBottom = true;
        JumpTo(tx, HangY(r.B));
        return true;
    }

    // Saut en cloche qui arrive pile en (tx, ty)
    void JumpTo(double tx, double ty)
    {
        int T = (int)Math.Max(35, Math.Min(70, Math.Abs(tx - x) / (S * 2.5)));
        double g = 0.22 * S;
        vx = (tx - x) / T;
        vy = (ty - y - g * T * (T + 1) / 2.0) / T;
        dir = vx >= 0 ? 1 : -1;
        perched = false;
        SetState(St.Jump, 0);
    }

    // ---------- Travail en direct dans l'explorateur ----------
    void StartWork(List<PlannedMove> plan, bool openIfNeeded)
    {
        string folder = plan.GroupBy(p => Path.GetDirectoryName(p.From), StringComparer.OrdinalIgnoreCase)
                            .OrderByDescending(gr => gr.Count()).First().Key;
        IntPtr h = Win.FindExplorer(folder);
        if (h == IntPtr.Zero && openIfNeeded && !hiddenFs && !dragging)
        {
            // Rangement demandé : on ouvre le dossier pour le voir travailler
            try { Process.Start("explorer.exe", "\"" + folder + "\""); } catch { }
            var poll = new System.Windows.Forms.Timer { Interval = 400 };
            int tries = 0;
            poll.Tick += (s, e) =>
            {
                IntPtr w = Win.FindExplorer(folder);
                if (w == IntPtr.Zero && ++tries < 15) return;
                poll.Stop();
                poll.Dispose();
                if (w != IntPtr.Zero) { Win.SetForegroundWindow(w); JumpIntoWindow(w, plan); }
                else Animate(() => DoMoves(plan), false);
            };
            poll.Start();
            return;
        }
        if (h == IntPtr.Zero || hiddenFs || dragging) { Animate(() => DoMoves(plan), plan.Count <= 2 && rnd.Next(2) == 0); return; }
        if (openIfNeeded) Win.SetForegroundWindow(h); // tu as demandé : on te montre la fenêtre
        JumpIntoWindow(h, plan);
    }

    void JumpIntoWindow(IntPtr h, List<PlannedMove> plan)
    {
        if (dragging) { DoMoves(plan); return; }
        FlushPending();
        perchHwnd = h;
        perchInside = true;
        Win.RECT r;
        if (!PerchRect(out r) || r.R - r.L < 24 * S || r.B - r.T < 20 * S)
        {
            perchHwnd = IntPtr.Zero; perchInside = false;
            Animate(() => DoMoves(plan), false);
            return;
        }
        workQueue = new List<PlannedMove>(plan);
        workDone = new List<MoveRecord>();
        workAll = new List<PlannedMove>(plan);
        workBatch = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        working = true;
        carrying = false; showFolder = false;
        Say("Je m'occupe de ce dossier : " + plan.Count + " fichier" + (plan.Count > 1 ? "s" : "") + " à ranger !", 4, null, null);
        double tx = r.L + (r.R - r.L) * (0.3 + 0.4 * rnd.NextDouble()) - W / 2.0;
        JumpTo(tx, PlatformY(r));
    }

    // Un aller-retour : prendre un (ou quelques) fichier(s), le porter dans son dossier
    void NextTrip()
    {
        if (workQueue.Count == 0) { FinishWork(); return; }
        int k = Math.Max(1, workQueue.Count / 12);
        var trip = workQueue.Take(k).ToList();
        workQueue.RemoveRange(0, trip.Count);
        string cat = trip[0].Cat;
        pending = () =>
        {
            var done = Rangement.Execute(trip, workBatch);
            workDone.AddRange(done);
            if (done.Count > 0)
            {
                string label = trip.Count == 1 ? Path.GetFileName(trip[0].From) + "\n→ " + Describe(trip[0]) : trip.Count + " fichiers → " + cat;
                Say(label, 3, null, null);
            }
        };
        Win.RECT r;
        if (!PerchRect(out r)) { FlushWork(); return; }
        StartCarry(r.L - Side * S + S, r.R - (11 + Side) * S - S);
    }

    string Describe(PlannedMove p)
    {
        string newName = Path.GetFileName(p.To), oldName = Path.GetFileName(p.From);
        string where = p.Cat == "Captures" ? "renommée" : p.Cat;
        return newName != oldName ? where + " (« " + newName + " »)" : where;
    }

    void StartCarry(double min, double max)
    {
        SetState(St.Carry, int.MaxValue);
        phase = 0;
        targetX = x + (rnd.Next(2) == 0 ? -1 : 1) * (40 + rnd.Next(160)) * S / 4.0;
        if (targetX < min || targetX > max) targetX = x - (targetX - x);
        targetX = Math.Max(min, Math.Min(max, targetX));
        dir = targetX >= x ? 1 : -1;
    }

    void FinishWork()
    {
        working = false;
        perchInside = false;
        int n = workDone.Count;
        var moved = new HashSet<string>(workDone.Select(d => d.from), StringComparer.OrdinalIgnoreCase);
        string batch = workBatch;
        alertTicks = 40;
        if (n > 0)
            Say("Fini ! Rangé : " + Rangement.Summary(workAll.Where(p => moved.Contains(p.From))) + ".", 15,
                "Clique pour voir tout ce que j'ai modifié", () => OpenFiles("historique"));
        else Say("Je n'ai rien pu ranger : les fichiers sont peut-être ouverts.", 5, null, null);
        tidyBusy = false;
        looseCount = Math.Max(0, looseCount - n);
        UpdateMood();
        LeavePerch(true);
    }

    // Interrompu (fenêtre fermée, attrapé à la souris…) : on finit le travail sans animation

    void FlushWork()
    {
        if (!working) return;
        FlushPending();
        var rest = workQueue.ToList();
        workQueue.Clear();
        if (rest.Count > 0) workDone.AddRange(Rangement.Execute(rest, workBatch));
        carrying = false; showFolder = false;
        bool wasPerched = perched;
        FinishWork();
        if (!wasPerched) { perched = false; perchHwnd = IntPtr.Zero; }
    }

    bool TryPerch()
    {
        IntPtr h = Win.GetForegroundWindow();
        if (h == IntPtr.Zero || h == Handle || (BubbleBusy && h == bubble.Handle)) return false;
        string cls = Win.ClassOf(h);
        if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return false;
        perchHwnd = h;
        perchInside = false;
        hangBottom = false;
        Win.RECT r;
        Rectangle wa = CurrentArea();
        if (!PerchRect(out r) || r.R - r.L < 22 * S || r.T < wa.Top + H || r.T > wa.Bottom - 3 * H || r.L > wa.Right - 12 * S || r.R < wa.Left + 12 * S)
        {
            perchHwnd = IntPtr.Zero;
            return false;
        }
        double tx = VisibleSpot(h, r, wa);
        if (double.IsNaN(tx)) { perchHwnd = IntPtr.Zero; return false; }
        JumpTo(tx, PlatformY(r));
        return true;
    }

    // Un endroit du haut de la fenêtre qui se voit vraiment à l'écran (pas de perchoir dans le vide)
    double VisibleSpot(IntPtr h, Win.RECT r, Rectangle wa)
    {
        double lo = Math.Max(r.L, wa.Left) - 2 * S, hi = Math.Min(r.R, wa.Right) - 17 * S;
        if (hi <= lo) return double.NaN;
        for (int i = 0; i < 8; i++)
        {
            double tx = lo + rnd.NextDouble() * (hi - lo);
            if (Win.EdgeVisible(h, tx + (Side + 1) * S, tx + (Side + 10) * S, r.T + 4)) return tx;
        }
        return double.NaN;
    }

    void LeavePerch(bool jump)
    {
        perched = false;
        perchHwnd = IntPtr.Zero;
        perchInside = false;
        hangBottom = false;
        st = jump ? St.Jump : St.Fall;
        vy = jump ? -S * 1.4 : 0;
        vx = jump ? (rnd.Next(2) == 0 ? -1 : 1) * S * 0.6 : 0;
    }

    // ---------- Souris ----------
    void OnDown(object s, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        lastTouch = DateTime.Now;
        mouseDown = true;
        downScreen = Cursor.Position;
        prevCursor = downScreen;
        grabOffset = new Point(downScreen.X - (int)x, downScreen.Y - (int)y);
    }

    void OnMove(object s, MouseEventArgs e)
    {
        if (!mouseDown || dragging || Hiding) return;
        Point c = Cursor.Position;
        if (Math.Abs(c.X - downScreen.X) + Math.Abs(c.Y - downScreen.Y) > 6)
        {
            FlushWork();
            FlushPending();
            carrying = false; showFolder = false;
            dragging = true;
            perched = false; perchHwnd = IntPtr.Zero; perchInside = false;
            st = St.Drag;
            if (hiccupLeft > 0) { hiccupLeft = 0; hicScared = true; } // la peur fait passer le hoquet
            if (rnd.Next(3) == 0) Say(Pick(LinesDrag), 3, null, null);
        }
    }

    void OnUp(object s, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        mouseDown = false;
        lastTouch = DateTime.Now;
        // Caché dans le coin : un clic sur sa tête ouvre Claude (s'il te fait coucou), ou le fait sortir
        if (st == St.Peek) { if (stTicks > 0) { stTicks = 0; OpenClaude(); } else Reveal(); return; }
        if (dragging)
        {
            dragging = false;
            // Trois lancers trop forts en deux minutes : il boude
            if (Math.Sqrt(vx * vx + vy * vy) > S * 1.5) stats.Add("lancers");
            if (!bouncy && Math.Sqrt(vx * vx + vy * vy) > S * 5)
            {
                var now = DateTime.Now;
                hardThrows.Add(now);
                hardThrows.RemoveAll(t => (now - t).TotalMinutes > 2);
                if (hardThrows.Count >= 3) { hardThrows.Clear(); sulkPending = true; }
            }
            vx = Math.Max(-S * 6, Math.Min(S * 6, vx));
            vy = Math.Max(-S * 8, Math.Min(S * 6, vy));
            st = St.Fall;
            if (bouncy) { vx *= speed; vy *= speed; StartBouncing(); } // en mode balle, il rebondit partout
        }
        else if (st == St.Sulk) Say(Pick(new[] { "Hmph.", "Je boude, je t'ai dit.", "…" }), 2, null, null, BubbleKind.Enerve);
        else { stats.Add("clics"); OpenClaude(); }
    }

    // ---------- Claude réfléchit / a fini ----------
    void OnClaudeEvent(string ev, string project, string session, string message)
    {
        session = session ?? "?";
        string where = string.IsNullOrEmpty(project) ? "" : " (" + project + ")";
        if (ev == "prompt")
        {
            thinking[session] = DateTime.Now; lastSeen[session] = DateTime.Now; stoppedAt.Remove(session);
            CheckMonitors();
            var r = buddy.OnPrompt(project, DateTime.Now, bavard && !BubbleBusy && !hiddenFs && DateTime.Now >= silenceUntil);
            if (r != null) Say(r.Text, r.Seconds, null, null, r.Kind);
            return;
        }
        if (ev == "tool")
        {
            // Signal en retard arrivé juste après la fin : on l'ignore
            DateTime st0;
            if (stoppedAt.TryGetValue(session, out st0) && (DateTime.Now - st0).TotalSeconds < 5) return;
            // Claude utilise un outil : il prend la loupe, le marteau, le terminal ou les jumelles
            if (!thinking.ContainsKey(session)) thinking[session] = DateTime.Now;
            lastSeen[session] = DateTime.Now;
            claudeTool = ToolProp(message);
            sessionTools[session] = claudeTool;
            stats.Tool(claudeTool);
            CheckMonitors();
            toolUntil = DateTime.Now.AddSeconds(10);
            return;
        }
        if (ev == "toolfail") { scratchTicks = 120; stats.Add("echecs"); return; } // il se gratte la tête
        if (ev == "notification")
        {
            // Seulement quand Claude attend ton accord, pas pour les simples rappels
            if (message == null || message.IndexOf("permission", StringComparison.OrdinalIgnoreCase) < 0) return;
            worriedTicks = 120;
            stats.Add("accords");
            Notice("Claude a besoin de ton accord pour continuer" + where + ".", 25, "Clique pour y aller", OpenClaude);
            return;
        }
        if (ev != "stop") return;
        DateTime since;
        bool had = thinking.TryGetValue(session, out since);
        thinking.Remove(session);
        lastSeen.Remove(session);
        sessionTools.Remove(session);
        stoppedAt[session] = DateTime.Now;
        if (thinking.Count == 0) claudeTool = null;
        TimeSpan dur = had ? DateTime.Now - since : TimeSpan.Zero;
        string statNote = stats.ClaudeReplied(had ? dur.TotalSeconds : 0); // « sa plus longue réflexion », « sa 25e réponse »…
        // Tu as déjà les yeux sur Claude et c'était rapide : un petit saut suffit
        if (string.Equals(Activity.ForegroundName(), "claude", StringComparison.OrdinalIgnoreCase) && dur.TotalSeconds < 30) { Hop(); return; }
        Notice("Claude a fini de répondre" + where + " !" + (had && dur.TotalSeconds >= 5 ? "\nIl a réfléchi " + Duration(dur) + "." : "") + (statNote != null ? "\n" + statNote : ""), 30,
               "Clique pour y retourner", OpenClaude);
    }

    static string Duration(TimeSpan t)
    {
        if (t.TotalSeconds < 60) return (int)t.TotalSeconds + " s";
        return (int)t.TotalMinutes + " min" + (t.Seconds > 0 ? " " + t.Seconds + " s" : "");
    }

    // Prévient avec un son, une bulle et un saut (gardé pour plus tard si tu es en plein écran)
    void Notice(string text, int seconds, string hint, Action onClick)
    {
        if (Hiding) { PeekUp(text.Contains("accord")); return; } // caché : il dépasse du coin et te fait coucou
        try { System.Media.SystemSounds.Asterisk.Play(); } catch { }
        if (hiddenFs) { pendingNotice = text; pendingNoticeClick = onClick; return; }
        ComeDown();
        Say(text, seconds, hint, onClick);
        alertTicks = 60;
        if (OnFloor() && !working) SetState(St.Cheer, 30);
    }

    // ---------- Sa maison ----------
    void SetHouse(bool on)
    {
        houseOn = on;
        SaveCfg();
        if (on && !hiddenFs) house.Show(); else house.Hide();
        if (houseItem != null && houseItem.Checked != on) houseItem.Checked = on;
        if (!on) { walkTarget = double.NaN; onArrive = null; }
        Say(on ? "Ma maison est de retour !" : "Maison rangée. Clic droit sur moi pour la remettre.", 4, null, null);
    }

    void OnHouseClick()
    {
        int n = Rangement.TotalTidied(), next = house.NextStep;
        Say("Ma maison : " + house.Title + ", grâce à " + n + " fichier" + (n > 1 ? "s" : "") + " rangé" + (n > 1 ? "s" : "") + "."
            + (next > 0 ? "\nProchain agrandissement à " + next + " fichiers rangés." : "\nC'est le plus beau château du bureau !"), 8, null, null);
        if (OnFloor() && !working) GoTo(house.CenterX, () => { SetState(St.Cheer, 25); alertTicks = 25; });
    }

    // ---------- Sauts de fenêtre en fenêtre ----------
    bool HopWindow()
    {
        Rectangle wa = CurrentArea();
        var skip = new[] { Handle, BubbleBusy ? bubble.Handle : IntPtr.Zero, house.Handle, perchHwnd };
        var list = WinList.Platforms(22 * S, wa, skip);
        if (list.Count == 0) return false;
        IntPtr h = list[rnd.Next(list.Count)];
        Win.RECT r;
        if (!Win.VisibleRect(h, out r)) return false;
        double tx = VisibleSpot(h, r, wa);
        if (double.IsNaN(tx)) return false;
        perched = false;
        perchHwnd = h;
        perchInside = false;
        hangBottom = false;
        JumpTo(tx, r.T - H + 2 * S);
        return true;
    }

    // Il pousse doucement la fenêtre sur laquelle il est assis, l'air innocent
    void UpdatePush()
    {
        if (--pushLeft <= 0)
        {
            SetState(St.Perch, rnd.Next(150, 350));
            if (!BubbleBusy) Say(Pick(new[] { "♪ Je n'ai rien fait…", "♪ Fiou fiou…", "Elle a bougé toute seule !" }), 4, null, null);
            return;
        }
        if (pushLeft % 2 == 0)
        {
            WinList.Nudge(perchHwnd, pushDir);
            perchOff -= pushDir; // la fenêtre glisse, lui reste en place
        }
    }

    // ---------- Boucle ----------
    void Tick(object sender, EventArgs e)
    {
        frame++;
        if (++slowTick >= 33) { slowTick = 0; SlowChecks(); }
        if (hiddenFs && st != St.Peek) return;

        Rectangle wa = CurrentArea();
        double ground = wa.Bottom - H, minX = MinX(wa), maxX = MaxX(wa), g = 0.22 * S;
        if (blink > 0) blink--; else if (rnd.Next(140) == 0) blink = 5;
        if (alertTicks > 0) alertTicks--;
        if (worriedTicks > 0) worriedTicks--;
        if (dizzyTicks > 0) dizzyTicks--;
        wallSquash *= 0.8;
        // Il suit le curseur des yeux
        Point cur = Cursor.Position;
        double dxc = cur.X - (x + W / 2.0);
        lookX = Math.Max(-0.45, Math.Min(0.45, dxc / 250.0));
        cursorSpeed = Math.Sqrt((cur.X - lastCursor.X) * (cur.X - lastCursor.X) + (cur.Y - lastCursor.Y) * (cur.Y - lastCursor.Y));

        // (Il ne s'accroche plus tout seul à la souris : c'était trop pénible.)

        // Sa cachette : il sort de l'écran, il fait le guet dans le coin, ou il a disparu
        if (st == St.Away) return;
        if (st == St.Peek)
        {
            StepPeek();
            if (st == St.Peek) { Location = new Point((int)x, (int)y); if (frame % 100 == 0) Win.KeepOnTop(Handle); Invalidate(); }
            return;
        }
        if (st == St.Leave)
        {
            StepLeave();
            if (st == St.Leave) { Location = new Point((int)x, (int)y); Invalidate(); }
            return;
        }
        if (st == St.Monitor) lookX = ((frame / 45) % Math.Max(1, Math.Min(4, thinking.Count))) % 2 == 0 ? -0.45 : 0.45;

        if (dragging)
        {
            Point c = Cursor.Position;
            vx = c.X - prevCursor.X; vy = c.Y - prevCursor.Y;
            prevCursor = c;
            x = c.X - grabOffset.X; y = c.Y - grabOffset.Y;
        }
        else if (st == St.Cling)
        {
            // Accroché au curseur par les mains
            vx = cur.X - lastCursor.X; vy = cur.Y - lastCursor.Y;
            x = cur.X - W / 2.0; y = cur.Y - 4.5 * S;
            if (--stTicks <= 0)
            {
                vx = Math.Max(-S * 4, Math.Min(S * 4, vx));
                vy = Math.Max(-S * 4, Math.Min(S * 2, vy));
                st = St.Fall;
            }
        }
        else if (st == St.Ceiling) StepCeiling(wa, minX, maxX);
        else if (st == St.Climb)
        {
            x = climbSide < 0 ? minX : maxX;
            if (climbHold > 0)
            {
                if (--climbHold == 0) { st = St.Fall; vx = -climbSide * S * 0.9; vy = -S * 1.2; }
            }
            else
            {
                y -= S * 0.22 * speed;
                if (y <= climbTop && climbCeiling)
                {
                    // Arrivé en haut : il avance suspendu au plafond, une main après l'autre
                    y = climbTop;
                    climbCeiling = false;
                    hangMove = true; hangT = 50; hangDir = -climbSide; dir = hangDir;
                    SetState(St.Ceiling, rnd.Next(150, 450));
                    GainXp(2);
                    if (Life.Memory("plafond", "🧗", "Ma première balade au plafond", "J'ai grimpé tout en haut de l'écran et j'ai traversé suspendu.")) Feel("fier", 6);
                }
                else if (y <= climbTop)
                {
                    y = climbTop;
                    climbHold = rnd.Next(60, 160);
                    if (bavard && !BubbleBusy && rnd.Next(3) == 0) Say(Pick(LinesClimb), 3, null, null);
                }
            }
        }
        else if (perched && st != St.Jump && st != St.Fall)
        {
            Win.RECT r;
            if (!PerchRect(out r)) { if (working) FlushWork(); LeavePerch(false); Feel("peur", 3); }
            else
            {
                y = PlatformY(r);
                x = r.L + perchOff;
                if (st == St.Carry)
                {
                    // Il travaille dans la fenêtre : il suit la fenêtre si tu la déplaces
                    double pmin = r.L - Side * S + S, pmax = r.R - (11 + Side) * S - S;
                    UpdateCarry(pmin, pmax);
                    x = Math.Max(pmin, Math.Min(pmax, x));
                    perchOff = x - r.L;
                }
                else if (!perchInside && (x < minX || x > maxX || r.T < wa.Top || (hangBottom && r.B > wa.Bottom - 8 * S))) LeavePerch(false);
                // Une autre fenêtre est passée par-dessus son perchoir : il tombe au lieu de flotter dans le vide
                else if (!perchInside && frame % 30 == 0 && !Win.EdgeVisible(perchHwnd, x + (Side + 1) * S, x + (Side + 10) * S, hangBottom ? r.B - 4 : r.T + 4)) LeavePerch(false);
                else if (working) { if (--stTicks <= 0) NextTrip(); }
                else if (st == St.Push) UpdatePush();
                else if (st == St.Hang) UpdateHang(r);
                else if (--stTicks <= 0 && !hover)
                {
                    if (!perchInside && st == St.Perch && rnd.Next(100) < 45) StartHang();
                    else if (rnd.Next(100) >= 55 || !HopWindow()) LeavePerch(true);
                }
                else if (stTicks == pushAt && !perchInside && Win.IdleSeconds() > 3)
                {
                    // De temps en temps, il pousse la fenêtre de quelques pixels
                    pushAt = -1;
                    pushCooldown = DateTime.Now.AddMinutes(rnd.Next(20, 40));
                    pushDir = rnd.Next(2) == 0 ? -1 : 1;
                    dir = pushDir;
                    pushLeft = 40;
                    SetState(St.Push, int.MaxValue);
                }
            }
        }
        else if (bouncing && st == St.Fall) StepBounce(wa, minX, maxX, ground, g);
        else if (st == St.Fall || st == St.Jump || y < ground - 0.5)
        {
            if (st != St.Jump) st = St.Fall;
            vy += g;
            if (spinTarget > 0) spin = Math.Min(spinTarget, spin + spinSpeed);
            x += vx; y += vy;
            if (x < minX) { x = minX; vx = -vx * 0.6; }
            if (x > maxX) { x = maxX; vx = -vx * 0.6; }
            Win.RECT r;
            if (perchHwnd != IntPtr.Zero && !perched && vy > 0 && PerchRect(out r))
            {
                double py = PlatformY(r);
                if (y >= py - 1 && y <= py + 3 * S && x + Side * S >= r.L - 3 * S && x + (Side + 11) * S <= r.R + 3 * S)
                {
                    perched = true;
                    perchOff = x - r.L;
                    squash = 0.7;
                    if (!hangBottom && !working) stats.Add("fenetres");
                    SpawnDust();
                    y = py; vx = 0; vy = 0;
                    EndSpin();
                    if (!hangBottom && !working && Life.Xp < 50 && rnd.Next(100) < 18) Slip();
                    else if (hangBottom) { squash = 0; StartHang(); }
                    else if (working) SetState(St.Perch, 15); // petite pause, puis au travail
                    else
                    {
                        SetState(St.Perch, rnd.Next(300, 900));
                        pushAt = DateTime.Now >= pushCooldown && rnd.Next(100) < 35 ? stTicks / 2 : -1;
                        if (bavard && !BubbleBusy && rnd.Next(3) == 0) Say(Pick(LinesPerch), 3, null, null);
                    }
                }
            }
            if (!perched && y >= ground)
            {
                bool hard = st == St.Fall && vy > S * 4;
                EndSpin();
                squash = Math.Min(1, 0.4 + vy / (S * 5)); // il s'écrase d'autant plus que la chute est forte
                SpawnDust();
                y = ground; vy = 0; vx = 0;
                perchHwnd = IntPtr.Zero;
                if (working) FlushWork(); // il a raté la fenêtre : on range quand même
                if (sulkPending)
                {
                    sulkPending = false;
                    jealousSulk = false;
                    SetState(St.Sulk, 2000); // environ une minute
                    stats.Add("bouderies");
                    Say("Hmph. Tu me lances trop fort. Je boude.", 5, null, null, BubbleKind.Enerve);
                }
                else
                {
                    if (hard)
                    {
                        buddy.Count("chutes");
                        GainXp(1);
                        bool thrown = hardThrows.Count > 0 && (DateTime.Now - hardThrows[hardThrows.Count - 1]).TotalSeconds < 4;
                        Feel(thrown ? "vexe" : "peur", 3);
                        Life.Memory("chute", "💥", "Ma première grosse chute", thrown ? "Tu m'as lancé super fort. J'ai vu des étoiles." : "Je suis tombé de tout en haut. Même pas mal (si, un peu).");
                    }
                    if (droppedFromHang && bavard && !BubbleBusy && rnd.Next(3) == 0) Say(buddy.AfterHang(), 3, null, null);
                    else if (hard && !BubbleBusy) Say(Pick(LinesOuch), 3, null, null, BubbleKind.Enerve);
                    droppedFromHang = false;
                    SetState(alertTicks > 0 ? St.Cheer : St.Idle, rnd.Next(30, 80));
                }
            }
        }
        else
        {
            y = ground;
            switch (st)
            {
                case St.Walk:
                    if (hover) break;
                    if (!double.IsNaN(walkTarget))
                    {
                        // Il va quelque part : sa maison, l'icône de ton appli, l'horloge, un trésor
                        dir = walkTarget > x + W / 2.0 ? 1 : -1;
                        if (Math.Abs(walkTarget - (x + W / 2.0)) < S * 2)
                        {
                            var arrive = onArrive;
                            SetState(St.Idle, 60);
                            if (arrive != null) arrive();
                            break;
                        }
                        x = Math.Max(minX, Math.Min(maxX, x + dir * S * 0.45 * speed));
                        break;
                    }
                    x += dir * S * 0.3 * WalkMul() * speed;
                    if (x < minX) { x = minX; if (rnd.Next(100) < 35) StartClimb(-1, wa); else dir = 1; }
                    if (x > maxX) { x = maxX; if (rnd.Next(100) < 35) StartClimb(1, wa); else dir = -1; }
                    break;
                case St.Sweep:
                    x += dir * S * 0.08;
                    if (frame % 70 == 0) dir = -dir;
                    x = Math.Max(minX, Math.Min(maxX, x));
                    break;
                case St.Carry: UpdateCarry(minX, maxX); break;
                case St.Eat: UpdateEat(); break;
                case St.Stamp:
                    if (stTicks == 22) { stampMarkTicks = 120; squash = 0.35; } // coup de tampon
                    break;
                case St.Trick:
                    trickT++;
                    if (trickKind == "roue") { x += dir * S * 0.35; spin = trickT * 9; }
                    else if (trickKind == "mains") x += dir * S * 0.12;
                    else if (trickKind == "moonwalk") x -= dir * S * 0.22;
                    if (x < minX || x > maxX) { x = Math.Max(minX, Math.Min(maxX, x)); dir = -dir; }
                    break;
                case St.Dance:
                    danceFrames++;
                    if (!MusicOn && DateTime.Now > danceUntil) stTicks = 0;
                    break;
                case St.Build:
                    if (stTicks % 18 == 0) SpawnDust();
                    break;
                case St.Rummage:
                    if (stTicks == 80) Say("Oh, " + RummageFinds[rummageItem] + " ! Je remets ça à sa place.", 4, null, null, BubbleKind.Pense);
                    if (stTicks == 2 && rnd.Next(3) == 0) WantSneeze(25, "poubelle");
                    break;
            }
            // Ctrl+Z : il recule de quelques pas
            if (undoTicks > 0) { undoTicks--; x = Math.Max(minX, Math.Min(maxX, x - dir * S * 0.35)); }
            if (st == St.Carry || st == St.Eat || st == St.Climb) { }
            else if (st == St.Cheer) { if (--stTicks <= 0) NextState(); } // bras en l'air, sans sauter : sa bulle reste lisible
            else if (--stTicks <= 0 && !hover) NextState();
        }

        // Décollage : il s'étire ; puis le corps reprend sa forme, la poussière retombe
        bool air = st == St.Jump || st == St.Fall;
        if (air && !wasAir && vy < 0) squash = -0.6;
        wasAir = air;
        squash *= 0.82;
        if (Math.Abs(squash) < 0.02) squash = 0;
        foreach (var d in dust) { d[0] += d[2]; d[1] -= 0.03; d[3]--; }
        dust.RemoveAll(d => d[3] <= 0);
        if (stampMarkTicks > 0) stampMarkTicks--;
        if (copyFlash > 0) copyFlash--;
        if (scratchTicks > 0) scratchTicks--;
        UpdateHiccups();
        UpdateButterfly();
        UpdateSneeze(wa);
        UpdateTrip(wa);
        UpdateTaskFright();
        UpdateSnipPose();
        UpdateCount();
        UpdateSoap();
        UpdateBalloon(wa);
        UpdatePlane();
        // Il regarde parfois autour de lui quand il ne fait rien
        if (st == St.Idle && lookAroundTicks <= 0 && rnd.Next(250) == 0) { lookAroundTicks = 70; lookAroundX = rnd.Next(2) == 0 ? -0.45 : 0.45; }
        if (lookAroundTicks > 0) { lookAroundTicks--; lookX = lookAroundTicks > 35 ? lookAroundX : -lookAroundX; }
        // Tes raccourcis et ton rythme de frappe
        input.Poll(cur != lastPollCursor);
        lastPollCursor = cur;

        lastCursor = cur;
        Location = new Point((int)x, (int)y);
        if (BubbleBusy)
        {
            bool ok = BubbleAllowed();
            if (ok && !bubble.Visible) bubble.Show();
            else if (!ok && bubble.Visible) bubble.Hide();
            bubble.Follow(this);
        }
        if (frame % 100 == 0) { Win.KeepOnTop(Handle); if (BubbleBusy) Win.KeepOnTop(bubble.Handle); }
        Invalidate();
    }

    // Il court chercher le fichier, le porte au-dessus de sa tête et le dépose dans un dossier
    void UpdateCarry(double minX, double maxX)
    {
        switch (phase)
        {
            case 0:
            case 2:
                double speed = S * (phase == 0 ? 1.0 : 0.8);
                if (Math.Abs(targetX - x) <= speed) { x = targetX; phase++; phaseTicks = phase == 1 ? 18 : 45; dropT = 0; if (phase == 3) { showFolder = true; FlushPending(); } }
                else x += Math.Sign(targetX - x) * speed;
                break;
            case 1:
                if (--phaseTicks <= 0)
                {
                    carrying = true;
                    phase = 2;
                    targetX = x + (rnd.Next(2) == 0 ? -1 : 1) * (80 + rnd.Next(220)) * S / 4.0;
                    if (targetX < minX || targetX > maxX) targetX = x - (targetX - x);
                    targetX = Math.Max(minX, Math.Min(maxX, targetX));
                    dir = targetX >= x ? 1 : -1;
                }
                break;
            case 3:
                dropT = Math.Min(1, dropT + 0.07);
                if (dropT >= 1) carrying = false;
                if (--phaseTicks <= 0)
                {
                    showFolder = false; carrying = false;
                    if (working) NextTrip();
                    else { SetState(St.Cheer, 25); alertTicks = 25; }
                }
                break;
        }
    }

    // Ou il le mange
    void UpdateEat()
    {
        if (--phaseTicks > 0) return;
        if (phase == 0) { phase = 1; phaseTicks = 40; FlushPending(); }
        else SetState(St.Idle, 60);
    }

    // Une fois par seconde : plein écran, absence, rangement, rappels
    void SlowChecks()
    {
        CheckFullscreen();
        try { WatchSnip(DateTime.Now); } catch (Exception ex) { Settings.Log(ex); }
        slowCount++;
        DateTime now = DateTime.Now;
        if (now.Hour != recHour) { recHour = now.Hour; Store.Tick(); } // prélèvements des charges fixes

        // Le rangement continue même quand tu n'es pas là (sans animation)
        if (slowCount % 60 == 8) AutoTidy(false);

        double idle = Win.IdleSeconds();
        if (idle > 300)
        {
            if (!away) { awaySince = now.AddSeconds(-idle); stats.Add("pauses"); stats.Away(); }
            away = true;
            FlushPending();
            if (!dragging && OnFloor() && st != St.Carry) GoSleep(int.MaxValue);
            return;
        }
        if (away)
        {
            // Réveil en sursaut quand tu bouges la souris
            away = false;
            if (OnFloor()) { st = St.Jump; vy = -S * 2; vx = 0; }
            alertTicks = 25;
            foreach (var r in rem) if (r.Key != "eau") r.Next = now.AddMinutes(r.Minutes);
            var back = buddy.OnReturn(now - awaySince, now);
            if ((now - awaySince).TotalHours >= 2) Feel("excite", 6); // tu lui as manqué
            if (!BubbleBusy && !hiddenFs)
            {
                if (back != null) Say(back.Text, back.Seconds, null, null, back.Kind);
                else Say(Pick(LinesBack), 4, null, null);
            }
        }
        if (hiddenFs) { FlushWork(); FlushPending(); }

        // Réponse interrompue (Échap) ou sans signal de fin : plus rien depuis 3 min, on oublie les « ... »
        foreach (var k in thinking.Keys.Where(k => k != "demo").ToList())
        {
            DateTime seen;
            if (!lastSeen.TryGetValue(k, out seen)) seen = thinking[k];
            if ((now - seen).TotalMinutes > 3) { thinking.Remove(k); lastSeen.Remove(k); }
        }
        if (thinking.Count == 0) claudeTool = null;

        // Corbeille vidée : il dit au revoir aux fichiers
        if (slowCount % 5 == 2)
        {
            long bin = Rangement.BinItems();
            if (lastBinItems > 0 && bin == 0 && !Busy())
            {
                SetState(St.Wave, 90);
                Say("Adieu, petits fichiers… Bon voyage !", 4, null, null, BubbleKind.Pense);
            }
            if (bin >= 0) lastBinItems = bin;
        }

        // Sa mémoire : heure d'arrivée, anniversaires
        DailyMemory(now);

        // Une vidéo à l'écran (YouTube, Twitch, Crunchyroll) ou le mode streaming : il va se cacher
        try { CheckVideo(now); } catch (Exception ex) { Settings.Log(ex); }
        // Les visites entre petits Claude
        try { SlowVisits(now); } catch (Exception ex) { Settings.Log(ex); }
        try { SlowFriends(now); } catch (Exception ex) { Settings.Log(ex); }

        // Ce qui se passe à l'écran
        if (!hiddenFs) { try { WatchScreen(now); } catch (Exception ex) { Settings.Log(ex); } }

        // Une nouvelle version publiée cette nuit ? (vérifié toutes les 2 h ; appliqué quand il ne fait rien d'important)
        if (Maj.On && now >= nextUpdateCheck) { nextUpdateCheck = now.AddHours(2); Maj.Check(this, false, OnUpdate); }
        if (restartPending && !Busy() && !working && !dragging && !BubbleBusy) RestartNow();

        // Ses pas du jour
        if (!double.IsNaN(lastX) && !dragging && (OnFloor() || st == St.Hang)) { buddy.AddSteps(Math.Abs(x - lastX) / (2.0 * S)); stats.Walked(Math.Abs(x - lastX), S * 24.0); }
        try { CheckMusic(now); } catch (Exception ex) { Settings.Log(ex); }
        lastX = x;

        // Tu laisses la souris sur lui : il se fait câliner
        if (hover && !dragging && (now - hoverSince).TotalSeconds >= 1.5 && !hiddenFs)
        {
            var pet = buddy.Petted(now, bavard && !BubbleBusy);
            if (pet != null) { Say(pet.Text, pet.Seconds, null, null, pet.Kind); alertTicks = 20; }
            if (pet != null || !bavard) Feel("content", 4);
        }

        // Tu tapes très vite, ou tu cliques dans tous les sens
        if (!hiddenFs && !BubbleBusy)
        {
            if (input.KeysPerSecond >= 6 && now >= typingTalkAt)
            {
                typingTalkAt = now.AddMinutes(10);
                alertTicks = 30;
                Say(Pick(new[] { "Wow, tu tapes vite !", "Tes doigts sont en feu !", "Clac clac clac… quelle vitesse !" }), 3, null, null);
            }
            else if (input.RecentClicks >= 7 && now >= clickTalkAt)
            {
                clickTalkAt = now.AddMinutes(10);
                worriedTicks = 60;
                Say("Doucement avec cette souris !", 3, null, null, BubbleKind.Enerve);
            }
        }

        // Un trésor apparaît de temps en temps sur la barre des tâches
        if (treasure != null && (treasure.IsDisposed || (now - treasure.Born).TotalMinutes > 20)) { if (!treasure.IsDisposed) treasure.Close(); treasure = null; }
        if (treasure == null && now >= nextTreasure && !hiddenFs)
        {
            nextTreasure = now.AddMinutes(rnd.Next(30, 90));
            SpawnTreasure();
        }

        // La maison grandit avec les fichiers rangés
        if (slowCount % 5 == 0)
        {
            house.Count = Rangement.TotalTidied();
            if (house.Level > houseLevel && houseLevel >= 0 && !hiddenFs)
            {
                alertTicks = 60;
                Say("Ma maison s'agrandit : c'est maintenant " + house.Title + " !", 8, "Clique pour la voir de près", OnHouseClick);
                Feel("fier", 10);
                Life.Memory("maison" + house.Level, "🏠", "Ma maison est devenue " + house.Title, "Grâce à tous les fichiers qu'on a rangés ensemble.");
                Life.Event("Ma maison est devenue " + house.Title + " !");
            }
            houseLevel = house.Level;
        }

        // Il s'adapte à ce que tu fais
        if (slowCount % 2 == 0)
        {
            string demo = Environment.GetEnvironmentVariable("PETITCLAUDE_ACTIVITY"); // variable : démo
            string cat = demo ?? Companion.Category(Handle);
            // Ses accessoires : lunettes, pop-corn, casque, lunettes de soleil
            activity = cat == "code" || cat == "film" || cat == "jeu" || cat == "musique" ? cat : null;
            // Ce qu'il en pense
            bool canTalk = bavard && !BubbleBusy && !hiddenFs && now >= silenceUntil && !Busy();
            var r = buddy.Tick(now, cat, demo != null ? null : Activity.ForegroundAppName(), 2, canTalk);
            if (r != null) Say(r.Text, r.Seconds, null, null, r.Kind);
            // Ses stats : le temps devant l'écran, et parfois un palier, un record, le bilan du soir ou une stat au hasard
            stats.Tick(now, cat);
            if (danceFrames > 0) { stats.Add("danse", danceFrames * 0.03); danceFrames = 0; }
            if (r == null && canTalk && OnFloor() && !Hiding) { string sr = stats.Remark(now); if (sr != null) Say(sr, sr.Contains("\n") ? 12 : 6, null, null); }
        }

        if (now >= nextDisk) { nextDisk = now.AddMinutes(10); CheckDisk(); }
        if (now >= nextCleanCheck) { nextCleanCheck = now.AddHours(6); CleanupSuggestion(); }

        if (hiddenFs || now < silenceUntil || BubbleBusy) return;

        foreach (var r in rem)
        {
            if (!r.On || now < r.Next) continue;
            r.Next = now.AddMinutes(r.Minutes);
            Action ack;
            if (r.Key == "eau") ack = Drink;
            else ack = () => { stats.Add("rappels"); Say(Pick(LinesBravo), 3, null, null); };
            ComeDown();
            Say(r.Lines[rnd.Next(r.Lines.Length)], 30, "Clique ici quand c'est fait", ack);
            alertTicks = 130;
            if (OnFloor()) SetState(St.Cheer, 30);
            return;
        }

        // Bilan automatique au début de chaque mois
        string monthKey = now.ToString("yyyy-MM"), said;
        cfg.TryGetValue("moisDit", out said);
        if (said != monthKey)
        {
            cfg["moisDit"] = monthKey;
            SaveCfg();
            var p = now.AddMonths(-1);
            decimal sp = Store.Spent(p.Year, p.Month, null);
            if (said != null && sp > 0)
            {
                string msg = "Nouveau mois ! En " + Store.MonthLower(p.Month) + ", tu as dépensé " + Store.Money(sp) + ".";
                if (Store.BudgetTotal > 0)
                    msg += sp <= Store.BudgetTotal ? "\nTu as économisé " + Store.Money(Store.BudgetTotal - sp) + ", bravo !"
                                                   : "\nC'est " + Store.Money(sp - Store.BudgetTotal) + " de plus que ton budget.";
                Say(msg, 15, "Clique pour voir le détail", () => OpenExpenses("mois-precedent"));
                return;
            }
        }

        if (now.Hour >= 23 && nightSaid != Today())
        {
            nightSaid = Today();
            int streak = LateStreak(now);
            Say(streak >= 3 ? "Ça fait " + streak + " soirs d'affilée que tu bosses tard… Pense à dormir, hein."
                            : "Il est tard… pense à aller dormir bientôt.", 8, null, null, streak >= 3 ? BubbleKind.Pense : BubbleKind.Parle);
            return;
        }

        if (bavard && mood == "grognon" && now >= nextMoodTalk)
        {
            nextMoodTalk = now.AddMinutes(rnd.Next(40, 70));
            Say(string.Format(Pick(LinesMessy), looseCount), 10, "Clique pour que je range", TidyNow, BubbleKind.Enerve);
            return;
        }

        if (bavard && now >= nextChat)
        {
            nextChat = now.AddMinutes(rnd.Next(20, 45));
            Say(mood == "content" && rnd.Next(4) == 0 ? "Ton bureau est tout propre, j'adore." : rnd.Next(4) == 0 ? Pick(LinesChat) : buddy.Musing(now), 6, null, null, BubbleKind.Pense);
        }
    }

    // Se cacher pendant les jeux, vidéos et présentations en plein écran
    void CheckFullscreen()
    {
        bool fs = false;
        IntPtr h = Win.GetForegroundWindow();
        if (h != IntPtr.Zero && h != Handle && !(BubbleBusy && h == bubble.Handle))
        {
            string cls = Win.ClassOf(h);
            Win.RECT r;
            if (cls != "Progman" && cls != "WorkerW" && cls != "Shell_TrayWnd")
            {
                // Vidéo ou jeu en plein écran : Windows le sait (même pour un navigateur agrandi passé en plein écran)
                if (Win.WindowsSaysFullscreen()) fs = true;
                // Fenêtre sans bordure qui couvre tout l'écran (jeux) ; une fenêtre simplement agrandie ne compte pas
                else if (!Win.IsZoomed(h) && Win.VisibleRect(h, out r))
                {
                    Rectangle sc = Screen.FromHandle(h).Bounds;
                    fs = r.L <= sc.Left && r.T <= sc.Top && r.R >= sc.Right && r.B >= sc.Bottom;
                }
            }
        }
        if (visibleFs) fs = false; // option « Visible en plein écran »
        if (fs == hiddenFs) return;
        hiddenFs = fs;
        bool tr = treasure != null && !treasure.IsDisposed;
        if (st == St.Peek) PlacePeek();
        if (fs) { if (st != St.Peek) Hide(); house.Hide(); if (BubbleBusy) bubble.Hide(); if (tr) treasure.Hide(); }
        else
        {
            if (!Hiding || st == St.Peek) Show(); if (houseOn && !streaming) house.Show(); if (BubbleBusy && BubbleAllowed()) bubble.Show(); if (tr) treasure.Show();
            if (pendingNotice != null) { Say(pendingNotice, 30, "Clique pour y retourner", pendingNoticeClick); alertTicks = 60; pendingNotice = null; }
        }
    }

    // ---------- Dessin ----------
    void Px(Graphics g, Brush b, int ox, int oy, double c, double r, double w, double h)
    {
        g.FillRectangle(b, (float)(ox + c * S), (float)(oy + r * S), (float)(w * S), (float)(h * S));
    }

    void DrawFile(Graphics g, int ox, int oy, double c, double r, double scale)
    {
        double w = 2 * scale, h = 2.6 * scale;
        Px(g, bLine, ox, oy, c - 0.15, r - 0.15, w + 0.3, h + 0.3);
        Px(g, bPaper, ox, oy, c, r, w, h);
        Px(g, bLine, ox, oy, c + w - 0.6 * scale, r, 0.6 * scale, 0.6 * scale);
        Px(g, bLine, ox, oy, c + 0.35 * scale, r + 1.1 * scale, w - 0.7 * scale, 0.25 * scale);
        Px(g, bLine, ox, oy, c + 0.35 * scale, r + 1.7 * scale, w - 0.9 * scale, 0.25 * scale);
    }

    void DrawFolder(Graphics g, int ox, int oy, double c, double r)
    {
        Px(g, bFolderDark, ox, oy, c, r, 1.3, 0.5);
        Px(g, bFolderDark, ox, oy, c, r + 0.4, 3.4, 2.2);
        Px(g, bFolder, ox, oy, c, r + 0.8, 3.4, 1.8);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (st == St.Peek) { DrawPeek(g); return; }
        bool bend = st == St.Carry && phase == 1;
        bool pushDown = st == St.Pushups && (frame / 12) % 2 == 0;
        int ox = Side * S, oy = 4 * S + ((st == St.Sit || bend || pushDown || st == St.Monitor) ? S : 0);
        string emo = EmotionNow();
        if (emo == "peur" && frame % 4 < 2) ox += Math.Max(1, S / 3); // il tremble
        if (hicFlash > 10) oy -= S / 2; // hic ! petit sursaut
        if (emo == "excite" && (st == St.Idle || st == St.Walk) && OnFloor()) oy -= (int)(Math.Abs(Math.Sin(frame / 5.0)) * S * 0.8); // il sautille
        bool sleep = st == St.Sleep, sulk = st == St.Sulk;
        bool yawnOpen = st == St.Yawn && stTicks < 45 && stTicks > 10;
        bool armsUp = dragging || st == St.Fall || st == St.Cheer || dropHover || (st == St.Jump && alertTicks > 0) || st == St.Cling || st == St.Juggle || (st == St.Plane && apPhase == 1) || (trpT > 0 && trpT < TrpHit)
                      || (carrying && phase >= 2) || (st == St.Yawn && stTicks < 38 && stTicks > 18);
        bool worried = worriedTicks > 0 || pushDown || st == St.Push;
        bool tmHide = tmT > 0 && !dragging; // les mains sur les yeux : le Gestionnaire des tâches est ouvert
        bool busyFace = sleep || sulk || st == St.Yawn;
        string eyes = sulk ? "none"
                    : snzT > 0 && !dragging ? (snzT < SnzBoom ? "focus" : "closed")
                    : trpT > 0 && !dragging ? (trpT < TrpHit ? "up" : trpT < TrpUp ? "closed" : "open")
                    : (sleep || st == St.Yawn || blink > 0 || dragging || pushDown || st == St.Read || (st == St.Eat && phase == 1)) ? "closed"
                    : (st == St.Rummage && stTicks > 80) ? "closed"
                    : (hicFlash > 8 || bfPhase == 2 || hover || dropHover || st == St.Cheer || st == St.Jump || st == St.Cling || st == St.Hang || st == St.Ceiling || st == St.Cake || st == St.Wave || undoTicks > 0 || mood == "content" && frame % 400 < 60) ? "up"
                    : activity == "code" ? "focus" : "open";
        if (st == St.Bubbles && eyes != "closed" && eyes != "none") eyes = SoapBlowing ? "focus" : "up"; // il souffle, puis regarde ses bulles monter
        if (st == St.Balloon && eyes != "closed" && eyes != "none" && (blPhase == 0 || blPhase == 1)) eyes = blPhase == 0 && BlBlowing ? "focus" : "up"; // il gonfle, puis admire son ballon
        if (st == St.Plane && eyes != "closed" && eyes != "none") eyes = apPhase == 0 ? "focus" : "up"; // il plie, puis suit son avion des yeux
        bool snpPose = snpT > 0 && !dragging && !armsUp && !tmHide; // il fait le V pour la photo (déjà prise)
        if (snpPose && eyes != "none") eyes = "up";
        if (ccT > 0 && !dragging && eyes != "none" && eyes != "closed") eyes = "up"; // il compte dans sa tête

        // Écrasé à l'atterrissage, étiré au décollage, et il respire quand il ne bouge pas (ancré sous ses pattes)
        double sx = 1, sy = 1;
        if (squash > 0) { sy = 1 - 0.28 * squash; sx = 1 + 0.2 * squash; }
        else if (squash < 0) { sy = 1 - 0.25 * squash; sx = 1 + 0.15 * squash; }
        if (st == St.Idle || st == St.Sit || st == St.Perch || st == St.Sleep) sy *= 1 + 0.03 * Math.Sin(frame / (sleep ? 30.0 : 18.0));
        // Mode balle : il s'étire en vol et s'aplatit contre les murs
        if (bouncing && st == St.Fall) { double s2 = Math.Min(0.22, Math.Abs(vy) / (S * 20.0)); sy += s2; sx -= s2 * 0.6; }
        if (snzT > 0 && snzT < SnzBoom) { double a = snzT / (double)SnzBoom; sy *= 1 + 0.12 * a; sx *= 1 - 0.05 * a; } // « a… a… » il prend son élan
        if (wallSquash > 0.02) { sx *= 1 - 0.3 * wallSquash; sy *= 1 + 0.2 * wallSquash; }
        // Salto, roue (il tourne sur lui-même) ou marche sur les mains (la tête en bas)
        float cx0 = ox + 5.5f * S, cy0 = oy + 4f * S;
        if (spin != 0) { g.TranslateTransform(cx0, cy0); g.RotateTransform((float)(spin * dir)); g.TranslateTransform(-cx0, -cy0); }
        if (st == St.Trick && trickKind == "mains") { g.TranslateTransform(0, cy0); g.ScaleTransform(1, -1); g.TranslateTransform(0, -cy0); }
        if (st == St.Dance) g.TranslateTransform((float)DanceSway, (float)-DanceHop); // il se dandine en rythme
        float ax = ox + 5.5f * S, ay = oy + 8f * S;
        double trpA = TripAngle();
        if (trpA > 0)
        {
            // Il bascule en avant autour du bout de ses pattes, jusqu'à s'étaler de tout son long
            double rad = trpA * Math.PI / 180;
            g.TranslateTransform(ax, ay - (float)(5.5 * S * Math.Sin(rad)));
            g.RotateTransform((float)(trpA * dir));
            g.TranslateTransform(-ax, -ay);
        }
        g.TranslateTransform(ax, ay);
        g.ScaleTransform((float)sx, (float)sy);
        g.TranslateTransform(-ax, -ay);

        {
        var bodyB = Costumes.B(skin.Body); var legB = Costumes.B(skin.Legs); var eyeB = Costumes.B(skin.Eyes); // les couleurs de son skin
        // Corps (avec un contour plus foncé pour les skins)
        for (int pass = skin.Outlined ? 0 : 1; pass < 2; pass++)
        for (int r = 0; r < BODY.Length; r++)
            for (int c = 0; c < 11; c++)
            {
                if (BODY[r][c] == '.') continue;
                if ((armsUp || tmHide || st == St.Climb || st == St.Hang || st == St.Ceiling) && r == 3 && (c < 2 || c > 8)) continue;
                if (r == 3 && ((DanceLeftUp && c < 2) || (DanceRightUp && c > 8))) continue;
                if (pass == 0) Px(g, Costumes.B(skin.Outline), ox, oy, c - 0.25, r - 0.25, 1.5, 1.5);
                else Px(g, bodyB, ox, oy, c, r, 1, 1);
            }

        Costumes.DrawUnder(g, skin.Id, ox, oy, S, frame, dir); // ventre, robe, blouse, côtes…

        // Yeux (qui suivent le curseur)
        double look = eyes == "closed" ? 0 : lookX;
        bool emoFace = emo != null && snzT == 0 && trpT == 0 && !sleep && !sulk && !dragging && eyes != "none" && st != St.Yawn;
        if (emoFace) DrawEmotion(g, ox, oy, emo, look);
        else foreach (int ec in new[] { 3, 7 })
        {
            if (eyes == "none") break; // il boude : on ne voit que son dos
            if (eyes == "closed") Px(g, eyeB, ox, oy, ec, 2, 1, 1);
            else if (eyes == "up") Px(g, eyeB, ox, oy, ec + look + (ec == 3 ? bfCross : -bfCross), 1, 1, 1);
            else if (eyes == "focus") Px(g, eyeB, ox, oy, ec + look, 1.5, 1, 0.8);
            else Px(g, eyeB, ox, oy, ec + look, 1, 1, 2);
        }
        if (st == St.Bubbles && SoapBlowing) Px(g, eyeB, ox, oy, dir > 0 ? 6.1 : 4.3, 3.1, 0.6, 0.6); // petite bouche en « o »
        if (st == St.Balloon && blPhase == 0 && BlBlowing)
        {
            // Les joues gonflées et la bouche en « o » contre l'embout
            Px(g, bodyB, ox, oy, 1.5, 1.9, 0.5, 1.0); Px(g, bodyB, ox, oy, 9.0, 1.9, 0.5, 1.0);
            Px(g, bBlush, ox, oy, 2.2, 2.3, 0.9, 0.5); Px(g, bBlush, ox, oy, 7.9, 2.3, 0.9, 0.5);
            Px(g, eyeB, ox, oy, dir > 0 ? 6.1 : 4.3, 3.1, 0.6, 0.6);
        }
        if (snzT >= SnzBoom && snzT < SnzBoom + 10) Px(g, eyeB, ox, oy, dir > 0 ? 5.6 : 4.4, 3, 1, 0.8); // la bouche grande ouverte : ATCHOUM !
        // Sourcils froncés quand c'est le bazar
        if (mood == "grognon" && eyes != "closed" && eyes != "none")
        {
            Px(g, bEye, ox, oy, 2.6, 0.15, 0.8, 0.4); Px(g, bEye, ox, oy, 3.3, 0.45, 0.8, 0.4);
            Px(g, bEye, ox, oy, 6.9, 0.45, 0.8, 0.4); Px(g, bEye, ox, oy, 7.6, 0.15, 0.8, 0.4);
        }
        if (snpPose) { Px(g, bBlush, ox, oy, 2.2, 3.2, 0.9, 0.5); Px(g, bBlush, ox, oy, 7.9, 3.2, 0.9, 0.5); }
        if (mood == "content" && !sleep && !worried && !sulk) { Px(g, bBlush, ox, oy, 2.2, 3.2, 0.9, 0.5); Px(g, bBlush, ox, oy, 7.9, 3.2, 0.9, 0.5); }
        if (worried) { Px(g, bSweat, ox, oy, 9.2, 0.3, 0.6, 0.9); Px(g, bSweat, ox, oy, 9.35, 1.1, 0.3, 0.3); }
        if (sulk)
        {
            // Petit nuage noir de mauvaise humeur au-dessus de sa tête
            Px(g, bCloud, ox, oy, 3, -2.6, 5, 1.2); Px(g, bCloud, ox, oy, 3.8, -3.2, 2, 0.8); Px(g, bCloud, ox, oy, 5.6, -3.0, 1.6, 0.8);
            if ((frame / 10) % 2 == 0) Px(g, bAlert, ox, oy, 5.2, -1.4, 0.4, 0.9);
        }

        // Accessoires selon ce que tu fais
        if (!busyFace && activity == "code")
        {
            foreach (double ec in new[] { 3.0, 7.0 })
            {
                Px(g, bGlass, ox, oy, ec - 0.45, 0.6, 1.9, 0.3); Px(g, bGlass, ox, oy, ec - 0.45, 2.3, 1.9, 0.3);
                Px(g, bGlass, ox, oy, ec - 0.45, 0.6, 0.3, 2); Px(g, bGlass, ox, oy, ec + 1.15, 0.6, 0.3, 2);
            }
            Px(g, bGlass, ox, oy, 4.45, 1.2, 2.1, 0.3);
        }
        else if (!busyFace && activity == "musique")
        {
            foreach (double ec in new[] { 3.0, 7.0 }) { Px(g, bGlass, ox, oy, ec - 0.55, 0.7, 2.1, 1.6); Px(g, bShine, ox, oy, ec - 0.25, 0.9, 0.45, 0.3); }
            Px(g, bGlass, ox, oy, 4.5, 1.1, 2, 0.35);
            if ((frame / 25) % 3 == 0) { double ny = -1.5 - (frame % 25) / 12.0; Px(g, bGlass, ox, oy, 10.6, ny, 0.5, 0.5); Px(g, bGlass, ox, oy, 11, ny - 1.2, 0.2, 1.3); }
        }
        else if (!busyFace && activity == "jeu")
        {
            Px(g, bHeadset, ox, oy, 1.4, -0.9, 8.2, 0.5);
            Px(g, bHeadset, ox, oy, 1.0, -0.6, 0.6, 1.0); Px(g, bHeadset, ox, oy, 9.4, -0.6, 0.6, 1.0);
            Px(g, bHeadset, ox, oy, 0.6, 0.3, 1.5, 2.2); Px(g, bHeadset, ox, oy, 8.9, 0.3, 1.5, 2.2);
            Px(g, bRgb[(frame / 15) % 3], ox, oy, 0.9, 1.0, 0.6, 0.7);
            Px(g, bHeadset, ox, oy, 1.8, 2.4, 2.2, 0.3); Px(g, bHeadset, ox, oy, 3.8, 2.25, 0.6, 0.6);
        }
        else if (!busyFace && activity == "film" && !armsUp)
        {
            // Pot de pop-corn, et de temps en temps un grain qui file dans sa bouche
            Px(g, bPopRed, ox, oy, 9.6, 2.4, 2.4, 3); Px(g, bShine, ox, oy, 10.1, 2.4, 0.4, 3); Px(g, bShine, ox, oy, 11.0, 2.4, 0.4, 3);
            Px(g, bPop, ox, oy, 9.7, 1.7, 0.8, 0.8); Px(g, bPop, ox, oy, 10.4, 1.3, 0.9, 0.9); Px(g, bPop, ox, oy, 11.2, 1.7, 0.8, 0.8);
            int t = frame % 70;
            if (t < 16) Px(g, bPop, ox, oy, 10.4 - (10.4 - 5.2) * t / 16.0, 1.3 + (3.6 - 1.3) * t / 16.0 - Math.Sin(t / 16.0 * Math.PI) * 1.5, 0.6, 0.6);
            else if (t < 34 && (frame / 5) % 2 == 0) Px(g, bEye, ox, oy, 4.6, 3.6, 1.8, 0.8);
        }

        // Bouche : bâillement, mastication
        if (yawnOpen) Px(g, bEye, ox, oy, 4.2, 3.3, 2.6, 1.6);
        else if (st == St.Eat && (phase == 0 && phaseTicks < 14 || phase == 1 && (frame / 6) % 2 == 0)) Px(g, bEye, ox, oy, 4, 3.6, 3, 1.1);

        // Bras
        if (tmHide && !armsUp)
        {
            // Les mains sur les yeux (bordées de sombre pour se voir sur le corps) ; de temps en temps,
            // une main glisse un peu pour jeter un œil
            var olB = Costumes.B(skin.Outline);
            bool peek = tmT > 40 && (tmT / 25) % 3 == 2;
            foreach (int side in new[] { -1, 1 })
            {
                double hx = side < 0 ? 2.25 : 6.25, ax0 = side < 0 ? 1.0 : 9.0;
                double hy = peek && side == dir ? 1.6 : 0.6; // le haut de la main
                Px(g, olB, ox, oy, ax0 - 0.2, hy + 1.2, 1.4, 4.2 - hy - 1.2);
                Px(g, bodyB, ox, oy, ax0, hy + 1.4, 1, 4.0 - hy - 1.4);
                Px(g, olB, ox, oy, hx, hy, 2.5, 2.6);
                Px(g, bodyB, ox, oy, hx + 0.25, hy + 0.25, 2.0, 2.1);
            }
        }
        else if (snpPose)
        {
            // Un bras levé, deux doigts en V, et une petite étincelle « clic ! » à côté
            double vc = dir > 0 ? 10 : 0;
            Px(g, bodyB, ox, oy, dir > 0 ? 9 : 1, 3, 1, 1); Px(g, bodyB, ox, oy, vc, 1, 1, 3);
            Px(g, bodyB, ox, oy, vc - 0.3, -0.3, 0.5, 1.5); Px(g, bodyB, ox, oy, vc + 0.8, -0.3, 0.5, 1.5);
            if ((snpT / 8) % 2 == 0) { double sc = dir > 0 ? 12.2 : -2.0; Px(g, bShine, ox, oy, sc, -1.2, 0.4, 1.2); Px(g, bShine, ox, oy, sc - 0.4, -0.8, 1.2, 0.4); }
        }
        else if (st == St.Dance && !armsUp)
        {
            // Les bras en rythme : droit, en bas, gauche, les deux
            if (DanceLeftUp) { Px(g, bodyB, ox, oy, 1, 3, 1, 1); Px(g, bodyB, ox, oy, 0, 1, 1, 3); }
            if (DanceRightUp) { Px(g, bodyB, ox, oy, 9, 3, 1, 1); Px(g, bodyB, ox, oy, 10, 1, 1, 3); }
        }
        else if (armsUp)
        {
            Px(g, bodyB, ox, oy, 1, 3, 1, 1); Px(g, bodyB, ox, oy, 0, 1, 1, 3);
            Px(g, bodyB, ox, oy, 9, 3, 1, 1); Px(g, bodyB, ox, oy, 10, 1, 1, 3);
        }
        else if (st == St.Push)
        {
            // Bras tendus vers la fenêtre qu'il pousse
            if (dir > 0) Px(g, bodyB, ox, oy, 11, 2.6, 1.2, 0.8); else Px(g, bodyB, ox, oy, -1.2, 2.6, 1.2, 0.8);
        }
        else if (st == St.Hang || st == St.Ceiling)
        {
            // Bras tendus au-dessus de la tête, mains sur le bord
            // Main après main quand il avance : une main lâche et va plus loin
            bool step = hangMove && hangT > 14 && (frame / 9) % 2 == 0;
            double lh = step && hangDir < 0 ? 0.7 : 0, rh = step && hangDir > 0 ? 0.7 : 0;
            Px(g, bodyB, ox, oy, 1, 3, 1, 1); Px(g, bodyB, ox, oy, 0.4 - lh * 0.4, -1.4 + lh, 1, 4.4 - lh);
            Px(g, bodyB, ox, oy, 9, 3, 1, 1); Px(g, bodyB, ox, oy, 9.6 + rh * 0.4, -1.4 + rh, 1, 4.4 - rh);
            Px(g, bodyB, ox, oy, 0.2 - lh * 0.4, -1.8 + lh, 1.4, 0.8); Px(g, bodyB, ox, oy, 9.4 + rh * 0.4, -1.8 + rh, 1.4, 0.8); // les mains
        }
        else if (st == St.Climb)
        {
            int k = (frame / 8) % 2;
            Px(g, bodyB, ox, oy, 1, 3, 1, 1); Px(g, bodyB, ox, oy, 0, 1 + k, 1, 3 - k);
            Px(g, bodyB, ox, oy, 9, 3, 1, 1); Px(g, bodyB, ox, oy, 10, 2 - k, 1, 2 + k);
        }

        // Pattes
        bool moving = (st == St.Walk && !hover) || st == St.Climb || (st == St.Carry && phase != 1 && phase != 3) || st == St.Sweep || st == St.Trick || st == St.Leave;
        int stepEvery = st == St.Carry ? 3 : Math.Max(2, (int)Math.Round(6 / speed));
        for (int i = 0; i < 4; i++)
        {
            int len = 2;
            if (st == St.Sit || bend) len = 1;
            else if (dragging || st == St.Cling) len = (i + frame / 4) % 2 == 0 ? 2 : 1;
            else if (pushDown) len = 1;
            else if (st == St.Perch) len = (i + frame / 18) % 2 == 0 ? 2 : 1;
            else if (st == St.Hang || st == St.Ceiling) len = (i + frame / 10) % 2 == 0 ? 2 : 1; // il gigote des pattes
            else if (moving && (i + frame / stepEvery) % 2 == 0) len = 1;
            else if (undoTicks > 0 && (i + frame / 3) % 2 == 0) len = 1; // petits pas en arrière
            else if (st == St.Idle && i == 3 && frame % 400 < 90 && (frame / 5) % 2 == 0) len = 1; // il tape du pied
            if (CountPaw() == (dir > 0 ? i : 3 - i)) len = 1; // il lève la patte qu'il compte
            if (skin.Outlined) Px(g, Costumes.B(skin.Outline), ox, oy, 2 + 2 * i - 0.25, 6, 1.5, len + 0.25);
            Px(g, legB, ox, oy, 2 + 2 * i, 6, 1, len);
        }

        // Son costume (son skin)
        Costumes.DrawOver(g, skin.Id, ox, oy, S, frame, look, eyes == "closed" || eyes == "none", st == St.Jump || st == St.Fall);
        if (bfPhase > 0) DrawButterfly(g, ox, oy);
        }

        // Fichier ramassé, porté, déposé ou mangé
        if (bend && phaseTicks < 12) DrawFile(g, ox, oy, dir > 0 ? 11.4 : -2.4, 4.6, 0.9);
        if (carrying && phase == 2) DrawFile(g, ox, oy, 4.5, -3.3, 1);
        if (showFolder)
        {
            double fc = dir > 0 ? 11.3 : -3.7;
            DrawFolder(g, ox, oy, fc, 5.8);
            if (carrying) DrawFile(g, ox, oy, 4.5 + (fc + 0.7 - 4.5) * dropT, -3.3 + (5.2 + 3.3) * dropT, 1 - 0.3 * dropT);
        }
        if (st == St.Eat && phase == 0)
        {
            double t = 1 - phaseTicks / 25.0;
            DrawFile(g, ox, oy, 4.5 + 0.2 * t, -3.3 + 6.8 * t, 1 - 0.7 * t);
        }

        // Balai
        if (st == St.Sweep)
        {
            double sw = Math.Sin(frame / 4.0) * 0.7;
            int sd = dir > 0 ? 1 : -1;
            double hx = sd > 0 ? 10 : 0, bx = sd > 0 ? 12.6 + sw : -3.6 + sw;
            for (int i = 0; i <= 6; i++) Px(g, bWood, ox, oy, hx + (bx + 0.9 - hx) * i / 6.0, 3 + 4 * i / 6.0, 0.55, 0.55);
            Px(g, bStraw, ox, oy, bx, 7, 2.2, 1);
            for (int i = 0; i < 3; i++) Px(g, bDust, ox, oy, bx + rnd.NextDouble() * 2.6 - 0.2, 6.2 + rnd.NextDouble() * 1.2, 0.35, 0.35);
        }

        // Bulle de pensée pendant que Claude réfléchit
        if (thinking.Count > 0 && !sleep && !sulk)
        {
            Px(g, bShine, ox, oy, 9.3, -0.7, 0.6, 0.6);
            Px(g, bShine, ox, oy, 10.1, -1.8, 0.9, 0.9);
            Px(g, bShine, ox, oy, 10.6, -3.8, 3.6, 1.8);
            Px(g, bShine, ox, oy, 10.9, -4.0, 3.0, 2.2);
            int dots = (frame / 12) % 4;
            for (int i = 0; i < dots; i++) Px(g, bGlass, ox, oy, 11.3 + i * 0.85, -3.1, 0.5, 0.5);
        }

        // L'outil que Claude utilise en ce moment
        string tool = st == St.Build ? "marteau" : thinking.Count > 0 && DateTime.Now < toolUntil && !sleep && !sulk && !armsUp ? claudeTool : null;
        if (tool == "loupe")
        {
            Px(g, bWood, ox, oy, 9.4, 3.2, 0.6, 1.6); Px(g, bWood, ox, oy, 9.9, 2.9, 0.5, 0.6);
            Px(g, bHeadset, ox, oy, 9.8, 0.4, 2.6, 2.6);
            Px(g, bSweat, ox, oy, 10.2, 0.8, 1.8, 1.8);
            Px(g, bShine, ox, oy, 10.4, 1.0, 0.5, 0.5);
        }
        else if (tool == "marteau")
        {
            if ((frame / 8) % 2 == 0) { Px(g, bWood, ox, oy, 10.4, 1.4, 0.5, 2.4); Px(g, bHeadset, ox, oy, 9.7, 0.5, 2.0, 1.0); }
            else
            {
                Px(g, bWood, ox, oy, 10.0, 3.2, 1.8, 0.5); Px(g, bHeadset, ox, oy, 11.6, 2.6, 1.0, 2.0);
                Px(g, bAlert, ox, oy, 12.8, 4.6, 0.5, 0.5); Px(g, bAlert, ox, oy, 12.4, 5.3, 0.4, 0.4); // étincelles
            }
        }
        else if (tool == "terminal")
        {
            Px(g, bHeadset, ox, oy, 2.6, 3.3, 5.8, 3.4);
            Px(g, bGlass, ox, oy, 2.9, 3.6, 5.2, 2.6);
            using (var green = new SolidBrush(Color.FromArgb(90, 220, 120)))
                for (int i = 0; i < 3; i++)
                {
                    double w = 1.2 + ((frame / 6 + i * 3) % 5) * 0.7;
                    Px(g, green, ox, oy, 3.2, 3.9 + i * 0.7, Math.Min(w, 4.4), 0.35);
                }
            if ((frame / 10) % 2 == 0) Px(g, bShine, ox, oy, 7.5, 5.3, 0.4, 0.5); // curseur qui clignote
        }
        else if (tool == "jumelles")
        {
            Px(g, bOrange, ox, oy, 1.4, 2.0, 1, 1.4); Px(g, bOrange, ox, oy, 8.6, 2.0, 1, 1.4);
            foreach (double ec in new[] { 2.4, 6.4 }) { Px(g, bGlass, ox, oy, ec, 0.4, 2.2, 2.2); Px(g, bSweat, ox, oy, ec + 0.4, 0.8, 1.4, 1.4); Px(g, bShine, ox, oy, ec + 0.5, 0.9, 0.4, 0.4); }
            Px(g, bGlass, ox, oy, 4.6, 1.1, 1.8, 0.6);
        }
        // Une commande de Claude a échoué : il se gratte la tête
        if (scratchTicks > 0 && !sleep)
        {
            Px(g, bOrange, ox, oy, 9.4, -0.6 + ((frame / 5) % 2) * 0.4, 1, 1.4);
            Px(g, bAlert, ox, oy, 4.6, -4, 1.6, 0.5); Px(g, bAlert, ox, oy, 5.8, -3.6, 0.5, 0.9);
            Px(g, bAlert, ox, oy, 5.2, -2.8, 0.6, 0.6); Px(g, bAlert, ox, oy, 5.2, -2.1, 0.5, 0.6); Px(g, bAlert, ox, oy, 5.2, -1.2, 0.5, 0.5);
        }

        // Ctrl+S : coup de tampon
        if (st == St.Stamp)
        {
            bool down = stTicks <= 22;
            double sr = down ? 4.6 : 0.6 + (40 - stTicks) * 0.05;
            Px(g, bWood, ox, oy, 11.1, sr - 1.6, 0.6, 1.8);
            Px(g, bPopRed, ox, oy, 10.5, sr, 1.8, 0.9);
            Px(g, bOrange, ox, oy, 9.4, Math.Min(3, sr - 0.8), 1.4, 0.8);
        }
        // Ctrl+C : il tient une copie ; Ctrl+V : la photocopie sort
        if (holdingCopy && DateTime.Now < copyUntil && !armsUp && !sleep) DrawFile(g, ox, oy, 9.6, 0.2, 0.8);
        if (copyFlash > 0)
        {
            double t = 1 - copyFlash / 40.0;
            DrawFile(g, ox, oy, 9.6 + t * 2.4, 0.2 - t * 3.6, 0.8);
            DrawFile(g, ox, oy, 9.6 - t * 1.2, 0.2 - t * 2.4, 0.8);
            if (copyFlash > 30) Px(g, bShine, ox, oy, 8.6, -1.6, 4, 0.6); // flash
        }
        // Il fait au revoir
        if (st == St.Wave) Px(g, bOrange, ox, oy, 10 + ((frame / 6) % 2) * 0.6, 0.2, 1, 2.6);
        // Gâteau d'anniversaire
        if (st == St.Cake)
        {
            using (var cream = new SolidBrush(Color.FromArgb(255, 245, 235)))
            using (var cake = new SolidBrush(Color.FromArgb(230, 140, 160)))
            {
                Px(g, cake, ox, oy, 2.6, 4.6, 5.8, 3.4);
                Px(g, cream, ox, oy, 2.4, 4.2, 6.2, 0.9);
                Px(g, cream, ox, oy, 3.0, 5.1, 0.6, 0.6); Px(g, cream, ox, oy, 5.2, 5.1, 0.6, 0.6); Px(g, cream, ox, oy, 7.2, 5.1, 0.6, 0.6);
            }
            Px(g, bPopRed, ox, oy, 5.3, 2.6, 0.5, 1.6);
            Px(g, (frame / 4) % 2 == 0 ? bAlert : bPopRed, ox, oy, 5.25, 1.9 - ((frame / 4) % 2) * 0.2, 0.6, 0.8);
        }
        // Il fouille la corbeille, puis brandit sa trouvaille
        if (st == St.Rummage && stTicks <= 80)
        {
            switch (rummageItem)
            {
                case 0: Px(g, bAlert, ox, oy, 4, -2.6, 3, 0.7); Px(g, bAlert, ox, oy, 3.6, -3.3, 0.7, 0.9); Px(g, bAlert, ox, oy, 6.7, -3.3, 0.7, 0.9); break;
                case 1:
                    using (var sock = new SolidBrush(Color.FromArgb(120, 160, 220)))
                    { Px(g, sock, ox, oy, 4.8, -3.6, 1.2, 2.4); Px(g, sock, ox, oy, 4.8, -1.6, 2.4, 1.0); Px(g, bShine, ox, oy, 4.8, -3.0, 1.2, 0.4); }
                    break;
                default: Px(g, bLine, ox, oy, 4.4, -3.4, 2.2, 2.0); Px(g, bPaper, ox, oy, 4.7, -3.1, 1.5, 1.4); break;
            }
        }

        // Quand il s'ennuie : jonglage, yo-yo, lecture
        if (st == St.Juggle)
            for (int i = 0; i < 3; i++)
            {
                double a = frame * 0.12 + i * 2.094;
                Px(g, bBalls[i], ox, oy, 4.8 + Math.Cos(a) * 3.4, -1.8 - Math.Abs(Math.Sin(a)) * 2, 0.9, 0.9);
            }
        if (st == St.YoYo)
        {
            double yy = 4 + (1 + Math.Sin(frame * 0.15)) * 1.6;
            Px(g, bLine, ox, oy, 10.4, 3.6, 0.15, yy - 3.6);
            Px(g, bBalls[0], ox, oy, 10, yy, 1, 1);
        }
        if (st == St.Read)
        {
            Px(g, bBook, ox, oy, 2.6, 2.3, 5.8, 2.9);
            Px(g, bPaper, ox, oy, 2.9, 2.5, 2.5, 2.4); Px(g, bPaper, ox, oy, 5.6, 2.5, 2.5, 2.4);
            for (int i = 0; i < 3; i++) { Px(g, bLine, ox, oy, 3.2, 3.0 + i * 0.6, 1.9, 0.18); Px(g, bLine, ox, oy, 5.9, 3.0 + i * 0.6, 1.9, 0.18); }
            if (frame % 200 < 12) Px(g, bPaper, ox, oy, 5.4 - (frame % 200) / 4.0, 2.4, 0.4, 2.6); // il tourne la page
        }
        if (st == St.Bubbles) DrawSoapWand(g, ox, oy);

        if (sleep)
        {
            int n = (frame / 20) % 3;
            for (int k = 0; k <= n; k++) DrawZ(g, ox + (9 + k) * S, 4 * S - (k + 1) * S - S / 2, Math.Max(1, S / 3));
        }

        if (alertTicks > 0 && (frame / 8) % 2 == 0 && !(carrying && phase == 2))
        {
            Px(g, bAlert, ox, 4 * S, 5, -4, 1, 1.6);
            Px(g, bAlert, ox, 4 * S, 5, -2, 1, 0.7);
        }

        // Ce qui est posé au sol ne s'écrase pas avec lui
        g.ResetTransform();
        if (st == St.Monitor) DrawMonitors(g, ox, 4 * S);
        if (st == St.Dance) DrawNotes(g, ox, 4 * S);
        DrawDizzy(g, ox, 4 * S);
        if (hicFlash > 0) DrawHic(g, ox + (int)(8.8 * S), 3 * S / 2 - (16 - hicFlash) * S / 12, Math.Max(1, S / 3));
        DrawCount(g, ox);
        int groundY = 4 * S;
        DrawSoap(g, ox, groundY);
        DrawBalloon(g, ox, groundY);
        DrawPlane(g, ox, groundY);
        foreach (var d in dust) Px(g, bDust, ox, groundY, d[0], d[1], 0.5 * d[3] / 20.0 + 0.15, 0.5 * d[3] / 20.0 + 0.15);
        if (stampMarkTicks > 0)
        {
            // La marque du tampon par terre
            Px(g, bPopRed, ox, groundY, 10.2, 7.3, 2.4, 0.6);
            Px(g, bPaper, ox, groundY, 10.6, 7.45, 0.5, 0.3); Px(g, bPaper, ox, groundY, 11.6, 7.45, 0.5, 0.3);
        }
        if (st == St.Rummage)
        {
            // La poubelle à côté de lui
            int side = dir > 0 ? 1 : -1;
            double bx = side > 0 ? 11.3 : -3.5;
            Px(g, bLine, ox, groundY, bx, 4.4, 2.6, 3.6);
            Px(g, bHeadset, ox, groundY, bx + 0.5, 4.8, 0.3, 2.8); Px(g, bHeadset, ox, groundY, bx + 1.4, 4.8, 0.3, 2.8);
            Px(g, bLine, ox, groundY, bx - 0.3 + side * 0.6, 3.4, 3.2, 0.6); // couvercle soulevé
        }
    }

    // ---------- Les bulles de savon ----------
    // Quand il s'ennuie, il trempe son petit anneau, souffle doucement et regarde ses bulles monter puis éclater.
    // Si la souris passe sur une bulle, elle éclate (et il le remarque, à sa façon).
    readonly SolidBrush bSoap = new SolidBrush(Color.FromArgb(150, 210, 240));
    readonly SolidBrush bWand = new SolidBrush(Color.FromArgb(235, 190, 70));
    int SoapCycle { get { return soapT % 90; } }
    bool SoapBlowing { get { return SoapCycle >= 25 && SoapCycle < 55; } }
    double WandC { get { return dir > 0 ? 11.5 : -0.5; } } // le centre de l'anneau, devant sa bouche
    double WandR { get { return SoapCycle < 25 ? Math.Round((2.0 + 1.25 * Math.Sin(SoapCycle / 25.0 * Math.PI)) * 4) / 4 : 2.0; } } // il le trempe, puis le lève
    double Thin { get { return Math.Max(0.25, 1.0 / S); } } // un trait d'au moins un pixel

    void UpdateSoap()
    {
        bool on = st == St.Bubbles;
        if (on && !soapWas)
        {
            soapT = 0; soapPopped = 0;
            Life.Memory("bulles", "🫧", "Mes premières bulles de savon", "Je m'ennuyais un peu, alors j'ai soufflé des bulles. Elles éclatent toutes, c'est le jeu.");
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (soapDay != today) { soapDay = today; Life.Event("Je m'ennuyais, alors j'ai fait des bulles de savon."); }
        }
        if (!on && soapWas && soapPopped >= 3 && bavard && !BubbleBusy && DateTime.Now >= silenceUntil && rnd.Next(2) == 0)
            Say(Pick(buddy.Taquin
                ? new[] { "Tu as éclaté toutes mes bulles. Bravo, champion.", "Je souffle, tu éclates. Super travail d'équipe." }
                : new[] { "Tu as attrapé mes bulles ! On rejoue quand tu veux.", "Hé, c'était amusant de les voir éclater !" }), 3, null, null, BubbleKind.Pense);
        soapWas = on;
        if (on)
        {
            soapT++;
            if (SoapBlowing && SoapCycle % 8 == 1 && soap.Count < 12)
                soap.Add(new[] { WandC + dir * 0.7, WandR, dir * (0.04 + rnd.NextDouble() * 0.05), -(0.025 + rnd.NextDouble() * 0.02), 60 + rnd.Next(60), 1.0 + 0.5 * rnd.Next(3), rnd.NextDouble() * 6, 0 });
        }
        if (soap.Count == 0) return;
        Point m = PointToClient(Cursor.Position);
        int ox = Side * S, oy = 4 * S;
        foreach (var b in soap)
        {
            // b : colonne, ligne, vitesse x, vitesse y, vie, taille, phase, éclatement
            if (b[7] > 0) { b[7]++; continue; }
            b[0] += b[2] + Math.Sin(frame * 0.1 + b[6]) * 0.012; b[2] *= 0.985;
            b[1] += b[3]; b[4]--;
            double half = b[5] / 2;
            double dx = m.X - (ox + b[0] * S), dy = m.Y - (oy + b[1] * S);
            bool touched = dx * dx + dy * dy < (half + 0.4) * (half + 0.4) * S * S;
            if (touched) soapPopped++;
            if (touched || b[4] <= 0 || b[1] - half < -3.8 || b[0] - half < -3.8 || b[0] + half > 14.8) b[7] = 1;
        }
        soap.RemoveAll(b => b[7] > 6);
    }

    void DrawSoapWand(Graphics g, int ox, int oy)
    {
        double c = WandC, r = WandR, k = 0.75, t = Thin;
        Px(g, bWand, ox, oy, dir > 0 ? c - 0.5 : c + 0.5 - t, r + k, t, Math.Max(t, 3.75 - (r + k))); // le manche, jusqu'à sa main
        Px(g, bWand, ox, oy, c - k + 0.25, r - k, 2 * k - 0.5, t); Px(g, bWand, ox, oy, c - k + 0.25, r + k - t, 2 * k - 0.5, t);
        Px(g, bWand, ox, oy, c - k, r - k + 0.25, t, 2 * k - 0.5); Px(g, bWand, ox, oy, c + k - t, r - k + 0.25, t, 2 * k - 0.5);
        if (SoapBlowing) Px(g, bSoap, ox, oy, c + dir * 0.25 - 0.25, r - 0.25, 0.5, 0.5); // le film de savon qui gonfle
    }

    void DrawSoap(Graphics g, int ox, int oy)
    {
        foreach (var b in soap)
        {
            double c = b[0], r = b[1], s = b[5], h = s / 2, t = Thin;
            if (b[7] > 0)
            {
                // Pop ! quatre petites gouttes qui partent en diagonale
                double d = (h + b[7] * 0.12) * 0.8;
                Px(g, bSoap, ox, oy, c - d - 0.12, r - d - 0.12, t, t); Px(g, bSoap, ox, oy, c + d - 0.12, r - d - 0.12, t, t);
                Px(g, bSoap, ox, oy, c - d - 0.12, r + d - 0.12, t, t); Px(g, bSoap, ox, oy, c + d - 0.12, r + d - 0.12, t, t);
                continue;
            }
            Px(g, bSoap, ox, oy, c - h + 0.25, r - h, s - 0.5, t); Px(g, bSoap, ox, oy, c - h + 0.25, r + h - t, s - 0.5, t);
            Px(g, bSoap, ox, oy, c - h, r - h + 0.25, t, s - 0.5); Px(g, bSoap, ox, oy, c + h - t, r - h + 0.25, t, s - 0.5);
            Px(g, bShine, ox, oy, c - h + 0.3, r - h + 0.3, t, t); // le petit reflet
        }
    }

    // ---------- Le ballon ----------
    // Quand il s'ennuie, il gonfle un ballon, joues gonflées, en trois grandes bouffées. Ensuite, au choix du hasard :
    // il le garde au bout de sa ficelle, il lui échappe et part en zigzag en se dégonflant, ou il souffle trop fort et POP !
    // Si la souris touche le ballon, il éclate aussi (et il le remarque, à sa façon).
    const int BlPuff = 45;
    static readonly SolidBrush[] BlBrushes = { new SolidBrush(Color.FromArgb(230, 80, 80)), new SolidBrush(Color.FromArgb(90, 160, 230)), new SolidBrush(Color.FromArgb(250, 200, 60)), new SolidBrush(Color.FromArgb(120, 200, 120)) };
    bool BlBlowing { get { return blT % BlPuff >= 15; } }

    void UpdateBalloon(Rectangle wa)
    {
        bool on = st == St.Balloon;
        if (on && !blWas)
        {
            blT = 0; blPhase = 0; blRad = 0.6; blRecoil = 0; blBits.Clear();
            int k = rnd.Next(10);
            blKind = k < 5 ? 0 : k < 8 ? 1 : 2; // 0 : il le garde, 1 : il s'échappe, 2 : il éclate
            blColor = rnd.Next(BlBrushes.Length);
            Life.Memory("ballon", "🎈", "Mon premier ballon", "Je m'ennuyais, alors j'ai gonflé un ballon. Trois grandes bouffées, les joues toutes rondes.");
        }
        blWas = on;
        if (!on) { blPhase = -1; blBits.Clear(); return; }
        blT++;
        if (blRecoil > 0) { blRecoil--; if (OnFloor()) x = Math.Max(MinX(wa), Math.Min(MaxX(wa), x - dir * S * 0.45)); } // POP ! il recule d'un coup
        foreach (var b in blBits) { b[0] += b[2]; b[1] += b[3]; b[3] += 0.03; b[4]--; }
        blBits.RemoveAll(b => b[4] <= 0);
        Point m = PointToClient(Cursor.Position);
        double mdx = m.X - (Side * S + blC * S), mdy = m.Y - (4 * S + blR * S);
        bool touched = (blPhase == 0 || blPhase == 1) && blRad > 1.0 && mdx * mdx + mdy * mdy < blRad * blRad * S * S;

        if (blPhase == 0)
        {
            // Il gonfle : il inspire, puis souffle (le ballon grossit devant sa bouche)
            stTicks = Math.Max(stTicks, 30);
            if (BlBlowing) blRad += 0.012;
            blC = dir > 0 ? 10 + blRad : 1 - blRad; blR = 2.4;
            if (touched) { BlPop(true); return; }
            if (blKind == 2 && blRad >= 1.95) { BlPop(false); return; }
            if (blKind != 2 && blT >= 3 * BlPuff)
            {
                if (blKind == 0)
                {
                    blPhase = 1; blT = 0; Feel("content", 6);
                    BlDayEvent("J'ai gonflé un ballon et je l'ai gardé un moment au bout de sa ficelle.");
                }
                else
                {
                    blPhase = 2; blT = 0; Feel("peur", 2);
                    blVc = dir * 0.3; blVr = -0.15;
                    BlDayEvent("J'ai gonflé un ballon, il m'a échappé et il est parti en zigzag en se dégonflant. Pfffrrt !");
                }
            }
            return;
        }
        if (blPhase == 1)
        {
            // Il le tient par la ficelle : le ballon monte doucement au-dessus de sa main et se balance
            double a = Math.Min(1, blT / 25.0);
            double tc = dir > 0 ? 12.6 : -1.6, tr = -1.2 + Math.Sin(frame * 0.06) * 0.3;
            double sc = dir > 0 ? 10 + blRad : 1 - blRad;
            blC = sc + (tc - sc) * a; blR = 2.4 + (tr - 2.4) * a;
            if (touched) BlPop(true);
            return;
        }
        if (blPhase == 2)
        {
            // Il s'échappe : il file en zigzag dans tous les sens et se dégonfle
            if (blT % 5 == 0) { blVc = (rnd.NextDouble() - 0.5) * 0.8; blVr = (rnd.NextDouble() - 0.6) * 0.6; }
            blC += blVc; blR += blVr;
            blRad = Math.Max(0.35, blRad - 0.025);
            if (blC - blRad < -3.8) { blC = -3.8 + blRad; blVc = Math.Abs(blVc); }
            if (blC + blRad > 14.8) { blC = 14.8 - blRad; blVc = -Math.Abs(blVc); }
            if (blR - blRad < -3.8) { blR = -3.8 + blRad; blVr = Math.Abs(blVr); }
            if (blR + blRad > 7.4) { blR = 7.4 - blRad; blVr = -Math.Abs(blVr); }
            stTicks = Math.Max(stTicks, 30);
            if (blT >= 55) { blPhase = 3; blT = 0; stTicks = 90; }
            return;
        }
        if (blPhase == 3)
        {
            // Tout mou, il retombe par terre à côté de lui
            if (blR < 7.5) { blR = Math.Min(7.5, blR + 0.12); stTicks = Math.Max(stTicks, 60); return; }
            if (blT < 1000)
            {
                blT = 1000; Feel("bof", 4);
                if (bavard && !BubbleBusy && DateTime.Now >= silenceUntil && rnd.Next(2) == 0)
                    Say(Pick(buddy.Taquin
                        ? new[] { "Tu n'as rien vu. Rien du tout.", "Il voulait sa liberté. Je respecte." }
                        : new[] { "Pfff… il s'est dégonflé.", "Raté ! Je ferai un meilleur nœud la prochaine fois." }), 3, null, null, BubbleKind.Pense);
            }
        }
    }

    void BlDayEvent(string text)
    {
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (blDay == today) return;
        blDay = today;
        Life.Event(text);
    }

    void BlPop(bool byMouse)
    {
        blPhase = 4; blT = 0; stTicks = 70;
        squash = 0.9; blRecoil = 6;
        for (int i = 0; i < 9; i++)
        {
            double a = i * Math.PI * 2 / 9 + rnd.NextDouble() * 0.4;
            blBits.Add(new[] { blC, blR, Math.Cos(a) * 0.3, Math.Sin(a) * 0.3 - 0.1, 18 + rnd.Next(10) });
        }
        Feel(byMouse ? "vexe" : "peur", 3);
        BlDayEvent(byMouse ? "J'avais gonflé un beau ballon, et tu l'as éclaté du bout de ta souris." : "J'ai gonflé un ballon trop fort : il m'a éclaté au nez. Quelle frayeur !");
        if (bavard && !BubbleBusy && DateTime.Now >= silenceUntil && rnd.Next(2) == 0)
            Say(Pick(byMouse
                ? (buddy.Taquin ? new[] { "Tu l'as fait exprès, avoue.", "Mon ballon ! Tu es content de toi ?" } : new[] { "Mon ballon ! …Bon, il était joli quand même.", "Oh ! Tu m'as fait sursauter." })
                : (buddy.Taquin ? new[] { "Bon. J'ai des poumons trop puissants, c'est tout.", "Personne n'a rien entendu." } : new[] { "Ouh là ! J'ai soufflé un peu trop fort.", "POP ! J'ai encore les oreilles qui sifflent." })),
                3, null, null, BubbleKind.Pense);
    }

    void DrawBalloonDisc(Graphics g, Brush b, int ox, int oy, double c, double r, double rad)
    {
        double ry = rad * 1.15; // un ballon, c'est un peu plus haut que large
        for (double yy = -ry; yy < ry; yy += 0.5)
        {
            double mid = (yy + 0.25) / ry;
            if (mid >= 1) continue;
            double hw = Math.Round(rad * Math.Sqrt(1 - mid * mid) * 2) / 2;
            if (hw > 0) Px(g, b, ox, oy, c - hw, r + yy, 2 * hw, 0.5);
        }
        if (rad > 0.8) Px(g, bShine, ox, oy, c - rad * 0.55, r - ry * 0.6, 0.5, 0.5); // le petit reflet
    }

    void DrawBalloon(Graphics g, int ox, int oy)
    {
        if (st != St.Balloon) return;
        var b = BlBrushes[blColor];
        foreach (var p in blBits) Px(g, b, ox, oy, p[0] - 0.2, p[1] - 0.2, 0.4, 0.4); // les morceaux qui volent
        if (blPhase == 0)
        {
            Px(g, b, ox, oy, dir > 0 ? 9.0 : 1.0, 2.25, 1.0, 0.3); // l'embout, dans sa bouche
            DrawBalloonDisc(g, b, ox, oy, blC, blR, blRad);
        }
        else if (blPhase == 1)
        {
            double hc = dir > 0 ? 10.6 : 0.4, hr = 3.4, ec = blC, er = blR + blRad * 1.15 + 0.3;
            for (int i = 0; i < 8; i++)
            {
                double t = i / 8.0;
                Px(g, bLine, ox, oy, hc + (ec - hc) * t + Math.Sin(t * 3 + frame * 0.1) * 0.15, hr + (er - hr) * t - 0.5, Thin, 0.55); // la ficelle
            }
            Px(g, b, ox, oy, ec - 0.25, er - 0.35, 0.5, 0.35); // le nœud
            DrawBalloonDisc(g, b, ox, oy, blC, blR, blRad);
        }
        else if (blPhase == 2) DrawBalloonDisc(g, b, ox, oy, blC, blR, blRad);
        else if (blPhase == 3)
        {
            if (blR < 7.5) DrawBalloonDisc(g, b, ox, oy, blC, blR, 0.35);
            else { Px(g, b, ox, oy, blC - 0.6, 7.5, 1.2, 0.4); Px(g, b, ox, oy, blC + 0.6, 7.6, 0.3, 0.3); } // tout mou, par terre
        }
    }

    // ---------- L'avion en papier ----------
    // Quand il s'ennuie, il plie une feuille en avion et le lance. L'avion file, fait demi-tour en l'air et revient :
    // soit il le rattrape fièrement, soit il se le prend sur la tête (bonk !), soit l'avion pique du nez tout de suite.
    // Si la souris touche l'avion en vol, il tombe en vrille.
    int apT, apPhase = -1, apKind, apThrows; bool apWas, apSaid; double apU, apR, apPu, apPr, apVr, apLieU = double.NaN; string apDay;
    double ApC(double u) { return dir > 0 ? u : 11 - u; } // de « devant lui » vers la colonne à l'écran

    void UpdatePlane()
    {
        bool on = st == St.Plane;
        if (on && !apWas)
        {
            apT = 0; apPhase = 0; apThrows = 0; apSaid = false; apLieU = double.NaN;
            Life.Memory("avion", "✈️", "Mon premier avion en papier", "Je m'ennuyais, alors j'ai plié une feuille en avion. Il vole… plus ou moins.");
        }
        apWas = on;
        if (!on) { apPhase = -1; return; }
        apT++;
        apPu = apU; apPr = apR;
        if (apPhase == 0)
        {
            // Il plie la feuille, en trois coups
            stTicks = Math.Max(stTicks, 30);
            apU = 11.0; apR = 3.0;
            if (apT >= 60) { apPhase = 1; apT = 0; }
            return;
        }
        if (apPhase == 1)
        {
            // Il vise, l'avion levé au-dessus de lui, puis le lance
            stTicks = Math.Max(stTicks, 30);
            apU = 9.5; apR = -0.6;
            if (apT >= 18)
            {
                apPhase = 2; apT = 0; apThrows++; squash = -0.3;
                int k = rnd.Next(10);
                apKind = k < 5 ? 0 : k < 8 ? 1 : 2; // 0 : il le rattrape, 1 : sur la tête, 2 : il pique du nez
            }
            return;
        }
        if (apPhase == 2)
        {
            // En vol : tout droit, puis demi-tour par en haut, puis retour vers lui
            stTicks = Math.Max(stTicks, 30);
            int t = apT;
            const double Rad = 1.4;
            if (t <= 12) { apU = 9.5 + 0.25 * t; apR = -0.6 - 0.03 * t; }
            else if (apKind == 2) { apPhase = 4; apT = 0; apVr = 0.05; return; }
            else if (t <= 48)
            {
                double a = (t - 12) / 36.0 * Math.PI;
                apU = 12.5 + Math.Sin(a) * Rad; apR = -0.96 - Rad + Math.Cos(a) * Rad;
            }
            else
            {
                double f = Math.Min(1, (t - 48) / 26.0);
                double tu = apKind == 0 ? 10.6 : 6.5, tr = apKind == 0 ? 3.0 : -0.2;
                apU = 12.5 + (tu - 12.5) * f; apR = -0.96 - 2 * Rad + (tr + 0.96 + 2 * Rad) * f;
                if (f >= 1)
                {
                    if (apKind == 0)
                    {
                        apPhase = 3; apT = 0; Feel(apThrows == 1 ? "fier" : "content", 3);
                        ApDayEvent("J'ai plié un avion en papier, il a fait demi-tour en l'air et je l'ai rattrapé. Pilote d'élite !");
                    }
                    else
                    {
                        apPhase = 4; apT = 0; apVr = 0; squash = 0.6; dizzyTicks = 60; Feel("vexe", 3);
                        ApDayEvent("J'ai lancé un avion en papier. Il a fait demi-tour… et il m'est revenu en plein sur la tête.");
                        ApThink(buddy.Taquin
                            ? new[] { "Personne n'a vu ça. Personne.", "C'est l'avion qui visait mal, pas moi." }
                            : new[] { "Aïe ! Il revient trop bien, celui-là.", "Bonk ! Bon, il sait faire demi-tour au moins." });
                    }
                    return;
                }
            }
            // La souris le touche en plein vol : il part en vrille
            Point m = PointToClient(Cursor.Position);
            double dx = m.X - (Side * S + ApC(apU) * S), dy = m.Y - (4 * S + apR * S);
            if (t > 3 && dx * dx + dy * dy < 1.0 * S * S)
            {
                apPhase = 4; apT = 0; apVr = 0.02; Feel("vexe", 3);
                ApDayEvent("J'ai lancé un avion en papier, et ta souris l'a abattu en plein vol.");
                ApThink(buddy.Taquin
                    ? new[] { "Abattu en plein vol. Merci, la tour de contrôle.", "C'était un vol pacifique, tu sais." }
                    : new[] { "Hé ! Mon avion !", "Oups, collision avec ta souris !" });
            }
            return;
        }
        if (apPhase == 3)
        {
            // Rattrapé ! Il le garde un instant dans la main, puis le relance
            apU = 10.6; apR = 3.0;
            if (apT >= 30) { apPhase = 1; apT = 0; }
            return;
        }
        if (apPhase == 4)
        {
            // Il tombe (vrille, bonk ou piqué), puis reste par terre
            stTicks = Math.Max(stTicks, 30);
            apVr = Math.Min(0.25, apVr + 0.02);
            apR += apVr; apU = Math.Max(-3.0, Math.Min(14.0, apU + 0.04));
            if (apR >= 7.6)
            {
                apLieU = apU; apPhase = 5; apT = 0;
                if (apKind == 2) { ApFlop(); ApDayEvent("J'ai plié un avion en papier. Il a piqué du nez direct. Il faut que je revoie mes plans."); }
            }
            return;
        }
        if (apPhase == 5)
        {
            // Il regarde son avion par terre… et en plie un autre
            if (apT >= 50) { apPhase = 0; apT = 0; }
        }
    }

    void ApFlop()
    {
        Feel("bof", 3);
        ApThink(buddy.Taquin
            ? new[] { "Il est aérodynamique comme une brique.", "Il voulait atterrir. Il a atterri." }
            : new[] { "Plouf… Je plierai mieux les ailes.", "Raté ! Le prochain volera mieux." });
    }

    void ApThink(string[] lines)
    {
        if (apSaid || !bavard || BubbleBusy || DateTime.Now < silenceUntil || rnd.Next(2) != 0) return;
        apSaid = true; // au plus une petite pensée par séance d'avions
        Say(Pick(lines), 3, null, null, BubbleKind.Pense);
    }

    void ApDayEvent(string text)
    {
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (apDay == today) return;
        apDay = today;
        Life.Event(text);
    }

    // Un morceau de l'avion, décrit pour un avion tourné vers la droite (hx = 1) et retourné sinon
    void ApPiece(Graphics g, Brush b, int ox, int oy, double c, int hx, double x, double y, double w, double h)
    {
        Px(g, b, ox, oy, hx > 0 ? c + x : c - x - w, y, w, h);
    }

    void DrawPlaneAt(Graphics g, int ox, int oy, double c, double r, int hx, double tilt)
    {
        tilt = Math.Max(-1, Math.Min(1, tilt));
        ApPiece(g, bPaper, ox, oy, c, hx, -1.0, r - 0.5 - tilt * 0.6, 0.6, 0.75); // l'aile, haute à l'arrière
        ApPiece(g, bPaper, ox, oy, c, hx, -0.4, r - 0.25, 0.7, 0.5);
        ApPiece(g, bPaper, ox, oy, c, hx, 0.3, r - 0.1 + tilt * 0.5, 0.6, 0.25); // le nez
        ApPiece(g, bLine, ox, oy, c, hx, -0.9, r + 0.25 - tilt * 0.3, 1.4, Thin); // le pli du dessous
    }

    void DrawPlane(Graphics g, int ox, int oy)
    {
        if (st != St.Plane || apPhase < 0) return;
        if (!double.IsNaN(apLieU))
        {
            // L'avion raté, tout froissé par terre
            double lc = ApC(apLieU);
            Px(g, bPaper, ox, oy, lc - 0.9, 7.55, 1.8, 0.35);
            Px(g, bPaper, ox, oy, lc + (dir > 0 ? 0.7 : -1.0), 7.25, 0.3, 0.35);
            Px(g, bLine, ox, oy, lc - 0.8, 7.85, 1.6, Thin);
        }
        if (apPhase == 5) return;
        int hd = dir > 0 ? 1 : -1;
        double c = ApC(apU);
        if (apPhase == 0)
        {
            // La feuille qui se plie : carrée, puis en deux, puis en avion
            int stage = apT / 20;
            if (stage == 0) { Px(g, bPaper, ox, oy, c - 0.8, 2.2, 1.6, 1.6); Px(g, bLine, ox, oy, c - 0.8, 3.0, 1.6, Thin); }
            else if (stage == 1) { Px(g, bPaper, ox, oy, c - 0.8, 2.7, 1.6, 0.9); Px(g, bLine, ox, oy, c - 0.8, 3.6 - Thin, 1.6, Thin); }
            else DrawPlaneAt(g, ox, oy, c, apR, hd, 0);
            return;
        }
        if (apPhase == 1 || apPhase == 3) { DrawPlaneAt(g, ox, oy, c, apR, hd, 0); return; }
        // En vol : il regarde dans le sens où il avance, le nez qui monte ou qui descend
        double dc = c - ApC(apPu), dr = apR - apPr;
        int hx = dc > 0.001 ? 1 : dc < -0.001 ? -1 : hd;
        double tilt = Math.Abs(dc) > 0.01 ? dr / Math.Abs(dc) : (dr > 0 ? 1 : dr < 0 ? -1 : 0);
        if (apPhase == 4 && apKind != 0 && apT % 8 < 4) hx = -hx; // en vrille
        DrawPlaneAt(g, ox, oy, c, apR, hx, tilt);
    }

    // ---------- Le hoquet ----------
    // Après avoir avalé une fenêtre, ça passe parfois mal : un petit « hic » de temps en temps.
    // Comme chez les humains, une bonne frayeur (l'attraper) le fait passer.
    void StartHiccups()
    {
        hiccupLeft = rnd.Next(5, 10);
        hicNext = rnd.Next(70, 120);
        hicCount = 0;
    }

    void UpdateHiccups()
    {
        if (hicFlash > 0) hicFlash--;
        bool calm = !dragging && OnFloor() && st != St.Fall && st != St.Jump && st != St.Drag;
        if (hicScared && calm)
        {
            hicScared = false;
            Feel("content", 4);
            Life.Event("J'avais le hoquet. Tu m'as attrapé par surprise et il est parti d'un coup !");
            if (bavard && !BubbleBusy && DateTime.Now >= silenceUntil)
                Say(buddy.Taquin ? "Tu m'as fait peur ! …Hé, mon hoquet est parti. Bon, merci quand même." : "Oh ! Tu m'as fait peur… mais mon hoquet est parti ! Merci.", 4, null, null);
        }
        if (hiccupLeft <= 0 || !calm) return;
        if (st == St.Sleep || st == St.Yawn || st == St.Trick || st == St.Climb || st == St.Hang || st == St.Eat) return;
        if (--hicNext > 0) return;
        hiccupLeft--; hicCount++;
        hicFlash = 16; squash = -0.5; blink = 0;
        hicNext = rnd.Next(55, 150); // entre 1,5 et 4,5 secondes
        if (hiccupLeft > 0) return;
        Life.Event("Après avoir avalé une fenêtre, j'ai eu le hoquet : " + hicCount + " « hic » d'affilée. Je mâcherai mieux la prochaine fois.");
        if (bavard && !BubbleBusy && DateTime.Now >= silenceUntil && rnd.Next(2) == 0)
            Say(Pick(new[] { "Ah… c'est passé.", "Fini, le hoquet. Je mâcherai mieux la prochaine fois.", "Ouf. Plus jamais je n'avale une fenêtre aussi vite." }), 3, null, null, BubbleKind.Pense);
    }

    // ---------- L'éternuement ----------
    // Quand un papillon repart de sa tête, ou après avoir fouillé une poubelle poussiéreuse, ça le chatouille :
    // « a… a… » il se cambre en plissant les yeux, puis ATCHOUM ! il s'aplatit, recule d'un coup et un petit
    // nuage part devant lui. Pas de bulle (sauf parfois une petite excuse) : juste une animation.
    const int SnzBoom = 45, SnzEnd = 80;
    string snzWhy;

    void WantSneeze(int wait, string why)
    {
        if (snzT > 0 || snzWait >= 0) return;
        snzWait = wait; snzWhy = why;
    }

    void UpdateSneeze(Rectangle wa)
    {
        bool calm = !dragging && OnFloor() && (st == St.Idle || st == St.Walk || st == St.Sit);
        if (snzT == 0)
        {
            if (snzWait < 0) return;
            if (snzWait > 0) { snzWait--; return; }
            if (!calm || trpT > 0 || tmT > 0 || ccT > 0 || hiccupLeft > 0 || bfPhase == 1 || bfPhase == 2) { if (rnd.Next(300) == 0) snzWait = -1; return; } // ça finit par passer
            snzWait = -1; snzT = 1;
            if (st == St.Walk) SetState(St.Idle, SnzEnd);
            return;
        }
        if (!calm) { snzT = 0; return; } // attrapé en plein « a… a… » : ça lui coupe l'envie
        stTicks = Math.Max(stTicks, 10);
        blink = 0;
        if (snzT == SnzBoom)
        {
            squash = 0.9;
            for (int i = 0; i < 9; i++)
                dust.Add(new[] { (dir > 0 ? 10.5 : 0.5) + dir * rnd.NextDouble(), 2.4 + rnd.NextDouble() * 1.2, dir * (0.25 + rnd.NextDouble() * 0.35), 12 + rnd.Next(8) });
        }
        if (snzT > SnzBoom && snzT <= SnzBoom + 6) x = Math.Max(MinX(wa), Math.Min(MaxX(wa), x - dir * S * 0.45)); // le recul
        if (++snzT < SnzEnd) return;
        snzT = 0;
        Sneezed();
    }

    void Sneezed()
    {
        bool pap = snzWhy == "papillon";
        Life.Memory("atchoum", "🤧", "Mon premier éternuement", pap ? "Un papillon m'a chatouillé le nez en repartant. ATCHOUM !" : "J'ai fouillé une poubelle pleine de poussière. ATCHOUM !");
        Life.Event(pap ? "Le papillon m'a chatouillé le nez en s'envolant : j'ai éternué." : "Il y avait plein de poussière dans la poubelle : j'ai éternué.");
        if (bavard && !BubbleBusy && DateTime.Now >= silenceUntil && rnd.Next(3) == 0)
            Say(Pick(buddy.Taquin
                ? (pap ? new[] { "Il l'a fait exprès, ce papillon.", "Pas de « à tes souhaits » ? Sympa." } : new[] { "Tu pourrais faire le ménage dans ta corbeille, quand même.", "Pas de « à tes souhaits » ? Sympa." })
                : (pap ? new[] { "Pardon ! Ses ailes m'ont chatouillé le nez.", "Atchoum… Oh pardon, petit papillon." } : new[] { "Pardon ! Toute cette poussière…", "Atchoum ! Ça chatouille, la poussière." })),
                3, null, null, BubbleKind.Pense);
    }

    // ---------- Le Gestionnaire des tâches ----------
    // Tu ouvres le Gestionnaire des tâches : il a peur que tu le fermes. Il se cache les yeux avec les mains
    // en tremblant (une main glisse parfois pour regarder), puis il est soulagé quand tu le refermes.
    // Une seule grosse frayeur par jour : après, il s'y fait.
    const int TmEnd = 150;

    void WatchTaskManager(string proc, string cls, DateTime now)
    {
        bool open = string.Equals(proc, "taskmgr", StringComparison.OrdinalIgnoreCase) || cls == "TaskManagerWindow";
        if (open == tmOpen) return;
        tmOpen = open;
        if (!open)
        {
            // Refermé : ouf, il est toujours là
            if (!tmScared) return;
            tmScared = false;
            Feel("content", 4);
            if (bavard && !BubbleBusy && now >= silenceUntil && !Busy() && rnd.Next(2) == 0)
                Say(Pick(buddy.Taquin
                    ? new[] { "Ouf. J'ai bien cru que tu allais cliquer sur « Fin de tâche ».", "Bon. Je t'ai à l'œil, maintenant." }
                    : new[] { "Ouf… tu ne m'as pas fermé.", "Pfiou ! Je suis toujours là." }), 3, null, null, BubbleKind.Pense);
            return;
        }
        string today = now.ToString("yyyy-MM-dd");
        if (tmDay == today) return;
        tmDay = today;
        tmScared = true;
        Feel("peur", 5);
        Life.Memory("gestionnaire", "😱", "Le Gestionnaire des tâches", "Tu as ouvert le Gestionnaire des tâches. J'ai cru que tu allais me fermer, alors je me suis caché les yeux.");
        Life.Event("Tu as ouvert le Gestionnaire des tâches. Je me suis caché les yeux, au cas où.");
        if (bavard && !BubbleBusy && now >= silenceUntil && !Busy())
            Say(Pick(buddy.Taquin
                ? new[] { "Le Gestionnaire des tâches ?! Je te préviens, je consomme presque rien !", "Si tu cliques sur « Fin de tâche », je hante ton ordi." }
                : new[] { "Le Gestionnaire des tâches ?! Tu ne vas pas me fermer, hein ?", "Oh non… Je suis un tout petit programme très sage, moi !" }), 4, null, null);
        if (Busy() || hover || bouncy || trpT > 0 || snzT > 0 || hiccupLeft > 0 || bfPhase != 0) return;
        if (st != St.Idle && st != St.Walk && st != St.Sit) return;
        tmT = 1;
        SetState(St.Idle, TmEnd);
    }

    void UpdateTaskFright()
    {
        if (tmT == 0) return;
        if (dragging || !OnFloor() || st != St.Idle) { tmT = 0; return; } // attrapé ou parti ailleurs : on oublie
        stTicks = Math.Max(stTicks, 10);
        blink = 0;
        if (++tmT < TmEnd) return;
        tmT = 0;
    }

    // ---------- La photo ----------
    // Tu fais une capture d'écran (Win+Maj+S, Impr. écran, Outil Capture) : pendant ce temps il est caché,
    // et quand l'outil se referme il prend la pose, le V de la victoire et un grand sourire… trop tard.
    // Au plus une fois tous les quarts d'heure, pour que ça reste drôle.
    const int SnpEnd = 110;

    void WatchSnip(DateTime now)
    {
        string proc = Activity.ForegroundName();
        bool open = string.Equals(proc, "ScreenClippingHost", StringComparison.OrdinalIgnoreCase)
                 || string.Equals(proc, "SnippingTool", StringComparison.OrdinalIgnoreCase);
        if (open == snpOpen) return;
        snpOpen = open;
        if (open || now < snpNext) return;
        if (Busy() || hover || bouncy || trpT > 0 || snzT > 0 || tmT > 0 || ccT > 0 || hiccupLeft > 0 || bfPhase != 0) return;
        if (st != St.Idle && st != St.Walk && st != St.Sit) return;
        snpNext = now.AddMinutes(15);
        snpT = 1;
        SetState(St.Idle, SnpEnd);
        Feel("content", 4);
        string today = now.ToString("yyyy-MM-dd");
        if (snpDay != today)
        {
            snpDay = today;
            Life.Memory("photo", "📸", "La photo ratée", "Tu as fait une capture d'écran. J'ai pris la pose… mais c'était déjà fini.");
            Life.Event("Tu as fait une capture d'écran. J'ai pris la pose, trop tard comme d'habitude.");
        }
        if (bavard && !BubbleBusy && now >= silenceUntil && rnd.Next(2) == 0)
            Say(Pick(buddy.Taquin
                ? new[] { "Tu m'as pris sans mon bon profil, là.", "Trop tard, je posais ! Recommence.", "Une photo sans moi ? Elle ne vaut rien." }
                : new[] { "Attends, j'étais pas prêt ! Refais-la !", "Cheese ! … Ah, c'est déjà pris ?", "J'espère que tu m'as eu sur la photo !" }), 3, null, null, BubbleKind.Pense);
    }

    void UpdateSnipPose()
    {
        if (snpT == 0) return;
        if (dragging || !OnFloor() || st != St.Idle) { snpT = 0; return; } // attrapé ou parti ailleurs : la pose est finie
        stTicks = Math.Max(stTicks, 10);
        if (++snpT < SnpEnd) return;
        snpT = 0;
    }

    // ---------- La calculatrice ----------
    // Tu ouvres la Calculatrice : lui aussi, il calcule ! Il lève ses quatre pattes une par une en comptant
    // (1, 2, 3, 4 en petits chiffres au-dessus de sa tête), puis se gratte la tête : au-delà de 4, il n'a plus de pattes.
    // Au plus une fois toutes les 20 minutes.
    const int CcStep = 20, CcCount = 4 * CcStep, CcEnd = CcCount + 45;

    void WatchCalc(string proc, string title, DateTime now)
    {
        bool open = string.Equals(proc, "CalculatorApp", StringComparison.OrdinalIgnoreCase)
                 || string.Equals(proc, "calc", StringComparison.OrdinalIgnoreCase)
                 || string.Equals(proc, "Calculator", StringComparison.OrdinalIgnoreCase)
                 || (string.Equals(proc, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)
                     && (title == "Calculatrice" || title == "Calculator"));
        if (open == ccOpen) return;
        ccOpen = open;
        if (!open || now < ccNext) return;
        if (Busy() || hover || bouncy || trpT > 0 || snzT > 0 || tmT > 0 || snpT > 0 || hiccupLeft > 0 || bfPhase != 0) return;
        if (st != St.Idle && st != St.Walk && st != St.Sit) return;
        ccNext = now.AddMinutes(20);
        ccT = 1;
        SetState(St.Idle, CcEnd);
        string today = now.ToString("yyyy-MM-dd");
        if (ccDay != today)
        {
            ccDay = today;
            Life.Memory("calculatrice", "🧮", "Le calcul sur les pattes", "Tu as ouvert la Calculatrice. J'ai voulu t'aider : j'ai compté sur mes pattes… jusqu'à 4.");
            Life.Event("Tu as sorti la Calculatrice. Moi, j'ai compté sur mes pattes : 4. Je ne sais pas aller plus loin.");
        }
    }

    // La patte levée en ce moment (0 à 3), ou -1
    int CountPaw()
    {
        if (ccT <= 0 || ccT >= CcCount || dragging) return -1;
        return (ccT - 1) / CcStep;
    }

    void UpdateCount()
    {
        if (ccT == 0) return;
        if (dragging || !OnFloor() || st != St.Idle) { ccT = 0; return; } // attrapé ou parti ailleurs : il perd le fil
        stTicks = Math.Max(stTicks, 10);
        ccT++;
        if (ccT == CcCount) scratchTicks = Math.Max(scratchTicks, 45); // plus de pattes : il se gratte la tête
        if (ccT < CcEnd) return;
        ccT = 0;
        DateTime now = DateTime.Now;
        if (bavard && !BubbleBusy && now >= silenceUntil && rnd.Next(2) == 0)
            Say(Pick(buddy.Taquin
                ? new[] { "Moi je compte sur mes pattes. Au-delà de 4, c'est ton problème.", "J'ai trouvé 4. Je trouve toujours 4.", "Une calculatrice ? Petite nature." }
                : new[] { "1, 2, 3, 4… Au-delà, je te laisse la calculatrice.", "J'ai compté sur mes pattes : ça fait 4 !", "Il me faudrait plus de pattes pour t'aider." }), 3, null, null, BubbleKind.Pense);
    }

    // Le chiffre qu'il compte, en petits pixels au-dessus de sa tête, qui monte doucement
    void DrawCount(Graphics g, int ox)
    {
        int paw = CountPaw();
        if (paw < 0) return;
        string[][] digits = {
            new[] { ".X.", "XX.", ".X.", ".X.", "XXX" },
            new[] { "XX.", "..X", ".X.", "X..", "XXX" },
            new[] { "XX.", "..X", ".X.", "..X", "XX." },
            new[] { "X.X", "X.X", "XXX", "..X", "..X" } };
        string[] d = digits[paw];
        int p = Math.Max(1, S / 3);
        int local = (ccT - 1) % CcStep;
        int gx = ox + 5 * S, gy = S - local * S / (2 * CcStep);
        for (int r = 0; r < d.Length; r++)
            for (int c = 0; c < d[r].Length; c++)
                if (d[r][c] == 'X') g.FillRectangle(bZ, gx + c * p, gy + r * p, p, p);
    }

    // ---------- Il trébuche ----------
    // De temps en temps, en se baladant, il se prend les pattes l'une dans l'autre : il bascule en avant,
    // s'étale de tout son long (petit nuage de poussière), reste un instant par terre, se relève, voit des
    // étoiles et regarde autour de lui pour vérifier que personne n'a rien vu.
    const int TrpTrip = 10, TrpHit = 19, TrpUp = 62, TrpStand = 74, TrpEnd = 120;

    double TripAngle()
    {
        if (trpT <= 0 || dragging) return 0;
        if (trpT < TrpTrip) return 18.0 * trpT / TrpTrip; // il trébuche
        if (trpT < TrpHit) { double f = (trpT - TrpTrip) / (double)(TrpHit - TrpTrip); return 18 + 72 * f * f; } // il tombe, de plus en plus vite
        if (trpT < TrpHit + 4) return 90 - 6 * Math.Sin((trpT - TrpHit) * Math.PI / 4); // petit rebond en touchant le sol
        if (trpT < TrpUp) return 90; // étalé par terre
        if (trpT < TrpStand) return 90.0 * (TrpStand - trpT) / (TrpStand - TrpUp); // il se relève
        return 0;
    }

    void UpdateTrip(Rectangle wa)
    {
        if (trpT == 0)
        {
            if (st != St.Walk || !double.IsNaN(walkTarget) || !OnFloor() || dragging || hover || bouncy || hiccupLeft > 0 || snzT > 0 || snzWait >= 0 || bfPhase != 0) return;
            if (DateTime.Now < trpNext || rnd.Next(400) != 0) return;
            trpNext = DateTime.Now.AddMinutes(rnd.Next(40, 100));
            trpT = 1;
            SetState(St.Idle, TrpEnd);
            return;
        }
        if (dragging || !OnFloor() || st != St.Idle) { trpT = 0; return; } // attrapé ou parti ailleurs : on oublie
        stTicks = Math.Max(stTicks, 10);
        blink = 0;
        if (trpT < TrpHit) x = Math.Max(MinX(wa), Math.Min(MaxX(wa), x + dir * S * (trpT < TrpTrip ? 0.3 : 0.15))); // emporté par son élan
        if (trpT == TrpHit)
        {
            // Boum : la poussière vole là où sa tête touche le sol
            for (int i = 0; i < 8; i++)
                dust.Add(new[] { (dir > 0 ? 11.0 : 0.0) + dir * rnd.NextDouble() * 3, 7.2 + rnd.NextDouble() * 0.4, dir * (0.1 + rnd.NextDouble() * 0.3), 12 + rnd.Next(8) });
        }
        if (trpT == TrpStand) { dizzyTicks = 45; lookAroundTicks = 70; lookAroundX = rnd.Next(2) == 0 ? -0.45 : 0.45; } // des étoiles, et il vérifie autour de lui
        if (++trpT < TrpEnd) return;
        trpT = 0;
        Tripped();
    }

    void Tripped()
    {
        // Ta souris était tout près de lui ? Alors tu as sûrement tout vu.
        Point m = PointToClient(Cursor.Position);
        double dx = m.X - W / 2.0, dy = m.Y - H / 2.0;
        bool seen = dx * dx + dy * dy < 30.0 * S * 30.0 * S;
        Feel(seen ? "vexe" : "bof", 3);
        Life.Memory("gamelle", "🤕", "Ma première gamelle", "Je me suis pris les pattes l'une dans l'autre et je me suis étalé de tout mon long. Même pas mal.");
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (trpDay != today)
        {
            trpDay = today;
            Life.Event(seen ? "Je me suis pris les pattes l'une dans l'autre et je me suis étalé. Tu as tout vu, évidemment."
                            : "Je me suis pris les pattes l'une dans l'autre et je me suis étalé. Personne n'a rien vu, ouf.");
        }
        if (!seen || !bavard || BubbleBusy || DateTime.Now < silenceUntil || rnd.Next(2) != 0) return;
        Say(Pick(buddy.Taquin
            ? new[] { "Tu n'as rien vu. D'accord ?", "C'est le sol qui a bougé, pas moi.", "Je vérifiais que la barre des tâches était solide." }
            : new[] { "Ça va, ça va, je n'ai rien !", "Oups… même pas mal.", "Mes pattes se sont emmêlées toutes seules." }),
            3, null, null, BubbleKind.Pense);
    }

    // ---------- Le papillon ----------
    // De temps en temps, en journée, un petit papillon vient se poser sur sa tête (ou sur son bras s'il porte
    // un costume). Il ne bouge plus d'un poil et le regarde en louchant, puis le papillon repart et il le suit des yeux.
    // Rien à l'écran en dehors de lui, pas de bulle : juste un petit moment.
    static readonly Color[] BfWings = { Color.FromArgb(250, 205, 70), Color.FromArgb(110, 170, 235), Color.FromArgb(240, 140, 190), Color.FromArgb(250, 250, 245) };

    void UpdateButterfly()
    {
        if (bfPhase == 0)
        {
            int h = DateTime.Now.Hour;
            if (DateTime.Now < bfNext || h < 8 || h >= 20 || st != St.Idle || trpT > 0 || tmT > 0 || snpT > 0 || ccT > 0 || !OnFloor() || dragging || hover || hiccupLeft > 0) return;
            if (rnd.Next(300) != 0) return;
            bfNext = DateTime.Now.AddMinutes(rnd.Next(45, 110));
            bfPhase = 1; bfT = 0; bfSide = rnd.Next(2) == 0 ? -1 : 1; bfColor = rnd.Next(BfWings.Length);
            bfOnHead = skin.Id == "classique";
            bfStay = rnd.Next(150, 260); // 5 à 8 secondes
            bfX = bfSide > 0 ? 14.5 : -3.5; bfY = -3.6;
            return;
        }
        bfT++;
        double lx = bfOnHead ? 5.2 : (dir > 0 ? 10.1 : 0.1), ly = bfOnHead ? -1.3 : 1.8; // où il se pose
        bool still = st == St.Idle && !dragging && OnFloor();
        if (bfPhase == 1) // il arrive en voletant
        {
            if (!still) { bfPhase = 3; bfT = 0; return; }
            stTicks = Math.Max(stTicks, 20);
            double t = Math.Min(1, bfT / 90.0), sx = bfSide > 0 ? 14.5 : -3.5;
            bfX = sx + (lx - sx) * t;
            bfY = -3.6 + (ly + 3.6) * t + Math.Sin(bfT / 4.0) * 0.6 * (1 - t);
            if (bfT >= 90) { bfPhase = 2; bfT = 0; bfX = lx; bfY = ly; }
        }
        else if (bfPhase == 2) // posé : il ne bouge plus et le regarde
        {
            bfX = lx; bfY = ly;
            if (bfOnHead) { bfCross = 0.6; lookX = 0; } else { bfCross = 0; lookX = dir > 0 ? 0.45 : -0.45; }
            blink = 0;
            if (still) stTicks = Math.Max(stTicks, 20);
            if (!still || hover || bfT >= bfStay) { bfPhase = 3; bfT = 0; bfCross = 0; if (still) { ButterflyGone(); if (bfOnHead && rnd.Next(3) == 0) WantSneeze(30, "papillon"); } }
        }
        else // il repart, et le petit Claude le suit des yeux
        {
            bfX += bfSide * -0.12 + Math.Sin(bfT / 5.0) * 0.08;
            bfY -= 0.06 + Math.Max(0, Math.Sin(bfT / 4.0)) * 0.08;
            lookX = Math.Max(-0.45, Math.Min(0.45, (bfX - 5) / 12.0));
            if (bfT > 110 || bfX < -5 || bfX > 16 || bfY < -5) bfPhase = 0;
        }
    }

    void ButterflyGone()
    {
        Feel("content", 4);
        Life.Memory("papillon", "🦋", "Un papillon s'est posé sur moi", bfOnHead ? "Sur ma tête ! Je n'ai pas osé bouger." : "Sur mon bras ! Je n'ai pas osé bouger.");
        Life.Event("Un papillon s'est posé sur " + (bfOnHead ? "ma tête" : "mon bras") + ". Je n'ai pas bougé d'un poil.");
        if (bavard && !BubbleBusy && DateTime.Now >= silenceUntil && rnd.Next(3) == 0)
            Say(Pick(buddy.Taquin
                ? new[] { "Il m'a pris pour une fleur. Normal, je suis magnifique.", "Reviens ! …Bon, tant pis." }
                : new[] { "Reviens quand tu veux, petit papillon.", "Il m'a pris pour une fleur !" }), 3, null, null, BubbleKind.Pense);
    }

    void DrawButterfly(Graphics g, int ox, int oy)
    {
        bool flap = bfPhase == 2 ? (bfT / 22) % 3 == 0 : (bfT / 3) % 2 == 0; // posé : il bat des ailes doucement
        const double k = 1.4; // taille du papillon
        double c = bfX, r = bfY;
        Action<Brush, double, double, double, double> px = (b, dc, dr, w, h) => Px(g, b, ox, oy, c + dc * k, r + dr * k, w * k, h * k);
        using (var wing = new SolidBrush(BfWings[bfColor]))
        using (var spot = new SolidBrush(Color.FromArgb(60, 45, 40)))
        {
            if (flap) { px(wing, -0.35, -0.3, 0.3, 0.9); px(wing, 0.35, -0.3, 0.3, 0.9); }
            else
            {
                px(wing, -0.9, -0.5, 0.85, 0.7); px(wing, 0.35, -0.5, 0.85, 0.7);
                px(wing, -0.7, 0.2, 0.65, 0.5); px(wing, 0.35, 0.2, 0.65, 0.5);
                px(spot, -0.6, -0.3, 0.25, 0.25); px(spot, 0.65, -0.3, 0.25, 0.25);
            }
            px(spot, 0, -0.5, 0.3, 1.1); // le corps
            px(spot, -0.15, -0.8, 0.15, 0.3); px(spot, 0.3, -0.8, 0.15, 0.3); // antennes
        }
    }

    // « hic » en petites lettres de pixels, comme ses « zzz »
    void DrawHic(Graphics g, int gx, int gy, int p)
    {
        string[] h = { "X.......", "X...X...", "XXX...XX", "X.X.X.X.", "X.X.X.XX" };
        for (int r = 0; r < h.Length; r++)
            for (int c = 0; c < h[r].Length; c++)
                if (h[r][c] == 'X') g.FillRectangle(bZ, gx + c * p, gy + r * p, p, p);
    }

    void DrawZ(Graphics g, int gx, int gy, int p)
    {
        int[,] pts = { { 0, 0 }, { 1, 0 }, { 2, 0 }, { 1, 1 }, { 0, 2 }, { 1, 2 }, { 2, 2 } };
        for (int i = 0; i < pts.GetLength(0); i++) g.FillRectangle(bZ, gx + pts[i, 0] * p, gy + pts[i, 1] * p, p, p);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        FlushPending();
        if (BubbleBusy) bubble.Close();
        base.OnFormClosing(e);
    }
}

// Les trois bulles de BD : il parle, il réfléchit, il est énervé
public enum BubbleKind { Parle, Pense, Enerve }

// Bulle de BD au-dessus du petit Claude
class Bubble : Form
{
    readonly string text, hint;
    readonly int S, pad, tail, marg, ow;
    readonly Font font, hintFont;
    readonly Size textSize, hintSize;
    readonly System.Windows.Forms.Timer life;
    readonly Action onClick;
    readonly BubbleKind kind;
    readonly Rectangle body;
    int tailX;

    static readonly Color Ink = Color.FromArgb(25, 24, 28), Muted = Color.FromArgb(105, 100, 96);
    static readonly Color White = Color.FromArgb(255, 254, 250), Angry = Color.FromArgb(255, 232, 120), AngryInk = Color.FromArgb(150, 20, 20);
    static readonly SolidBrush InkB = new SolidBrush(Ink), WhiteB = new SolidBrush(White);
    static readonly SolidBrush AngryB = new SolidBrush(Angry), AngryEdge = new SolidBrush(Color.FromArgb(205, 40, 35));

    public Bubble(string text, string hint, int seconds, int s, Action onClick, BubbleKind kind)
    {
        this.text = text; this.hint = hint; this.onClick = onClick; this.kind = kind; S = s;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;

        // Police façon BD (Comic Sans est livrée avec Windows), en gras quand il est énervé
        font = new Font("Comic Sans MS", kind == BubbleKind.Enerve ? 10.5f : 10f, kind == BubbleKind.Enerve ? FontStyle.Bold : FontStyle.Regular);
        hintFont = new Font("Comic Sans MS", 8f, FontStyle.Italic);
        textSize = TextRenderer.MeasureText(text, font, new Size(60 * S, 2000), TextFormatFlags.WordBreak);
        hintSize = hint == null ? Size.Empty : TextRenderer.MeasureText(hint, hintFont);
        ow = Math.Max(2, S / 2);
        pad = 3 * S;
        marg = kind == BubbleKind.Pense ? 2 * S + ow : kind == BubbleKind.Enerve ? 3 * S : ow;
        tail = kind == BubbleKind.Pense ? 5 * S : 4 * S;
        int bw = Math.Max(textSize.Width, hintSize.Width) + 2 * pad;
        int bh = textSize.Height + (hint == null ? 0 : hintSize.Height + S / 2) + 2 * pad;
        body = new Rectangle(marg, marg, bw, bh);
        ClientSize = new Size(bw + 2 * marg, bh + 2 * marg + tail);
        tailX = ClientSize.Width / 2;

        life = new System.Windows.Forms.Timer { Interval = Math.Max(1, seconds) * 1000 };
        life.Tick += (o, e) => Close();
        life.Start();
        MouseUp += (o, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            var cb = this.onClick;
            Close();
            if (cb != null) cb();
        };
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

    public void Follow(Form pet)
    {
        Rectangle wa = Screen.FromControl(pet).WorkingArea;
        int bx = pet.Left + pet.Width / 2 - Width / 2;
        bx = Math.Max(wa.Left, Math.Min(wa.Right - Width, bx));
        int by = pet.Top + 3 * S - Height;
        if (by < wa.Top) by = Math.Min(wa.Bottom - Height, pet.Bottom); // pas de place au-dessus : en dessous
        int tx = Math.Max(body.Left + 3 * S, Math.Min(body.Right - 3 * S, pet.Left + pet.Width / 2 - bx));
        if (tx != tailX) { tailX = tx; Invalidate(); }
        if (Left != bx || Top != by) Location = new Point(bx, by);
    }

    static System.Drawing.Drawing2D.GraphicsPath Rounded(Rectangle r, int rad)
    {
        var p = new System.Drawing.Drawing2D.GraphicsPath();
        rad = Math.Max(1, Math.Min(rad, Math.Min(r.Width, r.Height) / 2));
        int d = rad * 2;
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void Circle(Graphics g, Brush b, float cx, float cy, float r) { g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r); }

    // Points d'une bordure en dents de scie (bulle « énervé ») autour d'un rectangle
    PointF[] Spikes(Rectangle r, float inner, float outer)
    {
        var pts = new List<PointF>();
        float step = 2.4f * S;
        var corners = new[] { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(r.Right, r.Bottom), new PointF(r.Left, r.Bottom) };
        var normals = new[] { new PointF(0, -1), new PointF(1, 0), new PointF(0, 1), new PointF(-1, 0) };
        bool tip = false;
        for (int side = 0; side < 4; side++)
        {
            PointF a = corners[side], b = corners[(side + 1) % 4], n = normals[side];
            float len = (float)Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            int count = Math.Max(2, (int)(len / step));
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count, off = tip ? outer : inner;
                pts.Add(new PointF(a.X + (b.X - a.X) * t + n.X * off, a.Y + (b.Y - a.Y) * t + n.Y * off));
                tip = !tip;
            }
        }
        return pts.ToArray();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None; // pas d'anticrénelage : pas de liseré rose
        int bottom = body.Bottom;
        Color bg = White;
        switch (kind)
        {
            case BubbleKind.Parle:
            {
                int rad = Math.Min(body.Height / 2, 6 * S);
                // Queue pointue vers sa tête
                var tailOut = new[] { new Point(tailX - 2 * S, bottom - 2 * ow), new Point(tailX + S, bottom - 2 * ow), new Point(tailX - S, ClientSize.Height - 1) };
                var tailIn = new[] { new Point(tailX - 2 * S + ow + 1, bottom - 3 * ow), new Point(tailX + S - ow - 1, bottom - 3 * ow), new Point(tailX - S, ClientSize.Height - 1 - 2 * ow) };
                using (var outer = Rounded(body, rad)) g.FillPath(InkB, outer);
                g.FillPolygon(InkB, tailOut);
                using (var inner = Rounded(Rectangle.Inflate(body, -ow, -ow), rad - ow)) g.FillPath(WhiteB, inner);
                g.FillPolygon(WhiteB, tailIn);
                break;
            }
            case BubbleKind.Pense:
            {
                // Nuage : des ronds tout autour d'un rectangle, puis deux petites bulles vers sa tête
                float r = 1.7f * S;
                var centers = new List<PointF>();
                float step = 2.3f * S;
                for (float x0 = body.Left; x0 <= body.Right; x0 += step) { centers.Add(new PointF(x0, body.Top)); centers.Add(new PointF(x0, body.Bottom)); }
                for (float y0 = body.Top; y0 <= body.Bottom; y0 += step) { centers.Add(new PointF(body.Left, y0)); centers.Add(new PointF(body.Right, y0)); }
                float c1y = bottom + r + 1.4f * S, c2y = ClientSize.Height - 0.8f * S;
                foreach (var c in centers) Circle(g, InkB, c.X, c.Y, r + ow);
                g.FillRectangle(InkB, body);
                Circle(g, InkB, tailX, c1y, 1.1f * S + ow);
                Circle(g, InkB, tailX - 0.8f * S, c2y, 0.6f * S + ow);
                foreach (var c in centers) Circle(g, WhiteB, c.X, c.Y, r);
                g.FillRectangle(WhiteB, body);
                Circle(g, WhiteB, tailX, c1y, 1.1f * S);
                Circle(g, WhiteB, tailX - 0.8f * S, c2y, 0.6f * S);
                break;
            }
            default:
            {
                // Explosion en dents de scie, rouge et jaune, avec un éclair vers sa tête
                bg = Angry;
                var bolt = new[] { new Point(tailX - 2 * S, bottom), new Point(tailX + S, bottom), new Point(tailX, bottom + 2 * S), new Point(tailX + S, bottom + 2 * S), new Point(tailX - S, ClientSize.Height - 1), new Point(tailX - S / 2, bottom + 2 * S + S / 2), new Point(tailX - 2 * S, bottom + 2 * S + S / 2) };
                g.FillPolygon(AngryEdge, Spikes(body, 0.4f * S, 2.6f * S));
                g.FillPolygon(AngryEdge, bolt);
                g.FillPolygon(AngryB, Spikes(body, 0.4f * S - ow, 2.6f * S - 2 * ow));
                g.FillRectangle(AngryB, body);
                break;
            }
        }

        var tr = new Rectangle(body.Left + pad, body.Top + pad, body.Width - 2 * pad, textSize.Height);
        TextRenderer.DrawText(g, text, font, tr, kind == BubbleKind.Enerve ? AngryInk : Ink, bg, TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter);
        if (hint != null)
            TextRenderer.DrawText(g, hint, hintFont, new Rectangle(body.Left + pad, tr.Bottom + S / 2, body.Width - 2 * pad, hintSize.Height), Muted, bg, TextFormatFlags.HorizontalCenter);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        life.Stop();
        life.Dispose();
        font.Dispose();
        hintFont.Dispose();
        base.OnFormClosed(e);
    }
}

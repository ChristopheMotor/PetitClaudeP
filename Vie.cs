// Sa vie à lui : journal intime, souvenirs, ce que tu lui confies, ce qu'il apprend, ses goûts, ses projets,
// ses réactions à ce qui s'affiche à l'écran, et le géant qui avale les fenêtres qu'on ferme.
// Tout est gardé dans %APPDATA%\PetitClaude\vie.json. Les titres de fenêtres ne sont jamais enregistrés.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

public class LifeEntry { public string date; public string text; }
public class LifeMemory { public string key; public string date; public string icon; public string title; public string text; }
public class LifeNote { public int id; public string date; public string text; public bool asked; }
public class LifeProject { public string kind; public int progress; public string started; }

public class LifeData
{
    public List<LifeEntry> journal = new List<LifeEntry>();
    public List<LifeMemory> souvenirs = new List<LifeMemory>();
    public List<LifeNote> notes = new List<LifeNote>();
    public List<string> events = new List<string>();
    public int xp;
    public List<string> tricks = new List<string>();
    public Dictionary<string, double> tastes = new Dictionary<string, double>();
    public LifeProject project;
    public List<LifeEntry> projectsDone = new List<LifeEntry>();
    public int nextNoteId = 1;
}

static class Life
{
    static readonly object L = new object();
    static readonly JavaScriptSerializer Js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    static LifeData D;
    static string FilePath { get { return Path.Combine(Settings.Dir, "vie.json"); } }

    // Mis à jour par le petit Claude toutes les minutes (lus par la page du journal)
    public static string Draft = "";
    public static Dictionary<string, object> Info = new Dictionary<string, object>();

    static void Ensure()
    {
        if (D != null) return;
        try { if (File.Exists(FilePath)) D = Js.Deserialize<LifeData>(File.ReadAllText(FilePath, Encoding.UTF8)); }
        catch (Exception ex) { Settings.Log(ex); }
        if (D == null) D = new LifeData();
        if (D.journal == null) D.journal = new List<LifeEntry>();
        if (D.souvenirs == null) D.souvenirs = new List<LifeMemory>();
        if (D.notes == null) D.notes = new List<LifeNote>();
        if (D.events == null) D.events = new List<string>();
        if (D.tricks == null) D.tricks = new List<string>();
        if (D.tastes == null) D.tastes = new Dictionary<string, double>();
        if (D.projectsDone == null) D.projectsDone = new List<LifeEntry>();
    }

    static void Save()
    {
        try
        {
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, Js.Serialize(D), Encoding.UTF8);
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
        }
        catch (Exception ex) { Settings.Log(ex); }
    }

    static string Today() { return DateTime.Now.ToString("yyyy-MM-dd"); }

    // ---------- Ce qui se passe aujourd'hui (pour le journal du soir) ----------
    public static void Event(string text)
    {
        lock (L)
        {
            Ensure();
            D.events.Add(DateTime.Now.ToString("HH:mm") + "|" + text);
            if (D.events.Count > 60) D.events.RemoveAt(0);
            Save();
        }
    }

    public static List<string> TodayEvents() { lock (L) { Ensure(); return D.events.ToList(); } }

    public static void EndDay(string day, string text)
    {
        lock (L)
        {
            Ensure();
            if (!string.IsNullOrWhiteSpace(text) && !D.journal.Any(j => j.date == day)) D.journal.Add(new LifeEntry { date = day, text = text });
            if (D.journal.Count > 400) D.journal.RemoveAt(0);
            D.events.Clear();
            Save();
        }
    }

    // ---------- Souvenirs ----------
    public static bool Memory(string key, string icon, string title, string text, string date = null)
    {
        lock (L)
        {
            Ensure();
            if (key != null && D.souvenirs.Any(m => m.key == key)) return false;
            D.souvenirs.Add(new LifeMemory { key = key, date = date ?? Today(), icon = icon, title = title, text = text });
            Save();
            return true;
        }
    }

    public static List<LifeMemory> Memories() { lock (L) { Ensure(); return D.souvenirs.ToList(); } }

    // ---------- Ce que tu lui confies ----------
    public static LifeNote AddNote(string text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0) return null;
        if (text.Length > 300) text = text.Substring(0, 300);
        lock (L)
        {
            Ensure();
            var n = new LifeNote { id = D.nextNoteId++, date = Today(), text = text };
            D.notes.Add(n);
            Save();
            return n;
        }
    }

    public static void DeleteNote(int id) { lock (L) { Ensure(); D.notes.RemoveAll(n => n.id == id); Save(); } }

    // Un mot que tu lui as confié un jour précédent, dont il n'a pas encore reparlé
    public static LifeNote NoteToAsk()
    {
        lock (L)
        {
            Ensure();
            string today = Today();
            var n = D.notes.FirstOrDefault(x => !x.asked && string.CompareOrdinal(x.date, today) < 0);
            if (n == null) return null;
            n.asked = true;
            Save();
            return n;
        }
    }

    // ---------- Ce qu'il apprend ----------
    public static readonly string[] Tricks = { "salto", "roue", "mains", "moonwalk", "double" };
    static readonly int[] TrickXp = { 30, 80, 150, 240, 380 };
    static readonly string[] TrickNames = { "le salto", "la roue", "marcher sur les mains", "le moonwalk", "le double salto" };

    public static string TrickName(string k) { int i = Array.IndexOf(Tricks, k); return i < 0 ? k : TrickNames[i]; }
    public static int Xp { get { lock (L) { Ensure(); return D.xp; } } }
    public static List<string> Learned { get { lock (L) { Ensure(); return D.tricks.ToList(); } } }

    // Prochain tour à apprendre et l'expérience qui manque (null si tout est appris)
    public static string NextTrick(out int missing)
    {
        lock (L)
        {
            Ensure();
            for (int i = 0; i < Tricks.Length; i++)
                if (!D.tricks.Contains(Tricks[i])) { missing = Math.Max(0, TrickXp[i] - D.xp); return Tricks[i]; }
            missing = 0;
            return null;
        }
    }

    // Gagne de l'expérience ; renvoie le tour qu'il vient d'apprendre, ou null
    public static string AddXp(int n)
    {
        lock (L)
        {
            Ensure();
            D.xp += n;
            string learned = null;
            for (int i = 0; i < Tricks.Length && learned == null; i++)
                if (D.xp >= TrickXp[i] && !D.tricks.Contains(Tricks[i])) { D.tricks.Add(Tricks[i]); learned = Tricks[i]; }
            Save();
            return learned;
        }
    }

    // ---------- Ses goûts ----------
    static readonly string[] Cats = { "code", "film", "jeu", "musique", "reseau", "mail", "bureau", "discussion", "claude" };
    static readonly string[] CatNames = { "le code", "les vidéos", "les jeux vidéo", "la musique", "les réseaux sociaux", "les mails", "les documents", "les discussions", "l'autre Claude" };
    public static string CatName(string c) { int i = Array.IndexOf(Cats, c); return i < 0 ? c : CatNames[i]; }

    public static void InitTastes(Random rnd, string favorite)
    {
        lock (L)
        {
            Ensure();
            if (D.tastes.Count > 0) return;
            foreach (var c in Cats) D.tastes[c] = Math.Round(rnd.NextDouble() * 2.4 - 1.2, 2);
            if (favorite != null) D.tastes[favorite] = 2.4;
            // Un truc qu'il n'aime pas trop, pour avoir du caractère
            var others = Cats.Where(c => c != favorite).ToArray();
            D.tastes[others[rnd.Next(others.Length)]] = -1.8;
            Save();
        }
    }

    public static double Taste(string cat)
    {
        if (cat == null) return 0;
        lock (L) { Ensure(); double v; return D.tastes.TryGetValue(cat, out v) ? v : 0; }
    }

    public static string Favorite() { lock (L) { Ensure(); return D.tastes.Count == 0 ? null : D.tastes.OrderByDescending(kv => kv.Value).First().Key; } }

    // Chaque nuit, ses goûts bougent un peu : parfois il se met à aimer ce que tu fais beaucoup, parfois il s'en lasse
    public static List<string> DriftTastes(Random rnd, Dictionary<string, double> yesterday)
    {
        var said = new List<string>();
        lock (L)
        {
            Ensure();
            foreach (var c in Cats)
            {
                double v; D.tastes.TryGetValue(c, out v);
                double before = v;
                v += rnd.NextDouble() * 0.5 - 0.25;
                double spent;
                if (yesterday != null && yesterday.TryGetValue(c, out spent) && spent >= 3600)
                    v += rnd.Next(100) < 55 ? 0.45 : -0.45; // il s'y met… ou il en a marre
                v = Math.Max(-3, Math.Min(3, Math.Round(v, 2)));
                D.tastes[c] = v;
                if (before < 1.5 && v >= 1.5) said.Add("Je crois que je commence vraiment à aimer " + CatName(c) + ".");
                else if (before > -1.2 && v <= -1.2) said.Add("Je m'en lasse un peu, de " + CatName(c) + ".");
            }
            Save();
        }
        return said;
    }

    // ---------- Ses petits projets à côté de sa maison ----------
    static readonly string[] Projects = { "potager", "tour", "nichoir", "fusee", "mare", "eolienne" };
    static readonly string[] ProjectNames = { "un petit potager", "une tour de cailloux", "un nichoir pour les oiseaux", "une fusée en carton", "une petite mare", "une petite éolienne en bois" };
    public static string ProjectName(string k) { int i = Array.IndexOf(Projects, k); return i < 0 ? k : ProjectNames[i]; }

    public static LifeProject Project
    {
        get
        {
            lock (L)
            {
                Ensure();
                if (D.project == null)
                {
                    string last = D.projectsDone.Count > 0 ? D.projectsDone.Last().text : null;
                    var choices = Projects.Where(p => p != last).ToArray();
                    D.project = new LifeProject { kind = choices[new Random().Next(choices.Length)], progress = 0, started = Today() };
                    Save();
                }
                return new LifeProject { kind = D.project.kind, progress = D.project.progress, started = D.project.started };
            }
        }
    }

    public static string LastDone { get { lock (L) { Ensure(); return D.projectsDone.Count > 0 ? D.projectsDone.Last().text : null; } } }

    // Il avance son projet ; renvoie vrai quand il vient de le finir
    public static bool WorkOnProject(int amount)
    {
        lock (L)
        {
            Ensure();
            if (D.project == null) { var p = Project; }
            D.project.progress = Math.Min(100, D.project.progress + amount);
            bool done = D.project.progress >= 100;
            if (done)
            {
                D.projectsDone.Add(new LifeEntry { date = Today(), text = D.project.kind });
                D.project = null;
            }
            Save();
            return done;
        }
    }

    // ---------- Pour la page du journal ----------
    public static string ToJson()
    {
        lock (L)
        {
            Ensure();
            int missing;
            string next = NextTrick(out missing);
            var proj = Project;
            var o = new Dictionary<string, object>
            {
                { "aujourdhui", Draft },
                { "journal", D.journal.AsEnumerable().Reverse().Take(120).ToList() },
                { "souvenirs", D.souvenirs.AsEnumerable().Reverse().ToList() },
                { "notes", D.notes.AsEnumerable().Reverse().ToList() },
                { "tours", D.tricks.Select(TrickName).ToList() },
                { "prochainTour", next == null ? null : TrickName(next) },
                { "xp", D.xp },
                { "xpManque", missing },
                { "gouts", Cats.Select(c => new Dictionary<string, object> { { "nom", CatName(c) }, { "valeur", D.tastes.ContainsKey(c) ? D.tastes[c] : 0 } }).ToList() },
                { "projet", new Dictionary<string, object> { { "nom", ProjectName(proj.kind) }, { "avance", proj.progress } } },
                { "projetsFinis", D.projectsDone.AsEnumerable().Reverse().Select(p => new Dictionary<string, object> { { "date", p.date }, { "nom", ProjectName(p.text) } }).ToList() },
                { "info", Info }
            };
            return Js.Serialize(o);
        }
    }
}

// Une réaction à ce qui s'affiche à l'écran
class Reaction
{
    public string Text, Emotion, Click, Rival; // Rival : le nom d'une autre IA, s'il est jaloux
    public BubbleKind Kind = BubbleKind.Parle;
}

// Regarde la fenêtre au premier plan (titre, appli) et trouve quelque chose à en dire
class ScreenReact
{
    readonly Random rnd;
    string lastTitle;
    DateTime lastReact = DateTime.MinValue;
    readonly HashSet<string> seen = new HashSet<string>(); // en mémoire seulement, jamais enregistré

    public ScreenReact(Random rnd) { this.rnd = rnd; }

    static string Short(string s) { s = s.Trim(); return s.Length > 38 ? s.Substring(0, 36).TrimEnd() + "…" : s; }

    public Reaction Check(string proc, string title, string cls, bool taquin, DateTime now)
    {
        if (title == lastTitle) return null;
        lastTitle = title;
        if ((now - lastReact).TotalMinutes < 3) return null;
        string key;
        var r = Analyze((proc ?? "").ToLowerInvariant(), title ?? "", cls ?? "", taquin, now, out key);
        if (r == null || key == null || !seen.Add(key)) return null;
        lastReact = now;
        return r;
    }

    Reaction R(string text, string emotion = null, string click = null, BubbleKind kind = BubbleKind.Parle)
    {
        return new Reaction { Text = text, Emotion = emotion, Click = click, Kind = kind };
    }

    string Rival(string name, bool tq)
    {
        string[] a = tq
            ? new[] { name + " ?! Je vois. Je vais bouder un peu.", "Tu me trompes avec " + name + " ? Devant moi ?", name + "… Je ne dirai rien à l'autre Claude. Pour l'instant.", "Va demander à " + name + " de te faire des saltos, tiens." }
            : new[] { name + " ? … Je fais comme si je n'avais rien vu.", "Tu demandes à " + name + " ? Tu sais que je suis là, moi…", name + "… bon. Mais c'est moi ton préféré, hein ?", "Hmm, " + name + ". Il n'a même pas de pattes." };
        return a[rnd.Next(a.Length)];
    }

    Reaction Analyze(string p, string t, string cls, bool tq, DateTime now, out string key)
    {
        key = null;
        string tl = t.ToLowerInvariant();
        // Le bureau (Win + D)
        if (cls == "Progman" || cls == "WorkerW")
        {
            key = "bureau" + now.ToString("yyyyMMddHH");
            return rnd.Next(3) == 0 ? R(tq ? "Oh, le bureau. Tu fuis le travail ?" : "Oh, ton bureau ! Joli fond d'écran.", "content") : null;
        }
        if (t.Length == 0) return null;

        // La musique en cours (Spotify affiche « Artiste - Titre » pendant la lecture)
        if (p == "spotify" && t.Contains(" - "))
        {
            int i = t.IndexOf(" - ");
            string artist = t.Substring(0, i).Trim(), song = t.Substring(i + 3).Trim();
            key = "son:" + t;
            bool likes = (artist.ToLowerInvariant().GetHashCode() & 7) > 1; // il a ses artistes préférés… et les autres
            return likes ? R("♪ « " + Short(song) + " » de " + Short(artist) + " ! J'adore celle-là.", "excite")
                         : R(tq ? Short(artist) + "… sérieusement ? Bon, je me bouche les oreilles." : "Hmm, " + Short(artist) + "… pas trop mon style, mais si ça te plaît !", "bof");
        }

        // Une vidéo YouTube
        int yt = tl.LastIndexOf(" - youtube");
        if (yt > 0)
        {
            string vid = Regex.Replace(t.Substring(0, yt), @"^\(\d+\)\s*", "").Trim();
            if (vid.Length == 0) return null;
            key = "yt:" + vid;
            string v = vid.ToLowerInvariant();
            if (Regex.IsMatch(v, @"\b(tuto|tutorial|tutoriel|how to|comment|apprendre|cours)\b")) return R(tq ? "Un tuto ? Enfin tu apprends un truc !" : "Un tuto ? Tu apprends quoi de beau ?", "content");
            if (Regex.IsMatch(v, @"\b(recette|cuisine|recipe|cooking|gâteau|pizza|burger)\b")) return R("Miam, « " + Short(vid) + " »… ça me donne faim !", "excite");
            if (Regex.IsMatch(v, @"\b(chat|chats|chaton|cat|cats|kitten|chien|chiens|chiot|dog|dogs|puppy|animaux)\b")) return R("Des animaux ! Trop mignon !", "excite");
            if (Regex.IsMatch(v, @"\b(clip|official video|music video|lyrics|paroles|live)\b")) return R("Un clip ! Je danse.", "excite");
            if (Regex.IsMatch(v, @"\b(foot|match|but|goals|highlights|résumé|ligue|nba)\b")) return R(tq ? "Du sport… regardé depuis ton fauteuil." : "Allez ! Qui gagne ?", "excite");
            if (Regex.IsMatch(v, @"\b(horreur|horror|peur|scary|creepy)\b")) return R("Brrr… j'ai peur, moi. Je regarde entre mes doigts.", "peur");
            if (rnd.Next(2) == 0) return null;
            return R(tq ? "« " + Short(vid) + " » ? Tu regardes vraiment ça ?" : "« " + Short(vid) + " »… ça a l'air bien !", null, null, BubbleKind.Pense);
        }

        // Le fichier ouvert dans ton éditeur de code
        int ed = Math.Max(t.LastIndexOf(" - Visual Studio Code"), t.LastIndexOf(" - Cursor"));
        if (ed > 0)
        {
            string file = t.Substring(0, ed).Split(new[] { " - " }, StringSplitOptions.None)[0].Replace("●", "").Trim();
            if (file.Length == 0) return null;
            key = "code:" + file;
            if (rnd.Next(3) != 0) return null;
            return R(tq ? Short(file) + " ? Courage avec celui-là." : "Tu travailles sur " + Short(file) + " ? Je t'encourage !", null, null, BubbleKind.Pense);
        }

        // Une autre IA que Claude : il est jaloux
        if (!tl.Contains("claude"))
        {
            string rival = tl.Contains("chatgpt") || p == "chatgpt" ? "ChatGPT"
                         : tl.Contains("google gemini") ? "Gemini"
                         : tl.Contains("microsoft copilot") || p == "copilot" ? "Copilot"
                         : tl.Contains("mistral ai") || tl.Contains("le chat - mistral") ? "Le Chat"
                         : tl.Contains("perplexity") ? "Perplexity"
                         : tl.Contains("deepseek") ? "DeepSeek"
                         : null;
            if (rival != null)
            {
                key = "ia:" + rival + now.ToString("yyyyMMdd");
                var r = R(Rival(rival, tq), "vexe", null, rnd.Next(2) == 0 ? BubbleKind.Pense : BubbleKind.Parle);
                r.Rival = rival;
                return r;
            }
        }

        // Shopping : un clin d'œil vers tes dépenses
        foreach (var shop in new[] { "amazon", "vinted", "leboncoin", "cdiscount", "fnac", "aliexpress", "temu", "zalando", "ebay", "shein", "boulanger", "darty" })
            if (tl.Contains(shop))
            {
                key = "shop:" + shop + now.ToString("yyyyMMdd");
                string name = char.ToUpper(shop[0]) + shop.Substring(1);
                return R((tq ? "Encore du shopping sur " + name + " ? Ton budget tremble." : "Du shopping sur " + name + " ?") + " Si tu achètes, note-le !",
                         tq ? "bof" : "content", "depense");
            }

        // Mails non lus
        var m = Regex.Match(t, @"^\((\d+)\)");
        if (m.Success && (tl.Contains("gmail") || tl.Contains("outlook") || tl.Contains("boîte de réception") || tl.Contains("inbox")))
        {
            int n = int.Parse(m.Groups[1].Value);
            key = "mails:" + (n / 10);
            if (n < 10) return null;
            return R(n + " mails non lus ! " + (tq ? "Ta boîte va exploser." : "Courage, je suis là."), "peur");
        }

        if (tl.Contains("météo") || tl.Contains("meteo") || tl.Contains("weather")) { key = "meteo" + now.ToString("yyyyMMdd"); return R("Alors, il fait beau dehors ? Moi, ici, il fait toujours beau.", "content"); }
        if (tl.Contains("google maps") || tl.Contains("itinéraire") || tl.Contains("booking") || tl.Contains("airbnb")) { key = "voyage" + now.ToString("yyyyMMdd"); return R("Tu prépares un voyage ? Emmène-moi !", "excite"); }
        if (tl.Contains("wikipedia") || tl.Contains("wikipédia")) { key = "wiki" + now.ToString("yyyyMMdd"); return R("Wikipédia ! On apprend des trucs aujourd'hui.", "content", null, BubbleKind.Pense); }
        if ((p == "winword" || p == "excel" || p == "powerpnt") && t.Contains(" - "))
        {
            string doc = t.Substring(0, t.LastIndexOf(" - ")).Trim();
            key = "doc:" + doc;
            if (rnd.Next(2) == 0) return null;
            return R(tq ? "« " + Short(doc) + " »… passionnant." : "Joli document, « " + Short(doc) + " » !", null, null, BubbleKind.Pense);
        }
        return null;
    }
}

// Les fenêtres ouvertes, pour voir celles qui se ferment ou bougent
static class Windows2
{
    delegate bool EnumProc(IntPtr h, IntPtr lp);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lp);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);

    public static string Title(IntPtr h)
    {
        if (h == IntPtr.Zero) return "";
        var sb = new StringBuilder(512);
        GetWindowText(h, sb, 512);
        return sb.ToString();
    }

    public static Dictionary<IntPtr, Rectangle> Visible()
    {
        var d = new Dictionary<IntPtr, Rectangle>();
        uint mine = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        EnumWindows((h, lp) =>
        {
            if (!Win.IsWindowVisible(h) || Win.IsIconic(h) || GetWindowTextLength(h) == 0) return true;
            if ((GetWindowLong(h, -20) & 0x80) != 0) return true;
            int cloaked;
            if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            uint pid; GetWindowThreadProcessId(h, out pid);
            if (pid == mine) return true;
            string cls = Win.ClassOf(h);
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return true;
            Win.RECT r;
            if (!Win.VisibleRect(h, out r)) return true;
            d[h] = Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
            return true;
        }, IntPtr.Zero);
        return d;
    }
}

// Le petit Claude devient géant à la place d'une fenêtre qu'on vient de fermer, et il l'avale
class GiantForm : Form
{
    readonly Rectangle area;
    readonly string[] body;
    readonly Timer tm;
    readonly Action done;
    int t;
    const int Total = 110;
    readonly SolidBrush orange = new SolidBrush(Color.FromArgb(217, 119, 87)), eye = new SolidBrush(Color.FromArgb(26, 23, 22)),
        mouth = new SolidBrush(Color.FromArgb(70, 30, 25)), tongue = new SolidBrush(Color.FromArgb(230, 110, 120)),
        winBody = new SolidBrush(Color.FromArgb(235, 235, 238)), winBar = new SolidBrush(Color.FromArgb(200, 200, 208)),
        winLine = new SolidBrush(Color.FromArgb(215, 215, 222)), crumb = new SolidBrush(Color.FromArgb(180, 180, 190));

    public GiantForm(Rectangle windowRect, string[] body, Action done)
    {
        this.body = body; this.done = done;
        Rectangle sc = Screen.FromRectangle(windowRect).WorkingArea;
        area = Rectangle.Intersect(windowRect, sc);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;
        DoubleBuffered = true;
        Bounds = area;
        tm = new Timer { Interval = 30 };
        tm.Tick += (o, e) =>
        {
            if (++t >= Total) { tm.Stop(); Close(); if (this.done != null) this.done(); return; }
            Invalidate();
        };
        tm.Start();
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Win.WS_EX_TOOLWINDOW | Win.WS_EX_NOACTIVATE | Win.WS_EX_TOPMOST | 0x20; // clics traversants
            return cp;
        }
    }

    static double Ease(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int W = area.Width, Hh = area.Height;
        // Taille du géant : il prend presque toute la place de la fenêtre
        float P = Math.Max(4, Math.Min(W * 0.75f / 11f, Hh * 0.8f / 8.5f));
        // 0-25 il grandit, 25-40 il ouvre la bouche, 35-70 la fenêtre est aspirée, 70-85 il mâche, 85-110 il rapetisse
        double grow = t < 25 ? Ease(t / 25.0) : t > 85 ? 1 - Ease((t - 85) / 25.0) : 1;
        double open = t < 25 ? 0 : t < 40 ? Ease((t - 25) / 15.0) : t < 70 ? 1 : t < 85 ? ((t / 4) % 2 == 0 ? 0.25 : 0.05) : 0;
        double suck = t < 35 ? 0 : Ease((t - 35) / 35.0);
        float p = (float)(P * grow);
        float gw = 11 * p, gh = 8.5f * p;
        float gx = (W - gw) / 2f, gy = Hh - gh; // posé en bas de la fenêtre
        float mx = gx + 5.5f * p, my = gy + 3.4f * p; // la bouche

        // La fenêtre fermée, aspirée vers sa bouche (dessinée derrière lui)
        if (suck < 1)
        {
            float s = (float)(1 - suck);
            float fw = W * 0.92f * s, fh = Hh * 0.9f * s;
            float cx = W / 2f + (mx - W / 2f) * (float)suck, cy = Hh / 2f + (my - Hh / 2f) * (float)suck;
            var fr = new RectangleF(cx - fw / 2, cy - fh / 2, fw, fh);
            if (fw > 2 && fh > 2)
            {
                g.FillRectangle(winBody, fr);
                g.FillRectangle(winBar, fr.X, fr.Y, fr.Width, Math.Max(2, fh * 0.08f));
                for (int i = 1; i <= 4; i++) g.FillRectangle(winLine, fr.X + fw * 0.08f, fr.Y + fh * (0.15f + i * 0.14f), fw * (0.5f + (i % 2) * 0.3f), Math.Max(1, fh * 0.04f));
            }
        }
        if (p < 1) return;

        // Le géant
        for (int r = 0; r < body.Length; r++)
            for (int c = 0; c < 11; c++)
                if (body[r][c] != '.') g.FillRectangle(orange, gx + c * p, gy + r * p, p + 0.5f, p + 0.5f);
        for (int i = 0; i < 4; i++) g.FillRectangle(orange, gx + (2 + 2 * i) * p, gy + 6 * p, p, 2 * p);
        // Yeux : grands ouverts, puis fermés de bonheur pendant qu'il mâche
        bool chew = t >= 70 && t < 85;
        foreach (int ec in new[] { 3, 7 })
        {
            if (chew) g.FillRectangle(eye, gx + ec * p, gy + 1.6f * p, p, 0.4f * p);
            else g.FillRectangle(eye, gx + ec * p, gy + 0.8f * p, p, 1.6f * p);
        }
        // La bouche
        if (open > 0.02)
        {
            float mw = (float)(2.6 + 2.4 * open) * p, mh = (float)(0.4 + 2.0 * open) * p;
            g.FillRectangle(mouth, mx - mw / 2, my - mh / 2 + 0.6f * p, mw, mh);
            if (open > 0.5) g.FillRectangle(tongue, mx - mw / 4, my + mh / 2 + 0.6f * p - 0.5f * p, mw / 2, 0.5f * p);
        }
        // Miettes pendant qu'il mâche
        if (chew) for (int i = 0; i < 4; i++) g.FillRectangle(crumb, mx + (i - 2) * p * 1.3f, my + 2.4f * p + ((t + i * 3) % 6) * p * 0.2f, p * 0.4f, p * 0.4f);
    }
}

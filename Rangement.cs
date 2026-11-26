// Rangement des fichiers du petit Claude : tri par type, renommage, nettoyage, recherche,
// conversion en PDF et surveillance du disque. Rien n'est supprimé définitivement :
// les suppressions passent par la corbeille, et chaque rangement peut être annulé.
using System;
using System.Collections.Generic;
using System.Data.OleDb;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.VisualBasic.FileIO;

public class MoveRecord
{
    public string batch { get; set; }
    public string time { get; set; }
    public string from { get; set; }
    public string to { get; set; }
    public bool undone { get; set; }
}

public class TidyPrefs
{
    public bool downloads { get; set; }
    public bool desktop { get; set; }
    public bool rename { get; set; }
    public bool consent { get; set; } // tu as dit oui au premier rangement
    public int minAgeMinutes { get; set; }
}

public class PlannedMove
{
    public string From, To, Cat;
}

public class FileItem
{
    public string path { get; set; }
    public string name { get; set; }
    public string folder { get; set; }
    public long size { get; set; }
    public string date { get; set; }
    public string kind { get; set; }   // doublon, vieux, installateur, ou vide pour la recherche
    public string reason { get; set; }
    public bool dir { get; set; }
}

// Ce que la page Fichiers demande au petit Claude (réactions, rangement immédiat)
static class PetHooks
{
    public static Action TidyNow, Sweep, ChooseFolder;
    public static Action<int, long> Recycled;
    public static Action<string, string, string, string> ClaudeEvent; // événement, projet, session, message
    public static Action<string> NoteAdded; // tu lui as confié quelque chose depuis son carnet
}

static class Rangement
{
    static readonly JavaScriptSerializer Js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    static readonly object Lock = new object();
    public static TidyPrefs Prefs = new TidyPrefs();
    static List<MoveRecord> journal = new List<MoveRecord>();
    // Seuls les chemins que le petit Claude vient de te montrer peuvent être ouverts ou supprimés
    static HashSet<string> shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static HashSet<string> cleanupSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    static string PrefsPath { get { return Path.Combine(Settings.Dir, "rangement.json"); } }
    static string JournalPath { get { return Path.Combine(Settings.Dir, "rangement-journal.json"); } }

    // ---------- Dossiers ----------
    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    static string Known(string guid, string fallback)
    {
        IntPtr p;
        if (SHGetKnownFolderPath(new Guid(guid), 0, IntPtr.Zero, out p) == 0)
        {
            string s = Marshal.PtrToStringUni(p);
            Marshal.FreeCoTaskMem(p);
            return s;
        }
        return fallback;
    }

    static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static readonly string Downloads = Environment.GetEnvironmentVariable("PETITCLAUDE_DOWNLOADS")
        ?? Known("374DE290-123F-4565-9164-39C4925E467B", Path.Combine(Home, "Downloads"));
    public static readonly string Desktop = Environment.GetEnvironmentVariable("PETITCLAUDE_DESKTOP")
        ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    public static string DesktopTidy { get { return Path.Combine(Desktop, "Bureau rangé"); } }
    public static string ClaudeFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "claude"); } }
    static string Elsewhere { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Rangé par Claude"); } }
    static string[] ScreenshotFolders
    {
        get
        {
            if (Environment.GetEnvironmentVariable("PETITCLAUDE_DESKTOP") != null) return new string[0]; // mode essai
            string pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            return new[] { Path.Combine(pics, "Screenshots"), Path.Combine(pics, "Captures d’écran"), Path.Combine(pics, "Captures d'écran") };
        }
    }

    // ---------- Types de fichiers ----------
    static readonly Dictionary<string, string> Types = BuildTypes();

    static Dictionary<string, string> BuildTypes()
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Action<string, string> add = (cat, exts) => { foreach (var e in exts.Split(' ')) d["." + e] = cat; };
        add("Images", "jpg jpeg png gif webp bmp heic heif svg tif tiff ico avif");
        add("PDF", "pdf");
        add("Documents", "doc docx odt txt rtf md xls xlsx ods csv ppt pptx odp pages numbers key epub");
        add("Vidéos", "mp4 mov avi mkv webm wmv m4v 3gp");
        add("Musique", "mp3 wav flac m4a aac ogg wma");
        add("Installateurs", "exe msi msix msixbundle appx appxbundle");
        add("Archives", "zip rar 7z tar gz tgz bz2 xz iso");
        return d;
    }

    static readonly HashSet<string> Never = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".lnk", ".url", ".ini", ".tmp", ".crdownload", ".part", ".partial", ".download", ".opdownload", ".!ut", ".bc!", ".sys", ".dll"
    };

    public static string CategoryOf(string path)
    {
        string c;
        return Types.TryGetValue(Path.GetExtension(path), out c) ? c : null;
    }

    static string Label(string cat)
    {
        switch (cat)
        {
            case "Images": return "Image";
            case "Vidéos": return "Vidéo";
            case "Musique": return "Son";
            case "Archives": return "Archive";
            case "Installateurs": return "Installateur";
            default: return "Document";
        }
    }

    // ---------- Réglages et journal ----------
    public static void Load()
    {
        Prefs = null;
        try { if (File.Exists(PrefsPath)) Prefs = Js.Deserialize<TidyPrefs>(File.ReadAllText(PrefsPath, Encoding.UTF8)); }
        catch (Exception ex) { Settings.Log(ex); Prefs = null; }
        if (Prefs == null) Prefs = new TidyPrefs { downloads = true, desktop = true, rename = true, minAgeMinutes = 3 };
        if (Prefs.minAgeMinutes < 1) Prefs.minAgeMinutes = 3;
        try { if (File.Exists(JournalPath)) journal = Js.Deserialize<List<MoveRecord>>(File.ReadAllText(JournalPath, Encoding.UTF8)) ?? new List<MoveRecord>(); }
        catch (Exception ex) { Settings.Log(ex); journal = new List<MoveRecord>(); }
    }

    public static void SavePrefs()
    {
        try { Directory.CreateDirectory(Settings.Dir); File.WriteAllText(PrefsPath, Js.Serialize(Prefs), new UTF8Encoding(false)); }
        catch (Exception ex) { Settings.Log(ex); }
    }

    static void SaveJournal()
    {
        if (journal.Count > 1500) journal = journal.Skip(journal.Count - 1500).ToList();
        try { Directory.CreateDirectory(Settings.Dir); File.WriteAllText(JournalPath, Js.Serialize(journal), new UTF8Encoding(false)); }
        catch (Exception ex) { Settings.Log(ex); }
    }

    // ---------- Rangement ----------
    static IEnumerable<string> FilesIn(string dir)
    {
        try { return Directory.GetFiles(dir); }
        catch { return new string[0]; }
    }

    static bool Loose(FileInfo fi)
    {
        if ((fi.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.Temporary)) != 0) return false;
        return !Never.Contains(fi.Extension);
    }

    static bool IsLocked(FileInfo fi)
    {
        try { using (fi.Open(FileMode.Open, FileAccess.Read, FileShare.None)) { } return false; }
        catch { return true; }
    }

    // Fichiers en vrac sur le Bureau et dans Téléchargements (pour l'humeur du petit Claude)
    public static int LooseCount()
    {
        int n = 0;
        foreach (var dir in new[] { Desktop, Downloads })
            foreach (var f in FilesIn(dir))
                if (Loose(new FileInfo(f))) n++;
        return n;
    }

    public static List<PlannedMove> Plan()
    {
        var list = new List<PlannedMove>();
        if (Prefs.downloads) PlanFolder(Downloads, Downloads, list);
        if (Prefs.desktop) PlanFolder(Desktop, DesktopTidy, list);
        if (Prefs.rename)
            foreach (var dir in ScreenshotFolders)
                if (Directory.Exists(dir))
                    foreach (var f in FilesIn(dir))
                    {
                        var fi = new FileInfo(f);
                        if (!Loose(fi) || Young(fi)) continue;
                        string clean = CleanName(fi, "Images");
                        if (!string.Equals(clean, fi.Name, StringComparison.OrdinalIgnoreCase))
                            list.Add(new PlannedMove { From = f, To = Path.Combine(dir, clean), Cat = "Captures" });
                    }
        return list;
    }

    static bool Young(FileInfo fi)
    {
        var now = DateTime.Now;
        return (now - fi.LastWriteTime).TotalMinutes < Prefs.minAgeMinutes || (now - fi.CreationTime).TotalMinutes < Prefs.minAgeMinutes;
    }

    static void PlanFolder(string src, string destRoot, List<PlannedMove> list)
    {
        if (!Directory.Exists(src)) return;
        foreach (var f in FilesIn(src))
        {
            var fi = new FileInfo(f);
            string cat = CategoryOf(f);
            if (cat == null || !Loose(fi) || Young(fi) || IsLocked(fi)) continue;
            string name = Prefs.rename ? CleanName(fi, cat) : fi.Name;
            list.Add(new PlannedMove { From = f, To = Path.Combine(destRoot, cat, name), Cat = cat });
        }
    }

    // Dossier choisi par toi : chaque fichier en vrac va dans un sous-dossier par type, créé seulement si besoin.
    // Les types inconnus vont dans « Autres » ; les sous-dossiers existants ne bougent pas.
    public static List<PlannedMove> PlanChosen(string folder)
    {
        var list = new List<PlannedMove>();
        string root = Same(folder, Desktop) ? DesktopTidy : folder;
        foreach (var f in FilesIn(folder))
        {
            var fi = new FileInfo(f);
            if (!Loose(fi) || IsLocked(fi)) continue;
            string cat = CategoryOf(f) ?? "Autres";
            string name = Prefs.rename ? CleanName(fi, cat) : fi.Name;
            list.Add(new PlannedMove { From = f, To = Path.Combine(root, cat, name), Cat = cat });
        }
        return list;
    }

    static readonly string[] ProjectMarkers = { ".git", "package.json", "pom.xml", "Cargo.toml", "go.mod", "requirements.txt", "pyproject.toml", "composer.json", "build.cmd" };

    // Raison de refuser un dossier, ou null s'il peut être rangé
    public static string Forbidden(string folder)
    {
        string full;
        try { full = Path.GetFullPath(folder).TrimEnd('\\'); } catch { return "Je ne trouve pas ce dossier."; }
        if (!Directory.Exists(full)) return "Ce dossier n'existe plus.";
        if (string.Equals(Path.GetPathRoot(full).TrimEnd('\\'), full, StringComparison.OrdinalIgnoreCase))
            return "Je ne range pas la racine d'un disque, c'est trop risqué.";
        if (Same(full, Home)) return "Je ne range pas ton dossier personnel lui-même. Choisis plutôt un dossier dedans.";
        if (Same(full, Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath)))
            return "C'est ma maison ! Si je range ce dossier, je ne pourrai plus fonctionner.";
        foreach (var sf in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                                   Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
        {
            string s = Environment.GetFolderPath(sf);
            if (s.Length > 0 && (Same(full, s) || full.StartsWith(s.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)))
                return "C'est un dossier du système ou des programmes : je n'y touche pas.";
        }
        foreach (var m in ProjectMarkers)
            if (File.Exists(Path.Combine(full, m)) || Directory.Exists(Path.Combine(full, m)))
                return "Ça ressemble à un projet de code : si je déplace ses fichiers, il risque de ne plus marcher.";
        try
        {
            if (Directory.GetFiles(full, "*.sln").Length > 0 || Directory.GetFiles(full, "*.csproj").Length > 0)
                return "Ça ressemble à un projet de code : si je déplace ses fichiers, il risque de ne plus marcher.";
        }
        catch { }
        return null;
    }

    // Plan pour des fichiers lâchés sur le petit Claude
    public static List<PlannedMove> PlanDropped(IEnumerable<string> files)
    {
        var list = new List<PlannedMove>();
        foreach (var f in files)
        {
            if (!File.Exists(f)) continue;
            var fi = new FileInfo(f);
            string cat = CategoryOf(f) ?? "Divers";
            string dir = fi.DirectoryName;
            string root = Same(dir, Desktop) ? DesktopTidy : Same(dir, Downloads) ? Downloads : Elsewhere;
            string name = Prefs.rename ? CleanName(fi, cat) : fi.Name;
            list.Add(new PlannedMove { From = f, To = Path.Combine(root, cat, name), Cat = cat });
        }
        return list;
    }

    static bool Same(string a, string b)
    {
        return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }

    static readonly Regex CaptureName = new Regex(@"^(capture d.?(é|e)cran|capture|screenshot|screen shot|scr)\b", RegexOptions.IgnoreCase);
    static readonly Regex GenericName = new Regex(
        @"^(sans titre|untitled|image|img|photo|unnamed|download|t(é|e)l(é|e)chargement|fichier|file|document|nouveau document|new document|doc|scan)\s*(\(\d+\)|[-_ ]?\d{1,3})?$",
        RegexOptions.IgnoreCase);
    static readonly Regex DateInName = new Regex(@"(20\d\d)-?(\d\d)-?(\d\d)[ _T-]?(\d\d)[h.:-]?(\d\d)");
    static readonly Regex AlreadyClean = new Regex(@"^(Capture|Image|Document|Vidéo|Son|Archive|Installateur) \d{4}-\d{2}-\d{2} \d{2}h\d{2}");

    // « Sans titre (3).png » → « Image 2026-10-26 14h32.png »
    public static string CleanName(FileInfo fi, string cat)
    {
        string bn = Path.GetFileNameWithoutExtension(fi.Name).Trim(), ext = fi.Extension.ToLowerInvariant();
        if (AlreadyClean.IsMatch(bn)) return fi.Name;
        DateTime d = fi.CreationTime < fi.LastWriteTime ? fi.CreationTime : fi.LastWriteTime;
        // Si le nom contient déjà la date (« Capture d'écran 2026-10-20 101010 »), on la garde
        var m = DateInName.Match(bn);
        DateTime named;
        if (m.Success && DateTime.TryParseExact(m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + m.Groups[4].Value + m.Groups[5].Value,
                "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, out named)) d = named;
        string stamp = d.ToString("yyyy-MM-dd HH'h'mm", CultureInfo.InvariantCulture);
        if (CaptureName.IsMatch(bn)) return "Capture " + stamp + ext;
        if (GenericName.IsMatch(bn)) return Label(cat) + " " + stamp + ext;
        return fi.Name;
    }

    static string Unique(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return path;
        string dir = Path.GetDirectoryName(path), bn = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
        for (int i = 2; ; i++)
        {
            string c = Path.Combine(dir, bn + " (" + i + ")" + ext);
            if (!File.Exists(c) && !Directory.Exists(c)) return c;
        }
    }

    public static List<MoveRecord> Execute(List<PlannedMove> plan)
    {
        return Execute(plan, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
    }

    // Nombre de fichiers rangés (et pas annulés) : la maison grandit avec
    public static int TotalTidied() { lock (Lock) return journal.Count(r => !r.undone); }

    public static List<MoveRecord> Execute(List<PlannedMove> plan, string batch)
    {
        var done = new List<MoveRecord>();
        foreach (var p in plan)
        {
            try
            {
                if (!File.Exists(p.From)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(p.To));
                string to = Same(p.From, p.To) ? p.From : Unique(p.To);
                if (to == p.From) continue;
                File.Move(p.From, to);
                done.Add(new MoveRecord { batch = batch, time = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), from = p.From, to = to });
            }
            catch (Exception ex) { Settings.Log(ex); }
        }
        if (done.Count > 0) lock (Lock) { journal.AddRange(done); SaveJournal(); }
        return done;
    }

    public static string LastBatch()
    {
        lock (Lock)
        {
            var r = journal.LastOrDefault(x => !x.undone);
            return r == null ? null : r.batch;
        }
    }

    public static int Undo(string batch)
    {
        int n = 0;
        lock (Lock)
        {
            foreach (var r in journal.Where(x => x.batch == batch && !x.undone).Reverse().ToList())
            {
                try
                {
                    if (!File.Exists(r.to) || File.Exists(r.from)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(r.from));
                    File.Move(r.to, r.from);
                    r.undone = true;
                    n++;
                }
                catch (Exception ex) { Settings.Log(ex); }
            }
            SaveJournal();
        }
        return n;
    }

    public static object History()
    {
        lock (Lock)
        {
            return journal.GroupBy(r => r.batch).Reverse().Take(30).Select(g => new
            {
                batch = g.Key,
                time = g.First().time,
                count = g.Count(),
                undone = g.All(r => r.undone),
                items = g.Take(60).Select(r => new { from = r.from, to = r.to, undone = r.undone }).ToList()
            }).ToList();
        }
    }

    // Résumé lisible : « 3 images, 1 PDF »
    public static string Summary(IEnumerable<PlannedMove> plan)
    {
        var parts = plan.GroupBy(p => p.Cat).OrderByDescending(g => g.Count()).Select(g =>
        {
            int n = g.Count();
            switch (g.Key)
            {
                case "Images": return n + " image" + (n > 1 ? "s" : "");
                case "PDF": return n + " PDF";
                case "Documents": return n + " document" + (n > 1 ? "s" : "");
                case "Vidéos": return n + " vidéo" + (n > 1 ? "s" : "");
                case "Musique": return n + " son" + (n > 1 ? "s" : "");
                case "Installateurs": return n + " installateur" + (n > 1 ? "s" : "");
                case "Archives": return n + " archive" + (n > 1 ? "s" : "");
                case "Captures": return n + " capture" + (n > 1 ? "s" : "") + " renommée" + (n > 1 ? "s" : "");
                default: return n + " fichier" + (n > 1 ? "s" : "");
            }
        });
        return string.Join(", ", parts);
    }

    // ---------- Nettoyage ----------
    static void Collect(string dir, int depth, List<FileInfo> into)
    {
        if (!Directory.Exists(dir) || Same(dir, ClaudeFolder)) return;
        foreach (var f in FilesIn(dir))
        {
            var fi = new FileInfo(f);
            if (Loose(fi)) into.Add(fi);
        }
        if (depth <= 0) return;
        string[] subs;
        try { subs = Directory.GetDirectories(dir); } catch { return; }
        foreach (var s in subs)
        {
            var di = new DirectoryInfo(s);
            if ((di.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0) continue;
            if (Directory.Exists(Path.Combine(s, ".git")) || di.Name == "node_modules") continue; // projets de code : on n'y touche pas
            Collect(s, depth - 1, into);
        }
    }

    static string Hash(FileInfo f)
    {
        try
        {
            using (var sha = SHA1.Create())
            using (var s = f.OpenRead())
                return Convert.ToBase64String(sha.ComputeHash(s));
        }
        catch { return null; }
    }

    static FileItem Item(FileInfo f, string kind, string reason)
    {
        return new FileItem
        {
            path = f.FullName, name = f.Name, folder = Pretty(f.DirectoryName), size = f.Length,
            date = f.LastWriteTime.ToString("yyyy-MM-dd"), kind = kind, reason = reason
        };
    }

    static string Pretty(string dir)
    {
        if (dir == null) return "";
        if (dir.StartsWith(Desktop, StringComparison.OrdinalIgnoreCase)) return "Bureau" + dir.Substring(Desktop.Length);
        if (dir.StartsWith(Downloads, StringComparison.OrdinalIgnoreCase)) return "Téléchargements" + dir.Substring(Downloads.Length);
        if (dir.StartsWith(Home, StringComparison.OrdinalIgnoreCase)) return dir.Substring(Home.Length).TrimStart('\\');
        return dir;
    }

    public static List<FileItem> ScanCleanup()
    {
        var files = new List<FileInfo>();
        Collect(Downloads, 3, files);
        Collect(Desktop, 2, files);
        var items = new List<FileItem>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Doublons : même taille puis même contenu ; on garde le plus ancien
        foreach (var bySize in files.Where(f => f.Length > 1024 && f.Length < (1L << 31)).GroupBy(f => f.Length).Where(g => g.Count() > 1))
            foreach (var same in bySize.GroupBy(Hash).Where(h => h.Key != null && h.Count() > 1))
            {
                var ordered = same.OrderBy(f => f.CreationTime).ThenBy(f => f.Name.Length).ToList();
                var keep = ordered[0];
                foreach (var f in ordered.Skip(1))
                {
                    items.Add(Item(f, "doublon", "Copie de « " + keep.Name + " » (" + Pretty(keep.DirectoryName) + ")"));
                    taken.Add(f.FullName);
                }
            }

        var now = DateTime.Now;
        foreach (var f in files.Where(f => f.FullName.StartsWith(Downloads, StringComparison.OrdinalIgnoreCase) && !taken.Contains(f.FullName)))
        {
            DateTime last = f.LastWriteTime > f.CreationTime ? f.LastWriteTime : f.CreationTime;
            int days = (int)(now - last).TotalDays;
            if (CategoryOf(f.FullName) == "Installateurs" && days >= 7)
                items.Add(Item(f, "installateur", "Installateur téléchargé il y a " + Ago(days)));
            else if (days >= 120)
                items.Add(Item(f, "vieux", "Pas touché depuis " + Ago(days)));
        }
        lock (Lock) cleanupSet = new HashSet<string>(items.Select(i => i.path), StringComparer.OrdinalIgnoreCase);
        return items;
    }

    static string Ago(int days)
    {
        if (days < 60) return days + " jours";
        int m = days / 30;
        return m < 24 ? m + " mois" : (m / 12) + " ans";
    }

    // Mise à la corbeille (récupérable), uniquement des fichiers proposés par le dernier nettoyage
    public static int Recycle(IEnumerable<string> paths, out long freed)
    {
        freed = 0;
        int n = 0;
        foreach (var p in paths)
        {
            lock (Lock) if (!cleanupSet.Contains(p)) continue;
            try
            {
                if (!File.Exists(p)) continue;
                long size = new FileInfo(p).Length;
                FileSystem.DeleteFile(p, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                freed += size;
                n++;
                lock (Lock) cleanupSet.Remove(p);
            }
            catch (Exception ex) { Settings.Log(ex); }
        }
        return n;
    }

    // ---------- Recherche ----------
    public static List<FileItem> Search(string q)
    {
        var words = Regex.Replace(q ?? "", @"['%_\[\]""]", " ").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length > 0).Take(6).ToList();
        var res = new List<FileItem>();
        if (words.Count == 0) return res;
        try
        {
            // L'index de recherche de Windows : instantané
            using (var conn = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties=\"Application=Windows\""))
            {
                conn.Open();
                string where = string.Join(" AND ", words.Select(w => "System.FileName LIKE '%" + w + "%'"));
                string sql = "SELECT TOP 60 System.ItemPathDisplay, System.Size, System.DateModified FROM SYSTEMINDEX WHERE SCOPE='file:"
                    + Home.Replace('\\', '/') + "' AND " + where + " ORDER BY System.DateModified DESC";
                using (var cmd = new OleDbCommand(sql, conn))
                using (var r = cmd.ExecuteReader())
                    while (r.Read() && res.Count < 40)
                    {
                        string p = r[0] as string;
                        if (p == null || p.IndexOf(@"\AppData\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        res.Add(Found(p));
                    }
            }
        }
        catch (Exception ex) { Settings.Log(ex); }
        if (res.Count == 0) res = Walk(words);
        res = res.Where(x => x != null).ToList();
        lock (Lock) foreach (var f in res) shown.Add(f.path);
        return res;
    }

    static FileItem Found(string p)
    {
        try
        {
            if (Directory.Exists(p))
            {
                var di = new DirectoryInfo(p);
                return new FileItem { path = p, name = di.Name, folder = Pretty(di.Parent == null ? "" : di.Parent.FullName), date = di.LastWriteTime.ToString("yyyy-MM-dd"), dir = true };
            }
            var fi = new FileInfo(p);
            if (!fi.Exists) return null;
            return new FileItem { path = p, name = fi.Name, folder = Pretty(fi.DirectoryName), size = fi.Length, date = fi.LastWriteTime.ToString("yyyy-MM-dd") };
        }
        catch { return null; }
    }

    static string Fold(string s)
    {
        var n = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in n) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    // Si l'index Windows ne répond pas : on parcourt les dossiers perso
    static List<FileItem> Walk(List<string> words)
    {
        var res = new List<FileItem>();
        var w = words.Select(Fold).ToList();
        int seen = 0;
        var stack = new Stack<string>();
        foreach (var root in new[] {
            Desktop, Downloads, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic) })
            if (Directory.Exists(root)) stack.Push(root);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (stack.Count > 0 && res.Count < 40 && seen < 60000)
        {
            string dir = stack.Pop();
            if (!visited.Add(dir)) continue;
            string[] entries;
            try { entries = Directory.GetFileSystemEntries(dir); } catch { continue; }
            foreach (var e in entries)
            {
                seen++;
                string name = Path.GetFileName(e);
                bool isDir = Directory.Exists(e);
                if (isDir && (name == "node_modules" || name == ".git" || name.StartsWith("."))) continue;
                string f = Fold(name);
                if (w.All(x => f.Contains(x))) { var it = Found(e); if (it != null) res.Add(it); }
                if (isDir) stack.Push(e);
                if (res.Count >= 40) break;
            }
        }
        return res;
    }

    static bool Allowed(string p)
    {
        lock (Lock) return shown.Contains(p) || cleanupSet.Contains(p) || journal.Any(r => string.Equals(r.to, p, StringComparison.OrdinalIgnoreCase));
    }

    public static void Remember(string p) { lock (Lock) shown.Add(p); }

    public static bool Reveal(string p)
    {
        if (string.IsNullOrEmpty(p) || !Allowed(p) || (!File.Exists(p) && !Directory.Exists(p))) return false;
        Process.Start("explorer.exe", "/select,\"" + p + "\"");
        return true;
    }

    static readonly HashSet<string> NoOpen = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    { ".exe", ".msi", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".jse", ".wsf", ".scr", ".com", ".reg", ".msix", ".appx", ".lnk" };

    // Ouvre un fichier trouvé ; les programmes et scripts sont seulement montrés dans leur dossier
    public static bool Open(string p)
    {
        if (string.IsNullOrEmpty(p) || !Allowed(p)) return false;
        if (Directory.Exists(p)) { Process.Start("explorer.exe", "\"" + p + "\""); return true; }
        if (!File.Exists(p)) return false;
        if (NoOpen.Contains(Path.GetExtension(p))) return Reveal(p);
        Process.Start(p);
        return true;
    }

    // ---------- Disque et corbeille ----------
    [StructLayout(LayoutKind.Sequential)]
    struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);

    public static object Disk()
    {
        var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
        var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
        long binSize = 0, binItems = 0;
        if (SHQueryRecycleBin(null, ref info) == 0) { binSize = info.i64Size; binItems = info.i64NumItems; }
        return new { drive = d.Name, free = d.AvailableFreeSpace, total = d.TotalSize, bin = binSize, binItems = binItems };
    }

    // Nombre d'éléments dans la corbeille (−1 si inconnu)
    public static long BinItems()
    {
        var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
        return SHQueryRecycleBin(null, ref info) == 0 ? info.i64NumItems : -1;
    }

    public static bool DiskLow(out double freeGb)
    {
        var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
        freeGb = d.AvailableFreeSpace / 1e9;
        return freeGb < 15 || (double)d.AvailableFreeSpace / d.TotalSize < 0.08;
    }

    // Windows affiche lui-même sa demande de confirmation
    public static void EmptyBin(IntPtr owner) { SHEmptyRecycleBin(owner, null, 0); }

    // ---------- Fichiers lâchés sur le petit Claude ----------
    static readonly HashSet<string> PdfOk = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff" };

    public static bool AllImages(string[] files) { return files.Length > 0 && files.All(f => File.Exists(f) && PdfOk.Contains(Path.GetExtension(f))); }

    public static List<string> CopyToClaude(string[] files)
    {
        var done = new List<string>();
        Directory.CreateDirectory(ClaudeFolder);
        foreach (var f in files)
        {
            try
            {
                if (!File.Exists(f)) continue;
                string to = Unique(Path.Combine(ClaudeFolder, Path.GetFileName(f)));
                File.Copy(f, to);
                done.Add(to);
                Remember(to);
            }
            catch (Exception ex) { Settings.Log(ex); }
        }
        return done;
    }

    // Images → un PDF (une page par image, ajustée au format A4)
    public static string ImagesToPdf(string[] imgs)
    {
        string first = imgs[0];
        string name = Path.GetFileNameWithoutExtension(first) + (imgs.Length > 1 ? " (+" + (imgs.Length - 1) + ")" : "") + ".pdf";
        string outPath = Unique(Path.Combine(Path.GetDirectoryName(first), name));
        var inv = CultureInfo.InvariantCulture;
        var ms = new MemoryStream();
        var offsets = new List<long>();
        Action<string> w = s => { var b = Encoding.ASCII.GetBytes(s); ms.Write(b, 0, b.Length); };
        Action<int> begin = id => { while (offsets.Count < id) offsets.Add(0); offsets[id - 1] = ms.Position; w(id + " 0 obj\n"); };

        w("%PDF-1.4\n");
        ms.Write(new byte[] { 0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A }, 0, 6);
        int n = imgs.Length;
        begin(1); w("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        begin(2); w("<< /Type /Pages /Kids [" + string.Join(" ", Enumerable.Range(0, n).Select(i => (3 + 3 * i) + " 0 R")) + "] /Count " + n + " >>\nendobj\n");
        for (int i = 0; i < n; i++)
        {
            byte[] jpeg;
            int pw, ph;
            using (var src = Image.FromFile(imgs[i]))
            using (var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.White); g.DrawImage(src, 0, 0, src.Width, src.Height); }
                var enc = ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg");
                var ep = new EncoderParameters(1);
                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
                using (var js = new MemoryStream()) { bmp.Save(js, enc, ep); jpeg = js.ToArray(); }
                pw = src.Width; ph = src.Height;
            }
            // Page à la taille de l'image, réduite pour tenir dans un A4
            double boxW = pw <= ph ? 595 : 842, boxH = pw <= ph ? 842 : 595;
            double scale = Math.Min(1.5, Math.Min(boxW / pw, boxH / ph));
            double W = Math.Round(pw * scale, 2), H = Math.Round(ph * scale, 2);
            int page = 3 + 3 * i, content = page + 1, image = page + 2;
            begin(page);
            w(string.Format(inv, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {0} {1}] /Resources << /XObject << /Im0 {2} 0 R >> >> /Contents {3} 0 R >>\nendobj\n", W, H, image, content));
            string ops = string.Format(inv, "q {0} 0 0 {1} 0 0 cm /Im0 Do Q", W, H);
            begin(content);
            w("<< /Length " + ops.Length + " >>\nstream\n" + ops + "\nendstream\nendobj\n");
            begin(image);
            w("<< /Type /XObject /Subtype /Image /Width " + pw + " /Height " + ph + " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " + jpeg.Length + " >>\nstream\n");
            ms.Write(jpeg, 0, jpeg.Length);
            w("\nendstream\nendobj\n");
        }
        long xref = ms.Position;
        w("xref\n0 " + (offsets.Count + 1) + "\n0000000000 65535 f \n");
        foreach (var o in offsets) w(o.ToString("D10", inv) + " 00000 n \n");
        w("trailer\n<< /Size " + (offsets.Count + 1) + " /Root 1 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
        File.WriteAllBytes(outPath, ms.ToArray());
        Remember(outPath);
        return outPath;
    }
}

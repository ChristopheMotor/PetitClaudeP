// Dépenses perso du petit Claude. Les données restent sur le PC (%APPDATA%\PetitClaude\depenses.json).
// L'interface est une page web (depenses.html) servie en local par le petit Claude
// et ouverte dans une fenêtre d'appli Edge.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

public class Category
{
    public string id { get; set; }
    public string name { get; set; }
    public string emoji { get; set; }
    public string color { get; set; }
}

public class Expense
{
    public string id { get; set; }
    public string date { get; set; } // yyyy-MM-dd
    public string cat { get; set; }
    public decimal amount { get; set; }
    public string note { get; set; }
    public string rec { get; set; } // id de la charge fixe qui l'a créée, sinon null

    [ScriptIgnore]
    public DateTime Day
    {
        get
        {
            DateTime d;
            DateTime.TryParseExact(date ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
            return d;
        }
    }
}

// Charge fixe : un abonnement, un loyer… ajouté tout seul chaque mois à son jour de prélèvement
public class Recurring
{
    public string id { get; set; }
    public string name { get; set; }
    public string cat { get; set; }
    public decimal amount { get; set; }
    public int day { get; set; }
    public string since { get; set; } // yyyy-MM, premier mois concerné
    public List<string> skip { get; set; } // mois (yyyy-MM) où tu as supprimé le prélèvement
}

public class BudgetInfo
{
    public decimal total { get; set; }
    public Dictionary<string, decimal> cats { get; set; }
}

public class Data
{
    public List<Expense> expenses { get; set; }
    public BudgetInfo budget { get; set; }
    public List<Category> categories { get; set; }
    public List<Recurring> recurring { get; set; }
    public int rev { get; set; } // numéro de version : une fenêtre restée ouverte avec d'anciennes données ne peut pas les réécrire
}

static class Store
{
    public static readonly CultureInfo Fr = new CultureInfo("fr-FR");
    static readonly JavaScriptSerializer Js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    static string FilePath { get { return Path.Combine(Settings.Dir, "depenses.json"); } }
    static Data data = new Data();
    public static event Action<Expense> Added;

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath)) data = Js.Deserialize<Data>(File.ReadAllText(FilePath, Encoding.UTF8));
        }
        catch (Exception ex)
        {
            Settings.Log(ex);
            // fichier abîmé : on le met de côté au lieu de l'écraser
            try { File.Copy(FilePath, FilePath + ".abime-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true); } catch { }
            data = null;
        }
        if (data == null) data = new Data();
        Normalize(data);
    }

    static void Normalize(Data d)
    {
        if (d.expenses == null) d.expenses = new List<Expense>();
        d.expenses.RemoveAll(e => e == null || string.IsNullOrEmpty(e.id) || e.amount <= 0 || e.Day == DateTime.MinValue);
        if (d.budget == null) d.budget = new BudgetInfo();
        if (d.budget.cats == null) d.budget.cats = new Dictionary<string, decimal>();
        if (d.categories == null || d.categories.Count == 0) d.categories = Defaults();
        if (d.recurring == null) d.recurring = new List<Recurring>();
        d.recurring.RemoveAll(r => r == null || string.IsNullOrEmpty(r.id) || r.amount <= 0);
        foreach (var r in d.recurring)
        {
            r.day = Math.Max(1, Math.Min(31, r.day));
            DateTime s;
            if (!DateTime.TryParseExact(r.since ?? "", "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out s)) r.since = DateTime.Today.ToString("yyyy-MM");
            if (r.skip == null) r.skip = new List<string>();
        }
    }

    // Crée les prélèvements du mois dont le jour est arrivé. L'id est fixe (charge + mois) : jamais de doublon.
    static List<Expense> SyncRecurring(HashSet<string> known)
    {
        var fresh = new List<Expense>();
        var today = DateTime.Today;
        var thisMonth = new DateTime(today.Year, today.Month, 1);
        foreach (var r in data.recurring)
        {
            var m = DateTime.ParseExact(r.since, "yyyy-MM", CultureInfo.InvariantCulture);
            for (; m <= thisMonth; m = m.AddMonths(1))
            {
                string mk = m.ToString("yyyy-MM");
                var date = new DateTime(m.Year, m.Month, Math.Min(r.day, DateTime.DaysInMonth(m.Year, m.Month)));
                string id = "r-" + r.id + "-" + mk;
                if (date > today || r.skip.Contains(mk) || data.expenses.Any(e => e.id == id)) continue;
                var ex = new Expense { id = id, date = date.ToString("yyyy-MM-dd"), cat = r.cat, amount = r.amount, note = r.name, rec = r.id };
                data.expenses.Add(ex);
                if (!known.Contains(id)) fresh.Add(ex);
            }
        }
        return fresh;
    }

    // Appelé au démarrage et une fois par heure par le petit Claude
    public static void Tick()
    {
        var fresh = SyncRecurring(new HashSet<string>(data.expenses.Select(e => e.id)));
        if (fresh.Count == 0) return;
        data.rev++;
        Save();
        if (Added != null) Added(fresh[fresh.Count - 1]);
    }

    static List<Category> Defaults()
    {
        Func<string, string, string, string, Category> c = (id, n, e, col) => new Category { id = id, name = n, emoji = e, color = col };
        return new List<Category> {
            c("courses", "Courses", "🛒", "#d97757"), c("essence", "Essence", "⛽", "#e0a03c"),
            c("resto", "Resto", "🍕", "#d0587e"), c("maison", "Maison", "🏠", "#5b8bd0"),
            c("sante", "Santé", "💊", "#3fa37a"), c("abonnements", "Abonnements", "📺", "#8b6fd1"),
            c("loisirs", "Loisirs", "🎉", "#3ab0c9"), c("shopping", "Shopping", "🛍️", "#c96bb8"),
            c("autre", "Autre", "📦", "#8a8f98")
        };
    }

    public const string Conflict = "conflit";

    public static string ToJson() { return Js.Serialize(data); }

    // La page renvoie toutes ses données à chaque changement ; on repère les nouvelles dépenses pour que Claude réagisse
    public static string Replace(string json)
    {
        Data d;
        try { d = Js.Deserialize<Data>(json); }
        catch (Exception ex) { return "Données illisibles : " + ex.Message; }
        if (d == null) return "Données vides";
        if (d.rev != data.rev) return Conflict;
        Normalize(d);
        var old = new HashSet<string>(data.expenses.Select(e => e.id));
        d.rev = data.rev + 1;
        data = d;
        SyncRecurring(old);
        string err = Save();
        if (err != null) return err;
        var fresh = data.expenses.Where(e => !old.Contains(e.id)).ToList();
        if (fresh.Count > 0 && Added != null) Added(fresh[fresh.Count - 1]);
        return null;
    }

    static string Save()
    {
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, Js.Serialize(data), new UTF8Encoding(false));
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
            else File.Move(tmp, FilePath);
            return null;
        }
        catch (Exception ex) { Settings.Log(ex); return "Enregistrement impossible : " + ex.Message; }
    }

    public static decimal BudgetTotal { get { return data.budget.total; } }

    public static decimal CatBudget(string id)
    {
        decimal v;
        return data.budget.cats.TryGetValue(id, out v) ? v : 0;
    }

    public static decimal Spent(int y, int m, string cat)
    {
        return data.expenses.Where(e => e.Day.Year == y && e.Day.Month == m && (cat == null || e.cat == cat)).Sum(e => e.amount);
    }

    public static string CatName(string id)
    {
        var c = data.categories.FirstOrDefault(x => x.id == id);
        return c == null ? id : c.name;
    }

    public static string Money(decimal d) { return d.ToString("N2", Fr) + " €"; }

    public static string MonthName(int y, int m)
    {
        string n = Fr.DateTimeFormat.GetMonthName(m);
        return char.ToUpper(n[0]) + n.Substring(1) + " " + y;
    }

    public static string MonthLower(int m) { return Fr.DateTimeFormat.GetMonthName(m); }
}

// Petit serveur local : sert depenses.html et l'API de données, uniquement sur localhost
static class LocalServer
{
    static HttpListener http;
    static Control ui;
    public static Func<string> StatsJson; // ses stats (lues sur le fil de l'interface)
    public static Func<string> ChatJson;                      // la discussion entre amis
    public static Func<string, string, string, string> ChatSend; // action (mot, visite, emote, pfc), ami, texte
    static int port;
    static string token;

    public static void Start(Control uiThread)
    {
        ui = uiThread;
        token = LoadToken();
        for (int p = 47123; p < 47133 && http == null; p++)
        {
            try
            {
                var h = new HttpListener();
                h.Prefixes.Add("http://localhost:" + p + "/");
                h.Start();
                http = h;
                port = p;
            }
            catch { }
        }
        if (http == null) return;
        new Thread(Loop) { IsBackground = true }.Start();
    }

    // Un jeton gardé sur le PC : seule la page ouverte par le petit Claude peut lire et écrire les données
    static string LoadToken()
    {
        string f = Path.Combine(Settings.Dir, "jeton.txt");
        try { if (File.Exists(f)) { string t = File.ReadAllText(f).Trim(); if (t.Length >= 32) return t; } } catch { }
        string n = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        try { Directory.CreateDirectory(Settings.Dir); File.WriteAllText(f, n); } catch { }
        return n;
    }

    static void Loop()
    {
        while (true)
        {
            HttpListenerContext ctx;
            try { ctx = http.GetContext(); }
            catch { return; }
            ThreadPool.QueueUserWorkItem(_ => Handle(ctx));
        }
    }

    static void Handle(HttpListenerContext ctx)
    {
        var req = ctx.Request;
        var res = ctx.Response;
        try
        {
            string host = req.Headers["Host"] ?? "";
            if (host != "localhost:" + port && host != "127.0.0.1:" + port) { Send(res, 403, "text/plain", "refusé"); return; }
            string path = req.Url.AbsolutePath;
            if (path == "/" && req.HttpMethod == "GET") { Send(res, 200, "text/html; charset=utf-8", Page("depenses.html")); return; }
            if (path == "/fichiers" && req.HttpMethod == "GET") { Send(res, 200, "text/html; charset=utf-8", Page("fichiers.html")); return; }
            if (path == "/journal" && req.HttpMethod == "GET") { Send(res, 200, "text/html; charset=utf-8", Page("journal.html")); return; }
            if (path == "/chat" && req.HttpMethod == "GET") { Send(res, 200, "text/html; charset=utf-8", Page("chat.html")); return; }
            if (path.StartsWith("/api/chat"))
            {
                if (req.Headers["X-Petit-Claude"] != token) { Send(res, 403, "text/plain; charset=utf-8", "Accès refusé"); return; }
                if (req.HttpMethod == "GET") { Send(res, 200, "application/json; charset=utf-8", ChatJson == null ? "{}" : (string)ui.Invoke(ChatJson)); return; }
                string body;
                using (var r = new StreamReader(req.InputStream, Encoding.UTF8)) body = r.ReadToEnd();
                var d = Js.Deserialize<Dictionary<string, object>>(body) ?? new Dictionary<string, object>();
                string to = d.ContainsKey("to") && d["to"] != null ? d["to"].ToString() : null;
                string texte = d.ContainsKey("texte") && d["texte"] != null ? d["texte"].ToString() : null;
                string action = path.Length > 10 ? path.Substring(10) : "mot"; // /api/chat/visite, /emote, /pfc
                string err = to == null || ChatSend == null ? "destinataire manquant" : (string)ui.Invoke(ChatSend, action, to, texte);
                Send(res, 200, "application/json; charset=utf-8", err == null ? "{\"ok\":true}" : Js.Serialize(new Dictionary<string, object> { { "erreur", err } }));
                return;
            }
            if (path == "/stats" && req.HttpMethod == "GET") { Send(res, 200, "text/html; charset=utf-8", Page("stats.html")); return; }
            if (path == "/api/stats")
            {
                if (req.Headers["X-Petit-Claude"] != token) { Send(res, 403, "text/plain; charset=utf-8", "Accès refusé"); return; }
                string json = StatsJson == null ? "{}" : (string)ui.Invoke(StatsJson);
                Send(res, 200, "application/json; charset=utf-8", json);
                return;
            }
            if (path.StartsWith("/api/life"))
            {
                // Son carnet : journal, souvenirs, ce que tu lui confies
                if (req.Headers["X-Petit-Claude"] != token) { Send(res, 403, "text/plain; charset=utf-8", "Accès refusé"); return; }
                if (req.HttpMethod == "GET") { Send(res, 200, "application/json; charset=utf-8", Life.ToJson()); return; }
                string body;
                using (var r = new StreamReader(req.InputStream, Encoding.UTF8)) body = r.ReadToEnd();
                var d = Js.Deserialize<Dictionary<string, object>>(body) ?? new Dictionary<string, object>();
                if (path == "/api/life/note" && d.ContainsKey("text") && d["text"] != null)
                {
                    var n = Life.AddNote(d["text"].ToString());
                    if (n != null && PetHooks.NoteAdded != null) ui.BeginInvoke(PetHooks.NoteAdded, n.text);
                }
                else if (path == "/api/life/oublier" && d.ContainsKey("id")) Life.DeleteNote(Convert.ToInt32(d["id"]));
                Send(res, 200, "application/json; charset=utf-8", "{\"ok\":true}");
                return;
            }
            if (path == "/api/notify" && req.HttpMethod == "POST")
            {
                // Signal de Claude Code : il a commencé, fini, ou attend ton accord
                if (req.Headers["X-Petit-Claude"] != token) { Send(res, 403, "text/plain; charset=utf-8", "Accès refusé"); return; }
                string body;
                using (var r = new StreamReader(req.InputStream, Encoding.UTF8)) body = r.ReadToEnd();
                var d = Js.Deserialize<Dictionary<string, object>>(body) ?? new Dictionary<string, object>();
                Func<string, string> get = k => d.ContainsKey(k) && d[k] != null ? d[k].ToString() : null;
                if (PetHooks.ClaudeEvent != null) ui.BeginInvoke(PetHooks.ClaudeEvent, get("event"), get("project"), get("session"), get("message"));
                Send(res, 200, "application/json; charset=utf-8", "{\"ok\":true}");
                return;
            }
            if (path.StartsWith("/api/files/"))
            {
                if (req.Headers["X-Petit-Claude"] != token) { Send(res, 403, "text/plain; charset=utf-8", "Accès refusé"); return; }
                Send(res, 200, "application/json; charset=utf-8", Js.Serialize(Files(path.Substring(11), req)));
                return;
            }
            if (path == "/api/data")
            {
                if (req.Headers["X-Petit-Claude"] != token) { Send(res, 403, "text/plain; charset=utf-8", "Accès refusé"); return; }
                if (req.HttpMethod == "GET")
                {
                    Send(res, 200, "application/json; charset=utf-8", (string)ui.Invoke(new Func<string>(Store.ToJson)));
                    return;
                }
                if (req.HttpMethod == "PUT")
                {
                    string body;
                    using (var r = new StreamReader(req.InputStream, Encoding.UTF8)) body = r.ReadToEnd();
                    string err = (string)ui.Invoke(new Func<string>(() => Store.Replace(body)));
                    if (err == Store.Conflict) Send(res, 409, "text/plain; charset=utf-8", err);
                    else if (err != null) Send(res, 400, "text/plain; charset=utf-8", err);
                    else Send(res, 200, "application/json; charset=utf-8", (string)ui.Invoke(new Func<string>(Store.ToJson)));
                    return;
                }
            }
            Send(res, 404, "text/plain", "introuvable");
        }
        catch (Exception ex)
        {
            Settings.Log(ex);
            try { res.StatusCode = 500; res.Close(); } catch { }
        }
    }

    static void Send(HttpListenerResponse res, int code, string type, string body)
    {
        var b = Encoding.UTF8.GetBytes(body);
        res.StatusCode = code;
        res.ContentType = type;
        res.Headers["Cache-Control"] = "no-store";
        res.ContentLength64 = b.Length;
        res.OutputStream.Write(b, 0, b.Length);
        res.Close();
    }

    static readonly JavaScriptSerializer Js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

    // Routes de la page Fichiers
    static object Files(string action, HttpListenerRequest req)
    {
        Dictionary<string, object> body = null;
        if (req.HttpMethod == "POST")
            using (var r = new StreamReader(req.InputStream, Encoding.UTF8))
            {
                string s = r.ReadToEnd();
                body = string.IsNullOrWhiteSpace(s) ? new Dictionary<string, object>() : Js.Deserialize<Dictionary<string, object>>(s);
            }
        Func<string, string> str = k => body != null && body.ContainsKey(k) && body[k] != null ? body[k].ToString() : null;
        switch (action)
        {
            case "state":
                return new { prefs = Rangement.Prefs, disk = Rangement.Disk(), history = Rangement.History(), loose = Rangement.LooseCount(),
                             downloads = Rangement.Downloads, desktop = Rangement.Desktop };
            case "prefs":
                ui.Invoke(new Action(() =>
                {
                    foreach (var k in new[] { "downloads", "desktop", "rename" })
                        if (body.ContainsKey(k))
                        {
                            bool v = Convert.ToBoolean(body[k]);
                            if (k == "downloads") Rangement.Prefs.downloads = v;
                            else if (k == "desktop") Rangement.Prefs.desktop = v;
                            else Rangement.Prefs.rename = v;
                        }
                    Rangement.SavePrefs();
                }));
                return Rangement.Prefs;
            case "scan":
                if (PetHooks.Sweep != null) ui.BeginInvoke(PetHooks.Sweep);
                return Rangement.ScanCleanup();
            case "recycle":
            {
                var paths = ((System.Collections.ArrayList)body["paths"]).Cast<object>().Select(o => o.ToString()).ToList();
                long freed;
                int n = Rangement.Recycle(paths, out freed);
                if (n > 0 && PetHooks.Recycled != null) ui.BeginInvoke(PetHooks.Recycled, n, freed);
                return new { count = n, freed = freed };
            }
            case "search":
                return Rangement.Search(req.QueryString["q"]);
            case "reveal":
                return new { ok = Rangement.Reveal(str("path")) };
            case "open":
                return new { ok = Rangement.Open(str("path")) };
            case "undo":
                return new { count = Rangement.Undo(str("batch")) };
            case "tidyfolder":
                if (PetHooks.ChooseFolder != null) ui.BeginInvoke(PetHooks.ChooseFolder);
                return new { ok = true };
            case "tidy":
                if (PetHooks.TidyNow != null) ui.BeginInvoke(PetHooks.TidyNow);
                return new { ok = true };
            case "emptybin":
                ui.Invoke(new Action(() => Rangement.EmptyBin(ui.Handle)));
                return new { disk = Rangement.Disk() };
        }
        return new { error = "inconnu" };
    }

    static string Page(string file)
    {
        string p = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), file);
        return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8)
            : "<meta charset=utf-8><p style='font:16px Segoe UI;padding:40px'>Le fichier " + file + " doit être à côté de PetitClaude.exe.</p>";
    }

    // Ouvre l'appli dans une fenêtre Edge sans barre d'adresse (sinon dans le navigateur par défaut)
    public static bool Open(string view) { return Open("/", view); }

    public static bool Open(string page, string view) { return Open(page, view, 1200, 880, null); }

    // Une fenêtre à la taille voulue (la discussion : petite, à côté du petit Claude)
    public static bool Open(string page, string view, int w, int h, System.Drawing.Point? pos)
    {
        if (http == null) return false;
        string url = "http://localhost:" + port + page + "?k=" + token + (view != null ? "#" + view : "");
        string edge = null;
        foreach (var root in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
        {
            string e = Path.Combine(Environment.GetFolderPath(root), @"Microsoft\Edge\Application\msedge.exe");
            if (File.Exists(e)) { edge = e; break; }
        }
        try
        {
            if (edge != null) Process.Start(edge, "--app=\"" + url + "\" --window-size=" + w + "," + h + (pos != null ? " --window-position=" + pos.Value.X + "," + pos.Value.Y : ""));
            else Process.Start(url);
            return true;
        }
        catch (Exception ex) { Settings.Log(ex); return false; }
    }
}

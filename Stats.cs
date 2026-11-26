// Ses statistiques (repris de la version Mac) : ce qu'il compte pendant ta journée, jour par jour
// (60 derniers jours), ses records et ses totaux depuis le début. Rien que des compteurs et des durées :
// pas de titres de fenêtres ni de contenu. La journée commence à 5 h du matin.
// Mêmes clés que sur Mac : ecran (s), a_<activité> (s), messages, reponses, reflexion (s), reflexionMax (s),
// lecture, modif, terminal, web, autres, echecs, accords, coucous, eau, rappels, pauses, arrivee (s depuis minuit),
// lancers, bouderies, clics, rebonds, siestes, fenetres, escalades, trajetMM, titres, danse (s).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;

class Stats
{
    readonly Dictionary<string, string> cfg;
    readonly Random rnd = new Random();
    public string Day = "";
    public Dictionary<string, double> Today = new Dictionary<string, double>(), Totals = new Dictionary<string, double>();
    public Dictionary<string, Dictionary<string, double>> History = new Dictionary<string, Dictionary<string, double>>();
    public Dictionary<string, KeyValuePair<double, string>> Records = new Dictionary<string, KeyValuePair<double, string>>();
    HashSet<string> saidToday = new HashSet<string>(), milestonesSaid = new HashSet<string>();
    DateTime lastTick = DateTime.MinValue, lastRemark = DateTime.Now, nextFact = DateTime.Now.AddMinutes(25 + new Random().Next(20));
    int ticks;

    static readonly string[] RecordKeys = { "messages", "ecran", "a_code", "reponses", "eau", "reflexionMax", "lancers", "trajetMM" };
    public static readonly string[] Activities = { "code", "claude", "discussion", "musique", "film", "bureau", "jeu", "mail", "reseau" };
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture, Fr = new CultureInfo("fr-FR");

    public Stats(Dictionary<string, string> cfg) { this.cfg = cfg; Load(); Roll(DateTime.Now); }

    bool Taquin { get { string c; return cfg.TryGetValue("caractere", out c) && c == "taquin"; } }
    string Line(string gentil, string taquin) { return Taquin ? taquin : gentil; }
    static string LogicalDay(DateTime now) { return (now.Hour < 5 ? now.Date.AddDays(-1) : now.Date).ToString("yyyy-MM-dd"); }
    double V(Dictionary<string, double> d, string k) { double v; return d != null && d.TryGetValue(k, out v) ? v : 0; }
    string C(string k) { string v; return cfg.TryGetValue(k, out v) ? v : null; }

    // ---------- Enregistrement (dans reglages.ini, comme sur Mac) ----------
    public static Dictionary<string, double> Parse(string s)
    {
        var d = new Dictionary<string, double>();
        foreach (var part in (s ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split(':');
            double v;
            if (kv.Length == 2 && double.TryParse(kv[1], NumberStyles.Float, Inv, out v)) d[kv[0]] = v;
        }
        return d;
    }
    public static string Format(Dictionary<string, double> d)
    {
        return string.Join(";", d.Where(kv => kv.Value != 0).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + ":" + Math.Round(kv.Value).ToString(Inv)));
    }

    void Load()
    {
        Day = C("statsPlusJour") ?? "";
        Today = Parse(C("statsPlus"));
        Totals = Parse(C("statsTotaux"));
        foreach (var part in (C("statsHisto") ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
        {
            int i = part.IndexOf('=');
            if (i > 0) History[part.Substring(0, i)] = Parse(part.Substring(i + 1));
        }
        foreach (var part in (C("statsRecords") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var a = part.Split('=');
            if (a.Length != 2) continue;
            var b = a[1].Split('@');
            double v;
            if (b.Length == 2 && double.TryParse(b[0], NumberStyles.Float, Inv, out v)) Records[a[0]] = new KeyValuePair<double, string>(v, b[1]);
        }
        saidToday = new HashSet<string>((C("statsDit") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
        milestonesSaid = new HashSet<string>((C("statsPaliers") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
        if (C("statsPlusJour") == null) Seed();
    }

    public void Save()
    {
        if (Day.Length > 0) History[Day] = new Dictionary<string, double>(Today);
        UpdateRecords();
        var keep = History.Keys.OrderBy(k => k, StringComparer.Ordinal).Skip(Math.Max(0, History.Count - 60)).ToList();
        History = keep.ToDictionary(k => k, k => History[k]);
        cfg["statsPlusJour"] = Day;
        cfg["statsPlus"] = Format(Today);
        cfg["statsTotaux"] = Format(Totals);
        cfg["statsHisto"] = string.Join("|", keep.Select(k => k + "=" + Format(History[k])));
        cfg["statsRecords"] = string.Join(";", Records.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => r.Key + "=" + Math.Round(r.Value.Key).ToString(Inv) + "@" + r.Value.Value));
        cfg["statsDit"] = string.Join(",", saidToday.OrderBy(x => x));
        cfg["statsPaliers"] = string.Join(",", milestonesSaid.OrderBy(x => x));
        Settings.Save(cfg);
    }

    // La première fois : il reprend ce qu'il savait déjà (temps par activité, messages, verres d'eau, hier)
    void Seed()
    {
        string d = LogicalDay(DateTime.Now);
        if (C("statsJour") == d)
        {
            foreach (var kv in Parse(C("stats"))) Today["a_" + kv.Key] = kv.Value;
            Today["ecran"] = Today.Values.Sum();
            double p; if (double.TryParse(C("promptsJour"), NumberStyles.Float, Inv, out p)) Today["messages"] = p;
        }
        double w; if (C("verresDate") == DateTime.Today.ToString("yyyy-MM-dd") && double.TryParse(C("verres"), NumberStyles.Float, Inv, out w)) Today["eau"] = w;
        if (V(Today, "ecran") > 0) Today["arrivee"] = -1;
        Day = d;
        string y = C("hierJour");
        if (y != null && y != d)
        {
            var h = new Dictionary<string, double>();
            foreach (var kv in Parse(C("hier"))) h["a_" + kv.Key] = kv.Value;
            h["ecran"] = h.Values.Sum();
            double hp; if (double.TryParse(C("hierPrompts"), NumberStyles.Float, Inv, out hp)) h["messages"] = hp;
            History[y] = h;
        }
        History[d] = new Dictionary<string, double>(Today);
        foreach (var h in History.Values) foreach (var kv in h) Totals[kv.Key] = V(Totals, kv.Key) + kv.Value;
        if (C("premierJour") == null) cfg["premierJour"] = C("adoption") ?? DateTime.Today.ToString("yyyy-MM-dd");
        UpdateRecords();
        foreach (var m in Milestones()) if (m.Reached) milestonesSaid.Add(m.Id); // les paliers déjà passés ne sont pas annoncés
        Save();
    }

    void Roll(DateTime now)
    {
        string d = LogicalDay(now);
        if (d == Day) return;
        if (Day.Length > 0) History[Day] = new Dictionary<string, double>(Today);
        Day = d;
        Today = new Dictionary<string, double>();
        saidToday.Clear();
        Save();
    }

    // ---------- Compter ----------
    public void Add(string key, double v = 1)
    {
        Roll(DateTime.Now);
        Today[key] = V(Today, key) + v;
        Totals[key] = V(Totals, key) + v;
    }

    void SetMax(string key, double v)
    {
        Today[key] = Math.Max(V(Today, key), v);
        Totals[key] = Math.Max(V(Totals, key), v);
    }

    // Toutes les 2 secondes, quand tu es là : le temps devant l'écran et par activité
    public void Tick(DateTime now, string cat)
    {
        Roll(now);
        double dt = lastTick == DateTime.MinValue ? 0 : Math.Min(5, Math.Max(0, (now - lastTick).TotalSeconds));
        lastTick = now;
        if (dt > 0)
        {
            Add("ecran", dt);
            if (cat != null) Add("a_" + cat, dt);
            if (!Today.ContainsKey("arrivee")) Today["arrivee"] = now.Hour * 3600 + now.Minute * 60;
        }
        if (++ticks % 30 == 0) Save(); // toutes les minutes
    }
    public void Away() { lastTick = DateTime.MinValue; }

    // Il a marché : des pixels, convertis en vrais millimètres
    public void Walked(double pixels, double dpi)
    {
        if (pixels > 0 && dpi > 0) Add("trajetMM", pixels * 25.4 / dpi);
    }

    public void Tool(string prop)
    {
        Add(prop == "loupe" ? "lecture" : prop == "marteau" ? "modif" : prop == "terminal" ? "terminal" : prop == "jumelles" ? "web" : "autres");
    }

    // Claude a fini : un petit mot à ajouter à sa bulle, s'il y a de quoi
    public string ClaudeReplied(double thought)
    {
        double before = V(Today, "reflexionMax");
        Add("reponses");
        string note = null;
        if (thought > 0)
        {
            Add("reflexion", thought);
            SetMax("reflexionMax", thought);
            if (thought >= 60 && thought > before && V(Today, "reponses") >= 3) note = "Sa plus longue réflexion de la journée !";
        }
        int n = (int)V(Today, "reponses");
        if (note == null && new[] { 10, 25, 50, 75, 100, 150, 200 }.Contains(n)) note = "C'est sa " + n + "e réponse aujourd'hui.";
        Save();
        return note;
    }

    // ---------- Records ----------
    void UpdateRecords()
    {
        foreach (var k in RecordKeys)
        {
            double v = V(Today, k);
            if (v > 0 && v > (Records.ContainsKey(k) ? Records[k].Key : 0)) Records[k] = new KeyValuePair<double, string>(v, Day);
            foreach (var h in History)
            {
                if (h.Key == Day) continue;
                double hv = V(h.Value, k);
                if (hv > (Records.ContainsKey(k) ? Records[k].Key : 0)) Records[k] = new KeyValuePair<double, string>(hv, h.Key);
            }
        }
    }

    double BestBefore(string key) { return History.Where(h => h.Key != Day).Select(h => V(h.Value, key)).DefaultIfEmpty(0).Max(); }

    // ---------- Ensemble ----------
    public string FirstDay { get { return C("premierJour") ?? Day; } }
    static DateTime? Date(string s) { DateTime d; return DateTime.TryParseExact(s, "yyyy-MM-dd", Inv, DateTimeStyles.None, out d) ? d.AddHours(12) : (DateTime?)null; }
    public int DaysTogether { get { var a = Date(FirstDay); var b = Date(Day); return a == null || b == null ? 1 : Math.Max(1, (int)Math.Round((b.Value - a.Value).TotalDays) + 1); } }

    // Jours d'affilée où tu es venu le voir (au moins 5 minutes)
    public int Streak
    {
        get
        {
            var d = Date(Day); if (d == null) return 0;
            int n = V(Today, "ecran") >= 300 ? 1 : 0;
            var x = d.Value;
            while (true)
            {
                x = x.AddDays(-1);
                Dictionary<string, double> h;
                if (!History.TryGetValue(x.ToString("yyyy-MM-dd"), out h) || V(h, "ecran") < 300) break;
                n++;
            }
            return n;
        }
    }

    public Dictionary<string, double> Yesterday
    {
        get { var d = Date(Day); Dictionary<string, double> h; return d != null && History.TryGetValue(d.Value.AddDays(-1).ToString("yyyy-MM-dd"), out h) ? h : new Dictionary<string, double>(); }
    }

    public List<KeyValuePair<string, Dictionary<string, double>>> LastDays(int n)
    {
        var res = new List<KeyValuePair<string, Dictionary<string, double>>>();
        var d = Date(Day); if (d == null) return res;
        for (int i = n - 1; i >= 0; i--)
        {
            string k = d.Value.AddDays(-i).ToString("yyyy-MM-dd");
            Dictionary<string, double> h;
            res.Add(new KeyValuePair<string, Dictionary<string, double>>(k, k == Day ? Today : History.TryGetValue(k, out h) ? h : new Dictionary<string, double>()));
        }
        return res;
    }

    // ---------- Mise en forme ----------
    public static string Dur(double s)
    {
        if (s < 60) return s < 1 ? "0 min" : (int)s + " s";
        int m = (int)(s / 60);
        if (m < 60) return m + " min";
        return (m / 60) + " h" + (m % 60 > 0 ? " " + (m % 60).ToString("00") : "");
    }
    public static string Num(double v) { return Math.Round(v).ToString("N0", Fr); }
    public static string Distance(double mm)
    {
        if (mm < 1000) return (int)Math.Round(mm / 10) + " cm";
        if (mm < 1000000) { double m = mm / 1000; return m < 10 ? m.ToString("0.0", Fr) + " m" : (int)Math.Round(m) + " m"; }
        return (mm / 1000000).ToString("0.00", Fr) + " km";
    }
    static string Plural(double n, string one, string many) { return Num(n) + " " + (n >= 2 ? many : one); }
    static string Verb(string cat)
    {
        switch (cat)
        {
            case "code": return "coder"; case "film": return "regarder des vidéos"; case "jeu": return "jouer";
            case "musique": return "écouter de la musique"; case "reseau": return "traîner sur les réseaux"; case "mail": return "lire tes mails";
            case "bureau": return "travailler sur tes documents"; case "discussion": return "discuter"; case "claude": return "parler avec Claude";
            default: return "faire des trucs";
        }
    }

    public KeyValuePair<string, double>? TopActivity(Dictionary<string, double> values)
    {
        KeyValuePair<string, double>? best = null;
        foreach (var c in Activities)
        {
            double v = V(values, "a_" + c);
            if (v >= 60 && v > (best == null ? 0 : best.Value.Value)) best = new KeyValuePair<string, double>(c, v);
        }
        return best;
    }

    // ---------- Ce qu'il en dit ----------
    bool Once(string key) { if (saidToday.Contains(key)) return false; saidToday.Add(key); Save(); return true; }

    class Milestone { public string Id, Text; public bool Reached; }

    List<Milestone> Milestones()
    {
        var o = new List<Milestone>();
        Action<string, double[], double, Func<double, string>> step = (key, steps, value, text) =>
        { foreach (var s in steps) o.Add(new Milestone { Id = key + "-" + (long)s, Reached = value >= s, Text = text(s) }); };
        step("messages", new double[] { 50, 100, 250, 500, 1000, 2500, 5000, 10000 }, V(Totals, "messages"), n =>
            Line("C'est ton " + Num(n) + "e message à Claude depuis qu'on se connaît !", Num(n) + " messages à Claude depuis qu'on se connaît. Et à moi ? Zéro."));
        step("reponses", new double[] { 50, 100, 250, 500, 1000, 2500, 5000, 10000 }, V(Totals, "reponses"), n =>
            Line("Claude t'a répondu " + Num(n) + " fois depuis qu'on se connaît !", Num(n) + " réponses de Claude. Il bosse plus que toi."));
        step("reflexion", new double[] { 1, 5, 10, 25, 50, 100, 250 }.Select(x => x * 3600).ToArray(), V(Totals, "reflexion"), s =>
            Line("Claude a réfléchi " + (int)(s / 3600) + " h pour toi en tout. Quel cerveau !", (int)(s / 3600) + " h de réflexion de Claude pour toi. Tu lui dois un café."));
        step("ecran", new double[] { 10, 50, 100, 250, 500, 1000 }.Select(x => x * 3600).ToArray(), V(Totals, "ecran"), s =>
            Line("On a passé " + (int)(s / 3600) + " h ensemble devant l'écran !", (int)(s / 3600) + " h devant l'écran avec moi. Tu ne peux plus te passer de moi."));
        step("eau", new double[] { 10, 50, 100, 250, 500 }, V(Totals, "eau"), n =>
            Line(Num(n) + " verres d'eau depuis le début, bravo !", Num(n) + " verres d'eau. Tu es un poisson, maintenant."));
        step("lancers", new double[] { 25, 100, 250, 1000 }, V(Totals, "lancers"), n =>
            Line("Tu m'as lancé " + Num(n) + " fois en tout. Wiii !", Num(n) + " lancers en tout. J'ai le vertige à vie."));
        step("trajetMM", new double[] { 10000, 100000, 1000000, 10000000 }, V(Totals, "trajetMM"), mm =>
            Line("J'ai marché " + Distance(mm) + " sur ton écran depuis le début !", Distance(mm) + " à pied sur ton écran. Mes petites jambes n'en peuvent plus."));
        return o;
    }

    // Toutes les 2 secondes, s'il peut parler : un palier, un record, le bilan du soir, ou une stat au hasard
    public string Remark(DateTime now)
    {
        Roll(now);
        if ((now - lastRemark).TotalSeconds < 600) return null;
        var m = Milestones().FirstOrDefault(x => x.Reached && !milestonesSaid.Contains(x.Id));
        if (m != null) { milestonesSaid.Add(m.Id); Save(); lastRemark = now; return m.Text; }

        var recs = new[] {
            Tuple.Create("messages", 15.0, (Func<double, string>)(v => "Nouveau record : " + Num(v) + " messages à Claude en une journée !")),
            Tuple.Create("reponses", 15.0, (Func<double, string>)(v => "Nouveau record : Claude t'a répondu " + Num(v) + " fois aujourd'hui !")),
            Tuple.Create("ecran", 3 * 3600.0, (Func<double, string>)(v => "Nouveau record : " + Dur(v) + " devant l'écran aujourd'hui !")),
            Tuple.Create("a_code", 3600.0, (Func<double, string>)(v => "Nouveau record de code : " + Dur(v) + " aujourd'hui !")),
            Tuple.Create("eau", 4.0, (Func<double, string>)(v => "Record battu : " + Num(v) + " verres d'eau aujourd'hui !")) };
        foreach (var r in recs)
        {
            double v = V(Today, r.Item1), best = BestBefore(r.Item1);
            if (best >= r.Item2 && v > best && Once("record-" + r.Item1)) { lastRemark = now; return r.Item3(v); }
        }
        if (now.Hour >= 19 && V(Today, "ecran") >= 2 * 3600 && Once("bilan"))
        {
            lastRemark = now;
            return "Petit bilan du jour :\n" + string.Join("\n", SummaryLines(Today).Take(4));
        }
        if (now >= nextFact)
        {
            nextFact = now.AddMinutes(45 + rnd.Next(30));
            string f = RandomFact();
            if (f != null) { lastRemark = now; return f; }
        }
        return null;
    }

    public List<string> SummaryLines(Dictionary<string, double> v)
    {
        var o = new List<string>();
        if (V(v, "ecran") >= 60) o.Add("• " + Dur(V(v, "ecran")) + " devant l'écran");
        if (V(v, "reponses") > 0) o.Add("• Claude t'a répondu " + Plural(V(v, "reponses"), "fois", "fois") + (V(v, "reflexion") >= 60 ? " (" + Dur(V(v, "reflexion")) + " de réflexion)" : ""));
        else if (V(v, "messages") > 0) o.Add("• " + Plural(V(v, "messages"), "message", "messages") + " à Claude");
        double w = V(v, "eau");
        o.Add(w > 0 ? "• " + Plural(w, "verre", "verres") + " d'eau" : "• Aucun verre d'eau noté (clic droit quand tu bois)");
        if (V(v, "pauses") > 0) o.Add("• " + Plural(V(v, "pauses"), "pause", "pauses"));
        if (V(v, "lancers") > 0) o.Add("• Tu m'as lancé " + Plural(V(v, "lancers"), "fois", "fois"));
        return o;
    }

    public string RandomFact() { var f = Facts(); return f.Count == 0 ? null : f[rnd.Next(f.Count)]; }

    public List<string> Facts()
    {
        var t = Today;
        var f = new List<string>();
        if (V(t, "reflexion") >= 300) f.Add(Line("Claude a déjà réfléchi " + Dur(V(t, "reflexion")) + " pour toi aujourd'hui.", "Claude a réfléchi " + Dur(V(t, "reflexion")) + " pour toi aujourd'hui. Toi, un peu moins."));
        if (V(t, "messages") >= 5) f.Add(Line("Tu as envoyé " + Num(V(t, "messages")) + " messages à Claude aujourd'hui.", Num(V(t, "messages")) + " messages à Claude aujourd'hui. Il ne s'ennuie pas, lui."));
        if (V(t, "ecran") >= 3600) f.Add(Line("Déjà " + Dur(V(t, "ecran")) + " devant l'écran aujourd'hui.", Dur(V(t, "ecran")) + " d'écran aujourd'hui. Tes yeux ont envoyé une plainte."));
        if (V(t, "trajetMM") >= 500) f.Add(Line("J'ai marché " + Distance(V(t, "trajetMM")) + " sur ton écran aujourd'hui !", Distance(V(t, "trajetMM")) + " à pied aujourd'hui. Et toi, tu as bougé ?"));
        if (V(t, "modif") >= 10) f.Add("Claude a modifié des fichiers " + Num(V(t, "modif")) + " fois aujourd'hui.");
        if (V(t, "terminal") >= 10) f.Add("Claude a lancé " + Num(V(t, "terminal")) + " commandes dans le terminal aujourd'hui.");
        if (V(t, "reflexionMax") >= 120) f.Add("La plus longue réflexion de Claude aujourd'hui : " + Dur(V(t, "reflexionMax")) + ".");
        if (V(t, "lancers") >= 3) f.Add(Line("Tu m'as lancé " + Num(V(t, "lancers")) + " fois aujourd'hui. Wiii !", Num(V(t, "lancers")) + " lancers aujourd'hui. Je vais porter plainte."));
        if (V(t, "fenetres") >= 5) f.Add("Je me suis posé sur " + Num(V(t, "fenetres")) + " fenêtres aujourd'hui.");
        if (V(t, "danse") >= 60) f.Add(Line("J'ai dansé " + Dur(V(t, "danse")) + " aujourd'hui !", Dur(V(t, "danse")) + " de danse aujourd'hui. Je suis le roi de la piste."));
        if (V(t, "titres") >= 5) f.Add(Num(V(t, "titres")) + " titres écoutés aujourd'hui. Quelle ambiance !");
        double w = V(t, "eau");
        if (w == 0 && DateTime.Now.Hour >= 11) f.Add(Line("Zéro verre d'eau noté aujourd'hui… tu y penses ?", "Zéro verre d'eau aujourd'hui. Tu es un cactus ?"));
        else if (w >= 1) f.Add(Plural(w, "verre", "verres") + " d'eau aujourd'hui. Continue !");
        var top = TopActivity(t);
        if (top != null && top.Value.Value >= 1800) f.Add("Aujourd'hui, tu as surtout passé du temps à " + Verb(top.Value.Key) + " : " + Dur(top.Value.Value) + ".");
        var y = Yesterday;
        if (V(y, "ecran") >= 3600 && V(t, "ecran") >= 3600 && DateTime.Now.Hour >= 15)
            f.Add(V(t, "ecran") > V(y, "ecran") ? "Tu as déjà passé plus de temps devant l'écran qu'hier (" + Dur(V(y, "ecran")) + ")." : "Hier, tu avais passé " + Dur(V(y, "ecran")) + " devant l'écran. Aujourd'hui : " + Dur(V(t, "ecran")) + ".");
        if (DaysTogether >= 2) f.Add("On se connaît depuis " + DaysTogether + " jours.");
        if (Streak >= 3) f.Add(Streak + " jours d'affilée qu'on se voit !");
        return f;
    }

    // Hier, en une ligne (pour le bonjour du matin)
    public string YesterdayLine()
    {
        var y = Yesterday;
        if (V(y, "ecran") < 1800) return null;
        var parts = new List<string> { Dur(V(y, "ecran")) + " devant l'écran" };
        if (V(y, "reponses") > 0) parts.Add("Claude t'a répondu " + Plural(V(y, "reponses"), "fois", "fois"));
        if (V(y, "eau") > 0) parts.Add(Plural(V(y, "eau"), "verre", "verres") + " d'eau");
        return "Hier : " + string.Join(", ", parts) + ".";
    }

    // L'essentiel du jour (menu « Ses stats »)
    public List<string> Essentials()
    {
        var t = Today;
        var o = new List<string>();
        o.Add(Dur(V(t, "ecran")) + " devant l'écran");
        var top = TopActivity(t);
        if (top != null) o.Add("Surtout : " + Verb(top.Value.Key) + " (" + Dur(top.Value.Value) + ")");
        o.Add(Plural(V(t, "messages"), "message", "messages") + " à Claude, " + Plural(V(t, "reponses"), "réponse", "réponses"));
        o.Add(Plural(V(t, "eau"), "verre", "verres") + " d'eau");
        if (V(t, "lancers") > 0) o.Add("Lancé " + Plural(V(t, "lancers"), "fois", "fois"));
        o.Add("Il a marché " + Distance(V(t, "trajetMM")));
        return o;
    }

    // Pour la page des stats
    public string ToJson()
    {
        var o = new Dictionary<string, object>
        {
            { "jour", Day }, { "aujourdhui", Today }, { "totaux", Totals },
            { "jours", LastDays(7).Select(kv => new Dictionary<string, object> { { "jour", kv.Key }, { "v", kv.Value } }).ToList() },
            { "records", Records.ToDictionary(r => r.Key, r => (object)new Dictionary<string, object> { { "v", r.Value.Key }, { "jour", r.Value.Value } }) },
            { "serie", Streak }, { "ensemble", DaysTogether }, { "premierJour", FirstDay }
        };
        return new JavaScriptSerializer().Serialize(o);
    }
}

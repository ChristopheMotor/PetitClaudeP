// Sa personnalité : ce qu'il pense de ce que tu fais, ce dont il se souvient, ses petites attentions.
// Il ne lit le titre des fenêtres que pour deviner le type d'activité : rien n'est enregistré à part
// le temps passé par type (code, vidéos, jeux…) et le nombre de messages à Claude.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

class Remark
{
    public readonly string Text;
    public readonly BubbleKind Kind;
    public readonly int Seconds;
    public string Emotion; // ce qu'il ressent en le disant (excite, bof, fier…)
    public Remark(string text, BubbleKind kind, int seconds) { Text = text; Kind = kind; Seconds = seconds; }
}

class Companion
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);

    readonly Dictionary<string, string> cfg;
    readonly Random rnd;

    public Companion(Dictionary<string, string> cfg, Random rnd)
    {
        this.cfg = cfg; this.rnd = rnd;
        string g;
        if (!cfg.TryGetValue("gout", out g)) cfg["gout"] = new[] { "code", "musique", "film", "jeu" }[rnd.Next(4)];
        Life.InitTastes(rnd, cfg["gout"]);
        LoadDay();
    }

    // ---------- Réglages ----------
    public string Name
    {
        get { string n; return cfg.TryGetValue("prenom", out n) ? n : ""; }
        set { cfg["prenom"] = (value ?? "").Trim(); Settings.Save(cfg); }
    }
    public bool Taquin
    {
        get { string c; return cfg.TryGetValue("caractere", out c) && c == "taquin"; }
        set { cfg["caractere"] = value ? "taquin" : "gentil"; Settings.Save(cfg); }
    }
    string Gout { get { return cfg["gout"]; } }

    // « , Alex » une fois sur deux quand il connaît ton prénom
    string Hey() { return Name.Length > 0 && rnd.Next(2) == 0 ? ", " + Name : ""; }
    string HeyAlways() { return Name.Length > 0 ? ", " + Name : ""; }

    // ---------- Ce que tu fais ----------
    static HashSet<string> Set(string s) { return new HashSet<string>(s.Split('|'), StringComparer.OrdinalIgnoreCase); }
    static readonly HashSet<string> MailApps = Set("outlook|olk|hxoutlook|thunderbird|mailspring");
    static readonly HashSet<string> OfficeApps = Set("winword|excel|powerpnt|onenote|soffice|soffice.bin|scalc|swriter|acrord32|acrobat|notion");
    static readonly HashSet<string> ChatApps = Set("discord|whatsapp|telegram|signal|teams|ms-teams|slack|messenger");
    static readonly HashSet<string> BrowserApps = Set("chrome|msedge|firefox|opera|brave|vivaldi|arc");
    static readonly string[] SocialSites = { "reddit", "instagram", "tiktok", "facebook", "linkedin", "/ x", "twitter", "threads", "snapchat", "pinterest" };
    static readonly string[] MailSites = { "gmail", "outlook", "proton mail", "yahoo mail" };
    static readonly string[] ChatSites = { "whatsapp", "messenger", "discord" };

    // code, film, jeu, musique, reseau, mail, bureau, discussion, claude, ou null
    public static string Category(IntPtr mine)
    {
        string a = Activity.Current(mine);
        if (a != null) return a;
        IntPtr h = GetForegroundWindow();
        if (h == IntPtr.Zero || h == mine) return null;
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        string name;
        try { using (var p = Process.GetProcessById((int)pid)) name = p.ProcessName; }
        catch { return null; }
        if (string.Equals(name, "claude", StringComparison.OrdinalIgnoreCase)) return "claude";
        if (MailApps.Contains(name)) return "mail";
        if (OfficeApps.Contains(name)) return "bureau";
        if (ChatApps.Contains(name)) return "discussion";
        if (BrowserApps.Contains(name))
        {
            var sb = new StringBuilder(512);
            GetWindowText(h, sb, 512);
            string t = sb.ToString().ToLowerInvariant();
            if (SocialSites.Any(t.Contains)) return "reseau";
            if (MailSites.Any(t.Contains)) return "mail";
            if (ChatSites.Any(t.Contains)) return "discussion";
            if (t.Contains("claude")) return "claude";
            if (t.Contains("google docs") || t.Contains("google sheets") || t.Contains("notion")) return "bureau";
        }
        return null;
    }

    static string Verb(string cat)
    {
        switch (cat)
        {
            case "code": return "coder";
            case "film": return "regarder des vidéos";
            case "jeu": return "jouer";
            case "musique": return "écouter de la musique";
            case "reseau": return "traîner sur les réseaux";
            case "mail": return "lire tes mails";
            case "bureau": return "travailler sur tes documents";
            case "discussion": return "discuter";
            case "claude": return "parler avec Claude";
            default: return "faire des trucs";
        }
    }

    public static string Dur(double seconds)
    {
        int m = (int)(seconds / 60);
        if (m < 60) return Math.Max(1, m) + " min";
        return (m / 60) + " h" + (m % 60 >= 5 ? " " + (m % 60).ToString("00") : "");
    }

    // ---------- Ses répliques : [gentil, taquin] ----------
    static readonly Dictionary<string, string[][]> Open = new Dictionary<string, string[][]>
    {
        { "code", new[] { new[] { "Mode concentration : je mets mes lunettes.", "Allez, on code ! Je t'encourage.", "J'adore te regarder coder." },
                          new[] { "Encore du code ? T'es un vrai robot, toi.", "Lunettes sur le nez. Pas de bugs, hein.", "Allez, montre-moi tes plus beaux bugs." } } },
        { "film", new[] { new[] { "Séance ciné ? J'ai le pop-corn !", "Bonne vidéo ! Je regarde avec toi." },
                          new[] { "Encore une vidéo ? Juste une, hein…", "Pop-corn prêt. Le travail attendra, apparemment." } } },
        { "jeu", new[] { new[] { "Casque sur les oreilles, c'est parti !", "Bonne partie ! Gagne pour moi." },
                         new[] { "Une petite partie… ou trois, on se connaît.", "Je parie que tu vas perdre. Prouve-moi le contraire !" } } },
        { "musique", new[] { new[] { "Ça groove ! Lunettes de soleil de rigueur.", "Bonne musique, ça me donne envie de danser." },
                             new[] { "Encore cette playlist ? Bon, d'accord, elle est bien.", "Monte le son, sinon je ne danse pas." } } },
        { "reseau", new[] { new[] { "Petite pause réseaux ? Profites-en.", "Coucou les réseaux !" },
                            new[] { "Les réseaux… attention, ça aspire le temps.", "Allez, juste 5 minutes de scroll. Je chronomètre." } } },
        { "mail", new[] { new[] { "Les mails… courage, je suis là.", "Un petit tour dans tes mails ?" },
                          new[] { "Ah, les mails. Mon moment préféré… non.", "Combien de mails non lus ? Non, ne me dis pas." } } },
        { "bureau", new[] { new[] { "Un document à faire ? Tu vas gérer.", "Sérieux et efficace, j'aime ça." },
                            new[] { "Des tableaux… rien que d'y penser, je m'endors.", "Ah, la paperasse. Bon courage, moi je regarde." } } },
        { "discussion", new[] { new[] { "Tu discutes avec du monde ? Passe-leur le bonjour !", "Ah, on papote !" },
                                new[] { "Ça papote, ça papote…", "Dis-leur que je suis le plus mignon des Claude." } } },
        { "claude", new[] { new[] { "Tu passes voir le grand frère ? Salue-le pour moi !", "Claude et moi, on fait équipe." },
                            new[] { "Tu parles à l'autre Claude ? Je suis jaloux.", "Pfff, toujours lui. Et moi alors ?" } } },
    };

    static readonly Dictionary<string, string[][]> Long = new Dictionary<string, string[][]>
    {
        { "code", new[] { new[] { "Ça fait {0} que tu codes. Respect !", "{0} de code d'affilée… pense à t'étirer." },
                          new[] { "{0} de code. Tes yeux te détestent un peu.", "{0} non-stop ? Le café ne va pas suffire." } } },
        { "film", new[] { new[] { "{0} de vidéos, tu te détends bien." }, new[] { "{0} de vidéos… « juste un épisode », hein ?" } } },
        { "jeu", new[] { new[] { "{0} de jeu ! Tu gagnes, au moins ?" }, new[] { "{0} de jeu. Ton fauteuil a pris ta forme." } } },
        { "musique", new[] { new[] { "{0} de musique, quelle ambiance !" }, new[] { "{0} de musique, je connais les paroles par cœur maintenant." } } },
        { "reseau", new[] { new[] { "{0} sur les réseaux. On fait une pause ?" }, new[] { "{0} de scroll. Le bas du fil n'existe pas, tu sais." } } },
        { "mail", new[] { new[] { "{0} dans tes mails… tu mérites une pause." }, new[] { "{0} de mails. Tu es devenu facteur ?" } } },
        { "bureau", new[] { new[] { "{0} de travail sérieux, bravo !" }, new[] { "{0} de documents… tu rêves en cellules Excel maintenant ?" } } },
        { "discussion", new[] { new[] { "{0} à discuter, ça fait du bien de parler." }, new[] { "{0} à papoter. Tu leur racontes ma vie ?" } } },
        { "claude", new[] { new[] { "{0} avec Claude. Vous faites de grandes choses !" }, new[] { "{0} avec l'autre Claude… je compte, hein." } } },
    };

    static readonly Dictionary<string, int> LongMinutes = new Dictionary<string, int>
    {
        { "code", 50 }, { "film", 90 }, { "jeu", 75 }, { "musique", 120 }, { "reseau", 30 },
        { "mail", 25 }, { "bureau", 60 }, { "discussion", 40 }, { "claude", 60 }
    };

    string Line(string[][] bank) { var a = bank[Taquin ? 1 : 0]; return a[rnd.Next(a.Length)]; }
    string Line(string gentil, string taquin) { return Taquin ? taquin : gentil; }
    string[] Column(string[][] bank) { return bank[Taquin ? 1 : 0]; }

    // ---------- Sa mémoire de la journée ----------
    Dictionary<string, double> today = new Dictionary<string, double>();
    string day;
    int prompts;
    HashSet<string> projects = new HashSet<string>();
    HashSet<string> saidToday = new HashSet<string>();
    Dictionary<string, double> apps = new Dictionary<string, double>(), week = new Dictionary<string, double>();
    Dictionary<string, double> me = new Dictionary<string, double>(); // ses pas, chutes, suspensions du jour
    int saveCounter;
    Remark pending; // une nouvelle à annoncer dès qu'il peut parler (amitié qui grandit)

    static string LogicalDay(DateTime now) { return (now.Hour < 5 ? now.Date.AddDays(-1) : now.Date).ToString("yyyy-MM-dd"); }

    static string MondayOf(DateTime now)
    {
        DateTime d = now.Hour < 5 ? now.Date.AddDays(-1) : now.Date;
        return d.AddDays(-(((int)d.DayOfWeek + 6) % 7)).ToString("yyyy-MM-dd");
    }

    static string CleanApp(string a)
    {
        if (string.IsNullOrWhiteSpace(a)) return null;
        a = a.Replace(":", " ").Replace(";", " ").Replace("|", " ").Trim();
        if (a.Length > 40) a = a.Substring(0, 40);
        string low = a.ToLowerInvariant();
        // Pas lui-même, ni le bureau ou l'explorateur
        if (low == "petitclaude" || low == "explorer" || low.Contains("explorateur") || low == "windows explorer") return null;
        return a;
    }

    static Dictionary<string, double> ParseStats(string s)
    {
        var d = new Dictionary<string, double>();
        foreach (var part in (s ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split(':');
            double v;
            if (kv.Length == 2 && double.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) d[kv[0]] = v;
        }
        return d;
    }
    static string FormatStats(Dictionary<string, double> d)
    {
        return string.Join(";", d.Select(kv => kv.Key + ":" + ((int)kv.Value).ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    void LoadDay()
    {
        string v;
        cfg.TryGetValue("statsJour", out day);
        cfg.TryGetValue("stats", out v); today = ParseStats(v);
        cfg.TryGetValue("promptsJour", out v); int.TryParse(v, out prompts);
        cfg.TryGetValue("projetsJour", out v);
        projects = new HashSet<string>((v ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
        cfg.TryGetValue("ditJour", out v);
        saidToday = new HashSet<string>((v ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
        cfg.TryGetValue("applis", out v); apps = ParseStats(v);
        cfg.TryGetValue("semaine", out v); week = ParseStats(v);
        cfg.TryGetValue("moi", out v); me = ParseStats(v);
    }

    void SaveDay()
    {
        cfg["statsJour"] = day;
        cfg["stats"] = FormatStats(today);
        cfg["promptsJour"] = prompts.ToString();
        cfg["projetsJour"] = string.Join("|", projects);
        cfg["ditJour"] = string.Join("|", saidToday);
        cfg["applis"] = FormatStats(apps);
        cfg["semaine"] = FormatStats(week);
        cfg["moi"] = FormatStats(me);
        Settings.Save(cfg);
    }

    // Nouveau jour : aujourd'hui devient hier
    void Roll(DateTime now)
    {
        string d = LogicalDay(now);
        if (d == day) return;
        if (day != null)
        {
            cfg["hier"] = FormatStats(today);
            cfg["hierPrompts"] = prompts.ToString();
            cfg["hierJour"] = day;
            cfg["hierMoi"] = FormatStats(me);
            Life.EndDay(day, JournalText(day));
            var oldDay = today;
            Touch(2); // un jour de plus ensemble
            var changes = Life.DriftTastes(rnd, oldDay);
            foreach (var c in changes) Life.Event(c);
            if (changes.Count > 0 && pending == null) pending = new Remark(changes[0], BubbleKind.Pense, 6);
        }
        // Nouvelle semaine (lundi) : la semaine passée est gardée en mémoire
        string monday = MondayOf(now);
        string wk;
        cfg.TryGetValue("semaineDebut", out wk);
        if (wk != monday)
        {
            if (wk != null && week.Count > 0) cfg["semainePassee"] = FormatStats(week);
            cfg["semaineDebut"] = monday;
            week = new Dictionary<string, double>();
        }
        day = d;
        apps = new Dictionary<string, double>();
        me = new Dictionary<string, double>();
        today = new Dictionary<string, double>();
        prompts = 0;
        projects.Clear();
        saidToday.Clear();
        SaveDay();
    }

    // Une seule fois par jour
    bool Once(string key)
    {
        if (saidToday.Contains(key)) return false;
        saidToday.Add(key);
        SaveDay();
        return true;
    }

    // ---------- Toutes les 2 secondes ----------
    string current;
    DateTime currentSince = DateTime.Now, lastRemark = DateTime.MinValue, lastZap = DateTime.MinValue;
    int longSaid; // nombre de remarques déjà faites pour la séance en cours
    readonly Queue<DateTime> switches = new Queue<DateTime>();

    string currentApp;
    readonly HashSet<string> greetedApps = new HashSet<string>();

    public Remark Tick(DateTime now, string cat, string app, double seconds, bool canTalk)
    {
        Roll(now);
        if (cat != null)
        {
            double t;
            today.TryGetValue(cat, out t);
            today[cat] = t + seconds;
        }
        app = CleanApp(app);
        if (app != null)
        {
            double t;
            apps.TryGetValue(app, out t); apps[app] = t + seconds;
            week.TryGetValue(app, out t); week[app] = t + seconds;
        }
        if (pending != null && canTalk) { var p = pending; pending = null; lastRemark = now; return p; }

        // Une appli qu'il ne connaît pas encore aujourd'hui : il est curieux
        if (app != currentApp)
        {
            currentApp = app;
            if (app != null && cat == null && canTalk && greetedApps.Add(app) && (now - lastRemark).TotalMinutes >= 10 && rnd.Next(4) == 0)
            {
                lastRemark = now;
                return new Remark(string.Format(Line(new[]
                {
                    new[] { "Tiens, {0} ! Tu me montres comment ça marche ?", "Ah, {0}. Bonne idée !", "{0} ! Je regarde par-dessus ton épaule." },
                    new[] { "{0} ? Encore un truc que je ne comprends pas.", "{0}, sérieusement ? Bon, si tu le dis.", "Oh, {0}. Passionnant. Vraiment." }
                }), app), BubbleKind.Parle, 4);
            }
        }
        if (++saveCounter % 30 == 0 || saveCounter == 2)
        {
            SaveDay(); // toutes les minutes
            Life.Draft = JournalText(day);
            Life.Info = new Dictionary<string, object> { { "nom", Name }, { "amitie", Affection }, { "niveau", LevelTitle }, { "jours", DaysTogether() }, { "caractere", Taquin ? "taquin" : "gentil" } };
        }

        Remark said = null;
        if (cat != current)
        {
            double stayed = (now - currentSince).TotalSeconds;
            current = cat;
            currentSince = now;
            longSaid = 0;
            switches.Enqueue(now);
            // Ouverture : un mot sur ce que tu commences (pas à chaque fois)
            if (cat != null && canTalk && (now - lastRemark).TotalMinutes >= 10 && stayed > 20 && rnd.Next(3) == 0)
            {
                lastRemark = now;
                double taste = Life.Taste(cat);
                if (taste >= 1.5 && rnd.Next(2) == 0)
                    said = new Remark(Line("Oh, " + Verb(cat) + " ! J'adore ça.", "Enfin un truc intéressant : " + Verb(cat) + " !"), BubbleKind.Parle, 4) { Emotion = "excite" };
                else if (taste <= -1.2 && rnd.Next(2) == 0)
                    said = new Remark(Line("Bof, " + Verb(cat) + "… ce n'est pas trop mon truc, mais vas-y.", "Encore " + Verb(cat) + " ? Pfff. Moi je boude… un peu."), BubbleKind.Pense, 4) { Emotion = "bof" };
                else if (Open.ContainsKey(cat))
                    said = new Remark(Line(Open[cat]), BubbleKind.Parle, 4);
            }
        }
        while (switches.Count > 0 && (now - switches.Peek()).TotalSeconds > 120) switches.Dequeue();
        if (said != null || !canTalk) return said;

        // Tu passes d'une appli à l'autre sans arrêt
        if (switches.Count >= 10 && (now - lastZap).TotalMinutes >= 30)
        {
            lastZap = now; lastRemark = now;
            switches.Clear();
            return new Remark(Line("Tu passes d'une appli à l'autre… tout va bien ?", "Tu zappes plus vite que mon ombre !"), BubbleKind.Pense, 5);
        }

        // Une longue séance sur la même chose
        int lim;
        if (current != null && LongMinutes.TryGetValue(current, out lim))
        {
            double mins = (now - currentSince).TotalMinutes;
            if (mins >= lim * (longSaid + 1) && (now - lastRemark).TotalMinutes >= 5)
            {
                longSaid++;
                lastRemark = now;
                bool worried = current == "reseau" || (current == "code" && longSaid >= 2);
                return new Remark(string.Format(Line(Long[current]), Dur(mins * 60)), worried ? BubbleKind.Pense : BubbleKind.Parle, 6);
            }
        }

        // Grosse journée de code
        double code;
        if (today.TryGetValue("code", out code) && code >= 3 * 3600 && (now - lastRemark).TotalMinutes >= 5 && Once("code3h"))
        {
            lastRemark = now;
            return new Remark(string.Format(Line("Déjà {0} de code aujourd'hui. Grosse journée !", "{0} de code aujourd'hui… tu dors quand ?"), Dur(code)), BubbleKind.Parle, 6);
        }

        // L'heure du repas
        int hm = now.Hour * 60 + now.Minute;
        if (hm >= 12 * 60 + 30 && hm <= 13 * 60 + 45 && (now - lastRemark).TotalMinutes >= 5 && Once("repas"))
        {
            lastRemark = now;
            return new Remark(Line("Tu as pensé à manger" + Hey() + " ?", "Ventre vide, bugs garantis. Va manger !"), BubbleKind.Pense, 6);
        }

        // Vendredi soir
        if (now.DayOfWeek == DayOfWeek.Friday && now.Hour >= 17 && now.Hour < 22 && Once("vendredi"))
        {
            lastRemark = now;
            return new Remark(Line("C'est vendredi soir" + Hey() + ", bon week-end bientôt !", "Vendredi " + now.Hour + " h… tu es encore là, toi ?"), BubbleKind.Parle, 6);
        }
        return null;
    }

    // ---------- Bonjour du matin ----------
    public string Greeting(DateTime now)
    {
        Roll(now);
        string n = HeyAlways();
        string hello;
        switch (now.DayOfWeek)
        {
            case DayOfWeek.Monday: hello = now.Hour < 12 ? "Bonjour" + n + " ! Lundi… on y va ensemble." : "Coucou" + n + " ! Bon lundi."; break;
            case DayOfWeek.Friday: hello = "Bonjour" + n + " ! C'est vendredi, dernière ligne droite."; break;
            case DayOfWeek.Saturday:
            case DayOfWeek.Sunday: hello = Line("Bonjour" + n + " ! Même le week-end on se voit, j'adore.", "Le week-end et tu es là ? Tu ne peux pas te passer de moi" + n + "."); break;
            default: hello = (now.Hour < 12 ? "Bonjour" : now.Hour < 18 ? "Coucou" : "Bonsoir") + n + " !"; break;
        }

        if (Level >= 2 && rnd.Next(2) == 0) hello += Line(" Content de te revoir.", " Tu m'as manqué. Un peu. À peine.");
        // Le lundi : ton appli préférée de la semaine passée
        string sp;
        if (now.DayOfWeek == DayOfWeek.Monday && cfg.TryGetValue("semainePassee", out sp))
        {
            var w = ParseStats(sp);
            if (w.Count > 0)
            {
                var top = w.OrderByDescending(kv => kv.Value).First();
                if (top.Value >= 3600) hello += "\n" + Line("La semaine dernière, ton appli préférée, c'était " + top.Key + " (" + Dur(top.Value) + ").",
                                                            "La semaine dernière : " + Dur(top.Value) + " sur " + top.Key + ". Je ne juge pas. Enfin, un peu.");
            }
        }
        // Ce dont il se souvient d'hier (seulement si c'était vraiment hier)
        string hierJour, hier, hp;
        cfg.TryGetValue("hierJour", out hierJour);
        if (hierJour == now.Date.AddDays(now.Hour < 5 ? -2 : -1).ToString("yyyy-MM-dd") && cfg.TryGetValue("hier", out hier))
        {
            var st = ParseStats(hier);
            if (st.Count > 0)
            {
                var top = st.OrderByDescending(kv => kv.Value).First();
                if (top.Value >= 45 * 60)
                    hello += "\n" + Line("Hier, tu as surtout passé du temps à " + Verb(top.Key) + " (" + Dur(top.Value) + ").",
                                         "Hier : " + Dur(top.Value) + " à " + Verb(top.Key) + ". Je note tout, moi.");
            }
            int p;
            if (cfg.TryGetValue("hierPrompts", out hp) && int.TryParse(hp, out p) && p >= 5)
                hello += "\n" + Line("Et " + p + " messages à Claude, quelle équipe !", "Et " + p + " messages à l'autre Claude. Moi ? Zéro.");
        }
        var note = Life.NoteToAsk();
        if (note != null)
        {
            string when = note.date == now.Date.AddDays(-1).ToString("yyyy-MM-dd") ? "Hier" : "L'autre jour";
            hello += "\n" + when + ", tu m'as dit : « " + (note.text.Length > 80 ? note.text.Substring(0, 78) + "…" : note.text) + " ». "
                   + Line("Alors, ça s'est passé comment ?", "Alors ? Raconte !");
            Life.Event("J'ai repensé à ce que tu m'avais confié.");
        }
        return hello;
    }

    // ---------- Tu reviens après une absence ----------
    public Remark OnReturn(TimeSpan away, DateTime now)
    {
        current = null; currentSince = now; longSaid = 0;
        int hm = now.Hour * 60 + now.Minute;
        double m = away.TotalMinutes;
        if (m >= 25 && m <= 120 && hm >= 11 * 60 + 45 && hm <= 14 * 60 + 45)
            return new Remark(Line("Re" + Hey() + " ! J'espère que c'était bon.", "Re ! Tu m'as ramené un dessert ?"), BubbleKind.Parle, 5);
        if (m >= 180)
            return new Remark(string.Format(Line("Tu étais parti {0} ! Tu m'as manqué" + Hey() + ".", "{0} sans moi ?! J'ai failli faire mes valises."), Dur(away.TotalSeconds)), BubbleKind.Parle, 5);
        if (m >= 30)
            return new Remark(string.Format(Line("Re ! {0} sans toi, c'était long.", "{0} d'absence. J'ai tout rangé… ou pas."), Dur(away.TotalSeconds)), BubbleKind.Parle, 5);
        return null; // courte absence : ses répliques habituelles
    }

    // ---------- Tu envoies un message à Claude ----------
    public Remark OnPrompt(string project, DateTime now, bool canTalk)
    {
        Roll(now);
        prompts++;
        bool firstOfProject = !string.IsNullOrEmpty(project) && projects.Add(project);
        SaveDay();
        if (!canTalk) return null;
        if (new[] { 10, 25, 50, 100 }.Contains(prompts))
            return new Remark(Line(prompts + "e message à Claude aujourd'hui, quelle journée !", prompts + " messages à Claude aujourd'hui. Et à moi, zéro."), BubbleKind.Parle, 4);
        if (firstOfProject && prompts > 1 && rnd.Next(2) == 0)
            return new Remark(Line("On travaille sur " + project + " maintenant ?", "Ah, " + project + " ! Je me demandais quand tu y reviendrais."), BubbleKind.Pense, 4);
        return null;
    }

    // ---------- Votre amitié ----------
    static readonly int[] LevelAt = { 0, 15, 50, 120, 250, 500 };
    static readonly string[] LevelName = { "on fait connaissance", "copains", "bons amis", "meilleurs amis", "inséparables", "âmes sœurs pixelisées" };

    public int Affection { get { string v; int a; return cfg.TryGetValue("amitie", out v) && int.TryParse(v, out a) ? a : 0; } }
    public int Level { get { int l = 0; for (int i = 0; i < LevelAt.Length; i++) if (Affection >= LevelAt[i]) l = i; return l; } }
    public string LevelTitle { get { return LevelName[Level]; } }

    public void Touch(int pts)
    {
        int before = Level;
        cfg["amitie"] = (Affection + pts).ToString();
        Settings.Save(cfg);
        if (Level > before)
            Life.Memory("amitie" + Level, "💛", "On est devenus " + LevelTitle, "Ça fait " + DaysTogether() + " jours qu'on se connaît.");
        if (Level > before)
            pending = new Remark(Line("Tu sais quoi" + Hey() + " ? Je crois qu'on est " + LevelTitle + " maintenant. ♥",
                                      "Bon… j'avoue. On est " + LevelTitle + ". Mais ne le répète à personne."), BubbleKind.Parle, 7);
    }

    // Tu laisses la souris sur lui
    DateTime lastPet = DateTime.MinValue;
    public Remark Petted(DateTime now, bool canTalk)
    {
        if ((now - lastPet).TotalMinutes < 3) return null;
        lastPet = now;
        Touch(1);
        Count("calins");
        if (!canTalk) return null;
        string[] g = Level >= 3 ? new[] { "♥ Je suis bien avec toi.", "Hihi… encore !", "Tu es mon humain préféré." }
                   : new[] { "Hihi, ça chatouille !", "Oh, un câlin ?", "Tu es gentil avec moi." };
        string[] t = Level >= 3 ? new[] { "Bon, d'accord, j'adore ça. Contents ?", "Arrête… non, continue." }
                   : new[] { "Hé, pas touche… bon, d'accord, encore un peu.", "Tu me papouilles, là ?" };
        return new Remark(Line(new[] { g, t }), BubbleKind.Parle, 3);
    }

    public void Count(string what)
    {
        double v; me.TryGetValue(what, out v); me[what] = v + 1;
    }
    public void AddSteps(double n)
    {
        if (n <= 0 || n > 200) return;
        double v; me.TryGetValue("pas", out v); me["pas"] = v + n;
    }

    // Juste après avoir lâché le bord d'une fenêtre
    public string AfterHang()
    {
        return Line(new[]
        {
            new[] { "Ouf, mes petits bras !", "C'était haut !", "Je m'entraîne pour les jeux olympiques." },
            new[] { "J'ai lâché exprès. Si, si.", "Personne n'a rien vu, d'accord ?", "Mes bras sont en guimauve." }
        });
    }

    int DaysTogether()
    {
        string a; DateTime d;
        return cfg.TryGetValue("adoption", out a) && DateTime.TryParse(a, out d) ? (int)(DateTime.Today - d.Date).TotalDays : 0;
    }

    // Ce qui lui passe par la tête quand il se balade
    public string Musing(DateTime now)
    {
        var ideas = new List<string>();
        double steps; me.TryGetValue("pas", out steps);
        if (steps >= 200) ideas.Add(Line("J'ai déjà fait " + ((int)steps).ToString("N0") + " pas aujourd'hui !", ((int)steps).ToString("N0") + " pas aujourd'hui. Et toi, tu as bougé ?"));
        double hangs; me.TryGetValue("suspensions", out hangs);
        if (hangs >= 3) ideas.Add(Line("Je me suis suspendu " + (int)hangs + " fois aujourd'hui. Gros bras !", (int)hangs + " suspensions. Appelle-moi Tarzan."));
        int days = DaysTogether();
        if (days >= 2) ideas.Add(Line("Ça fait " + days + " jours qu'on se connaît" + Hey() + ".", days + " jours que je te supporte. Je rigole. Un peu."));
        if (week.Count > 0)
        {
            var top = week.OrderByDescending(kv => kv.Value).First();
            if (top.Value >= 3600) ideas.Add(Line("Cette semaine, tu passes beaucoup de temps sur " + top.Key + ".", top.Key + ", encore et toujours " + top.Key + "…"));
        }
        string fav = Life.Favorite() ?? Gout;
        ideas.Add(Line("En ce moment, ce que je préfère, c'est " + Life.CatName(fav) + ".", "Tu sais ce qui me plairait ? Un peu plus de " + Life.CatName(fav).Replace("le ", "").Replace("la ", "").Replace("les ", "").Replace("l'", "") + "."));
        int missing;
        string nextTrick = Life.NextTrick(out missing);
        if (nextTrick != null && missing < 25) ideas.Add(Line("Je m'entraîne pour " + Life.TrickName(nextTrick) + ". J'y suis presque !", "Bientôt je saurai faire " + Life.TrickName(nextTrick) + ". Tu vas être jaloux."));
        ideas.AddRange(Column(new[]
        {
            new[] { "Je me demande ce qu'il y a derrière ton écran.", "Un jour, je grimperai tout en haut de l'écran.", "Tu crois que l'autre Claude pense à moi ?",
                    "Les fenêtres, vues d'en dessous, c'est joli aussi.", "J'aime bien notre petite routine.", "Si tu as besoin de moi, je ne suis jamais loin." },
            new[] { "Je me demande ce qu'il y a derrière ton écran. Sûrement des miettes.", "Un jour je serai plus grand que la barre des tâches. Tu verras.",
                    "L'autre Claude est plus intelligent, mais moi je suis plus mignon.", "Ta barre des tâches mériterait un coup de balai.", "Je m'ennuie… non, je rigole, je t'observe." }
        }));
        if (Level >= 2) ideas.Add(Line("Je suis content d'être sur ton ordi, tu sais.", "Avoue, tu serais perdu sans moi."));
        return ideas[rnd.Next(ideas.Count)];
    }

    static string Present(string cat)
    {
        switch (cat)
        {
            case "code": return "codes";
            case "musique": return "mets de la musique";
            case "film": return "regardes des vidéos";
            case "jeu": return "joues";
            default: return "es là";
        }
    }

    // ---------- Son journal intime ----------
    public string JournalText(string dayIso)
    {
        var lines = new List<string>();
        string you = Name.Length > 0 ? Name : "Mon humain";
        lines.Add(new[] { "Cher journal,", "Cher journal, c'est encore moi.", "Coucou journal !", "Cher journal, quelle journée…" }[Math.Abs((dayIso ?? "").GetHashCode()) % 4]);

        var top = today.Where(kv => kv.Value >= 300).OrderByDescending(kv => kv.Value).Take(2).ToList();
        if (top.Count > 0)
        {
            string l = you + " a surtout passé du temps à " + Verb(top[0].Key) + " (" + Dur(top[0].Value) + ")";
            if (top.Count > 1) l += ", et aussi à " + Verb(top[1].Key) + " (" + Dur(top[1].Value) + ")";
            double t = Life.Taste(top[0].Key);
            l += t >= 1.5 ? ". J'adore quand on fait ça !" : t <= -1.2 ? ". Bon, moi ce n'est pas mon truc, mais j'ai été patient." : ".";
            lines.Add(l);
        }
        else lines.Add("Journée calme. " + you + " n'était pas beaucoup là, alors j'ai gardé la maison.");
        var topApp = apps.Where(kv => kv.Value >= 900).OrderByDescending(kv => kv.Value).FirstOrDefault();
        if (topApp.Key != null) lines.Add("L'appli de la journée : " + topApp.Key + ".");
        if (prompts > 0) lines.Add(prompts + " message" + (prompts > 1 ? "s" : "") + " à l'autre Claude" + (projects.Count > 0 ? ", sur " + string.Join(", ", projects.Take(3)) : "") + ".");

        double pas, chutes, susp, calins;
        me.TryGetValue("pas", out pas); me.TryGetValue("chutes", out chutes); me.TryGetValue("suspensions", out susp); me.TryGetValue("calins", out calins);
        var mine = new List<string>();
        if (pas >= 50) mine.Add("j'ai fait " + ((int)pas).ToString("N0") + " pas");
        if (susp > 0) mine.Add("je me suis suspendu " + (int)susp + " fois");
        if (chutes > 0) mine.Add("je suis tombé " + (int)chutes + " fois" + (chutes >= 3 ? " (aïe)" : ""));
        if (mine.Count > 0) lines.Add("De mon côté, " + string.Join(", ", mine) + ".");
        if (calins >= 1) lines.Add(calins >= 3 ? "J'ai eu plein de câlins aujourd'hui. ♥" : "J'ai eu un câlin. ♥");

        foreach (var e in Life.TodayEvents())
        {
            int i = e.IndexOf('|');
            if (i > 0) lines.Add("À " + e.Substring(0, i).Replace(":", " h ") + " : " + e.Substring(i + 1));
        }
        lines.Add(new[] { "À demain !", "Bonne nuit, journal.", "Vivement demain.", "Je suis content d'être là." }[Math.Abs(((dayIso ?? "") + "x").GetHashCode()) % 4]);
        return string.Join("\n", lines);
    }

    // ---------- « Raconte-moi ma journée » ----------
    public string DaySummary(DateTime now)
    {
        Roll(now);
        var parts = today.Where(kv => kv.Value >= 60).OrderByDescending(kv => kv.Value).Take(4)
                         .Select(kv => "• " + Dur(kv.Value) + " à " + Verb(kv.Key)).ToList();
        if (prompts > 0) parts.Add("• " + prompts + " message" + (prompts > 1 ? "s" : "") + " à Claude" + (projects.Count > 0 ? " (" + string.Join(", ", projects.Take(3)) + ")" : ""));
        var topApp = apps.Where(kv => kv.Value >= 600).OrderByDescending(kv => kv.Value).FirstOrDefault();
        if (topApp.Key != null) parts.Add("• Ton appli du jour : " + topApp.Key + " (" + Dur(topApp.Value) + ")");
        double pas, chutes, susp;
        me.TryGetValue("pas", out pas); me.TryGetValue("chutes", out chutes); me.TryGetValue("suspensions", out susp);
        string mine = "Moi : " + ((int)pas).ToString("N0") + " pas" + (susp > 0 ? ", " + (int)susp + " suspension" + (susp > 1 ? "s" : "") : "")
                    + (chutes > 0 ? ", " + (int)chutes + " chute" + (chutes > 1 ? "s" : "") : "") + ".";
        string friends = "Nous deux : " + LevelTitle + " (" + Affection + " ♥).";
        if (parts.Count == 0) return Line("Pas grand-chose à raconter pour l'instant. On commence ?", "Aujourd'hui ? Rien. Le néant. Le vide.") + "\n" + mine + "\n" + friends;
        string top = today.Count > 0 ? today.OrderByDescending(kv => kv.Value).First().Key : null;
        string end = top == "code" ? Line("Belle journée de travail !", "Un vrai codeur fou.")
                   : top == "film" || top == "jeu" ? Line("Une journée détente, ça fait du bien.", "Productivité : discutable.")
                   : top == "reseau" ? Line("Beaucoup de réseaux… une pause dehors ?", "Le scroll, sport national.")
                   : Line("Joli programme !", "Pas mal, pas mal.");
        return "Ta journée" + HeyAlways() + " :\n" + string.Join("\n", parts) + "\n" + end + "\n" + mine + "\n" + friends;
    }
}

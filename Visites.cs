// Les visites entre petits Claude : ton petit Claude va voir celui d'un ami (et inversement).
// La boîte aux lettres est la branche « visites » du dépôt GitHub (privé), dans un dossier à part :
// %APPDATA%\PetitClaude\visites. Elle ne touche ni à main, ni aux autres branches.
//   presence/<id>.json            : qui est là (prénom, skin, système, dernière fois vu)
//   boites/<id>/<date>-<de>.json  : le courrier pour <id> (une visite, un trésor, un petit mot)
// Le format est décrit dans VISITES.md, pour que la version Mac puisse faire pareil.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class Friend
{
    public string id, nom, skin, os, vu;
    public bool direct;   // il écoute le direct (messages instantanés)
    public bool occupe;   // en plein écran, en vidéo ou en mode streaming
    public List<string> fonctions;   // ce que sa version comprend : emotes, pfc, statut
    public bool Can(string f) { return fonctions != null && fonctions.Contains(f); }
    public bool EnLigne
    {
        get { DateTime d; return DateTime.TryParse(vu, null, System.Globalization.DateTimeStyles.RoundtripKind, out d) && (DateTime.UtcNow - d.ToUniversalTime()).TotalMinutes < 8; }
    }
    public string Nom { get { return string.IsNullOrWhiteSpace(nom) ? "ton ami" : nom; } }
}

class VisitMsg
{
    public string de, deNom, deSkin, type, texte, tresor, date; // type : visite, tresor, mot
}

static class Visits
{
    public static bool On = true;
    public static string MyId, MyName = "", MySkin = "classique";
    public static string BaseDir = Settings.Dir;          // changeable pour les essais
    static string Dir { get { return Path.Combine(BaseDir, "visites"); } }
    static readonly JavaScriptSerializer Js = new JavaScriptSerializer();
    static readonly object L = new object();
    static readonly List<KeyValuePair<string, VisitMsg>> outbox = new List<KeyValuePair<string, VisitMsg>>();
    static List<Friend> friends = new List<Friend>();
    static int running;
    public static string LastError;
    public static string SalonTopic, SalonKey;            // le salon du direct (salon.json)
    public static volatile bool MyBusy;                   // je suis occupé (plein écran, vidéo, streaming)
    public static readonly string[] MyFunctions = { "emotes", "pfc", "statut" };

    // Envoie au mieux : en direct si l'ami l'écoute, sinon (ou si le relais ne répond pas) par la boîte aux lettres
    public static void SendTo(Friend f, string type, string texte, string tresor)
    {
        var m = new VisitMsg { de = MyId, deNom = MyName, deSkin = MySkin, type = type, texte = texte, tresor = tresor, date = DateTime.UtcNow.ToString("o") };
        if (f.direct && Live.Ready)
        {
            ThreadPool.QueueUserWorkItem(_ => { if (!Live.Send(f.id, m)) lock (L) outbox.Add(new KeyValuePair<string, VisitMsg>(f.id, m)); });
            return;
        }
        lock (L) outbox.Add(new KeyValuePair<string, VisitMsg>(f.id, m));
    }

    public static List<Friend> Friends { get { lock (L) return friends.ToList(); } }

    static int Run(string args, out string output, string cwd = null)
    {
        output = "";
        try
        {
            var psi = new ProcessStartInfo("git", args)
            {
                WorkingDirectory = cwd ?? Dir, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            psi.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0"; // jamais de fenêtre de mot de passe en arrière-plan
            using (var p = Process.Start(psi))
            {
                var err = p.StandardError.ReadToEndAsync();
                string o = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } return -1; }
                output = (o + "\n" + err.Result).Trim();
                return p.ExitCode;
            }
        }
        catch (Exception ex) { output = ex.Message; return -1; }
    }
    static bool Git(string args) { string o; return Run(args, out o) == 0; }

    // L'adresse du dépôt : celle du dossier du programme (ou PETITCLAUDE_VISITES_REMOTE pour les essais)
    static string Remote()
    {
        string r = Environment.GetEnvironmentVariable("PETITCLAUDE_VISITES_REMOTE");
        if (!string.IsNullOrEmpty(r)) return r;
        string o;
        return Run("remote get-url origin", out o, Path.GetDirectoryName(Application.ExecutablePath)) == 0 ? o.Trim() : null;
    }

    static bool EnsureRepo()
    {
        if (Directory.Exists(Path.Combine(Dir, ".git"))) return true;
        string remote = Remote();
        if (remote == null) { LastError = "Pas de dépôt GitHub : les visites ont besoin du dossier git du petit Claude."; return false; }
        Directory.CreateDirectory(Dir);
        Git("init -q");
        Git("config user.name \"Petit Claude\"");
        Git("config user.email \"petit-claude@users.noreply.github.com\"");
        Git("config core.autocrlf false");
        Git("remote add origin \"" + remote + "\"");
        if (Git("fetch -q origin visites")) return Git("checkout -q -b visites origin/visites");
        // Première fois : on crée la boîte aux lettres
        Git("checkout -q --orphan visites");
        File.WriteAllText(Path.Combine(Dir, "README.md"), "# La boîte aux lettres des petits Claude\n\nIci, les petits Claude se donnent rendez-vous. Voir VISITES.md sur la branche main.\n", new UTF8Encoding(false));
        Git("add -A");
        Git("commit -q -m \"Boîte aux lettres des petits Claude\"");
        return Git("push -q -u origin visites");
    }

    public static void Send(string to, string type, string texte, string tresor)
    {
        var m = new VisitMsg { de = MyId, deNom = MyName, deSkin = MySkin, type = type, texte = texte, tresor = tresor, date = DateTime.UtcNow.ToString("o") };
        lock (L) outbox.Add(new KeyValuePair<string, VisitMsg>(to, m));
    }

    // Une synchronisation complète, en arrière-plan ; received est appelé sur le fil de l'interface
    public static void Sync(Control ui, Action<List<VisitMsg>> received)
    {
        if (!On || MyId == null || Interlocked.Exchange(ref running, 1) == 1) return;
        new Thread(() =>
        {
            List<VisitMsg> got = null;
            try { got = SyncNow(); }
            catch (Exception ex) { Settings.Log(ex); }
            finally { Interlocked.Exchange(ref running, 0); }
            if (got != null && got.Count > 0 && ui != null) { try { ui.BeginInvoke(received, got); } catch { } }
        }) { IsBackground = true }.Start();
    }

    public static List<VisitMsg> SyncNow()
    {
        var got = new List<VisitMsg>();
        if (!EnsureRepo()) return got;
        if (Git("fetch -q origin visites")) Git("reset -q --hard origin/visites");

        // Le salon du direct : un nom secret et une clé, créés par le premier petit Claude qui passe
        string salon = Path.Combine(Dir, "salon.json");
        if (!File.Exists(salon))
        {
            var rng = new System.Security.Cryptography.RNGCryptoServiceProvider();
            byte[] t = new byte[12], k = new byte[32];
            rng.GetBytes(t); rng.GetBytes(k);
            var sal = new Dictionary<string, object> { { "relais", Live.Server }, { "salon", "petitclaude-" + BitConverter.ToString(t).Replace("-", "").ToLowerInvariant() }, { "cle", Convert.ToBase64String(k) } };
            File.WriteAllText(salon, Js.Serialize(sal), new UTF8Encoding(false));
        }
        try
        {
            var sd = Js.Deserialize<Dictionary<string, object>>(File.ReadAllText(salon, Encoding.UTF8));
            SalonTopic = sd["salon"].ToString(); SalonKey = sd["cle"].ToString();
        }
        catch (Exception ex) { Settings.Log(ex); }

        // Je suis là
        Directory.CreateDirectory(Path.Combine(Dir, "presence"));
        var me = new Dictionary<string, object> { { "id", MyId }, { "nom", MyName }, { "skin", MySkin }, { "os", "windows" }, { "direct", SalonTopic != null }, { "occupe", MyBusy }, { "fonctions", MyFunctions }, { "vu", DateTime.UtcNow.ToString("o") } };
        File.WriteAllText(Path.Combine(Dir, "presence", MyId + ".json"), Js.Serialize(me), new UTF8Encoding(false));

        // Mon courrier
        string box = Path.Combine(Dir, "boites", MyId);
        if (Directory.Exists(box))
            foreach (var f in Directory.GetFiles(box, "*.json").OrderBy(x => x))
            {
                try { var m = Js.Deserialize<VisitMsg>(File.ReadAllText(f, Encoding.UTF8)); if (m != null) got.Add(m); } catch { }
                File.Delete(f);
            }

        // Le courrier que j'envoie
        List<KeyValuePair<string, VisitMsg>> send;
        lock (L) { send = outbox.ToList(); outbox.Clear(); }
        foreach (var kv in send)
        {
            string dir = Path.Combine(Dir, "boites", kv.Key);
            Directory.CreateDirectory(dir);
            // Un nom unique par lettre, même si plusieurs partent dans la même milliseconde
            string file = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + "-" + MyId + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".json";
            File.WriteAllText(Path.Combine(dir, file), Js.Serialize(kv.Value), new UTF8Encoding(false));
        }

        // Qui d'autre est là
        var list = new List<Friend>();
        foreach (var f in Directory.GetFiles(Path.Combine(Dir, "presence"), "*.json"))
        {
            try { var fr = Js.Deserialize<Friend>(File.ReadAllText(f, Encoding.UTF8)); if (fr != null && fr.id != MyId) list.Add(fr); } catch { }
        }
        lock (L) friends = list;

        Git("add -A");
        string o;
        if (Run("diff --cached --quiet", out o) != 0)
        {
            Git("commit -q -m \"" + (send.Count > 0 ? "Courrier de " : "Présence de ") + MyId + "\"");
            if (!Git("push -q origin HEAD:visites"))
            {
                // Quelqu'un a écrit en même temps : on se remet à jour et on réessaie
                if (!Git("pull -q --rebase origin visites")) { Git("rebase --abort"); Git("reset -q --hard origin/visites"); }
                if (!Git("push -q origin HEAD:visites")) { lock (L) outbox.InsertRange(0, send); LastError = "Envoi impossible pour l'instant."; }
            }
        }
        return got;
    }
}

// Le petit Claude d'un ami, venu en visite sur ta barre des tâches
class VisitorForm : Form
{
    readonly int S, Side = 4;
    readonly Skin skin;
    readonly string name;
    readonly Func<double> targetX;     // où est ton petit Claude
    readonly Func<bool> hidden;        // plein écran : il se cache
    readonly System.Windows.Forms.Timer tm;
    double x, y, vy; int dir = -1, frame, phase, ticks; // 0 : il arrive, 1 : il joue, 2 : il repart
    readonly Random rnd = new Random();
    public event Action Arrived, Left;
    static readonly string[] Body = { "..XXXXXXX..", "..XXXXXXX..", "..XXXXXXX..", "XXXXXXXXXXX", "..XXXXXXX..", "..XXXXXXX.." };

    readonly string emote; // coucou, coeur, rire, danse : il surgit au bord de l'écran, fait le geste, et repart
    public VisitorForm(int s, string skinId, string friendName, Func<double> targetX, Func<bool> hidden) : this(s, skinId, friendName, targetX, hidden, null) { }
    public VisitorForm(int s, string skinId, string friendName, Func<double> targetX, Func<bool> hidden, string emote)
    {
        this.emote = emote;
        S = s; skin = Skin.Named(skinId); name = friendName; this.targetX = targetX; this.hidden = hidden;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;
        DoubleBuffered = true;
        ClientSize = new Size((11 + 2 * Side) * S, 16 * S);
        Cursor = Cursors.Hand;
        MouseUp += (o, e) => { if (e.Button == MouseButtons.Left) Bounce(); }; // un clic : il sautille
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        x = wa.Right; y = wa.Bottom - Height;
        if (emote != null) { x = wa.Right - Width - S; phase = 1; } // il surgit tout de suite dans le coin
        Location = new Point((int)x, (int)y);
        tm = new System.Windows.Forms.Timer { Interval = 30 };
        tm.Tick += (o, e) => Step();
        tm.Start();
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= Win.WS_EX_TOOLWINDOW | Win.WS_EX_NOACTIVATE | Win.WS_EX_TOPMOST; return cp; }
    }

    public double CenterX { get { return x + Width / 2.0; } }
    public string From;                                   // l'identifiant du petit Claude en visite
    public string FriendName { get { return name; } }
    public void Stay() { if (phase == 1) ticks = 0; }     // on se parle : il reste encore un peu
    public void Bounce() { if (vy == 0) vy = -S * 2.4; Stay(); }
    public void GoHome() { if (phase < 2) { phase = 2; dir = 1; } }
    public bool Kicked;                                   // on l'a mis dehors : il repart en courant (repris de la version Mac)
    public void Kick() { Kicked = true; GoHome(); }

    void Step()
    {
        frame++;
        if (hidden()) { if (Visible) Hide(); return; }
        if (!Visible) Show();
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        double ground = wa.Bottom - Height;
        if (y < ground || vy != 0) { vy += 0.22 * S; y += vy; if (y >= ground) { y = ground; vy = 0; } }
        if (phase == 0)
        {
            // Il arrive par la droite, jusqu'à côté de ton petit Claude
            double goal = targetX() + 15 * S;
            dir = goal < CenterX ? -1 : 1;
            x += dir * S * 0.4;
            if (Math.Abs(goal - CenterX) < S * 2) { phase = 1; ticks = 0; dir = -1; if (Arrived != null) Arrived(); }
        }
        else if (phase == 1)
        {
            // Ils jouent un peu : il sautille, se tourne vers lui
            ticks++;
            if (emote != null)
            {
                dir = -1;
                if (emote == "danse" && ticks % 16 == 0 && vy == 0) vy = -S * 1.6;
                if (emote == "coucou" && ticks == 5) vy = -S * 1.8;
                if (ticks > 120) { Kicked = true; GoHome(); } // le geste est fini : il file
                goto done;
            }
            dir = targetX() < CenterX ? -1 : 1;
            if (ticks % 70 == 20 && vy == 0) vy = -S * 2.2;
            if (ticks > 1000) GoHome(); // au bout de 30 secondes environ (plus si on se parle)
        }
        else
        {
            x += S * (Kicked ? 1.1 : 0.45);
            if (x > wa.Right + 2) { tm.Stop(); Close(); if (Left != null) Left(); return; }
        }
        done:
        Location = new Point((int)x, (int)y);
        if (frame % 100 == 0) Win.KeepOnTop(Handle);
        Invalidate();
    }

    void P(Graphics g, SolidBrush b, double c, double r, double w, double h)
    {
        g.FillRectangle(b, (float)(Side * S + c * S), (float)(8 * S + r * S), (float)(w * S), (float)(h * S));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        // Son prénom au-dessus de sa tête
        g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
        using (var f = new Font("Segoe UI", Math.Max(7, S * 2.2f), FontStyle.Bold, GraphicsUnit.Pixel))
        {
            var sz = g.MeasureString(name, f);
            float tx = Width / 2f - sz.Width / 2, ty = 0;
            using (var dark = new SolidBrush(Color.FromArgb(40, 30, 25)))
                foreach (var d in new[] { new[] { -1, 0 }, new[] { 1, 0 }, new[] { 0, -1 }, new[] { 0, 1 } }) g.DrawString(name, f, dark, tx + d[0], ty + d[1]);
            g.DrawString(name, f, Brushes.White, tx, ty);
        }
        var bodyB = Costumes.B(skin.Body); var legB = Costumes.B(skin.Legs); var eyeB = Costumes.B(skin.Eyes);
        bool moving = phase != 1;
        bool wave = emote == "coucou" || (emote == "danse" && (frame / 8) % 2 == 0), both = emote == "danse" && (frame / 8) % 2 == 1;
        if (emote == "rire") g.TranslateTransform(frame % 4 < 2 ? S / 3f : -S / 3f, 0); // il se tord de rire
        for (int pass = skin.Outlined ? 0 : 1; pass < 2; pass++)
            for (int r = 0; r < Body.Length; r++)
                for (int c = 0; c < 11; c++)
                {
                    if (Body[r][c] == '.') continue;
                    if (r == 3 && ((wave && c < 2) || (both && c > 8))) continue;
                    if (pass == 0) P(g, Costumes.B(skin.Outline), c - 0.25, r - 0.25, 1.5, 1.5); else P(g, bodyB, c, r, 1, 1);
                }
        Costumes.DrawUnder(g, skin.Id, Side * S, 8 * S, S, frame, dir);
        double look = dir * 0.4;
        if (emote == "rire" || emote == "coeur")
            foreach (int ec in new[] { 3, 7 }) { P(g, eyeB, ec - 0.2, 1.7, 0.5, 0.5); P(g, eyeB, ec + 0.25, 1.25, 0.5, 0.5); P(g, eyeB, ec + 0.7, 1.7, 0.5, 0.5); }
        else
        foreach (int ec in new[] { 3, 7 })
            if (frame % 140 < 5) P(g, eyeB, ec, 2, 1, 1); else P(g, eyeB, ec + look, 1, 1, 2);
        // Le geste : un bras qui fait coucou, des cœurs, un fou rire, une petite danse
        if (wave) { P(g, bodyB, 1, 3, 1, 1); P(g, bodyB, ((frame / 6) % 2 == 0 ? -0.2 : 0.4), 0.6, 1, 3); }
        if (both) { P(g, bodyB, 9, 3, 1, 1); P(g, bodyB, 10, 0.6, 1, 3); }
        if (emote == "rire") { P(g, eyeB, 4.2, 3.2, 2.6, 1.2); P(g, Costumes.B(0xF49C9C), 4.8, 3.9, 1.4, 0.5); }
        if (emote == "coeur")
            for (int k = 0; k < 3; k++)
            {
                double t = ((frame + k * 14) % 42) / 42.0, hx = 2 + k * 3.2 + Math.Sin(t * 6 + k) * 0.6, hy = -0.5 - t * 5;
                var h = Costumes.B(0xE24B4A);
                P(g, h, hx, hy, 0.6, 0.5); P(g, h, hx + 0.8, hy, 0.6, 0.5); P(g, h, hx - 0.1, hy + 0.4, 1.6, 0.5); P(g, h, hx + 0.25, hy + 0.85, 0.9, 0.4); P(g, h, hx + 0.55, hy + 1.2, 0.3, 0.3);
            }
        if (emote == "danse")
            for (int k = 0; k < 2; k++)
            {
                int t = (frame + k * 24) % 48;
                var n = Costumes.B(new uint[] { 0xE24B4A, 0x378ADD, 0xFAC775 }[(frame / 48 + k) % 3]);
                double nx = k == 0 ? -1.4 + t * 0.02 : 11.2 - t * 0.02, ny = -0.4 - 2.4 * t / 47.0;
                P(g, n, nx, ny, 0.7, 0.55); P(g, n, nx + 0.5, ny - 1.3, 0.2, 1.4); P(g, n, nx + 0.5, ny - 1.3, 0.6, 0.3);
            }
        for (int i = 0; i < 4; i++)
        {
            int len = moving && (i + frame / (Kicked ? 3 : 6)) % 2 == 0 ? 1 : 2;
            P(g, legB, 2 + 2 * i, 6, 1, len);
        }
        Costumes.DrawOver(g, skin.Id, Side * S, 8 * S, S, frame, look, false, vy != 0);
    }
}

// ---------- Les visites, côté petit Claude ----------
partial class Pet
{
    DateTime nextVisitSync = DateTime.Now.AddSeconds(40), nextAutoVisit = DateTime.Now.AddMinutes(60 + new Random().Next(90));
    DateTime visitAwayUntil = DateTime.MinValue, leaveForVisitAt = DateTime.MinValue;
    string visitingName;
    TimeSpan awayFor = TimeSpan.FromMinutes(2);
    DateTime chatUntil = DateTime.MinValue;               // on se parle : la boîte aux lettres est relevée toutes les 20 s
    VisitorForm visitor;
    readonly List<VisitMsg> pendingVisits = new List<VisitMsg>();

    void InitVisits()
    {
        LocalServer.ChatJson = () => ChatJson();
        LocalServer.ChatSend = (action, to, t) => ChatSend(action, to, t);
        string v;
        if (!cfg.TryGetValue("visiteId", out v) || string.IsNullOrEmpty(v))
        {
            // Toujours le même pour ce PC et cette session Windows, même si ses réglages n'ont pas pu être enregistrés
            using (var sha = System.Security.Cryptography.SHA1.Create())
            {
                var h = sha.ComputeHash(Encoding.UTF8.GetBytes(Environment.MachineName + "|" + Environment.UserName + "|petit-claude"));
                v = BitConverter.ToString(h).Replace("-", "").Substring(0, 10).ToLowerInvariant();
            }
            cfg["visiteId"] = v;
            Settings.Save(cfg);
        }
        Visits.MyId = v;
        if (cfg.TryGetValue("visites", out v)) Visits.On = v != "0";
    }

    // Chaque seconde : la boîte aux lettres, les départs en visite, et les amis qui arrivent
    void SlowVisits(DateTime now)
    {
        Visits.MyName = buddy.Name;
        Visits.MySkin = skin.Id;
        if (Visits.On && now >= nextVisitSync)
        {
            nextVisitSync = now < chatUntil && !Live.Connected ? now.AddSeconds(20) : now.AddMinutes(2);
            Visits.Sync(this, msgs => pendingVisits.AddRange(msgs));
        }
        // Le direct : les messages arrivent en moins d'une seconde
        if (Visits.On && Visits.SalonTopic != null) Live.Configure(this, Visits.SalonTopic, Visits.SalonKey, m => pendingVisits.Add(m));
        // Émotes, jeux, statuts : traités tout de suite (sans visiteur)
        while (pendingVisits.Count > 0 && (pendingVisits[0].type == "emote" || pendingVisits[0].type == "pfc" || pendingVisits[0].type == "statut"))
        {
            var sp = pendingVisits[0];
            pendingVisits.RemoveAt(0);
            try { HandleSpecial(sp); } catch (Exception ex) { Settings.Log(ex); }
        }
        // Occupé : les mots arrivent en silence dans la discussion
        if (pendingVisits.Count > 0 && pendingVisits[0].type == "mot" && IAmBusy)
        {
            var bm = pendingVisits[0];
            pendingVisits.RemoveAt(0);
            string bw = string.IsNullOrWhiteSpace(bm.deNom) ? "ton ami" : bm.deNom;
            AddChat(bm.de, bw, bm.texte, false);
            missedWhileBusy++;
        }
        // Un mot n'a besoin de personne : il s'affiche tout de suite dans une bulle
        if (pendingVisits.Count > 0 && pendingVisits[0].type == "mot" && !Hiding && !hiddenFs && !dragging)
        {
            var m = pendingVisits[0];
            pendingVisits.RemoveAt(0);
            if (visitor != null && visitor.From == m.de) visitor.Stay();
            Deliver(m, string.IsNullOrWhiteSpace(m.deNom) ? "ton ami" : m.deNom);
        }
        // Il a dit au revoir : il part (il sort de l'écran en marchant)
        if (leaveForVisitAt != DateTime.MinValue && now >= leaveForVisitAt)
        {
            leaveForVisitAt = DateTime.MinValue;
            visitAwayUntil = now + awayFor;
        }
        // Du courrier arrive pendant qu'il est en visite : il rentre tout de suite pour l'accueillir
        if (pendingVisits.Count > 0 && visitingName != null && now < visitAwayUntil && leaveForVisitAt == DateTime.MinValue) visitAwayUntil = now;
        // Le même ami est déjà là : il livre le message sans repartir ni revenir
        if (pendingVisits.Count > 0 && visitor != null && pendingVisits[0].de == visitor.From && !Hiding && !hiddenFs)
        {
            var m = pendingVisits[0];
            pendingVisits.RemoveAt(0);
            visitor.Stay();
            Deliver(m, string.IsNullOrWhiteSpace(m.deNom) ? "ton ami" : m.deNom);
        }
        // De temps en temps, il va voir un ami qui est en ligne
        if (Visits.On && now >= nextAutoVisit && bavard && OnFloor() && !Busy() && !hiddenFs && visitor == null)
        {
            nextAutoVisit = now.AddMinutes(90 + rnd.Next(150));
            var online = Visits.Friends.Where(f => f.EnLigne).ToList();
            if (online.Count > 0) GoVisit(online[rnd.Next(online.Count)], "visite", null, null);
        }
        // Un ami arrive (on attend qu'il soit là et visible pour l'accueillir)
        if (pendingVisits.Count > 0 && visitor == null && !Hiding && !hiddenFs && !dragging)
        {
            var m = pendingVisits[0];
            pendingVisits.RemoveAt(0);
            ShowVisitor(m);
        }
        // Pendant la visite, ils jouent : il sautille lui aussi
        if (visitor != null && OnFloor() && !Busy() && rnd.Next(6) == 0) Hop();
    }

    // Il part voir le petit Claude d'un ami (avec un cadeau ou un mot, éventuellement)
    void GoVisit(Friend f, string type, string texte, string tresor)
    {
        Visits.SendTo(f, type, texte, tresor);
        if (!(f.direct && Live.Ready)) nextVisitSync = DateTime.Now.AddSeconds(2);
        // Un mot part tout seul : personne ne bouge
        if (type == "mot")
        {
            AddChat(f.id, f.Nom, texte, true);
            chatUntil = DateTime.Now.AddMinutes(5);
            Feel("content", 3);
            if (!ChatInFront()) Say(f.direct && Live.Ready ? "C'est envoyé !" : "C'est envoyé ! Le petit Claude de " + f.Nom + " le reçoit dans quelques secondes.", 2, null, null);
            return;
        }
        // Un ami est chez lui : il ne part pas (sinon son invité se retrouve tout seul), il lui confie le courrier
        // (repris de la version Mac)
        if (visitor != null)
        {
            if (type == "mot") chatUntil = DateTime.Now.AddMinutes(5);
            string guest = visitor.FriendName;
            Say(visitor.From == f.id
                    ? (type == "visite" ? "Mais le petit Claude de " + f.Nom + " est déjà là ! On joue ensemble."
                                        : "Je donne ça au petit Claude de " + f.Nom + ", il le rapporte chez lui !")
                    : "Le petit Claude de " + guest + " est chez moi, je ne peux pas partir : je glisse ça dans la boîte du petit Claude de " + f.Nom + ".", 5, null, null);
            visitor.Stay();
            return;
        }
        if (!f.EnLigne)
        {
            Say(type == "visite" ? "Le petit Claude de " + f.Nom + " n'est pas là. Je lui laisse un mot pour dire que je suis passé."
                                 : "Le petit Claude de " + f.Nom + " n'est pas là : je dépose ça dans sa boîte aux lettres.", 5, null, null);
            return;
        }
        visitingName = f.Nom;
        awayFor = type == "tresor" ? TimeSpan.FromSeconds(75) : TimeSpan.FromMinutes(2);
        Feel("excite", 5);
        Say(type == "tresor" ? "Je file apporter " + Treasure.WithArticle(tresor) + " au petit Claude de " + f.Nom + ", je reviens vite !"
          : "Je vais rendre visite au petit Claude de " + f.Nom + " ! À tout à l'heure.", 3, null, null);
        leaveForVisitAt = DateTime.Now.AddSeconds(3);
        Life.Event("Je suis allé voir le petit Claude de " + f.Nom + ".");
    }

    // De retour : il raconte (appelé quand il revient)
    bool TellVisitStory()
    {
        if (visitingName == null) return false;
        if (DateTime.Now < visitAwayUntil) visitAwayUntil = DateTime.Now; // revenu plus tôt : la visite est finie quand même
        string n = visitingName;
        visitingName = null;
        Feel("content", 6);
        buddy.Touch(1);
        Life.Memory("visite_aller", "🏡", "Ma première visite chez un ami", "Je suis allé voir le petit Claude de " + n + ".");
        Say(Pick(new[] {
            "Je reviens de chez le petit Claude de " + n + " ! On a bien rigolé.",
            "Me revoilà ! Chez " + n + ", il y a plein de fenêtres à escalader.",
            "Le petit Claude de " + n + " te passe le bonjour !",
            "Quelle visite ! On a fait la course sur sa barre des tâches." }), 6, null, null);
        return true;
    }

    // Le petit Claude d'un ami arrive sur ta barre des tâches
    void ShowVisitor(VisitMsg m)
    {
        string who = string.IsNullOrWhiteSpace(m.deNom) ? "ton ami" : m.deNom;
        ComeDown(); // il descend accueillir son ami sur la barre des tâches
        visitor = new VisitorForm(S, m.deSkin ?? "classique", who, () => x + W / 2.0, () => hiddenFs || Hiding);
        visitor.From = m.de;
        var vm = new ContextMenuStrip();
        vm.Items.Add("Lui répondre…", null, (o, e) => Reply(m, who));
        var gift = new ToolStripMenuItem("Lui offrir un trésor");
        vm.Items.Add(gift);
        vm.Items.Add("Lui dire au revoir", null, (o, e) => { if (visitor != null) visitor.GoHome(); });
        vm.Items.Add("Le mettre dehors", null, (o, e) => KickVisitor());
        vm.Opening += (o, e) =>
        {
            gift.DropDownItems.Clear();
            var f = Visits.Friends.FirstOrDefault(x => x.id == m.de) ?? new Friend { id = m.de, nom = m.deNom, skin = m.deSkin, vu = DateTime.UtcNow.ToString("o") };
            foreach (var k in Treasure.Kinds)
            {
                int n;
                if (!house.Treasures.TryGetValue(k, out n) || n <= 0) continue;
                string kind = k;
                gift.DropDownItems.Add(Treasure.WithArticle(k) + " (" + n + ")", null, (o2, e2) =>
                {
                    int c; house.Treasures.TryGetValue(kind, out c);
                    if (c <= 0) return;
                    house.Treasures[kind] = c - 1; cfg["tresor_" + kind] = (c - 1).ToString(); Settings.Save(cfg); house.Invalidate();
                    GoVisit(f, "tresor", null, kind);
                });
            }
            gift.Enabled = gift.DropDownItems.Count > 0;
            if (visitor != null) visitor.Stay();
        };
        visitor.ContextMenuStrip = vm;
        visitor.Arrived += () =>
        {
            Feel("excite", 8);
            dir = 1;
            if (OnFloor() && !Busy()) SetState(St.Cheer, 40);
            buddy.Touch(2);
            Life.Memory("visite_" + m.de, "🏡", "La première visite du petit Claude de " + who, "Il est venu me voir sur ta barre des tâches.");
            Deliver(m, who);
        };
        visitor.Left += () =>
        {
            bool kicked = visitor != null && visitor.Kicked;
            visitor = null;
            if (!kicked && !Hiding && bavard && !BubbleBusy) Say("Au revoir, petit Claude de " + who + " ! Reviens vite.", 3, null, null);
        };
        visitor.Show();
    }

    void Deliver(VisitMsg m, string who)
    {
            ComeDown(); // sur un mur, au plafond ou sur une fenêtre : il redescend pour qu'on voie sa bulle
            if (m.type == "tresor" && !string.IsNullOrEmpty(m.tresor) && Treasure.Kinds.Contains(m.tresor))
            {
                int n;
                house.Treasures.TryGetValue(m.tresor, out n);
                house.Treasures[m.tresor] = n + 1;
                cfg["tresor_" + m.tresor] = (n + 1).ToString();
                Settings.Save(cfg);
                house.Invalidate();
                Life.Event("Le petit Claude de " + who + " m'a offert " + Treasure.WithArticle(m.tresor) + ".");
                Say("Le petit Claude de " + who + " m'apporte " + Treasure.WithArticle(m.tresor) + " ! Je " + (m.tresor == "trèfle" ? "le" : "la") + " range dans ma maison.", 7, null, null);
            }
            else if (m.type == "mot" && !string.IsNullOrWhiteSpace(m.texte))
            {
                Life.Event("Le petit Claude de " + who + " m'a apporté un mot.");
                AddChat(m.de, who, m.texte, false);
                chatUntil = DateTime.Now.AddMinutes(5);
                nextVisitSync = DateTime.Now.AddSeconds(20);
                Feel("content", 4);
                if (!ChatInFront()) Say(who + " : « " + (m.texte.Length > 200 ? m.texte.Substring(0, 198) + "…" : m.texte) + " »", 25,
                    "Clique pour lui répondre", () => Reply(m, who));
            }
            else
            {
                Life.Event("Le petit Claude de " + who + " est venu me voir !");
                Say(Pick(new[] { "Oh ! Le petit Claude de " + who + " vient me voir !", "Regarde qui est là : le petit Claude de " + who + " !", "Coucou le petit Claude de " + who + " ! Entre, entre !" }), 5, null, null);
            }
    }

    // Dehors ! Il repart en courant
    void KickVisitor()
    {
        if (visitor == null || visitor.Kicked) return;
        string who = visitor.FriendName;
        visitor.Kick();
        ComeDown();
        Say(Pick(new[] { "Allez, file ! À la prochaine, petit Claude de " + who + ".", "Bon, c'est l'heure de rentrer, petit Claude de " + who + " !", "Ouste ! On a du travail ici." }), 3, null, null);
    }

    // Répondre : la fenêtre de discussion s'ouvre sur cet ami
    void Reply(VisitMsg m, string who) { OpenChat(m.de); }

    // ---------- La discussion (page chat.html) ----------
    class ChatLine { public string ami, nom, texte, heure; public bool moi; }
    List<ChatLine> chatLines;
    string ChatFile { get { return Path.Combine(Settings.Dir, "discussions.json"); } }

    List<ChatLine> Chat
    {
        get
        {
            if (chatLines != null) return chatLines;
            try { chatLines = File.Exists(ChatFile) ? new JavaScriptSerializer().Deserialize<List<ChatLine>>(File.ReadAllText(ChatFile, Encoding.UTF8)) : null; } catch { }
            return chatLines ?? (chatLines = new List<ChatLine>());
        }
    }

    void AddChat(string ami, string nom, string texte, bool moi)
    {
        Chat.Add(new ChatLine { ami = ami, nom = nom, texte = texte, moi = moi, heure = DateTime.UtcNow.ToString("o") });
        if (Chat.Count > 400) Chat.RemoveRange(0, Chat.Count - 400);
        try { File.WriteAllText(ChatFile, new JavaScriptSerializer().Serialize(Chat), new UTF8Encoding(false)); } catch (Exception ex) { Settings.Log(ex); }
    }

    void OpenChat(string friendId)
    {
        // Une petite fenêtre, juste au-dessus de lui
        Rectangle wa = CurrentArea();
        int w = Math.Max(340, 92 * S), h = Math.Max(480, 130 * S);
        var pos = new Point((int)Math.Max(wa.Left, Math.Min(wa.Right - w, x + W / 2.0 - w / 2.0)), wa.Bottom - h - H);
        if (!LocalServer.Open("/chat", friendId, w, h, pos)) Say("Je n'arrive pas à ouvrir la discussion. Relance-moi et réessaie.", 5, null, null);
    }

    // La discussion est ouverte devant toi : pas besoin de bulle en plus
    static bool ChatInFront() { return Windows2.Title(Win.GetForegroundWindow()).StartsWith("Discussion"); }

    string ChatJson()
    {
        var amis = Visits.Friends.Select(f => new Dictionary<string, object> { { "id", f.id }, { "nom", f.Nom }, { "skin", f.skin ?? "classique" }, { "enLigne", f.EnLigne }, { "direct", f.direct },
            { "occupe", FriendBusy(f) }, { "emotes", f.Can("emotes") }, { "pfc", f.Can("pfc") }, { "score", PfcScore(f.id) }, { "partie", PfcState(f.id) } }).ToList();
        // Les amis qui t'ont écrit mais ne sont plus dans la boîte aux lettres restent dans la liste
        foreach (var g in Chat.GroupBy(c => c.ami))
            if (!amis.Any(a => (string)a["id"] == g.Key))
                amis.Add(new Dictionary<string, object> { { "id", g.Key }, { "nom", g.Select(c => c.nom).LastOrDefault(n => !string.IsNullOrEmpty(n)) ?? "ton ami" }, { "skin", "classique" }, { "enLigne", false }, { "direct", false } });
        var o = new Dictionary<string, object> { { "amis", amis }, { "messages", Chat }, { "peutPartir", !Hiding && visitingName == null && visitor == null } };
        return new JavaScriptSerializer().Serialize(o);
    }

    string ChatSend(string action, string to, string texte)
    {
        var f = Visits.Friends.FirstOrDefault(x => x.id == to);
        if (f == null) { var last = Chat.LastOrDefault(c => c.ami == to); f = new Friend { id = to, nom = last != null ? last.nom : null, vu = "" }; }
        if (action == "visite") { GoVisit(f, "visite", null, null); return null; }
        if (action == "emote") return SendEmote(f, texte);
        if (action == "pfc") return PlayPfc(f, texte);
        texte = (texte ?? "").Trim();
        if (texte.Length == 0) return "vide";
        GoVisit(f, "mot", texte.Length > 300 ? texte.Substring(0, 300) : texte, null);
        return null;
    }

    // Le menu « Ses amis »
    ToolStripMenuItem FriendsMenu()
    {
        var m = new ToolStripMenuItem("Ses amis");
        m.DropDownItems.Add("…");
        m.DropDownOpening += (o, e) =>
        {
            m.DropDownItems.Clear();
            var list = Visits.Friends.OrderByDescending(f => f.EnLigne).ThenBy(f => f.Nom).ToList();
            if (!Visits.On) m.DropDownItems.Add(new ToolStripMenuItem("Les visites sont coupées") { Enabled = false });
            else if (Visits.LastError != null && list.Count == 0) m.DropDownItems.Add(new ToolStripMenuItem(Visits.LastError) { Enabled = false });
            else if (list.Count == 0) m.DropDownItems.Add(new ToolStripMenuItem("Pas encore d'ami ici. Il faut que ton ami ait la même version.") { Enabled = false });
            foreach (var fr in list)
            {
                var f = fr;
                var it = new ToolStripMenuItem("Le petit Claude de " + f.Nom + (f.EnLigne ? "  (en ligne)" : "  (absent)"), Skin.Named(f.skin).Icon(20));
                // Pourquoi il ne peut pas partir, dit clairement dans le menu
                string why = visitor != null ? " (pas pendant que le petit Claude de " + visitor.FriendName + " est là)"
                           : visitingName != null ? " (je suis déjà en visite)"
                           : Hiding ? " (je suis caché : fais-moi revenir d'abord)"
                           : !f.EnLigne ? " (absent : je lui laisserai juste un mot)" : "";
                var go = new ToolStripMenuItem("Lui rendre visite" + why, null, (s2, e2) => GoVisit(f, "visite", null, null))
                { Enabled = !Hiding && visitingName == null && visitor == null };
                it.DropDownItems.Add(go);
                var gift = new ToolStripMenuItem("Lui offrir un trésor");
                foreach (var k in Treasure.Kinds)
                {
                    int n;
                    if (!house.Treasures.TryGetValue(k, out n) || n <= 0) continue;
                    string kind = k;
                    gift.DropDownItems.Add(Treasure.WithArticle(k) + " (" + n + ")", null, (s2, e2) =>
                    {
                        int c;
                        house.Treasures.TryGetValue(kind, out c);
                        if (c <= 0) return;
                        house.Treasures[kind] = c - 1;
                        cfg["tresor_" + kind] = (c - 1).ToString();
                        Settings.Save(cfg);
                        house.Invalidate();
                        GoVisit(f, "tresor", null, kind);
                    });
                }
                if (gift.DropDownItems.Count == 0) gift.Enabled = false;
                it.DropDownItems.Add(gift);
                it.DropDownItems.Insert(0, new ToolStripMenuItem("Discuter avec lui…", null, (s2, e2) => OpenChat(f.id)));
                m.DropDownItems.Add(it);
            }
            if (visitor != null) m.DropDownItems.Add("Faire partir le petit Claude de " + visitor.FriendName, null, (s2, e2) => KickVisitor());
            m.DropDownItems.Add(new ToolStripSeparator());
            if (buddy.Name.Length == 0) m.DropDownItems.Add(new ToolStripMenuItem("Astuce : dis-moi ton prénom (Sa personnalité), tes amis le verront") { Enabled = false });
            m.DropDownItems.Add(Check("Visites entre amis", Visits.On, v => { Visits.On = v; SaveCfg(); if (v) nextVisitSync = DateTime.Now; }));
        };
        return m;
    }
}

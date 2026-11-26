// Repris de la version Mac : il danse sur ta musique, ses stats (menu et page),
// et l'option « Visible en plein écran ».
using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class Pet
{
    Stats stats;
    bool visibleFs;                                       // reste visible quand une appli est en plein écran
    // ---------- La musique ----------
    static readonly string[] MusicApps = { "Spotify", "Deezer", "TIDAL" };
    bool musicPlaying, musicFront;
    string lastTrack;
    DateTime trackStarted = DateTime.MinValue, lastTrackSaid = DateTime.MinValue;
    int danceFrames;

    bool MusicOn { get { return musicPlaying; } }

    // Spotify (ou Deezer, Tidal) affiche « Artiste - Titre » dans sa fenêtre quand ça joue, et juste son nom en pause
    static string PlayingTitle(out bool front)
    {
        front = false;
        string fg = Activity.ForegroundName();
        foreach (var app in MusicApps)
        {
            Process[] ps;
            try { ps = Process.GetProcessesByName(app); } catch { continue; }
            foreach (var p in ps)
            {
                string t;
                try { t = p.MainWindowTitle; } catch { t = null; } finally { p.Dispose(); }
                if (string.IsNullOrEmpty(t) || !t.Contains(" - ")) continue;
                if (t.StartsWith("Spotify", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Deezer", StringComparison.OrdinalIgnoreCase) || t.StartsWith("TIDAL", StringComparison.OrdinalIgnoreCase)) continue;
                front = string.Equals(fg, app, StringComparison.OrdinalIgnoreCase);
                return t;
            }
        }
        return null;
    }

    // Chaque seconde : est-ce que ça joue ? un nouveau titre ?
    void CheckMusic(DateTime now)
    {
        bool front;
        string title = PlayingTitle(out front);
        bool wasOn = musicPlaying;
        musicPlaying = title != null;
        musicFront = musicPlaying && front;
        if (!musicPlaying) { trackStarted = DateTime.MinValue; return; }
        bool newTrack = title != lastTrack;
        if (newTrack)
        {
            lastTrack = title;
            trackStarted = now;   // compté dans ses stats s'il joue encore dans 30 secondes (pas les titres passés)
            SayTrack(title);
        }
        if (trackStarted != DateTime.MinValue && (now - trackStarted).TotalSeconds >= 30) { trackStarted = DateTime.MinValue; stats.Add("titres"); }
        if ((!wasOn || newTrack) && (musicFront || newTrack)) StartDancing();
    }

    void StartDancing()
    {
        if (!OnFloor() || Hiding || dragging || !(st == St.Idle || st == St.Walk || st == St.Sit || st == St.Wave)) return;
        SetState(St.Dance, rnd.Next(300, 600));
    }

    // De temps en temps, un mot sur le titre qui démarre
    void SayTrack(string title)
    {
        var now = DateTime.Now;
        if (!bavard || BubbleBusy || Hiding || !OnFloor() || (now - lastTrackSaid).TotalSeconds < 600 || rnd.Next(3) != 0) return;
        lastTrackSaid = now;
        int i = title.IndexOf(" - ");
        string artist = title.Substring(0, i).Trim(), name = title.Substring(i + 3).Trim();
        if (name.Length > 40) name = name.Substring(0, 39) + "…";
        if (artist.Length > 30) artist = artist.Substring(0, 29) + "…";
        var lines = buddy.Taquin
            ? new[] { "Encore « " + name + " » ? Bon, je danse quand même.", "« " + name + " »… tes goûts musicaux m'étonnent toujours.", "Monte le son, c'est « " + name + " » !" }
            : new[] { "Oh, « " + name + " » ! J'adore ce son.", "« " + name + " », ça groove !", "Allez, on danse sur « " + name + " » !", "« " + name + " » de " + artist + " ! Bon choix." };
        Say(Pick(lines), 4, null, null);
    }

    // Un temps toutes les 16 images (environ 125 battements par minute)
    int BeatIndex { get { return (frame / 16) % 4; } }   // 0 : bras droit levé, 1 : bras en bas, 2 : bras gauche, 3 : les deux
    double DanceHop { get { return st == St.Dance ? Math.Abs(Math.Sin(frame / 16.0 * Math.PI)) * 0.6 * S : 0; } }
    double DanceSway { get { return st == St.Dance ? Math.Sin(frame / 16.0 * Math.PI) * 0.4 * S : 0; } }
    bool DanceLeftUp { get { return st == St.Dance && (BeatIndex == 2 || BeatIndex == 3); } }
    bool DanceRightUp { get { return st == St.Dance && (BeatIndex == 0 || BeatIndex == 3); } }

    // Des notes de couleur qui montent de chaque côté de lui
    void DrawNotes(Graphics g, int ox, int oy)
    {
        for (int k = 0; k < 2; k++)
        {
            int t = (frame + k * 24) % 48;
            double nx = k == 0 ? -1.6 + t * 0.02 : 11.4 - t * 0.02;
            double ny = -0.4 - 2.6 * t / 47.0;
            var c = bRgb[(frame / 48 + k) % 3];
            Px(g, c, ox, oy, nx, ny, 0.7, 0.55);
            Px(g, c, ox, oy, nx + 0.5, ny - 1.3, 0.2, 1.4);
            Px(g, c, ox, oy, nx + 0.5, ny - 1.3, 0.6, 0.3);
        }
    }

    // ---------- Ses stats : le menu ----------
    ToolStripMenuItem StatsMenu()
    {
        var m = new ToolStripMenuItem("Ses stats");
        m.DropDownItems.Add("…");
        m.DropDownOpening += (o, e) =>
        {
            m.DropDownItems.Clear();
            m.DropDownItems.Add(new ToolStripMenuItem("Aujourd'hui") { Enabled = false });
            foreach (var l in stats.Essentials())
            {
                string line = l;
                m.DropDownItems.Add("   " + line, null, (s2, e2) => Say(line + ".", 4, null, null)); // un clic : il te la dit
            }
            m.DropDownItems.Add(new ToolStripSeparator());
            m.DropDownItems.Add(new ToolStripMenuItem("Ensemble depuis " + stats.DaysTogether + " jour" + (stats.DaysTogether > 1 ? "s" : "") + (stats.Streak >= 2 ? ", " + stats.Streak + " jours d'affilée" : "")) { Enabled = false });
            m.DropDownItems.Add("Dis-moi une stat", null, (s2, e2) => Say(stats.RandomFact() ?? "Pas encore assez de stats. Reviens dans un moment !", 6, null, null));
            m.DropDownItems.Add("Ouvrir la page des stats…", null, (s2, e2) => { stats.Save(); if (LocalServer.Open("/stats", null)) Hop(); });
        };
        return m;
    }

    void AddMusiqueMenu(ToolStripItemCollection lui, ToolStripItemCollection reglages)
    {
        lui.Add(StatsMenu());
        reglages.Add(Check("Visible en plein écran", visibleFs, v => { visibleFs = v; cfg["visiblePleinEcran"] = v ? "1" : "0"; Settings.Save(cfg); }));
    }

    void InitMusique()
    {
        stats = new Stats(cfg);
        string v;
        visibleFs = cfg.TryGetValue("visiblePleinEcran", out v) && v == "1";
        LocalServer.StatsJson = () => stats.ToJson();
    }
}

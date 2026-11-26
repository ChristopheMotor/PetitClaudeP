// Entre amis, en direct : les émotes (coucou, cœur, fou rire, danse), pierre-feuille-ciseaux,
// « Tym vient d'arriver », et le statut « occupé » (les messages attendent en silence).
// Format : VISITES.md, section « Émotes, jeux et statut ».
using System;
using System.Collections.Generic;
using System.Linq;

partial class Pet
{
    VisitorForm emoteForm;
    DateTime danceUntil = DateTime.MinValue;               // une danse demandée par un ami, même sans musique
    int missedWhileBusy;                                   // messages arrivés pendant que tu étais occupé
    bool wasBusy, onlineBaseline;
    HashSet<string> knownOnline = new HashSet<string>();
    readonly Dictionary<string, KeyValuePair<bool, DateTime>> busyFromDirect = new Dictionary<string, KeyValuePair<bool, DateTime>>();

    static readonly Dictionary<string, string> EmoteText = new Dictionary<string, string>
    {
        { "coucou", "👋 coucou" }, { "coeur", "❤️ un cœur" }, { "rire", "😂 un fou rire" }, { "danse", "💃 une petite danse" }
    };

    // Occupé : une appli en plein écran, une vidéo, ou le mode streaming
    bool IAmBusy { get { return hiddenFs || streaming || Lurking; } }

    bool FriendBusy(Friend f)
    {
        KeyValuePair<bool, DateTime> d;
        DateTime vu;
        if (busyFromDirect.TryGetValue(f.id, out d) && (!DateTime.TryParse(f.vu, null, System.Globalization.DateTimeStyles.RoundtripKind, out vu) || d.Value > vu.ToUniversalTime()))
            return d.Key;
        return f.occupe;
    }

    void SendSpecial(Friend f, string type, string texte)
    {
        Visits.SendTo(f, type, texte, null);
        if (!(f.direct && Live.Ready)) nextVisitSync = DateTime.Now.AddSeconds(2);
    }

    // ---------- Chaque seconde ----------
    void SlowFriends(DateTime now)
    {
        // Mon statut change : je préviens mes amis tout de suite
        bool busy = IAmBusy;
        Visits.MyBusy = busy;
        if (busy != wasBusy)
        {
            wasBusy = busy;
            foreach (var f in Visits.Friends.Where(x => x.EnLigne && x.Can("statut"))) SendSpecial(f, "statut", busy ? "occupe" : "libre");
            // De retour : le récap de ce qui est arrivé pendant ce temps
            if (!busy && missedWhileBusy > 0)
            {
                int n = missedWhileBusy;
                missedWhileBusy = 0;
                Say("Pendant que tu étais occupé, tu as reçu " + n + " message" + (n > 1 ? "s" : "") + ".", 12, "Clique pour les lire", () => OpenChat(null));
            }
        }

        // Un ami vient d'arriver
        var online = new HashSet<string>(Visits.Friends.Where(f => f.EnLigne).Select(f => f.id));
        if (!onlineBaseline) { if (Visits.Friends.Count > 0) { onlineBaseline = true; knownOnline = online; } return; }
        foreach (var id in online.Where(i => !knownOnline.Contains(i)).ToList())
        {
            var f = Visits.Friends.First(x => x.id == id);
            if (busy || !bavard || Hiding) continue;
            var ff = f;
            Feel("excite", 5);
            ComeDown();
            Say("Le petit Claude de " + f.Nom + " vient d'arriver !", 10, f.Can("emotes") ? "Clique pour lui faire coucou" : "Clique pour lui écrire",
                () => { if (ff.Can("emotes")) SendEmote(ff, "coucou"); else OpenChat(ff.id); });
        }
        knownOnline = online;
    }

    // ---------- Les messages spéciaux ----------
    void HandleSpecial(VisitMsg m)
    {
        string who = string.IsNullOrWhiteSpace(m.deNom) ? "ton ami" : m.deNom;
        if (m.type == "statut")
        {
            busyFromDirect[m.de] = new KeyValuePair<bool, DateTime>(m.texte == "occupe", DateTime.UtcNow);
            return;
        }
        if (m.type == "emote")
        {
            string label;
            if (m.texte == null || !EmoteText.TryGetValue(m.texte, out label)) return;
            AddChat(m.de, who, label, false);
            if (IAmBusy || ChatInFront()) return; // occupé, ou déjà devant la discussion : pas d'animation en plus
            ShowEmote(m, who);
            return;
        }
        if (m.type == "pfc") ReceivePfc(m, who);
    }

    // Le petit Claude de l'ami surgit au bord de l'écran et fait le geste ; le tien répond
    void ShowEmote(VisitMsg m, string who)
    {
        if (emoteForm != null && !emoteForm.IsDisposed) emoteForm.Close();
        emoteForm = new VisitorForm(S, m.deSkin ?? "classique", who, () => x + W / 2.0, () => hiddenFs || Hiding, m.texte);
        emoteForm.Left += () => emoteForm = null;
        emoteForm.Show();
        ComeDown();
        switch (m.texte)
        {
            case "coucou": if (OnFloor() && !Busy()) SetState(St.Wave, 70); Feel("content", 4); break;
            case "coeur": Feel("content", 6); buddy.Touch(1); break;
            case "rire": Feel("excite", 5); if (OnFloor() && !Busy()) SetState(St.Cheer, 40); break;
            case "danse": if (OnFloor() && !Busy()) { danceUntil = DateTime.Now.AddSeconds(5); SetState(St.Dance, 160); } break;
        }
    }

    string SendEmote(Friend f, string emote)
    {
        string label;
        if (emote == null || !EmoteText.TryGetValue(emote, out label)) return "émote inconnue";
        if (!f.Can("emotes")) return "Son petit Claude ne connaît pas encore les émotes.";
        SendSpecial(f, "emote", emote);
        AddChat(f.id, f.Nom, label, true);
        if (!ChatInFront()) { Feel("content", 3); if (OnFloor() && !Busy() && emote == "coucou") SetState(St.Wave, 50); }
        return null;
    }

    // ---------- Pierre-feuille-ciseaux ----------
    // Un message « pfc » : texte = "<partie>|<choix>" (choix : pierre, feuille, ciseaux).
    // Celui qui lance la partie envoie son choix ; l'autre répond avec le sien ; chacun calcule le résultat.
    class Pfc { public string id, mine, theirs; }
    readonly Dictionary<string, Pfc> games = new Dictionary<string, Pfc>();
    static readonly Dictionary<string, string> PfcIcon = new Dictionary<string, string> { { "pierre", "✊" }, { "feuille", "✋" }, { "ciseaux", "✌️" } };

    string PlayPfc(Friend f, string choix)
    {
        if (choix == null || !PfcIcon.ContainsKey(choix)) return "choix inconnu";
        if (!f.Can("pfc")) return "Son petit Claude ne connaît pas encore ce jeu.";
        Pfc g;
        if (!games.TryGetValue(f.id, out g) || g.mine != null) { g = new Pfc { id = Guid.NewGuid().ToString("N").Substring(0, 8) }; games[f.id] = g; }
        g.mine = choix;
        SendSpecial(f, "pfc", g.id + "|" + choix);
        if (g.theirs == null) AddChat(f.id, f.Nom, "✊✋✌️ Je te défie à pierre-feuille-ciseaux !", true);
        else FinishPfc(f.id, f.Nom, g);
        return null;
    }

    void ReceivePfc(VisitMsg m, string who)
    {
        var parts = (m.texte ?? "").Split('|');
        if (parts.Length != 2 || !PfcIcon.ContainsKey(parts[1])) return;
        Pfc g;
        games.TryGetValue(m.de, out g);
        // Une nouvelle partie lancée par l'ami (si on a lancé en même temps, son choix répond au mien)
        if (g == null || (g.id != parts[0] && !(g.mine != null && g.theirs == null)))
        {
            g = new Pfc { id = parts[0] };
            games[m.de] = g;
        }
        g.theirs = parts[1];
        if (g.mine == null)
        {
            AddChat(m.de, who, "✊✋✌️ Je te défie à pierre-feuille-ciseaux ! À toi de choisir.", false);
            if (!IAmBusy && !ChatInFront()) { ComeDown(); Say("Le petit Claude de " + who + " te défie à pierre-feuille-ciseaux !", 15, "Clique pour jouer", () => OpenChat(m.de)); }
            else if (IAmBusy) missedWhileBusy++;
        }
        else FinishPfc(m.de, who, g);
    }

    void FinishPfc(string friendId, string who, Pfc g)
    {
        games.Remove(friendId);
        int r = g.mine == g.theirs ? 0 : ((g.mine == "pierre" && g.theirs == "ciseaux") || (g.mine == "feuille" && g.theirs == "pierre") || (g.mine == "ciseaux" && g.theirs == "feuille")) ? 1 : -1;
        var sc = PfcScoreParts(friendId);
        if (r > 0) sc[0]++; else if (r < 0) sc[1]++; else sc[2]++;
        cfg["pfc_" + friendId] = sc[0] + "-" + sc[1] + "-" + sc[2];
        Settings.Save(cfg);
        string res = PfcIcon[g.mine] + " contre " + PfcIcon[g.theirs] + " : " + (r > 0 ? "tu gagnes !" : r < 0 ? "tu perds…" : "égalité !") + "  (" + sc[0] + " - " + sc[1] + ")";
        AddChat(friendId, who, res, true);
        Life.Event("Pierre-feuille-ciseaux contre le petit Claude de " + who + " : " + (r > 0 ? "gagné" : r < 0 ? "perdu" : "égalité") + " (" + sc[0] + " - " + sc[1] + ").");
        Life.Memory("pfc_" + friendId, "✊", "Notre première partie de pierre-feuille-ciseaux", "Contre le petit Claude de " + who + ".");
        if (r > 0) { Feel("fier", 6); if (OnFloor() && !Busy()) SetState(St.Cheer, 40); }
        else if (r < 0) Feel("vexe", 4);
        if (!ChatInFront() && !IAmBusy) Say(res.Replace("tu gagnes", "on a gagné").Replace("tu perds", "on a perdu"), 6, null, null);
    }

    int[] PfcScoreParts(string friendId)
    {
        string v;
        var s = new[] { 0, 0, 0 };
        if (cfg.TryGetValue("pfc_" + friendId, out v))
        {
            var p = v.Split('-');
            for (int i = 0; i < 3 && i < p.Length; i++) int.TryParse(p[i], out s[i]);
        }
        return s;
    }
    string PfcScore(string friendId) { var s = PfcScoreParts(friendId); return s[0] + s[1] + s[2] == 0 ? null : s[0] + " - " + s[1]; }

    // Pour la fenêtre de discussion : où en est la partie ?
    object PfcState(string friendId)
    {
        Pfc g;
        if (!games.TryGetValue(friendId, out g)) return null;
        return new Dictionary<string, object> { { "aToi", g.mine == null }, { "attente", g.mine != null && g.theirs == null } };
    }
}

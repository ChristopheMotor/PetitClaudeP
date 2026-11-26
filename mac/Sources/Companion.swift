// Sa personnalité : ce qu'il pense de ce que tu fais, ce dont il se souvient, ses petites attentions.
// Il devine ton activité seulement avec l'appli au premier plan. Rien n'est enregistré à part
// le temps passé par type d'activité (code, vidéos, jeux…) et le nombre de messages à Claude.
import AppKit

struct Remark {
    let text: String
    let kind: BubbleKind
    let seconds: Double
}

@MainActor
final class Companion {
    private let cfg = Settings.shared

    init() {
        if cfg["gout"] == nil { cfg["gout"] = ["code", "musique", "film", "jeu"].pick() }
        loadDay()
    }

    // ---------- Réglages ----------
    var name: String {
        get { cfg["prenom"] ?? "" }
        set { cfg["prenom"] = newValue.trimmingCharacters(in: .whitespacesAndNewlines) }
    }
    var taquin: Bool {
        get { cfg["caractere"] == "taquin" }
        set { cfg["caractere"] = newValue ? "taquin" : "gentil" }
    }
    private var gout: String { cfg["gout"] ?? "code" }

    // « , Alex » une fois sur deux quand il connaît ton prénom
    private func hey() -> String { !name.isEmpty && Bool.random() ? ", " + name : "" }
    private func heyAlways() -> String { name.isEmpty ? "" : ", " + name }

    // ---------- Ce que tu fais ----------
    static let claudeBundle = "com.anthropic.claudefordesktop"
    private static let codeApps: Set<String> = [
        "com.microsoft.vscode", "com.microsoft.vscodeinsiders", "com.todesktop.230313mzl4w4u92", "com.apple.dt.xcode",
        "com.sublimetext.4", "com.sublimetext.3", "dev.zed.zed", "com.panic.nova", "com.vscodium", "com.exafunction.windsurf",
        "com.apple.terminal", "com.googlecode.iterm2", "dev.warp.warp-stable", "com.mitchellh.ghostty",
        "com.github.wez.wezterm", "net.kovidgoyal.kitty", "io.alacritty", "com.google.android.studio"]
    private static let videoApps: Set<String> = [
        "com.colliderli.iina", "org.videolan.vlc", "com.apple.tv", "com.apple.quicktimeplayerx", "com.netflix.netflix",
        "com.firecore.infuse", "tv.plex.desktop"]
    private static let musicApps: Set<String> = [
        "com.spotify.client", "com.apple.music", "com.deezer.deezer-desktop", "com.tidal.desktop", "com.apple.podcasts"]
    private static let gameApps: Set<String> = [
        "com.valvesoftware.steam", "com.epicgames.epicgameslauncher", "net.battle.app", "com.blizzard.worldofwarcraft",
        "com.riotgames.leagueoflegends", "com.mojang.minecraftlauncher", "com.heroicgameslauncher.hgl"]
    private static let mailApps: Set<String> = [
        "com.apple.mail", "com.microsoft.outlook", "com.readdle.smartemail-mac", "com.readdle.spark",
        "org.mozilla.thunderbird", "com.superhuman.electron", "it.bloop.airmail2"]
    private static let officeApps: Set<String> = [
        "com.microsoft.word", "com.microsoft.excel", "com.microsoft.powerpoint", "com.microsoft.onenote.mac",
        "com.apple.iwork.pages", "com.apple.iwork.numbers", "com.apple.iwork.keynote", "notion.id", "md.obsidian",
        "org.libreoffice.script", "com.adobe.acrobat.pro", "com.apple.notes"]
    private static let chatApps: Set<String> = [
        "com.hnc.discord", "net.whatsapp.whatsapp", "desktop.whatsapp", "ru.keepcoder.telegram", "org.telegram.desktop",
        "org.whispersystems.signal-desktop", "com.microsoft.teams2", "com.microsoft.teams", "com.tinyspeck.slackmacgap",
        "com.apple.mobilesms", "com.facebook.archon"]

    private static var categoryCache: [String: String] = [:]

    // code, film, jeu, musique, mail, bureau, discussion, claude, ou nil
    static func category(of app: NSRunningApplication?) -> String? {
        guard let app = app, app.processIdentifier != ProcessInfo.processInfo.processIdentifier,
              let id = app.bundleIdentifier?.lowercased() else { return nil }
        if id == claudeBundle { return "claude" }
        if codeApps.contains(id) || id.hasPrefix("com.jetbrains.") { return "code" }
        if videoApps.contains(id) { return "film" }
        if musicApps.contains(id) { return "musique" }
        if gameApps.contains(id) { return "jeu" }
        if mailApps.contains(id) { return "mail" }
        if officeApps.contains(id) { return "bureau" }
        if chatApps.contains(id) { return "discussion" }
        // Sinon, la catégorie déclarée par l'appli elle-même (jeux, musique, vidéo…)
        if let c = categoryCache[id] { return c.isEmpty ? nil : c }
        var found = ""
        if let url = app.bundleURL, let info = Bundle(url: url)?.infoDictionary,
           let cat = (info["LSApplicationCategoryType"] as? String)?.lowercased() {
            if cat.contains("games") { found = "jeu" }
            else if cat.contains("developer-tools") { found = "code" }
            else if cat.contains("music") { found = "musique" }
            else if cat.contains("video") || cat.contains("entertainment") { found = "film" }
            else if cat.contains("social-networking") { found = "discussion" }
        }
        categoryCache[id] = found
        return found.isEmpty ? nil : found
    }

    static func verb(_ cat: String) -> String {
        switch cat {
        case "code": return "coder"
        case "film": return "regarder des vidéos"
        case "jeu": return "jouer"
        case "musique": return "écouter de la musique"
        case "reseau": return "traîner sur les réseaux"
        case "mail": return "lire tes mails"
        case "bureau": return "travailler sur tes documents"
        case "discussion": return "discuter"
        case "claude": return "parler avec Claude"
        default: return "faire des trucs"
        }
    }

    static func dur(_ seconds: Double) -> String {
        let m = Int(seconds / 60)
        if m < 60 { return "\(max(1, m)) min" }
        return "\(m / 60) h" + (m % 60 >= 5 ? String(format: " %02d", m % 60) : "")
    }

    // ---------- Ses répliques : [gentil, taquin] ----------
    private static let open: [String: [[String]]] = [
        "code": [["Mode concentration : je mets mes lunettes.", "Allez, on code ! Je t'encourage.", "J'adore te regarder coder."],
                 ["Encore du code ? T'es un vrai robot, toi.", "Lunettes sur le nez. Pas de bugs, hein.", "Allez, montre-moi tes plus beaux bugs."]],
        "film": [["Séance ciné ? J'ai le pop-corn !", "Bonne vidéo ! Je regarde avec toi."],
                 ["Encore une vidéo ? Juste une, hein…", "Pop-corn prêt. Le travail attendra, apparemment."]],
        "jeu": [["Casque sur les oreilles, c'est parti !", "Bonne partie ! Gagne pour moi."],
                ["Une petite partie… ou trois, on se connaît.", "Je parie que tu vas perdre. Prouve-moi le contraire !"]],
        "musique": [["Ça groove ! Lunettes de soleil de rigueur.", "Bonne musique, ça me donne envie de danser."],
                    ["Encore cette playlist ? Bon, d'accord, elle est bien.", "Monte le son, sinon je ne danse pas."]],
        "mail": [["Les mails… courage, je suis là.", "Un petit tour dans tes mails ?"],
                 ["Ah, les mails. Mon moment préféré… non.", "Combien de mails non lus ? Non, ne me dis pas."]],
        "bureau": [["Un document à faire ? Tu vas gérer.", "Sérieux et efficace, j'aime ça."],
                   ["Des tableaux… rien que d'y penser, je m'endors.", "Ah, la paperasse. Bon courage, moi je regarde."]],
        "discussion": [["Tu discutes avec du monde ? Passe-leur le bonjour !", "Ah, on papote !"],
                       ["Ça papote, ça papote…", "Dis-leur que je suis le plus mignon des Claude."]],
        "claude": [["Tu passes voir le grand frère ? Salue-le pour moi !", "Claude et moi, on fait équipe."],
                   ["Tu parles à l'autre Claude ? Je suis jaloux.", "Pfff, toujours lui. Et moi alors ?"]],
    ]

    private static let long: [String: [[String]]] = [
        "code": [["Ça fait {0} que tu codes. Respect !", "{0} de code d'affilée… pense à t'étirer."],
                 ["{0} de code. Tes yeux te détestent un peu.", "{0} non-stop ? Le café ne va pas suffire."]],
        "film": [["{0} de vidéos, tu te détends bien."], ["{0} de vidéos… « juste un épisode », hein ?"]],
        "jeu": [["{0} de jeu ! Tu gagnes, au moins ?"], ["{0} de jeu. Ton fauteuil a pris ta forme."]],
        "musique": [["{0} de musique, quelle ambiance !"], ["{0} de musique, je connais les paroles par cœur maintenant."]],
        "mail": [["{0} dans tes mails… tu mérites une pause."], ["{0} de mails. Tu es devenu facteur ?"]],
        "bureau": [["{0} de travail sérieux, bravo !"], ["{0} de documents… tu rêves en cellules Excel maintenant ?"]],
        "discussion": [["{0} à discuter, ça fait du bien de parler."], ["{0} à papoter. Tu leur racontes ma vie ?"]],
        "claude": [["{0} avec Claude. Vous faites de grandes choses !"], ["{0} avec l'autre Claude… je compte, hein."]],
    ]

    private static let longMinutes: [String: Double] = [
        "code": 50, "film": 90, "jeu": 75, "musique": 120, "mail": 25, "bureau": 60, "discussion": 40, "claude": 60]

    private func line(_ bank: [[String]]) -> String { bank[taquin ? 1 : 0].pick() }
    private func line(_ gentil: String, _ taquinText: String) -> String { taquin ? taquinText : gentil }

    // ---------- Sa mémoire de la journée ----------
    private var today: [String: Double] = [:]
    private var day: String?
    private var prompts = 0
    private(set) var projects: [String] = []
    private var saidToday: Set<String> = []
    private var saveCounter = 0

    // La journée commence à 5 h du matin
    static func logicalDay(_ now: Date) -> String {
        let h = Calendar.current.component(.hour, from: now)
        return todayString(h < 5 ? now.addingTimeInterval(-86400) : now)
    }

    private static func parseStats(_ s: String?) -> [String: Double] {
        var d = [String: Double]()
        for part in (s ?? "").split(separator: ";") {
            let kv = part.split(separator: ":")
            if kv.count == 2, let v = Double(kv[1]) { d[String(kv[0])] = v }
        }
        return d
    }
    private static func formatStats(_ d: [String: Double]) -> String {
        d.map { "\($0.key):\(Int($0.value))" }.sorted().joined(separator: ";")
    }

    private func loadDay() {
        day = cfg["statsJour"]
        today = Companion.parseStats(cfg["stats"])
        prompts = cfg.int("promptsJour")
        projects = (cfg["projetsJour"] ?? "").split(separator: "|").map(String.init)
        saidToday = Set((cfg["ditJour"] ?? "").split(separator: "|").map(String.init))
    }

    private func saveDay() {
        cfg.set(["statsJour": day ?? "", "stats": Companion.formatStats(today), "promptsJour": String(prompts),
                 "projetsJour": projects.joined(separator: "|"), "ditJour": saidToday.joined(separator: "|")])
    }

    // Nouveau jour : aujourd'hui devient hier
    private func roll(_ now: Date) {
        let d = Companion.logicalDay(now)
        if d == day { return }
        if let old = day, !old.isEmpty {
            cfg.set(["hier": Companion.formatStats(today), "hierPrompts": String(prompts), "hierJour": old])
        }
        day = d
        today = [:]
        prompts = 0
        projects = []
        saidToday = []
        saveDay()
    }

    // Une seule fois par jour
    func once(_ key: String) -> Bool {
        roll(Date())
        if saidToday.contains(key) { return false }
        saidToday.insert(key)
        saveDay()
        return true
    }

    // ---------- Toutes les 2 secondes ----------
    private var current: String?
    private var currentSince = Date()
    private var lastRemark = Date.distantPast, lastZap = Date.distantPast
    private var longSaid = 0
    private var switches: [Date] = []

    func tick(_ now: Date, cat: String?, seconds: Double, canTalk: Bool) -> Remark? {
        roll(now)
        if let c = cat { today[c, default: 0] += seconds }
        saveCounter += 1
        if saveCounter % 30 == 0 { saveDay() } // toutes les minutes

        var said: Remark?
        if cat != current {
            let stayed = now.timeIntervalSince(currentSince)
            current = cat
            currentSince = now
            longSaid = 0
            switches.append(now)
            // Un mot sur ce que tu commences (pas à chaque fois)
            if let c = cat, canTalk, now.timeIntervalSince(lastRemark) >= 600, stayed > 20, Int.random(in: 0..<3) == 0 {
                lastRemark = now
                if c == gout && Bool.random() {
                    said = Remark(text: line("Oh, \(Companion.verb(c)) ! C'est mon truc préféré.", "Enfin un truc intéressant : \(Companion.verb(c)) !"), kind: .parle, seconds: 4)
                } else if let bank = Companion.open[c] {
                    said = Remark(text: line(bank), kind: .parle, seconds: 4)
                }
            }
        }
        switches.removeAll { now.timeIntervalSince($0) > 120 }
        if said != nil || !canTalk { return said }

        // Tu passes d'une appli à l'autre sans arrêt
        if switches.count >= 10 && now.timeIntervalSince(lastZap) >= 1800 {
            lastZap = now; lastRemark = now
            switches.removeAll()
            return Remark(text: line("Tu passes d'une appli à l'autre… tout va bien ?", "Tu zappes plus vite que mon ombre !"), kind: .pense, seconds: 5)
        }

        // Une longue séance sur la même chose
        if let c = current, let lim = Companion.longMinutes[c], let bank = Companion.long[c] {
            let mins = now.timeIntervalSince(currentSince) / 60
            if mins >= lim * Double(longSaid + 1) && now.timeIntervalSince(lastRemark) >= 300 {
                longSaid += 1
                lastRemark = now
                let worried = c == "code" && longSaid >= 2
                return Remark(text: line(bank).replacingOccurrences(of: "{0}", with: Companion.dur(mins * 60)), kind: worried ? .pense : .parle, seconds: 6)
            }
        }

        // Grosse journée de code
        if let code = today["code"], code >= 3 * 3600, now.timeIntervalSince(lastRemark) >= 300, once("code3h") {
            lastRemark = now
            let t = line("Déjà {0} de code aujourd'hui. Grosse journée !", "{0} de code aujourd'hui… tu dors quand ?")
            return Remark(text: t.replacingOccurrences(of: "{0}", with: Companion.dur(code)), kind: .parle, seconds: 6)
        }

        let cal = Calendar.current
        let hour = cal.component(.hour, from: now)
        let hm = hour * 60 + cal.component(.minute, from: now)

        // L'heure du repas
        if hm >= 12 * 60 + 30 && hm <= 13 * 60 + 45 && now.timeIntervalSince(lastRemark) >= 300 && once("repas") {
            lastRemark = now
            return Remark(text: line("Tu as pensé à manger\(hey()) ?", "Ventre vide, bugs garantis. Va manger !"), kind: .pense, seconds: 6)
        }

        // Vendredi soir
        if cal.component(.weekday, from: now) == 6 && hour >= 17 && hour < 22 && once("vendredi") {
            lastRemark = now
            return Remark(text: line("C'est vendredi soir\(hey()), bon week-end bientôt !", "Vendredi \(hour) h… tu es encore là, toi ?"), kind: .parle, seconds: 6)
        }

        // Il est tard
        if (hour >= 23 || hour < 3) && once("tard") {
            lastRemark = now
            return Remark(text: line("Il se fait tard\(hey())… on dort bientôt ?", "Minuit passé et toujours là ? Les hiboux, ça dort le jour."), kind: .pense, seconds: 6)
        }
        return nil
    }

    // ---------- Bonjour du matin ----------
    func greeting(_ now: Date) -> String {
        roll(now)
        let n = heyAlways()
        let cal = Calendar.current
        let hour = cal.component(.hour, from: now)
        var hello: String
        switch cal.component(.weekday, from: now) {
        case 2: hello = hour < 12 ? "Bonjour\(n) ! Lundi… on y va ensemble." : "Coucou\(n) ! Bon lundi."
        case 6: hello = "Bonjour\(n) ! C'est vendredi, dernière ligne droite."
        case 1, 7: hello = line("Bonjour\(n) ! Même le week-end on se voit, j'adore.", "Le week-end et tu es là ? Tu ne peux pas te passer de moi\(n).")
        default: hello = (hour < 12 ? "Bonjour" : hour < 18 ? "Coucou" : "Bonsoir") + n + " !"
        }

        // Ce dont il se souvient d'hier (seulement si c'était vraiment hier)
        let yesterday = todayString(now.addingTimeInterval(hour < 5 ? -2 * 86400 : -86400))
        if cfg["hierJour"] == yesterday {
            let st = Companion.parseStats(cfg["hier"])
            if let top = st.max(by: { $0.value < $1.value }), top.value >= 45 * 60 {
                hello += "\n" + line("Hier, tu as surtout passé du temps à \(Companion.verb(top.key)) (\(Companion.dur(top.value))).",
                                     "Hier : \(Companion.dur(top.value)) à \(Companion.verb(top.key)). Je note tout, moi.")
            }
            let p = cfg.int("hierPrompts")
            if p >= 5 {
                hello += "\n" + line("Et \(p) messages à Claude, quelle équipe !", "Et \(p) messages à l'autre Claude. Moi ? Zéro.")
            }
        }
        return hello
    }

    // ---------- Tu reviens après une absence ----------
    func onReturn(away: TimeInterval, now: Date) -> Remark? {
        current = nil; currentSince = now; longSaid = 0
        let cal = Calendar.current
        let hm = cal.component(.hour, from: now) * 60 + cal.component(.minute, from: now)
        let m = away / 60
        if m >= 25 && m <= 120 && hm >= 11 * 60 + 45 && hm <= 14 * 60 + 45 {
            return Remark(text: line("Re\(hey()) ! J'espère que c'était bon.", "Re ! Tu m'as ramené un dessert ?"), kind: .parle, seconds: 5)
        }
        if m >= 180 {
            let t = line("Tu étais parti {0} ! Tu m'as manqué\(hey()).", "{0} sans moi ?! J'ai failli faire mes valises.")
            return Remark(text: t.replacingOccurrences(of: "{0}", with: Companion.dur(away)), kind: .parle, seconds: 5)
        }
        if m >= 30 {
            let t = line("Re ! {0} sans toi, c'était long.", "{0} d'absence. J'ai fait la sieste… ou pas.")
            return Remark(text: t.replacingOccurrences(of: "{0}", with: Companion.dur(away)), kind: .parle, seconds: 5)
        }
        return nil // courte absence : ses répliques habituelles
    }

    // ---------- Tu envoies un message à Claude ----------
    func onPrompt(project: String?, now: Date, canTalk: Bool) -> Remark? {
        roll(now)
        prompts += 1
        var firstOfProject = false
        if let p = project, !p.isEmpty, !projects.contains(p) { projects.append(p); firstOfProject = true }
        saveDay()
        if !canTalk { return nil }
        if [10, 25, 50, 100].contains(prompts) {
            return Remark(text: line("\(prompts)e message à Claude aujourd'hui, quelle journée !", "\(prompts) messages à Claude aujourd'hui. Et à moi, zéro."), kind: .parle, seconds: 4)
        }
        if firstOfProject && prompts > 1 && Bool.random(), let p = project {
            return Remark(text: line("On travaille sur \(p) maintenant ?", "Ah, \(p) ! Je me demandais quand tu y reviendrais."), kind: .pense, seconds: 4)
        }
        return nil
    }

    // ---------- « Raconte-moi ma journée » ----------
    // top : avant le reste (temps devant l'écran) ; bottom : après (réponses de Claude, eau…), venus de ses stats
    func daySummary(_ now: Date, top: [String] = [], bottom: [String] = []) -> String {
        roll(now)
        var parts = top + today.filter { $0.value >= 60 }.sorted { $0.value > $1.value }.prefix(4)
            .map { "• \(Companion.dur($0.value)) à \(Companion.verb($0.key))" }
        if prompts > 0 {
            parts.append("• \(prompts) message\(prompts > 1 ? "s" : "") à Claude" + (projects.isEmpty ? "" : " (\(projects.prefix(3).joined(separator: ", ")))"))
        }
        if parts.isEmpty {
            return line("Pas grand-chose à raconter pour l'instant. On commence ?", "Aujourd'hui ? Rien. Le néant. Le vide. Moi, j'ai marché.")
        }
        parts += bottom
        let top = today.max(by: { $0.value < $1.value })?.key
        let end: String
        switch top {
        case "code": end = line("Belle journée de travail !", "Un vrai codeur fou.")
        case "film", "jeu": end = line("Une journée détente, ça fait du bien.", "Productivité : discutable.")
        default: end = line("Joli programme !", "Pas mal, pas mal.")
        }
        return "Ta journée\(heyAlways()) :\n" + parts.joined(separator: "\n") + "\n" + end
    }
}

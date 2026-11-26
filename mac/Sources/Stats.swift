// Ses statistiques : ce qu'il compte pendant ta journée, jour par jour (60 derniers jours), ses records
// et ses totaux depuis le début. Rien que des compteurs et des durées : pas de titres de fenêtres ni de contenu.
// La journée commence à 5 h du matin, comme sa mémoire de la journée (Companion).
import AppKit

@MainActor
final class Stats {
    private let cfg = Settings.shared
    private let readOnly: Bool

    private(set) var day = ""                                   // la journée en cours
    private(set) var today: [String: Double] = [:]              // compteurs du jour
    private(set) var totals: [String: Double] = [:]             // depuis le début
    private(set) var history: [String: [String: Double]] = [:]  // jour → compteurs (aujourd'hui compris)
    private(set) var records: [String: (value: Double, day: String)] = [:]
    private var saidToday: Set<String> = []
    private var milestonesSaid: Set<String> = []
    private var lastTick: Date?
    private var ticks = 0
    private var lastRemark = Date()
    private var nextFact = Date().addingTimeInterval(Double.random(in: 25...45) * 60)

    // Les compteurs (clés du fichier de réglages) :
    //   ecran (s), a_<activité> (s), messages, reponses, reflexion (s), reflexionMax (s),
    //   lecture, modif, terminal, web, autres (outils de Claude), echecs, accords, coucous,
    //   eau, rappels, pauses, arrivee (s depuis minuit), lancers, bouderies, clics, rebonds,
    //   siestes, fenetres, escalades, trajetMM (mm parcourus sur ton écran), titres (musique), danse (s),
    //   messages_vps, reponses_vps, reflexion_vps, outils_vps (la part des chats de ton VPS)
    static let maxKeys: Set<String> = ["reflexionMax"]
    static let recordKeys = ["messages", "ecran", "a_code", "reponses", "eau", "reflexionMax", "lancers", "trajetMM"]
    static let activities = ["code", "claude", "discussion", "musique", "film", "bureau", "jeu", "mail"]

    init(readOnly: Bool = false) {
        self.readOnly = readOnly
        load()
        roll(Date())
    }

    // ---------- Enregistrement ----------
    static func parse(_ s: String?) -> [String: Double] {
        var d = [String: Double]()
        for part in (s ?? "").split(separator: ";") {
            let kv = part.split(separator: ":")
            if kv.count == 2, let v = Double(kv[1]) { d[String(kv[0])] = v }
        }
        return d
    }
    static func format(_ d: [String: Double]) -> String {
        d.filter { $0.value != 0 }.map { "\($0.key):\(Int($0.value.rounded()))" }.sorted().joined(separator: ";")
    }

    private func load() {
        day = cfg["statsPlusJour"] ?? ""
        today = Stats.parse(cfg["statsPlus"])
        totals = Stats.parse(cfg["statsTotaux"])
        for part in (cfg["statsHisto"] ?? "").split(separator: "|") {
            let kv = part.split(separator: "=", maxSplits: 1)
            if kv.count == 2 { history[String(kv[0])] = Stats.parse(String(kv[1])) }
        }
        for part in (cfg["statsRecords"] ?? "").split(separator: ";") {
            let a = part.split(separator: "=")
            guard a.count == 2 else { continue }
            let b = a[1].split(separator: "@")
            if b.count == 2, let v = Double(b[0]) { records[String(a[0])] = (v, String(b[1])) }
        }
        saidToday = Set((cfg["statsDit"] ?? "").split(separator: ",").map(String.init))
        milestonesSaid = Set((cfg["statsPaliers"] ?? "").split(separator: ",").map(String.init))
        if cfg["statsPlusJour"] == nil { seed() }
    }

    func save() {
        guard !readOnly else { return }
        if !day.isEmpty { history[day] = today }
        updateRecords()
        let keep = history.keys.sorted().suffix(60)
        history = history.filter { keep.contains($0.key) }
        cfg.set(["statsPlusJour": day, "statsPlus": Stats.format(today), "statsTotaux": Stats.format(totals),
                 "statsHisto": keep.map { "\($0)=\(Stats.format(history[$0] ?? [:]))" }.joined(separator: "|"),
                 "statsRecords": records.map { "\($0.key)=\(Int($0.value.value.rounded()))@\($0.value.day)" }.sorted().joined(separator: ";"),
                 "statsDit": saidToday.sorted().joined(separator: ","),
                 "statsPaliers": milestonesSaid.sorted().joined(separator: ",")])
    }

    // La première fois : il reprend ce qu'il savait déjà (temps par activité, messages, verres d'eau, hier)
    private func seed() {
        let d = Companion.logicalDay(Date())
        if cfg["statsJour"] == d {
            for (k, v) in Stats.parse(cfg["stats"]) { today["a_" + k] = v }
            today["ecran"] = today.values.reduce(0, +)
            today["messages"] = Double(cfg.int("promptsJour"))
        }
        if cfg["verresJour"] == todayString() { today["eau"] = Double(cfg.int("verres")) }
        if (today["ecran"] ?? 0) > 0 { today["arrivee"] = -1 }   // déjà là avant lui : l'heure d'arrivée est inconnue
        day = d
        if let y = cfg["hierJour"], y != d {
            var h = [String: Double]()
            for (k, v) in Stats.parse(cfg["hier"]) { h["a_" + k] = v }
            h["ecran"] = h.values.reduce(0, +)
            h["messages"] = Double(cfg.int("hierPrompts"))
            history[y] = h
        }
        history[d] = today
        for (_, h) in history { for (k, v) in h { totals[k, default: 0] += v } }
        if cfg["premierJour"] == nil && !readOnly {
            let made = (try? FileManager.default.attributesOfItem(atPath: Paths.dir.path)[.creationDate]) as? Date
            cfg["premierJour"] = todayString(min(made ?? Date(), Date()))
        }
        updateRecords()
        // Les paliers déjà passés ne sont pas annoncés
        for m in milestones() where m.reached { milestonesSaid.insert(m.id) }
        save()
    }

    // Nouveau jour : on repart de zéro (la journée d'avant reste dans l'historique)
    private func roll(_ now: Date) {
        let d = Companion.logicalDay(now)
        if d == day { return }
        if !day.isEmpty { history[day] = today }
        day = d
        today = [:]
        saidToday = []
        save()
    }

    // ---------- Compter ----------
    func add(_ key: String, _ v: Double = 1) {
        roll(Date())
        today[key, default: 0] += v
        totals[key, default: 0] += v
    }

    private func setMax(_ key: String, _ v: Double) {
        today[key] = max(today[key] ?? 0, v)
        totals[key] = max(totals[key] ?? 0, v)
    }

    // Toutes les secondes : le temps devant l'écran et par activité
    func tick(_ now: Date, active: Bool, cat: String?) {
        roll(now)
        let dt = lastTick.map { min(5, max(0, now.timeIntervalSince($0))) } ?? 0
        lastTick = now
        if active && dt > 0 {
            add("ecran", dt)
            if let c = cat { add("a_" + c, dt) }
            if today["arrivee"] == nil {
                let c = Calendar.current.dateComponents([.hour, .minute], from: now)
                today["arrivee"] = Double((c.hour ?? 0) * 3600 + (c.minute ?? 0) * 60)
            }
        }
        ticks += 1
        if ticks % 60 == 0 { save() }   // toutes les minutes
    }

    // Il a marché : des points à l'écran, convertis en vrais millimètres
    func walked(_ points: CGFloat, on screen: NSScreen?) {
        guard points > 0 else { return }
        add("trajetMM", Double(points / Stats.pointsPerMM(screen)))
    }

    private static var ppmmCache: [UInt32: CGFloat] = [:]
    static func pointsPerMM(_ scr: NSScreen?) -> CGFloat {
        guard let s = scr, let n = s.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber else { return 4 }
        if let v = ppmmCache[n.uint32Value] { return v }
        let mm = CGDisplayScreenSize(CGDirectDisplayID(n.uint32Value))
        let v = mm.width > 10 ? s.frame.width / mm.width : 4
        ppmmCache[n.uint32Value] = v
        return v
    }

    // L'outil que Claude vient d'utiliser
    func tool(_ prop: String?) {
        switch prop {
        case "loupe": add("lecture")
        case "marteau": add("modif")
        case "terminal": add("terminal")
        case "jumelles": add("web")
        default: add("autres")
        }
    }

    // Claude a fini : renvoie un petit mot à ajouter à sa bulle, s'il y a de quoi
    func claudeReplied(thought: Double?, remote: Bool = false) -> String? {
        let before = today["reflexionMax"] ?? 0
        add("reponses")
        if remote { add("reponses_vps") }
        var note: String?
        if let t = thought, t > 0 {
            add("reflexion", t)
            if remote { add("reflexion_vps", t) }
            setMax("reflexionMax", t)
            if t >= 60 && t > before && (today["reponses"] ?? 0) >= 3 { note = "Sa plus longue réflexion de la journée !" }
        }
        let n = Int(today["reponses"] ?? 0)
        if note == nil && [10, 25, 50, 75, 100, 150, 200].contains(n) { note = "C'est sa \(n)e réponse aujourd'hui." }
        save()
        return note
    }

    // ---------- Records ----------
    private func updateRecords() {
        for k in Stats.recordKeys {
            let v = today[k] ?? 0
            if v > 0 && v > (records[k]?.value ?? 0) { records[k] = (v, day) }
            for (d, h) in history where d != day {
                let hv = h[k] ?? 0
                if hv > (records[k]?.value ?? 0) { records[k] = (hv, d) }
            }
        }
    }

    // Le record avant aujourd'hui
    private func bestBefore(_ key: String) -> Double {
        history.filter { $0.key != day }.map { $0.value[key] ?? 0 }.max() ?? 0
    }

    // ---------- Ensemble ----------
    var firstDay: String { cfg["premierJour"] ?? day }

    var daysTogether: Int {
        guard let a = Stats.date(firstDay), let b = Stats.date(day) else { return 1 }
        return max(1, (Calendar.current.dateComponents([.day], from: a, to: b).day ?? 0) + 1)
    }

    // Jours d'affilée où tu es venu le voir (au moins 5 minutes ; aujourd'hui compte dès 5 minutes)
    var streak: Int {
        guard var d = Stats.date(day) else { return 0 }
        var n = (today["ecran"] ?? 0) >= 300 ? 1 : 0
        while true {
            d = d.addingTimeInterval(-86400)
            guard let h = history[todayString(d)], (h["ecran"] ?? 0) >= 300 else { break }
            n += 1
        }
        return n
    }

    var yesterday: [String: Double] {
        guard let d = Stats.date(day) else { return [:] }
        return history[todayString(d.addingTimeInterval(-86400))] ?? [:]
    }

    // Les 7 derniers jours, du plus ancien à aujourd'hui (les jours sans lui sont à zéro)
    func lastDays(_ n: Int) -> [(day: String, values: [String: Double])] {
        guard let d = Stats.date(day) else { return [] }
        return (0..<n).reversed().map { i in
            let k = todayString(d.addingTimeInterval(-Double(i) * 86400))
            return (k, k == day ? today : history[k] ?? [:])
        }
    }

    private static let parser: DateFormatter = {
        let f = DateFormatter()
        f.dateFormat = "yyyy-MM-dd"
        return f
    }()

    static func date(_ s: String) -> Date? {
        parser.date(from: s).map { $0.addingTimeInterval(12 * 3600) }   // midi, pour éviter les changements d'heure
    }

    // ---------- Mise en forme ----------
    static func dur(_ s: Double) -> String {
        if s < 60 { return s < 1 ? "0 min" : "\(Int(s)) s" }
        let m = Int(s / 60)
        if m < 60 { return "\(m) min" }
        return "\(m / 60) h" + (m % 60 > 0 ? String(format: " %02d", m % 60) : "")
    }

    static func num(_ v: Double) -> String {
        let f = NumberFormatter()
        f.numberStyle = .decimal
        f.locale = Locale(identifier: "fr_FR")
        f.maximumFractionDigits = 0
        return f.string(from: NSNumber(value: v.rounded())) ?? "\(Int(v))"
    }

    static func distance(_ mm: Double) -> String {
        if mm < 1000 { return "\(Int((mm / 10).rounded())) cm" }
        if mm < 1_000_000 {
            let m = mm / 1000
            return m < 10 ? String(format: "%.1f m", m).replacingOccurrences(of: ".", with: ",") : "\(Int(m.rounded())) m"
        }
        return String(format: "%.2f km", mm / 1_000_000).replacingOccurrences(of: ".", with: ",")
    }

    static func clock(_ s: Double) -> String {
        let m = Int(s / 60)
        return "\(m / 60) h " + String(format: "%02d", m % 60)
    }

    static func shortDate(_ s: String) -> String {
        guard let d = date(s) else { return s }
        let f = DateFormatter()
        f.locale = Locale(identifier: "fr_FR")
        f.dateFormat = "d MMM"
        return f.string(from: d)
    }

    static func plural(_ n: Double, _ one: String, _ many: String) -> String {
        "\(num(n)) \(n >= 2 ? many : one)"
    }

    // Ce que tu as le plus fait aujourd'hui
    func topActivity(_ values: [String: Double]) -> (cat: String, seconds: Double)? {
        var best: (cat: String, seconds: Double)?
        for c in Stats.activities {
            let v = values["a_" + c] ?? 0
            if v >= 60 && v > (best?.seconds ?? 0) { best = (c, v) }
        }
        return best
    }

    // ---------- Ce qu'il en dit ----------
    private var taquin: Bool { cfg["caractere"] == "taquin" }
    private func line(_ gentil: String, _ taquinText: String) -> String { taquin ? taquinText : gentil }

    private func once(_ key: String) -> Bool {
        if saidToday.contains(key) { return false }
        saidToday.insert(key)
        save()
        return true
    }

    struct Milestone { let id: String; let reached: Bool; let text: String }

    // Les paliers depuis le début (chacun annoncé une seule fois)
    private func milestones() -> [Milestone] {
        var out: [Milestone] = []
        func step(_ key: String, _ steps: [Double], _ value: Double, _ text: (Double) -> String) {
            for s in steps { out.append(Milestone(id: "\(key)-\(Int(s))", reached: value >= s, text: text(s))) }
        }
        let t = totals
        step("messages", [50, 100, 250, 500, 1000, 2500, 5000, 10000], t["messages"] ?? 0) { n in
            self.line("C'est ton \(Stats.num(n))e message à Claude depuis qu'on se connaît !", "\(Stats.num(n)) messages à Claude depuis qu'on se connaît. Et à moi ? Zéro.") }
        step("reponses", [50, 100, 250, 500, 1000, 2500, 5000, 10000], t["reponses"] ?? 0) { n in
            self.line("Claude t'a répondu \(Stats.num(n)) fois depuis qu'on se connaît !", "\(Stats.num(n)) réponses de Claude. Il bosse plus que toi.") }
        step("reflexion", [1, 5, 10, 25, 50, 100, 250].map { $0 * 3600 }, t["reflexion"] ?? 0) { s in
            self.line("Claude a réfléchi \(Int(s / 3600)) h pour toi en tout. Quel cerveau !", "\(Int(s / 3600)) h de réflexion de Claude pour toi. Tu lui dois un café.") }
        step("ecran", [10, 50, 100, 250, 500, 1000].map { $0 * 3600 }, t["ecran"] ?? 0) { s in
            self.line("On a passé \(Int(s / 3600)) h ensemble devant l'écran !", "\(Int(s / 3600)) h devant l'écran avec moi. Tu ne peux plus te passer de moi.") }
        step("eau", [10, 50, 100, 250, 500], t["eau"] ?? 0) { n in
            self.line("\(Stats.num(n)) verres d'eau depuis le début, bravo !", "\(Stats.num(n)) verres d'eau. Tu es un poisson, maintenant.") }
        step("lancers", [25, 100, 250, 1000], t["lancers"] ?? 0) { n in
            self.line("Tu m'as lancé \(Stats.num(n)) fois en tout. Wiii !", "\(Stats.num(n)) lancers en tout. J'ai le vertige à vie.") }
        step("trajetMM", [10_000, 100_000, 1_000_000, 10_000_000], t["trajetMM"] ?? 0) { mm in
            self.line("J'ai marché \(Stats.distance(mm)) sur ton écran depuis le début !", "\(Stats.distance(mm)) à pied sur ton écran. Mes petites jambes n'en peuvent plus.") }
        step("jours", [7, 30, 50, 100, 200, 365, 500, 730], Double(daysTogether)) { n in
            self.line("Ça fait \(Int(n)) jours qu'on est ensemble !", "\(Int(n)) jours ensemble. Tu ne te débarrasseras pas de moi.") }
        return out
    }

    // Toutes les 2 secondes, s'il peut parler : un palier, un record, le bilan du soir, ou une stat au hasard
    func remark(_ now: Date) -> Remark? {
        roll(now)
        guard now.timeIntervalSince(lastRemark) >= 600 else { return nil }

        if let m = milestones().first(where: { $0.reached && !milestonesSaid.contains($0.id) }) {
            milestonesSaid.insert(m.id)
            save()
            lastRemark = now
            return Remark(text: m.text, kind: .parle, seconds: 6)
        }

        // Records du jour (seulement contre un vrai record d'avant)
        let recs: [(String, Double, (Double) -> String)] = [
            ("messages", 15, { "Nouveau record : \(Stats.num($0)) messages à Claude en une journée !" }),
            ("reponses", 15, { "Nouveau record : Claude t'a répondu \(Stats.num($0)) fois aujourd'hui !" }),
            ("ecran", 3 * 3600, { "Nouveau record : \(Stats.dur($0)) devant l'écran aujourd'hui !" }),
            ("a_code", 3600, { "Nouveau record de code : \(Stats.dur($0)) aujourd'hui !" }),
            ("eau", 4, { "Record battu : \(Stats.num($0)) verres d'eau aujourd'hui !" }),
        ]
        for (k, minimum, text) in recs {
            let v = today[k] ?? 0, best = bestBefore(k)
            if best >= minimum && v > best && once("record-" + k) {
                lastRemark = now
                return Remark(text: text(v), kind: .parle, seconds: 6)
            }
        }

        // Le bilan du soir
        let hour = Calendar.current.component(.hour, from: now)
        if hour >= 19 && (today["ecran"] ?? 0) >= 2 * 3600 && once("bilan") {
            lastRemark = now
            return Remark(text: "Petit bilan du jour :\n" + summaryLines(today).prefix(4).joined(separator: "\n"), kind: .parle, seconds: 12)
        }

        // De temps en temps, une stat au hasard
        if now >= nextFact {
            nextFact = now.addingTimeInterval(Double.random(in: 45...75) * 60)
            if let f = randomFact() {
                lastRemark = now
                return Remark(text: f, kind: .parle, seconds: 6)
            }
        }
        return nil
    }

    // Les grandes lignes d'une journée (bilan du soir)
    func summaryLines(_ v: [String: Double]) -> [String] {
        let x = dayExtras(v)
        let msg = (v["reponses"] ?? 0) == 0 && (v["messages"] ?? 0) > 0 ? ["• \(Stats.plural(v["messages"]!, "message", "messages")) à Claude"] : []
        return x.top + msg + x.bottom
    }

    // Pour « Raconte-moi ma journée » : avant (l'écran) et après (Claude, l'eau, les pauses, les lancers) ce qu'il sait déjà
    func dayExtras(_ v: [String: Double]) -> (top: [String], bottom: [String]) {
        var top: [String] = [], bottom: [String] = []
        if let e = v["ecran"], e >= 60 { top.append("• \(Stats.dur(e)) devant l'écran") }
        if let r = v["reponses"], r > 0 {
            bottom.append("• Claude t'a répondu \(Stats.plural(r, "fois", "fois"))" + ((v["reflexion"] ?? 0) >= 60 ? " (\(Stats.dur(v["reflexion"]!)) de réflexion)" : ""))
        }
        let w = v["eau"] ?? 0
        bottom.append(w > 0 ? "• \(Stats.plural(w, "verre", "verres")) d'eau" : "• Aucun verre d'eau noté (clic droit quand tu bois)")
        if let p = v["pauses"], p > 0 { bottom.append("• \(Stats.plural(p, "pause", "pauses"))") }
        if let l = v["lancers"], l > 0 { bottom.append("• Tu m'as lancé \(Stats.plural(l, "fois", "fois"))") }
        return (top, bottom)
    }

    // Une stat au hasard parmi celles qui ont du sens maintenant
    func randomFact() -> String? { facts().randomElement() }

    func facts() -> [String] {
        let t = today
        var facts: [String] = []
        if let r = t["reflexion"], r >= 300 {
            facts.append(line("Claude a déjà réfléchi \(Stats.dur(r)) pour toi aujourd'hui.", "Claude a réfléchi \(Stats.dur(r)) pour toi aujourd'hui. Toi, un peu moins."))
        }
        if let m = t["messages"], m >= 5 {
            facts.append(line("Tu as envoyé \(Stats.num(m)) messages à Claude aujourd'hui.", "\(Stats.num(m)) messages à Claude aujourd'hui. Il ne s'ennuie pas, lui."))
        }
        if let e = t["ecran"], e >= 3600 {
            facts.append(line("Déjà \(Stats.dur(e)) devant l'écran aujourd'hui.", "\(Stats.dur(e)) d'écran aujourd'hui. Tes yeux ont envoyé une plainte."))
        }
        if let mm = t["trajetMM"], mm >= 500 {
            facts.append(line("J'ai marché \(Stats.distance(mm)) sur ton écran aujourd'hui !", "\(Stats.distance(mm)) à pied aujourd'hui. Et toi, tu as bougé ?"))
        }
        if let m = t["modif"], m >= 10 { facts.append("Claude a modifié des fichiers \(Stats.num(m)) fois aujourd'hui.") }
        if let c = t["terminal"], c >= 10 { facts.append("Claude a lancé \(Stats.num(c)) commandes dans le terminal aujourd'hui.") }
        if let x = t["reflexionMax"], x >= 120 { facts.append("La plus longue réflexion de Claude aujourd'hui : \(Stats.dur(x)).") }
        if let l = t["lancers"], l >= 3 { facts.append(line("Tu m'as lancé \(Stats.num(l)) fois aujourd'hui. Wiii !", "\(Stats.num(l)) lancers aujourd'hui. Je vais porter plainte.")) }
        if let f = t["fenetres"], f >= 5 { facts.append("Je me suis posé sur \(Stats.num(f)) fenêtres aujourd'hui.") }
        if let d = t["danse"], d >= 60 { facts.append(line("J'ai dansé \(Stats.dur(d)) aujourd'hui !", "\(Stats.dur(d)) de danse aujourd'hui. Je suis le roi de la piste.")) }
        if let n = t["titres"], n >= 5 { facts.append("\(Stats.num(n)) titres écoutés aujourd'hui. Quelle ambiance !") }
        let hour = Calendar.current.component(.hour, from: Date())
        let w = t["eau"] ?? 0
        if w == 0 && hour >= 11 { facts.append(line("Zéro verre d'eau noté aujourd'hui… tu y penses ?", "Zéro verre d'eau aujourd'hui. Tu es un cactus ?")) }
        else if w >= 1 { facts.append("\(Stats.plural(w, "verre", "verres")) d'eau aujourd'hui. Continue !") }
        if let top = topActivity(t), top.seconds >= 1800 {
            facts.append("Aujourd'hui, tu as surtout passé du temps à \(Companion.verb(top.cat)) : \(Stats.dur(top.seconds)).")
        }
        let y = yesterday
        if let e = t["ecran"], let ye = y["ecran"], ye >= 3600, e >= 3600, hour >= 15 {
            facts.append(e > ye ? "Tu as déjà passé plus de temps devant l'écran qu'hier (\(Stats.dur(ye)))." : "Hier, tu avais passé \(Stats.dur(ye)) devant l'écran. Aujourd'hui : \(Stats.dur(e)).")
        }
        if daysTogether >= 2 { facts.append("On se connaît depuis \(daysTogether) jours.") }
        let s = streak
        if s >= 3 { facts.append("\(s) jours d'affilée qu'on se voit !") }
        return facts
    }

    // Hier, en une ligne (pour le bonjour du matin)
    func yesterdayLine() -> String? {
        let y = yesterday
        guard let e = y["ecran"], e >= 1800 else { return nil }
        var parts = ["\(Stats.dur(e)) devant l'écran"]
        if let r = y["reponses"], r > 0 { parts.append("Claude t'a répondu \(Stats.plural(r, "fois", "fois"))") }
        if let w = y["eau"], w > 0 { parts.append(Stats.plural(w, "verre", "verres") + " d'eau") }
        return "Hier : " + parts.joined(separator: ", ") + "."
    }

    // ---------- Le texte de « PetitClaude --stats » ----------
    func report() -> String {
        var out = ["Aujourd'hui (\(day)) :"]
        for (k, v) in today.sorted(by: { $0.key < $1.key }) { out.append("  \(k) = \(Int(v.rounded()))") }
        out.append("Depuis le début (\(firstDay), \(daysTogether) jours, série de \(streak)) :")
        for (k, v) in totals.sorted(by: { $0.key < $1.key }) { out.append("  \(k) = \(Int(v.rounded()))") }
        out.append("Records :")
        for (k, r) in records.sorted(by: { $0.key < $1.key }) { out.append("  \(k) = \(Int(r.value.rounded())) le \(r.day)") }
        out.append("Historique : " + history.keys.sorted().joined(separator: ", "))
        out.append("Ce qu'il peut dire en ce moment :")
        for f in facts() { out.append("  « \(f) »") }
        out.append("Bonjour du matin : « \(yesterdayLine() ?? "(rien sur hier)") »")
        out.append("Bilan du soir :\n" + summaryLines(today).map { "  " + $0 }.joined(separator: "\n"))
        return out.joined(separator: "\n")
    }
}

// Le lien avec Brainless : le petit Claude lit ton emploi du temps, tes devoirs et ta routine,
// te prévient avant les cours, coche ta routine quand tu cliques, et note tes dépenses.
// Il parle à Brainless par son serveur local (prise Unix, messages JSON-RPC précédés de leur longueur).
import AppKit
import Darwin

enum Brainless {
    static let bundleID = "clearpath.Brainless"
    static var socketPath: String {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/Application Support/Brainless/brainless-ipc.sock").path
    }
    private static let queue = DispatchQueue(label: "fr.petitclaude.brainless")

    // Appel en arrière-plan, réponse sur le fil principal (nil si Brainless n'est pas joignable)
    static func call(_ method: String, _ params: [String: Any] = [:], done: @escaping @MainActor ([String: Any]?) -> Void) {
        let body = try? JSONSerialization.data(withJSONObject: ["jsonrpc": "2.0", "id": Int.random(in: 1...999_999),
                                                                "method": method, "params": params])
        queue.async {
            let result = body.flatMap { callSync(method, $0) }
            let box = UncheckedBox(result)
            DispatchQueue.main.async { MainActor.assumeIsolated { done(box.value) } }
        }
    }

    private struct UncheckedBox: @unchecked Sendable {
        let value: [String: Any]?
        init(_ v: [String: Any]?) { value = v }
    }

    // Appel direct et bloquant (pour la ligne de commande)
    static func request(_ method: String, _ params: [String: Any] = [:]) -> [String: Any]? {
        guard let body = try? JSONSerialization.data(withJSONObject: ["jsonrpc": "2.0", "id": 1, "method": method, "params": params]) else { return nil }
        return callSync(method, body)
    }

    private static func callSync(_ method: String, _ body: Data) -> [String: Any]? {
        let fd = socket(AF_UNIX, SOCK_STREAM, 0)
        guard fd >= 0 else { return nil }
        defer { close(fd) }
        var tv = timeval(tv_sec: 3, tv_usec: 0)
        setsockopt(fd, SOL_SOCKET, SO_RCVTIMEO, &tv, socklen_t(MemoryLayout<timeval>.size))
        setsockopt(fd, SOL_SOCKET, SO_SNDTIMEO, &tv, socklen_t(MemoryLayout<timeval>.size))
        var one: Int32 = 1
        setsockopt(fd, SOL_SOCKET, SO_NOSIGPIPE, &one, socklen_t(MemoryLayout<Int32>.size))

        var addr = sockaddr_un()
        addr.sun_family = sa_family_t(AF_UNIX)
        let path = Array(socketPath.utf8)
        guard path.count < MemoryLayout.size(ofValue: addr.sun_path) else { return nil }
        withUnsafeMutableBytes(of: &addr.sun_path) { $0.copyBytes(from: path) }
        let ok = withUnsafePointer(to: &addr) {
            $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { connect(fd, $0, socklen_t(MemoryLayout<sockaddr_un>.size)) }
        }
        guard ok == 0 else { return nil }

        var frame = Data([UInt8(body.count >> 24 & 0xff), UInt8(body.count >> 16 & 0xff), UInt8(body.count >> 8 & 0xff), UInt8(body.count & 0xff)])
        frame.append(body)
        guard writeAll(fd, frame), let hdr = readExact(fd, 4) else { return nil }
        let length = Int(hdr[0]) << 24 | Int(hdr[1]) << 16 | Int(hdr[2]) << 8 | Int(hdr[3])
        guard length > 0, length < 8_000_000, let data = readExact(fd, length),
              let obj = try? JSONSerialization.jsonObject(with: Data(data)) as? [String: Any] else { return nil }
        if let err = obj["error"] as? [String: Any] {
            Log.error("Brainless \(method) : \(err["message"] ?? err)")
            return nil
        }
        return obj["result"] as? [String: Any]
    }

    private static func writeAll(_ fd: Int32, _ data: Data) -> Bool {
        data.withUnsafeBytes { raw -> Bool in
            var sent = 0
            while sent < data.count {
                let n = write(fd, raw.baseAddress!.advanced(by: sent), data.count - sent)
                if n <= 0 { return false }
                sent += n
            }
            return true
        }
    }

    private static func readExact(_ fd: Int32, _ count: Int) -> [UInt8]? {
        var buf = [UInt8](repeating: 0, count: count)
        var got = 0
        while got < count {
            let n = buf.withUnsafeMutableBytes { read(fd, $0.baseAddress!.advanced(by: got), count - got) }
            if n <= 0 { return nil }
            got += n
        }
        return buf
    }
}

// Ce que le petit Claude fait avec Brainless
@MainActor
final class BrainlessBuddy {
    weak var pet: Pet?
    private let cfg = Settings.shared
    private(set) var schedule: [String: Any]?
    private(set) var routine: [String: Any]?
    private var lastFetch = Date.distantPast
    private(set) var reachable = false

    var on: Bool {
        get { cfg.bool("brainless", true) }
        set { cfg.setBool("brainless", newValue) }
    }

    init(pet: Pet) {
        self.pet = pet
        refresh()
    }

    // ---------- Données ----------
    func refresh(then: (() -> Void)? = nil) {
        lastFetch = Date()
        Brainless.call("get_today_schedule") { [weak self] s in
            self?.schedule = s
            Brainless.call("list_routine") { [weak self] r in
                self?.routine = r
                self?.reachable = s != nil || r != nil
                then?()
            }
        }
    }

    private var sessions: [[String: Any]] {
        guard let s = schedule, (s["date"] as? String) == todayString() else { return [] }
        return s["sessions"] as? [[String: Any]] ?? []
    }

    private func assignments(_ key: String) -> [[String: Any]] {
        guard let s = schedule, (s["date"] as? String) == todayString() else { return [] }
        return s[key] as? [[String: Any]] ?? []
    }

    // « 9h », « 13h30 » ou « 11:00 » → heure et minutes
    private static func clock(_ text: String) -> (Int, Int)? {
        let digits = text.split(whereSeparator: { !$0.isNumber }).map { Int($0) ?? 0 }
        guard let h = digits.first, h < 24 else { return nil }
        return (h, digits.count > 1 ? digits[1] : 0)
    }

    private static func date(_ day: String, _ hm: (Int, Int)) -> Date? {
        let f = DateFormatter()
        f.dateFormat = "yyyy-MM-dd"
        guard let d = f.date(from: day) else { return nil }
        return Calendar.current.date(bySettingHour: hm.0, minute: hm.1, second: 0, of: d)
    }

    // Ce qu'il a déjà dit aujourd'hui (pour ne rien répéter).
    // Une phrase par ligne : les clés contiennent des « | », on ne s'en sert donc pas pour les séparer.
    private func once(_ key: String) -> Bool {
        let today = todayString()
        var said = cfg["brainlessJour"] == today ? Set((cfg["brainlessDit"] ?? "").split(separator: "\n").map(String.init)) : []
        if said.contains(key) { return false }
        said.insert(key)
        cfg.set(["brainlessJour": today, "brainlessDit": said.sorted().joined(separator: "\n")])
        return true
    }

    // ---------- Toutes les secondes ----------
    func tick(_ now: Date) {
        guard on else { return }
        if now.timeIntervalSince(lastFetch) > 60 { refresh() }
        guard let pet = pet, pet.awaySince == nil, now >= pet.silenceUntil, pet.bubble == nil, pet.onFloor else { return }
        if classSoon(now, pet) { return }
        if routineNow(now, pet) { return }
        homework(now, pet)
    }

    // 10 minutes avant un cours
    private func classSoon(_ now: Date, _ pet: Pet) -> Bool {
        for s in sessions {
            guard let start = (s["start"] as? String).flatMap(BrainlessBuddy.clock),
                  let at = BrainlessBuddy.date(todayString(), start) else { continue }
            let left = at.timeIntervalSince(now)
            guard left > 0 && left <= 600 else { continue }
            let course = s["course"] as? String ?? "Cours"
            guard once("cours|\(s["start"] ?? "")|\(course)") else { continue }
            let room = (s["room"] as? String).map { "\n\($0)" } ?? ""
            pet.notice("Cours dans \(max(1, Int((left / 60).rounded(.up)))) min : \(course)\(room)", 20, hint: nil, onClick: nil)
            return true
        }
        return false
    }

    // À l'heure d'un élément de ta routine
    private func routineNow(_ now: Date, _ pet: Pet) -> Bool {
        guard let r = routine, let day = r["date"] as? String, let items = r["items"] as? [[String: Any]] else { return false }
        for it in items {
            guard (it["scheduled"] as? Bool) == true, (it["done"] as? Bool) != true,
                  let id = it["id"] as? String, let time = it["time"] as? String,
                  let hm = BrainlessBuddy.clock(time), var due = BrainlessBuddy.date(day, hm) else { continue }
            if hm.0 < 5 { due = due.addingTimeInterval(86400) } // la journée de routine va de 5 h à 5 h
            let late = now.timeIntervalSince(due)
            guard late >= 0 && late < 20 * 60, once("routine|\(day)|\(id)") else { continue }
            let title = it["title"] as? String ?? "Routine"
            pet.comeDown()
            pet.say(routineLine(title, time), 25, hint: "Clique quand c'est fait (je coche dans Brainless)") { [weak self] in
                self?.check(id: id, day: day, title: title)
            }
            return true
        }
        return false
    }

    private func routineLine(_ title: String, _ time: String) -> String {
        let t = title.lowercased()
        let taquin = pet?.buddy.taquin ?? false
        if t.contains("repas") { return taquin ? "\(title) ! Ventre vide, bugs garantis." : "C'est l'heure de manger : \(title) !" }
        if t.contains("coucher") { return taquin ? "Au lit ! Même les petits Claude dorment." : "Il est \(time) : au lit, bonne nuit !" }
        if t.contains("lever") { return "Debout ! C'est l'heure du lever." }
        if t.contains("salle") || t.contains("calisth") || t.contains("sport") {
            return taquin ? "\(title) ! Allez, je compte les pompes." : "C'est l'heure : \(title). Je t'encourage !"
        }
        if t.contains("taf") || t.contains("travail") { return "C'est l'heure : \(title). On s'y met ?" }
        if t.contains("jeu") { return "C'est l'heure : \(title) ! Amuse-toi bien." }
        return "C'est l'heure : \(title) !"
    }

    func check(id: String, day: String, title: String) {
        Brainless.call("check_routine", ["item_id": id, "date": day, "done": true]) { [weak self] r in
            guard let pet = self?.pet else { return }
            if let r = r {
                let streak = r["streak"] as? Int ?? 0
                pet.say("« \(title) » coché dans Brainless !" + (streak > 1 ? " Série : \(streak) jours." : ""), 4)
                pet.setState(.cheer, 30)
            } else {
                pet.say("Je n'ai pas réussi à cocher dans Brainless. Il est ouvert ?", 5, kind: .pense)
            }
            self?.refresh()
        }
    }

    // Une fois par jour : les devoirs à rendre
    private func homework(_ now: Date, _ pet: Pet) {
        guard Calendar.current.component(.hour, from: now) >= 8 else { return }
        let today = assignments("assignments_due_today"), late = assignments("assignments_overdue")
        guard !today.isEmpty || !late.isEmpty, once("devoirs") else { return }
        pet.say(homeworkText(today: today, late: late), 10, kind: .pense)
    }

    private func homeworkText(today: [[String: Any]], late: [[String: Any]]) -> String {
        func names(_ a: [[String: Any]]) -> String {
            a.prefix(3).map { "\($0["title"] as? String ?? "?") (\(($0["course"] as? String ?? "").replacingOccurrences(of: #"^UE\d+ - "#, with: "", options: .regularExpression)))" }
                .joined(separator: ", ")
        }
        var parts = [String]()
        if !today.isEmpty { parts.append("À rendre aujourd'hui : \(names(today)).") }
        if !late.isEmpty {
            let n = late.count
            parts.append((pet?.buddy.taquin ?? false)
                ? "\(n) devoir\(n > 1 ? "s" : "") en retard… je dis ça, je dis rien : \(names(late))."
                : "\(n) devoir\(n > 1 ? "s" : "") en retard : \(names(late)). On s'y met ?")
        }
        return parts.joined(separator: "\n")
    }

    // Une ligne pour le bonjour du matin
    func greetingLine() -> String? {
        guard on else { return nil }
        let s = sessions
        guard let first = s.first?["start"] as? String else { return nil }
        return "Aujourd'hui : \(s.count) cours, le premier à \(first)."
    }

    // ---------- Menu ----------
    func showDay() {
        refresh { [weak self] in
            guard let self = self, let pet = self.pet else { return }
            guard self.reachable, let s = self.schedule else { return self.unreachable() }
            let weekday = s["weekday"] as? String ?? "Aujourd'hui"
            var lines = [String]()
            if self.sessions.isEmpty { lines.append("Pas de cours aujourd'hui !") }
            for c in self.sessions {
                lines.append("• \(c["start"] as? String ?? "?")–\(c["end"] as? String ?? "?") \(c["course"] as? String ?? "")")
            }
            let hw = self.homeworkText(today: self.assignments("assignments_due_today"), late: self.assignments("assignments_overdue"))
            if !hw.isEmpty { lines.append(hw) }
            let week = self.assignments("assignments_due_this_week")
            if !week.isEmpty { lines.append("Cette semaine : \(week.count) devoir\(week.count > 1 ? "s" : "") à rendre.") }
            pet.comeDown()
            pet.say("\(weekday) :\n" + lines.joined(separator: "\n"), 15)
        }
    }

    func showRoutine() {
        refresh { [weak self] in
            guard let self = self, let pet = self.pet else { return }
            guard self.reachable, let r = self.routine, let day = r["date"] as? String,
                  let items = r["items"] as? [[String: Any]] else { return self.unreachable() }
            let todo = items.filter { ($0["scheduled"] as? Bool) == true && ($0["done"] as? Bool) != true }
            pet.comeDown()
            if todo.isEmpty { pet.say("Toute ta routine du jour est faite. Bravo !", 5); pet.setState(.cheer, 30); return }
            let list = todo.prefix(6).map { "• \($0["time"] as? String ?? "") \($0["title"] as? String ?? "")" }.joined(separator: "\n")
            let current = todo.first { ($0["now"] as? String) == "current" }
            if let c = current, let id = c["id"] as? String, let title = c["title"] as? String {
                pet.say("Encore aujourd'hui :\n" + list, 15, hint: "Clique pour cocher « \(title) »") { [weak self] in
                    self?.check(id: id, day: day, title: title)
                }
            } else {
                pet.say("Encore aujourd'hui :\n" + list, 15)
            }
        }
    }

    func addExpense() {
        NSApp.activate(ignoringOtherApps: true)
        let a = NSAlert()
        a.messageText = "Ajouter une dépense dans Brainless"
        a.informativeText = "Le montant et ce que c'est, par exemple « 42,90 courses leclerc »."
        let field = NSTextField(frame: NSRect(x: 0, y: 0, width: 260, height: 24))
        field.placeholderString = "42,90 courses leclerc"
        a.accessoryView = field
        a.addButton(withTitle: "Ajouter")
        a.addButton(withTitle: "Annuler")
        a.window.initialFirstResponder = field
        guard a.runModal() == .alertFirstButtonReturn else { return }
        guard let (amount, label) = BrainlessBuddy.parseExpense(field.stringValue) else {
            pet?.say("Je n'ai pas trouvé de montant. Essaie « 42,90 courses ».", 5, kind: .pense)
            return
        }
        Brainless.call("add_budget_entry", ["label": label, "amount": amount, "kind": "expense"]) { [weak self] r in
            guard let pet = self?.pet else { return }
            if r != nil {
                let f = NumberFormatter()
                f.locale = Locale(identifier: "fr_FR"); f.numberStyle = .decimal
                f.minimumFractionDigits = 2; f.maximumFractionDigits = 2
                pet.say("Noté dans Brainless : \(f.string(from: NSNumber(value: amount)) ?? "\(amount)") € · \(label)", 4)
            } else {
                self?.unreachable()
            }
        }
    }

    // « 42,90 courses leclerc » ou « courses 12.5 » → (42.9, "courses leclerc")
    nonisolated static func parseExpense(_ text: String) -> (Double, String)? {
        let t = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let r = t.range(of: #"\d+(?:[.,]\d{1,2})?"#, options: .regularExpression),
              let amount = Double(t[r].replacingOccurrences(of: ",", with: ".")), amount > 0 else { return nil }
        var label = t.replacingCharacters(in: r, with: "")
            .replacingOccurrences(of: #"(?i)€|\beuros?\b|\beur\b"#, with: "", options: .regularExpression)
            .replacingOccurrences(of: #"\s+"#, with: " ", options: .regularExpression)
            .trimmingCharacters(in: .whitespacesAndNewlines)
        if label.isEmpty { label = "Dépense" }
        return (amount, label)
    }

    private func unreachable() {
        pet?.say("Je n'arrive pas à joindre Brainless. Il est ouvert ?", 6, hint: "Clique pour l'ouvrir", kind: .pense) { [weak self] in
            self?.pet?.activateApp(Brainless.bundleID)
        }
    }
}

// Les visites entre petits Claude, au même format que la version Windows (VISITES.md, sur la branche main) :
// ton petit Claude va voir celui d'un ami, lui apporte un trésor ou un petit mot, et reçoit sa visite.
// La boîte aux lettres est la branche « visites » du dépôt GitHub, copiée dans
// ~/Library/Application Support/PetitClaude/visites et synchronisée toutes les 2 minutes, en arrière-plan,
// seulement quand tu es devant ton Mac.
//   presence/<id>.json          : qui est là (prénom, skin, système, dernière fois vu)
//   boites/<id>/<date>-<de>-….json : le courrier pour <id> (une visite, un trésor, un petit mot)
//   salon.json                  : le salon du direct (Direct.swift), pour les messages instantanés
import AppKit
import CryptoKit

struct Friend {
    let id: String, nom: String, skin: String, os: String
    let vu: Date?
    var direct = false   // il écoute le direct (messages instantanés)
    var occupe = false   // plein écran, vidéo ou mode streaming
    var fonctions: [String] = []   // ce que sa version comprend : emotes, pfc, statut
    func can(_ f: String) -> Bool { fonctions.contains(f) }
    var online: Bool { vu.map { Date().timeIntervalSince($0) < 8 * 60 } ?? false }   // vu il y a moins de 8 minutes
    var name: String { nom.trimmingCharacters(in: .whitespaces).isEmpty ? "ton ami" : nom }
}

struct VisitLetter {
    let file: String
    let de: String, deNom: String, deSkin: String, type: String
    let texte: String?, tresor: String?
    var who: String { deNom.trimmingCharacters(in: .whitespaces).isEmpty ? "ton ami" : deNom }
}

// Les trésors (les mêmes que sur Windows)
enum Treasure {
    static let kinds = ["pièce", "gemme", "étoile", "clé", "trèfle"]
    static func withArticle(_ k: String) -> String { (k == "trèfle" ? "un " : "une ") + k }
    static func pronoun(_ k: String) -> String { k == "trèfle" ? "le" : "la" }
}

// ---------- La boîte aux lettres (tout se passe sur sa propre file, jamais sur celle de l'interface) ----------
final class VisitBox: @unchecked Sendable {
    static let shared = VisitBox()
    struct Me { let id: String, nom: String, skin: String; var busy = false }
    // Ce que cette version comprend en plus des visites (annoncé dans la présence)
    static let functions = ["emotes", "pfc", "statut"]
    static let specialTypes: Set<String> = ["emote", "pfc", "statut"]
    struct Salon { let topic: String, key: String }

    private let queue = DispatchQueue(label: "fr.petitclaude.visites")
    private var outbox: [(to: String, letter: [String: Any])] = []
    private var seen: [String] = []          // les lettres déjà lues (au cas où leur suppression n'a pas pu partir)
    private(set) var lastError: String?
    private(set) var salon: Salon?           // le salon du direct (salon.json)

    // Pour les essais : un autre dépôt, un autre dossier
    let dir: URL = {
        if let d = ProcessInfo.processInfo.environment["PETITCLAUDE_VISITES_DOSSIER"], !d.isEmpty { return URL(fileURLWithPath: d) }
        return Paths.dir.appendingPathComponent("visites", isDirectory: true)
    }()
    private var seenFile: URL { dir.deletingLastPathComponent().appendingPathComponent(dir.lastPathComponent + "-lues.txt") }

    // L'adresse du dépôt : celle du dossier du projet, notée dans l'appli par build.sh
    var remote: String? {
        if let r = ProcessInfo.processInfo.environment["PETITCLAUDE_VISITES_REMOTE"], !r.isEmpty { return r }
        return (Bundle.main.object(forInfoDictionaryKey: "PetitClaudeDepot") as? String).flatMap { $0.isEmpty ? nil : $0 }
    }

    private init() {
        seen = (try? String(contentsOf: seenFile, encoding: .utf8))?.split(separator: "\n").map(String.init) ?? []
    }

    // L'identifiant de ce Mac : 10 caractères hexadécimaux, toujours les mêmes (comme sur Windows)
    static func makeId() -> String {
        let machine = Host.current().localizedName ?? ProcessInfo.processInfo.hostName
        let digest = Insecure.SHA1.hash(data: Data("\(machine)|\(NSUserName())|petit-claude".utf8))
        return String(digest.map { String(format: "%02x", $0) }.joined().prefix(10))
    }

    // ---------- git ----------
    @discardableResult
    private func git(_ args: [String]) -> (ok: Bool, out: String) {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/git")
        p.arguments = args
        p.currentDirectoryURL = dir
        var env = ProcessInfo.processInfo.environment
        env["GIT_TERMINAL_PROMPT"] = "0"   // jamais de demande de mot de passe en arrière-plan
        p.environment = env
        let pipe = Pipe()
        p.standardOutput = pipe
        p.standardError = pipe
        p.standardInput = FileHandle.nullDevice
        do { try p.run() } catch { return (false, error.localizedDescription) }
        let kill = DispatchWorkItem { if p.isRunning { p.terminate() } }
        DispatchQueue.global().asyncAfter(deadline: .now() + 60, execute: kill)
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        p.waitUntilExit()
        kill.cancel()
        return (p.terminationStatus == 0, String(decoding: data, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines))
    }

    private func ensureRepo() -> Bool {
        if FileManager.default.fileExists(atPath: dir.appendingPathComponent(".git").path) { return true }
        guard let remote = remote else {
            lastError = "Pas de dépôt GitHub : recompile l'appli avec build.sh depuis le dossier du projet."
            return false
        }
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        git(["init", "-q"])
        git(["config", "user.name", "Petit Claude"])
        git(["config", "user.email", "petit-claude@users.noreply.github.com"])
        git(["config", "core.autocrlf", "false"])
        git(["remote", "add", "origin", remote])
        if git(["fetch", "-q", "origin", "visites"]).ok { return git(["checkout", "-q", "-b", "visites", "origin/visites"]).ok }
        // Première fois : on crée la boîte aux lettres
        git(["checkout", "-q", "--orphan", "visites"])
        let readme = "# La boîte aux lettres des petits Claude\n\nIci, les petits Claude se donnent rendez-vous. Voir VISITES.md sur la branche main.\n"
        try? readme.write(to: dir.appendingPathComponent("README.md"), atomically: true, encoding: .utf8)
        git(["add", "-A"])
        git(["commit", "-q", "-m", "Boîte aux lettres des petits Claude"])
        return git(["push", "-q", "-u", "origin", "visites"]).ok
    }

    // ---------- Les dates (UTC, ISO 8601) ----------
    static func stamp(_ d: Date = Date()) -> String {
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return f.string(from: d)
    }

    // Windows écrit 7 chiffres après la virgule : on ne garde que les secondes
    static func parse(_ s: String?) -> Date? {
        guard let s = s, s.count >= 19 else { return nil }
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime]
        if s.hasSuffix("Z") || s.count == 19 { return f.date(from: String(s.prefix(19)) + "Z") }
        return f.date(from: s) ?? f.date(from: String(s.prefix(19)) + "Z")
    }

    private func json(_ obj: [String: Any]) -> Data? {
        try? JSONSerialization.data(withJSONObject: obj, options: [.sortedKeys, .withoutEscapingSlashes])
    }

    // ---------- Envoyer, synchroniser ----------
    static func letter(from me: Me, type: String, texte: String? = nil, tresor: String? = nil) -> [String: Any] {
        ["de": me.id, "deNom": me.nom, "deSkin": me.skin, "type": type,
         "texte": texte ?? NSNull(), "tresor": tresor ?? NSNull(), "date": VisitBox.stamp()]
    }

    func send(to: String, from me: Me, type: String, texte: String? = nil, tresor: String? = nil) {
        enqueue(to: to, letter: VisitBox.letter(from: me, type: type, texte: texte, tresor: tresor))
    }

    // Une lettre qui partira à la prochaine synchronisation
    func enqueue(to: String, letter: [String: Any]) {
        queue.async { self.outbox.append((to, letter)) }
    }

    // Une synchronisation complète, en arrière-plan ; done est appelé sur le fil de l'interface
    func sync(_ me: Me, done: @escaping @MainActor ([VisitLetter], [Friend], String?, Salon?) -> Void) {
        queue.async {
            let got = self.syncNow(me)
            let friends = self.friends(me)
            let error = self.lastError, salon = self.salon
            DispatchQueue.main.async { MainActor.assumeIsolated { done(got, friends, error, salon) } }
        }
    }

    // La même chose, tout de suite (pour « PetitClaude --visites »)
    func syncBlocking(_ me: Me) -> ([VisitLetter], [Friend], String?) {
        queue.sync { (syncNow(me), friends(me), lastError) }
    }

    // Le salon tel qu'il est dans la copie locale (sans synchroniser)
    func localSalon() -> Salon? {
        guard let d = try? Data(contentsOf: dir.appendingPathComponent("salon.json")),
              let o = try? JSONSerialization.jsonObject(with: d) as? [String: Any],
              let t = o["salon"] as? String, let k = o["cle"] as? String, !t.isEmpty, !k.isEmpty else { return nil }
        return Salon(topic: t, key: k)
    }

    private static func randomBytes(_ n: Int) -> Data {
        var d = Data(count: n)
        _ = d.withUnsafeMutableBytes { SecRandomCopyBytes(kSecRandomDefault, n, $0.baseAddress!) }
        return d
    }

    private func syncNow(_ me: Me) -> [VisitLetter] {
        lastError = nil
        guard ensureRepo() else { return [] }
        if git(["fetch", "-q", "origin", "visites"]).ok { git(["reset", "-q", "--hard", "origin/visites"]) }
        else { lastError = "Boîte aux lettres injoignable (réseau, ou git demande un mot de passe)." }
        let fm = FileManager.default

        // Le salon du direct : un nom secret et une clé, créés par le premier petit Claude qui passe
        let salonFile = dir.appendingPathComponent("salon.json")
        if !fm.fileExists(atPath: salonFile.path) {
            let t = VisitBox.randomBytes(12).map { String(format: "%02x", $0) }.joined()
            if let d = json(["relais": LiveLink.server, "salon": "petitclaude-" + t, "cle": VisitBox.randomBytes(32).base64EncodedString()]) {
                try? d.write(to: salonFile)
            }
        }
        salon = localSalon()

        // Je suis là
        let presence = dir.appendingPathComponent("presence", isDirectory: true)
        try? fm.createDirectory(at: presence, withIntermediateDirectories: true)
        if let d = json(["id": me.id, "nom": me.nom, "skin": me.skin, "os": "mac", "direct": salon != nil,
                         "occupe": me.busy, "fonctions": VisitBox.functions, "vu": VisitBox.stamp()]) {
            try? d.write(to: presence.appendingPathComponent(me.id + ".json"))
        }

        // Mon courrier (chaque lettre n'est montrée qu'une fois, même si sa suppression n'a pas pu partir)
        var got: [VisitLetter] = []
        let box = dir.appendingPathComponent("boites/\(me.id)", isDirectory: true)
        let files = ((try? fm.contentsOfDirectory(atPath: box.path)) ?? []).filter { $0.hasSuffix(".json") }.sorted()
        for name in files {
            let url = box.appendingPathComponent(name)
            if !seen.contains(name), let d = try? Data(contentsOf: url),
               let o = try? JSONSerialization.jsonObject(with: d) as? [String: Any], let type = o["type"] as? String {
                got.append(VisitLetter(file: name, de: o["de"] as? String ?? "", deNom: o["deNom"] as? String ?? "",
                                       deSkin: o["deSkin"] as? String ?? "classique", type: type,
                                       texte: (o["texte"] as? String).map { String($0.prefix(300)) }, tresor: o["tresor"] as? String))
                seen.append(name)
            }
            try? fm.removeItem(at: url)
        }
        if !got.isEmpty {
            seen = Array(seen.suffix(300))
            try? seen.joined(separator: "\n").write(to: seenFile, atomically: true, encoding: .utf8)
        }

        // Le courrier que j'envoie (un nom unique par lettre)
        let send = outbox
        outbox.removeAll()
        let f = DateFormatter()
        f.dateFormat = "yyyyMMddHHmmssSSS"
        f.timeZone = TimeZone(identifier: "UTC")
        for (to, letter) in send where to.range(of: #"^[0-9a-z]{1,40}$"#, options: .regularExpression) != nil {
            let folder = dir.appendingPathComponent("boites/\(to)", isDirectory: true)
            try? fm.createDirectory(at: folder, withIntermediateDirectories: true)
            let rnd = String(UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased().prefix(6))
            if let d = json(letter) { try? d.write(to: folder.appendingPathComponent("\(f.string(from: Date()))-\(me.id)-\(rnd).json")) }
        }

        git(["add", "-A"])
        if !git(["diff", "--cached", "--quiet"]).ok {
            git(["commit", "-q", "-m", (send.isEmpty ? "Présence de " : "Courrier de ") + me.id])
            if !git(["push", "-q", "origin", "HEAD:visites"]).ok {
                // Quelqu'un a écrit en même temps : on se remet à jour et on réessaie
                if !git(["pull", "-q", "--rebase", "origin", "visites"]).ok {
                    git(["rebase", "--abort"])
                    git(["reset", "-q", "--hard", "origin/visites"])
                }
                if !git(["push", "-q", "origin", "HEAD:visites"]).ok {
                    outbox.insert(contentsOf: send, at: 0)   // il réessaiera à la prochaine synchronisation
                    lastError = "Envoi impossible pour l'instant."
                }
            }
        }
        return got
    }

    // Qui d'autre est là
    func friends(_ me: Me) -> [Friend] {
        let presence = dir.appendingPathComponent("presence", isDirectory: true)
        let files = ((try? FileManager.default.contentsOfDirectory(atPath: presence.path)) ?? []).filter { $0.hasSuffix(".json") }
        return files.compactMap { name in
            guard let d = try? Data(contentsOf: presence.appendingPathComponent(name)),
                  let o = try? JSONSerialization.jsonObject(with: d) as? [String: Any],
                  let id = o["id"] as? String, id != me.id else { return nil }
            return Friend(id: id, nom: o["nom"] as? String ?? "", skin: o["skin"] as? String ?? "classique",
                          os: o["os"] as? String ?? "", vu: VisitBox.parse(o["vu"] as? String), direct: o["direct"] as? Bool ?? false,
                          occupe: o["occupe"] as? Bool ?? false, fonctions: o["fonctions"] as? [String] ?? [])
        }
    }
}


// ---------- Le petit Claude d'un ami, venu en visite au-dessus de ton Dock ----------
// Il reste environ 30 secondes (plus si on se parle). Un clic le fait sautiller ; un clic droit : lui répondre,
// lui offrir un trésor, lui dire au revoir ou le mettre dehors.
@MainActor
final class VisitorWindow: NSObject {
    private let panel: NSPanel
    private let view: VisitorView
    private let puppet: Pet          // un petit Claude « marionnette », seulement pour le dessin
    private weak var host: Pet?
    private var x: CGFloat, y: CGFloat, vy: CGFloat = 0
    private var phase = 0            // 0 : il arrive, 1 : ils jouent, 2 : il repart
    private var ticks = 0
    private var timer: Timer?
    private(set) var kicked = false  // on l'a mis dehors : il repart en courant
    var onArrived: (() -> Void)?
    var onLeft: (() -> Void)?
    var onRightClick: ((NSEvent, NSView) -> Void)?
    let emote: String?               // coucou, coeur, rire, danse : il surgit dans le coin, fait le geste, et repart

    init(host: Pet, skinId: String, name: String, emote: String? = nil) {
        self.host = host
        self.emote = emote
        puppet = Pet(apercu: ())
        puppet.skin = Skin.named(skinId)
        puppet.dir = -1
        view = VisitorView(puppet: puppet, name: name, extraTop: emote == nil ? 0 : 2 * puppet.S)
        view.emote = emote
        panel = NSPanel(contentRect: NSRect(origin: .zero, size: view.frame.size),
                        styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        if emote != nil {
            // Il surgit tout de suite dans le coin en bas à droite (son prénom et ses notes restent dans l'écran)
            x = min(host.area.maxX - (puppet.side + 13) * puppet.S,
                    host.area.maxX - 6 - view.frame.width / 2 - (puppet.side + 5.5) * puppet.S)
            phase = 1
        } else {
            x = host.area.maxX - puppet.side * puppet.S + 4     // juste derrière le bord droit
        }
        y = host.area.minY
        super.init()
        view.clicked = { [weak self] in self?.bounce() }
        view.rightClicked = { [weak self] e in
            guard let s = self else { return }
            s.onRightClick?(e, s.view)
        }
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.level = .floating
        panel.collectionBehavior = host.baseBehavior
        panel.ignoresMouseEvents = true
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.contentView = view
        place()
        panel.orderFrontRegardless()
        let t = Timer(timeInterval: 0.03, repeats: true) { [weak self] _ in MainActor.assumeIsolated { self?.step() } }
        RunLoop.main.add(t, forMode: .common)
        timer = t
    }

    func goHome() { if phase < 2 { phase = 2; puppet.dir = 1 } }

    // Dehors ! Il repart en courant
    func kick() {
        kicked = true
        goHome()
    }

    // On se parle : il reste encore un peu
    func stay() { if phase == 1 { ticks = 0 } }

    // Un clic : il sautille
    func bounce() {
        if vy == 0 && phase < 2 { vy = 2.4 * puppet.S; puppet.squash = -0.6 }
        stay()
    }

    func close() {
        timer?.invalidate()
        timer = nil
        panel.orderOut(nil)
    }

    // À côté de ton petit Claude (à sa droite s'il y a la place)
    private func goal(_ h: Pet) -> CGFloat {
        let right = h.x + h.W * 0.8
        return right <= h.wallMaxX ? right : h.x - h.W * 0.8
    }

    private func step() {
        guard let h = host else { close(); return }
        ticks += 1
        puppet.frame += 1
        if puppet.blink > 0 { puppet.blink -= 1 } else if Int.random(in: 0..<160) == 0 { puppet.blink = 5 }
        if puppet.squash != 0 { puppet.squash *= 0.82; if abs(puppet.squash) < 0.03 { puppet.squash = 0 } }
        let ground = h.area.minY
        if vy != 0 || y > ground {
            vy -= h.gravity
            y += vy
            if y <= ground { y = ground; vy = 0; puppet.squash = 0.4 }
        }
        switch phase {
        case 0:   // il arrive en marchant par la droite
            let g = goal(h)
            puppet.st = .walk
            puppet.dir = g < x ? -1 : 1
            x += puppet.dir * 2
            puppet.moveClock += 1
            if abs(x - g) <= 2 { x = g; phase = 1; ticks = 0; puppet.st = .idle; onArrived?() }
        case 1 where emote != nil:   // le geste, 3 à 4 secondes, puis il file
            puppet.dir = -1
            switch emote {
            case "coucou":
                puppet.st = .wave
                if ticks == 5 { vy = 1.8 * puppet.S; puppet.squash = -0.6 }
            case "danse":
                puppet.st = .dance
                if ticks % 16 == 0 && vy == 0 { vy = 1.6 * puppet.S }
            case "rire":
                puppet.st = .cheer
            default:
                puppet.st = vy != 0 ? .jump : .idle
            }
            puppet.hover = emote == "coeur" || emote == "rire"   // les yeux plissés de joie
            if ticks > 120 { puppet.hover = false; kick() }
        case 1:   // ils sautillent ensemble, environ 30 secondes (plus si on se parle)
            puppet.st = vy != 0 ? .jump : .idle
            if ticks % 70 == 20 && vy == 0 { vy = 2.2 * puppet.S; puppet.squash = -0.6 }
            if ticks > 1000 { goHome() }
        default:  // il repart par la droite (en courant, si on l'a mis dehors)
            puppet.st = .walk
            x += kicked ? 5 : 2
            puppet.moveClock += kicked ? 2.5 : 1
            if x + puppet.side * puppet.S > h.screenFull.maxX + 4 { close(); onLeft?(); return }
        }
        // Quand le tien se cache (vidéo, mode streaming), il se fait discret aussi
        let a: CGFloat = h.hiding ? 0 : 1
        if panel.alphaValue != a { panel.alphaValue = a }
        place()
        // Les clics passent à travers sa fenêtre, sauf sur lui
        let o = panel.frame.origin
        let body = NSRect(x: o.x + view.offsetX + puppet.side * puppet.S, y: o.y, width: 11 * puppet.S, height: (8 - puppet.skin.topRow) * puppet.S)
        let over = a > 0 && phase < 2 && body.contains(NSEvent.mouseLocation)
        if panel.ignoresMouseEvents == over { panel.ignoresMouseEvents = !over }
        view.needsDisplay = true
    }

    private func place() {
        let o = NSPoint(x: round(x - view.offsetX), y: round(y))
        if panel.frame.origin != o { panel.setFrameOrigin(o) }
    }
}

// Son dessin : le prénom au-dessus de sa tête, puis le petit Claude avec son skin
@MainActor
final class VisitorView: NSView {
    let puppet: Pet
    let name: String
    let offsetX: CGFloat                 // le petit Claude est centré dans une fenêtre assez large pour le prénom
    let extraTop: CGFloat                // de la place au-dessus (les cœurs qui montent)
    var emote: String?
    private static let labelH: CGFloat = 16
    private static let font = NSFont.boldSystemFont(ofSize: 11)
    private static let heart = CGColor(srgbRed: 0.886, green: 0.294, blue: 0.29, alpha: 1)
    var clicked: (() -> Void)?
    var rightClicked: ((NSEvent) -> Void)?
    override var isFlipped: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseUp(with event: NSEvent) { clicked?() }
    override func rightMouseDown(with event: NSEvent) { rightClicked?(event) }

    init(puppet: Pet, name: String, extraTop: CGFloat = 0) {
        self.puppet = puppet
        self.name = name
        self.extraTop = extraTop
        let textW = (name as NSString).size(withAttributes: [.font: VisitorView.font]).width
        let w = max(puppet.W, ceil(textW) + 10)
        offsetX = (w - puppet.W) / 2
        super.init(frame: NSRect(x: 0, y: 0, width: w, height: puppet.H + VisitorView.labelH + extraTop))
    }
    required init?(coder: NSCoder) { fatalError() }

    override func draw(_ dirtyRect: NSRect) {
        guard let g = NSGraphicsContext.current?.cgContext else { return }
        // Le prénom, en blanc avec un contour sombre, juste au-dessus de sa tête
        let head = VisitorView.labelH + extraTop + max(0, (puppet.top + puppet.skin.topRow) * puppet.S)
        let size = (name as NSString).size(withAttributes: [.font: VisitorView.font])
        let p = NSPoint(x: (bounds.width - size.width) / 2, y: max(0, head - size.height - 1))
        let dark: [NSAttributedString.Key: Any] = [.font: VisitorView.font, .foregroundColor: NSColor(white: 0.1, alpha: 0.9)]
        for (dx, dy) in [(-1.0, 0.0), (1, 0), (0, -1), (0, 1)] { (name as NSString).draw(at: NSPoint(x: p.x + dx, y: p.y + dy), withAttributes: dark) }
        (name as NSString).draw(at: p, withAttributes: [.font: VisitorView.font, .foregroundColor: NSColor.white])
        g.saveGState()
        // Le fou rire : il se tord dans tous les sens
        let shake = emote == "rire" ? (puppet.frame % 4 < 2 ? puppet.S / 3 : -puppet.S / 3) : 0
        g.translateBy(x: offsetX + shake, y: VisitorView.labelH + extraTop)
        puppet.draw(g)
        // Des cœurs qui montent au-dessus de sa tête
        if emote == "coeur" {
            let ox = puppet.side * puppet.S, oy = puppet.top * puppet.S
            for k in 0..<3 {
                let t = CGFloat((puppet.frame + k * 14) % 42) / 42
                let hx = 2 + CGFloat(k) * 3.2 + sin(t * 6 + CGFloat(k)) * 0.6, hy = -0.5 - t * 5
                for (c, r, w, h) in [(hx, hy, 0.6, 0.5), (hx + 0.8, hy, 0.6, 0.5), (hx - 0.1, hy + 0.4, 1.6, 0.5),
                                     (hx + 0.25, hy + 0.85, 0.9, 0.4), (hx + 0.55, hy + 1.2, 0.3, 0.3)] as [(CGFloat, CGFloat, CGFloat, CGFloat)] {
                    puppet.px(g, VisitorView.heart, ox, oy, c, r, w, h)
                }
            }
        }
        g.restoreGState()
    }
}

// ---------- Les visites, côté petit Claude ----------
extension Pet {
    var visitsOn: Bool {
        get { cfg.bool("visites", true) }
        set { cfg.setBool("visites", newValue) }
    }

    var visitId: String {
        if let env = ProcessInfo.processInfo.environment["PETITCLAUDE_VISITES_ID"], !env.isEmpty { return env }
        if let v = cfg["visiteId"], v.range(of: #"^[0-9a-f]{10}$"#, options: .regularExpression) != nil { return v }
        let v = VisitBox.makeId()
        cfg["visiteId"] = v
        return v
    }

    var visitMe: VisitBox.Me { VisitBox.Me(id: visitId, nom: buddy.name, skin: skin.id, busy: iAmBusy) }

    // Chaque seconde : la boîte aux lettres, le courrier qui arrive, les départs en visite
    func visitsTick(_ now: Date) {
        if let until = visitAwayUntil, now >= until { finishVisit() }
        guard visitsOn else { return }
        // La boîte aux lettres : toutes les 2 minutes, toutes les 20 s quand on se parle (si le direct ne marche pas)
        if now >= nextVisitSync && awaySince == nil && !visitSyncing {
            nextVisitSync = now.addingTimeInterval(now < chatUntil && !LiveLink.shared.connected ? 20 : 120)
            syncVisits()
        }
        // Émotes, jeux, statuts : tout de suite, sans visiteur (Friends.swift)
        while let i = pendingLetters.firstIndex(where: { VisitBox.specialTypes.contains($0.type) }) {
            handleSpecial(pendingLetters.remove(at: i))
        }
        // Occupé : les mots arrivent en silence dans la discussion (récap au retour)
        if iAmBusy {
            while let i = pendingLetters.firstIndex(where: { $0.type == "mot" }) {
                let m = pendingLetters.remove(at: i)
                guard let t = m.texte?.trimmingCharacters(in: .whitespacesAndNewlines), !t.isEmpty else { continue }
                addChat(m.de, m.who, t, moi: false)
                missedWhileBusy += 1
            }
        }
        if let m = pendingLetters.first {
            if let until = visitAwayUntil, until > now {
                visitAwayUntil = now   // du courrier pendant qu'il est en visite : il rentre tout de suite pour l'accueillir
            } else if !hiding && !dragging && awaySince == nil {
                if m.type == "mot" {
                    // Un mot n'a besoin de personne : il s'affiche tout de suite dans une bulle
                    pendingLetters.removeFirst()
                    if visitorFrom == m.de { visitor?.stay() }
                    deliver(m)
                } else if visitor != nil && visitorFrom == m.de {
                    // Le même ami est déjà là : il livre sans repartir ni revenir
                    pendingLetters.removeFirst()
                    visitor?.stay()
                    deliver(m)
                } else if visitor == nil && onFloor {
                    pendingLetters.removeFirst()
                    receive(m)
                }
            }
        }
        // Tout seul, de temps en temps, s'il y a un ami en ligne
        if now >= nextAutoVisit {
            nextAutoVisit = now.addingTimeInterval(Double.random(in: 90...240) * 60)
            if !hiding, visitor == nil, awaySince == nil, onFloor, let f = friends.filter(\.online).randomElement() { goVisit(f, type: "visite") }
        }
        // Pendant la visite d'un ami, ils jouent : il sautille lui aussi
        if visitor != nil && onFloor && [.idle, .walk, .sit].contains(st) && Int.random(in: 0..<6) == 0 { hop() }
    }

    func syncVisits() {
        visitSyncing = true
        VisitBox.shared.sync(visitMe) { [weak self] letters, friends, error, salon in
            guard let s = self else { return }
            s.visitSyncing = false
            let blocked = s.blockedFriends
            s.friends = friends.filter { blocked[$0.id] == nil }
            s.pendingLetters += letters.filter { blocked[$0.de] == nil }   // le courrier d'un ami bloqué est jeté
            if let e = error, e != s.lastVisitError { Log.error("Visites : \(e)") }
            s.lastVisitError = error
            if let sal = salon, s.visitsOn { s.startDirect(sal) }
            // Un ami vient d'arriver ? (comparé à la synchronisation d'avant, si elle est récente)
            if error == nil {
                let online = Set(s.friends.filter(\.online).map(\.id))
                if let before = s.onlineFriends, Date().timeIntervalSince(s.onlineCheckedAt) < 300 {
                    s.noticeArrivals(online.subtracting(before))
                }
                s.onlineFriends = online
                s.onlineCheckedAt = Date()
            }
            s.chatWindow?.reload()
        }
    }

    // Le direct : les messages arrivent en moins d'une seconde
    func startDirect(_ sal: VisitBox.Salon) {
        LiveLink.shared.configure(topic: sal.topic, keyB64: sal.key, myId: visitId) { d in
            let box = SendableBox(value: d)
            DispatchQueue.main.async { MainActor.assumeIsolated { (NSApp.delegate as? AppDelegate)?.pet?.receiveDirect(box.value) } }
        }
    }

    func receiveDirect(_ d: [String: Any]) {
        guard visitsOn, let type = d["type"] as? String, let de = d["de"] as? String, blockedFriends[de] == nil else { return }
        directFrom.insert(de)   // il écoute le direct : on lui répondra par là
        pendingLetters.append(VisitLetter(file: "direct-" + (d["id"] as? String ?? ""), de: de, deNom: d["deNom"] as? String ?? "",
                                          deSkin: d["deSkin"] as? String ?? "classique", type: type,
                                          texte: (d["texte"] as? String).map { String($0.prefix(300)) }, tresor: d["tresor"] as? String))
    }

    // Envoie au mieux : en direct si l'ami l'écoute, sinon (ou si le relais ne répond pas) par la boîte aux lettres
    // (directOnly : seulement en direct, pour ce qui ne sert plus à rien en retard, comme le statut)
    @discardableResult
    func sendTo(_ f: Friend, type: String, texte: String? = nil, tresor: String? = nil, directOnly: Bool = false) -> Bool {
        if f.id == "demo" { return true }   // « --demo » : rien ne part
        let letter = VisitBox.letter(from: visitMe, type: type, texte: texte, tresor: tresor)
        if (f.direct || directFrom.contains(f.id)) && LiveLink.shared.ready {
            let box = SendableBox(value: letter), to = f.id
            LiveLink.shared.send(to: to, letter: letter) { ok in
                guard !ok, !directOnly else { return }
                VisitBox.shared.enqueue(to: to, letter: box.value)
                DispatchQueue.main.async { MainActor.assumeIsolated { (NSApp.delegate as? AppDelegate)?.pet?.nextVisitSync = Date() } }
            }
            return true
        }
        if directOnly { return false }
        VisitBox.shared.enqueue(to: f.id, letter: letter)
        nextVisitSync = Date().addingTimeInterval(2)
        return false
    }

    // Il part voir le petit Claude d'un ami (avec un trésor), ou lui envoie un mot
    func goVisit(_ f: Friend, type: String, texte: String? = nil, tresor: String? = nil) {
        // Un mot part tout seul : personne ne bouge
        if type == "mot" {
            let direct = sendTo(f, type: type, texte: texte)
            addChat(f.id, f.name, texte ?? "", moi: true)
            chatUntil = Date().addingTimeInterval(300)
            visitor?.stay()
            if !chatInFront {
                say(direct ? "C'est envoyé !" : "C'est envoyé ! Le petit Claude de \(f.name) le reçoit dans une minute ou deux.", direct ? 2 : 4)
            }
            return
        }
        guard visitAwayUntil == nil, visitingName == nil else { return }
        sendTo(f, type: type, texte: texte, tresor: tresor)
        stats.add("visites_faites")
        comeDown()
        // Un ami est chez lui : il ne part pas (sinon son invité se retrouve tout seul), il lui confie le courrier
        if let guest = visitorName {
            say(visitorFrom == f.id ? (type == "visite" ? "Mais le petit Claude de \(f.name) est déjà là ! On joue ensemble."
                                                        : "Je donne ça au petit Claude de \(f.name), il le rapporte chez lui !")
                                    : "Le petit Claude de \(guest) est chez moi, je ne peux pas partir : je glisse ça dans la boîte du petit Claude de \(f.name).", 5)
            visitor?.stay()
            return
        }
        if !f.online {
            say(type == "visite" ? "Le petit Claude de \(f.name) n'est pas là. Je lui laisse un mot pour dire que je suis passé."
                                 : "Le petit Claude de \(f.name) n'est pas là : je dépose ça dans sa boîte aux lettres.", 5)
            return
        }
        visitingName = f.name
        awayFor = type == "tresor" ? 75 : 120
        say(type == "tresor" ? "Je file apporter \(Treasure.withArticle(tresor ?? "pièce")) au petit Claude de \(f.name), je reviens vite !"
                             : "Je vais rendre visite au petit Claude de \(f.name) ! À tout à l'heure.", 3)
        setState(.cheer, 30)
        // Il sort de l'écran en marchant après avoir parlé, et reste parti 2 minutes (75 s pour un trésor)
        DispatchQueue.main.asyncAfter(deadline: .now() + 3) { [weak self] in
            MainActor.assumeIsolated {
                guard let s = self, s.visitingName != nil, s.visitAwayUntil == nil else { return }
                if s.visitor != nil {   // un ami vient d'arriver : il reste avec lui
                    s.visitingName = nil
                    s.say("Oh, un ami arrive ! Je reste avec lui.", 3)
                    return
                }
                s.visitAwayUntil = Date().addingTimeInterval(s.awayFor)
            }
        }
    }

    // Il revient et raconte
    func finishVisit() {
        let n = visitingName ?? "ton ami"
        visitAwayUntil = nil
        visitingName = nil
        guard !wantHidden else { return }   // une vidéo ou le mode streaming : il reste caché
        if hiding { comeBack() }
        say(["Je reviens de chez le petit Claude de \(n) ! On a bien rigolé.",
             "Me revoilà ! Chez \(n), il y a plein de fenêtres à escalader.",
             "Le petit Claude de \(n) te passe le bonjour !",
             "Quelle visite ! On a fait la course sur son écran."].pick(), 6)
    }

    // Le petit Claude d'un ami arrive
    func receive(_ m: VisitLetter) {
        let who = m.who
        visitorName = who
        visitorFrom = m.de
        let v = VisitorWindow(host: self, skinId: m.deSkin, name: who)
        visitor = v
        comeDown()
        stats.add("visites_recues")
        v.onArrived = { [weak self] in
            guard let s = self else { return }
            s.setState(.cheer, 30)
            s.deliver(m)
        }
        v.onRightClick = { [weak self] e, view in self?.visitorMenu(e, in: view) }
        v.onLeft = { [weak self, weak v] in
            guard let s = self else { return }
            s.visitor = nil
            s.visitorName = nil
            s.visitorFrom = nil
            if v?.kicked != true && !s.hiding && s.canTalk { s.say("Au revoir, petit Claude de \(who) ! Reviens vite.", 3) }
        }
    }

    // Ce que le courrier apporte : un trésor, un mot (avec réponse d'un clic), ou juste le bonjour
    func deliver(_ m: VisitLetter) {
        let who = m.who
        if m.type == "tresor", let k = m.tresor, Treasure.kinds.contains(k) {
            let n = cfg.int("tresor_" + k) + 1
            cfg["tresor_" + k] = String(n)
            say("Le petit Claude de \(who) m'apporte \(Treasure.withArticle(k)) ! Je \(Treasure.pronoun(k)) range précieusement.", 7)
        } else if m.type == "mot", let t = m.texte?.trimmingCharacters(in: .whitespacesAndNewlines), !t.isEmpty {
            addChat(m.de, who, t, moi: false)
            chatUntil = Date().addingTimeInterval(300)
            nextVisitSync = Date().addingTimeInterval(20)
            if chatInFront { return }   // la discussion est déjà devant toi
            comeDown()
            say("\(who) : « \(t.count > 200 ? String(t.prefix(198)) + "…" : t) »", 25, hint: "Clique pour lui répondre") { [weak self] in
                self?.openChat(m.de)
            }
        } else {
            say(["Oh ! Le petit Claude de \(who) vient me voir !", "Regarde qui est là : le petit Claude de \(who) !",
                 "Coucou le petit Claude de \(who) ! Entre, entre !"].pick(), 5)
        }
    }

    // Un ami, même s'il n'est pas (ou plus) dans la boîte aux lettres : ce qu'on sait de lui depuis le lancement
    // (il nous a écrit en direct : on lui répond par là ; il nous a envoyé une émote : il les comprend)
    func friend(_ id: String, name: String, skin: String = "classique") -> Friend {
        var f = friends.first { $0.id == id } ?? Friend(id: id, nom: name, skin: skin, os: "", vu: Date())
        if directFrom.contains(id) { f.direct = true }
        if specialsFrom.contains(id) && f.fonctions.isEmpty { f.fonctions = VisitBox.functions }
        return f
    }

    // Clic droit sur l'ami venu en visite
    func visitorMenu(_ e: NSEvent, in view: NSView) {
        guard let from = visitorFrom else { return }
        visitor?.stay()
        let who = visitorName ?? "ton ami"
        let f = friend(from, name: who == "ton ami" ? "" : who)
        let m = NSMenu()
        m.autoenablesItems = false
        m.addItem(item("Lui répondre…") { [weak self] in self?.openChat(from) })
        m.addItem(giftItem(for: f))
        m.addItem(item("Lui dire au revoir") { [weak self] in self?.visitor?.goHome() })
        m.addItem(item("Le mettre dehors") { [weak self] in self?.kickVisitor() })
        NSMenu.popUpContextMenu(m, with: e, for: view)
    }

    // « Lui offrir un trésor » : ceux qu'on t'a offerts
    private func giftItem(for f: Friend) -> NSMenuItem {
        let gifts = NSMenu()
        for k in Treasure.kinds where cfg.int("tresor_" + k) > 0 {
            gifts.addItem(item("\(Treasure.withArticle(k)) (\(cfg.int("tresor_" + k)))") { [weak self] in
                guard let s = self, s.cfg.int("tresor_" + k) > 0, s.visitingName == nil else { return }
                s.cfg["tresor_" + k] = String(s.cfg.int("tresor_" + k) - 1)
                s.goVisit(f, type: "tresor", tresor: k)
            })
        }
        let g = NSMenuItem(title: "Lui offrir un trésor", action: nil, keyEquivalent: "")
        g.submenu = gifts
        g.isEnabled = !gifts.items.isEmpty
        return g
    }

    // ---------- Clic droit > Ses amis ----------
    func friendsMenu() -> NSMenu {
        let m = NSMenu()
        m.autoenablesItems = false
        func note(_ t: String) { let it = NSMenuItem(title: t, action: nil, keyEquivalent: ""); it.isEnabled = false; m.addItem(it) }
        if !visitsOn {
            note("Les visites sont coupées")
        } else if friends.isEmpty {
            note(visitSyncing || lastVisitError == nil ? "Pas encore d'ami ici. Il faut que ton ami ait la même version." : "Boîte aux lettres injoignable pour l'instant")
        } else {
            for f in friends.sorted(by: { ($0.online ? 0 : 1, $0.name) < ($1.online ? 0 : 1, $1.name) }) {
                let it = NSMenuItem(title: "Le petit Claude de \(f.name)  (\(f.online ? (friendBusy(f) ? "occupé" : "en ligne") : "absent"))", action: nil, keyEquivalent: "")
                it.image = Pet.skinIcon(Skin.named(f.skin), size: 20)
                let sub = NSMenu()
                sub.autoenablesItems = false
                sub.addItem(item("Discuter avec lui…") { [weak self] in self?.openChat(f.id) })
                if f.can("emotes") && f.online {
                    sub.addItem(item("Lui faire coucou 👋") { [weak self] in self?.sendEmote(f, "coucou") })
                }
                let go = item(visitor == nil ? "Lui rendre visite" : "Lui rendre visite (pas pendant qu'un ami est là)") { [weak self] in
                    self?.goVisit(f, type: "visite")
                }
                go.isEnabled = !hiding && visitingName == nil && visitor == nil
                sub.addItem(go)
                if Treasure.kinds.contains(where: { cfg.int("tresor_" + $0) > 0 }) { sub.addItem(giftItem(for: f)) }
                sub.addItem(.separator())
                sub.addItem(item("Le bloquer (il ne viendra plus)") { [weak self] in self?.blockFriend(f) })
                it.submenu = sub
                m.addItem(it)
            }
            if LiveLink.shared.connected { note("Le direct est branché : les mots arrivent tout de suite") }
        }
        let blocked = blockedFriends
        if !blocked.isEmpty {
            let bm = NSMenu()
            for (id, name) in blocked.sorted(by: { $0.value < $1.value }) {
                bm.addItem(item("Débloquer le petit Claude de \(name)") { [weak self] in self?.unblockFriend(id, name) })
            }
            let bi = NSMenuItem(title: "Petits Claude bloqués", action: nil, keyEquivalent: "")
            bi.submenu = bm
            m.addItem(bi)
        }
        if buddy.name.isEmpty { note("Astuce : dis-moi ton prénom (Sa personnalité), tes amis le verront") }
        m.addItem(.separator())
        m.addItem(item("Visites entre amis", checked: visitsOn) { [weak self] in
            guard let s = self else { return }
            s.visitsOn.toggle()
            if s.visitsOn { s.nextVisitSync = Date() } else { LiveLink.shared.stop() }
        })
        return m
    }

    // ---------- Mettre dehors, bloquer ----------
    // Clic droit > Faire partir… (ou « Le mettre dehors » sur lui) : il repart en courant
    func kickVisitor() {
        guard let v = visitor, !v.kicked else { return }
        let who = visitorName ?? "ton ami"
        v.kick()
        comeDown()
        say(["Allez, file ! À la prochaine, petit Claude de \(who).", "Bon, c'est l'heure de rentrer, petit Claude de \(who) !",
             "Ouste ! On a du travail ici."].pick(), 3)
    }

    // Les petits Claude bloqués : id → prénom (ils n'apparaissent plus, et leur courrier est jeté)
    var blockedFriends: [String: String] {
        get {
            var d: [String: String] = [:]
            for part in (cfg["amisBloques"] ?? "").split(separator: "\n") {
                let kv = part.split(separator: "=", maxSplits: 1)
                if kv.count == 2 { d[String(kv[0])] = String(kv[1]) }
            }
            return d
        }
        set { cfg["amisBloques"] = newValue.map { "\($0.key)=\($0.value)" }.sorted().joined(separator: "\n") }
    }

    func blockFriend(_ f: Friend) {
        var b = blockedFriends
        b[f.id] = f.name
        blockedFriends = b
        friends.removeAll { $0.id == f.id }
        pendingLetters.removeAll { $0.de == f.id }
        if visitorFrom == f.id { kickVisitor() }
        else { say("D'accord : le petit Claude de \(f.name) ne viendra plus. (Ses amis > Petits Claude bloqués pour changer d'avis.)", 5) }
    }

    func unblockFriend(_ id: String, _ name: String) {
        var b = blockedFriends
        b[id] = nil
        blockedFriends = b
        nextVisitSync = Date()   // il réapparaît à la prochaine synchronisation
        say("Le petit Claude de \(name) peut revenir !", 3)
    }
}

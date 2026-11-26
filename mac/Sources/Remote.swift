// Les chats de Claude Code sur ton VPS. Sur le VPS, 5 petits hooks notent chaque événement (message, outil,
// fin de réponse, demande d'accord) dans ~/.petitclaude/events.jsonl. Le petit Claude les lit en direct par ssh,
// avec ta clé, comme « ssh vps » dans un terminal : pas de port ouvert, pas de mot de passe.
// Côté Mac, ces événements arrivent comme ceux des chats en local, marqués « VPS ».
import AppKit

enum Remote {
    // Le script appelé par les hooks sur le VPS : il ajoute une ligne au fichier, et c'est tout
    static let hookScript = """
    #!/bin/sh
    # Petit Claude (Mac) : note l'événement de Claude Code. Le Mac le lit par ssh. Installé par « Brancher un VPS ».
    d="$HOME/.petitclaude"
    f="$d/events.jsonl"
    mkdir -p "$d"
    j=$(tr -d '\\n\\r')
    [ -z "$j" ] && j='{}'
    [ -f "$f" ] && [ "$(wc -c < "$f")" -gt 1000000 ] && : > "$f"
    printf '{"ev":"%s","machine":"%s","hs":"%s","data":%s}\\n' "$2" "$(hostname)" "${CLAUDE_CODE_HOST_SESSION_ID:-}" "$j" >> "$f"

    """
    static let hookCommand = "\"$HOME/.petitclaude/PetitClaude-hook.sh\" --notify "
    static let events: Set<String> = ["prompt", "stop", "notification", "tool", "toolfail"]

    struct Failure: LocalizedError {
        let message: String
        var errorDescription: String? { message }
    }

    // Un nom de ~/.ssh/config (ou utilisateur@adresse), rien d'autre
    static func validHost(_ h: String) -> Bool {
        h.range(of: #"^[A-Za-z0-9_][A-Za-z0-9._@-]{0,99}$"#, options: .regularExpression) != nil
    }

    // Les noms de machines de ~/.ssh/config (sans les jokers)
    static func configHosts() -> [String] {
        let url = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".ssh/config")
        guard let text = try? String(contentsOf: url, encoding: .utf8) else { return [] }
        var out: [String] = []
        for line in text.split(separator: "\n") {
            let parts = line.trimmingCharacters(in: .whitespaces).split(whereSeparator: { $0 == " " || $0 == "\t" })
            guard parts.count >= 2, parts[0].lowercased() == "host" else { continue }
            out += parts.dropFirst().map(String.init).filter { !$0.contains("*") && !$0.contains("?") && validHost($0) }
        }
        return out
    }

    // Lance une commande sur le VPS (sans jamais demander de mot de passe)
    @discardableResult
    static func ssh(_ host: String, _ command: String, input: Data? = nil) throws -> Data {
        guard validHost(host) else { throw Failure(message: "Nom de machine invalide : \(host)") }
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/ssh")
        p.arguments = ["-T", "-o", "BatchMode=yes", "-o", "ConnectTimeout=10", host, command]
        let out = Pipe(), err = Pipe(), inp = Pipe()
        p.standardOutput = out
        p.standardError = err
        p.standardInput = input == nil ? FileHandle.nullDevice : inp
        try p.run()
        if let d = input {
            inp.fileHandleForWriting.write(d)
            try? inp.fileHandleForWriting.close()
        }
        let o = out.fileHandleForReading.readDataToEndOfFile()
        let e = err.fileHandleForReading.readDataToEndOfFile()
        p.waitUntilExit()
        guard p.terminationStatus == 0 else {
            let why = String(data: e, encoding: .utf8)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            throw Failure(message: "ssh \(host) a échoué" + (why.isEmpty ? "." : " : \(why.prefix(200))"))
        }
        return o
    }

    private static func readSettings(_ host: String) throws -> [String: Any] {
        let data = try ssh(host, "cat ~/.claude/settings.json 2>/dev/null || true")
        guard !String(decoding: data, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return [:] }
        guard let obj = try JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            throw Failure(message: "~/.claude/settings.json du VPS n'est pas un objet JSON.")
        }
        return obj
    }

    // Écrit les réglages (après une copie de sécurité : settings.json.avant-petitclaude)
    private static func writeSettings(_ host: String, _ obj: [String: Any]) throws {
        let data = try JSONSerialization.data(withJSONObject: obj, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes])
        try ssh(host, "mkdir -p ~/.claude && { [ ! -f ~/.claude/settings.json ] || cp ~/.claude/settings.json ~/.claude/settings.json.avant-petitclaude; }"
                + " && cat > ~/.claude/settings.json.petitclaude && mv ~/.claude/settings.json.petitclaude ~/.claude/settings.json", input: data)
    }

    static func install(_ host: String) throws {
        try ssh(host, "mkdir -p ~/.petitclaude && cat > ~/.petitclaude/PetitClaude-hook.sh && chmod +x ~/.petitclaude/PetitClaude-hook.sh"
                + " && touch ~/.petitclaude/events.jsonl", input: Data(hookScript.utf8))
        try writeSettings(host, ClaudeLink.withHooks(try readSettings(host)) { hookCommand + $0 })
    }

    static func uninstall(_ host: String) throws {
        let obj = try readSettings(host)
        if ClaudeLink.hasHooks(obj) { try writeSettings(host, ClaudeLink.withoutHooks(obj)) }
        try ssh(host, "rm -rf ~/.petitclaude")
    }

    static func isInstalled(_ host: String) throws -> Bool { ClaudeLink.hasHooks(try readSettings(host)) }

    // Une ligne du fichier → les mêmes infos qu'un hook en local (seulement les 5 événements de Claude Code)
    static func parse(_ line: Data) -> [String: String]? {
        guard let obj = try? JSONSerialization.jsonObject(with: line) as? [String: Any],
              let ev = obj["ev"] as? String, events.contains(ev) else { return nil }
        let machine = (obj["machine"] as? String).flatMap { validHost($0) ? $0 : nil } ?? "VPS"
        var info: [String: String] = ["ev": ev, "machine": machine]
        if let d = obj["data"] as? [String: Any] {
            if let s = d["session_id"] as? String { info["session"] = "vps-" + String(s.prefix(80)) }
            if let c = d["cwd"] as? String { info["cwd"] = String(c.prefix(500)) }
            if let m = d["message"] as? String { info["message"] = String(m.prefix(300)) }
            if let t = d["tool_name"] as? String { info["tool"] = String(t.prefix(80)) }
        }
        // Une conversation de l'appli Claude (session SSH) : un clic sur la bulle y retourne
        if let h = obj["hs"] as? String, h.range(of: #"^local_[A-Za-z0-9-]{1,64}$"#, options: .regularExpression) != nil { info["host"] = h }
        return info
    }
}

// La connexion en direct au VPS : « tail -F » du fichier d'événements, par ssh, qui se reconnecte toute seule
@MainActor
final class RemoteLink {
    private(set) var host: String?
    private(set) var connected = false
    var onEvent: (([String: String]) -> Void)?
    private var proc: Process?
    private var buffer = Data()
    private var retry: TimeInterval = 5
    private var stopped = true
    private var pending: Timer?

    // Une connexion restée ouverte par un petit Claude arrêté brutalement : on la ferme (au lancement seulement)
    static func closeLeftovers() {
        let old = Process()
        old.executableURL = URL(fileURLWithPath: "/usr/bin/pkill")
        old.arguments = ["-f", "echo petitclaude-pret"]
        try? old.run()
        old.waitUntilExit()
    }

    init() {
        // Au réveil du Mac, la connexion est souvent morte : on la relance tout de suite
        NSWorkspace.shared.notificationCenter.addObserver(self, selector: #selector(woke), name: NSWorkspace.didWakeNotification, object: nil)
    }

    func start(_ host: String) {
        stop()
        self.host = host
        stopped = false
        retry = 5
        launch()
    }

    func stop() {
        stopped = true
        pending?.invalidate()
        pending = nil
        proc?.terminate()
        proc = nil
        connected = false
        host = nil
    }

    @objc private func woke() {
        guard let h = host, !stopped else { return }
        start(h)
    }

    private func launch() {
        guard !stopped, let host = host, Remote.validHost(host) else { return }
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/ssh")
        p.arguments = ["-T", "-o", "BatchMode=yes", "-o", "ConnectTimeout=10", "-o", "ServerAliveInterval=30", "-o", "ServerAliveCountMax=3",
                       host, "mkdir -p ~/.petitclaude && touch ~/.petitclaude/events.jsonl && echo petitclaude-pret"
                             + " && exec tail -n0 -F ~/.petitclaude/events.jsonl 2>/dev/null"]
        let out = Pipe()
        p.standardOutput = out
        p.standardError = FileHandle.nullDevice
        p.standardInput = FileHandle.nullDevice
        out.fileHandleForReading.readabilityHandler = { [weak self] h in
            let d = h.availableData
            if d.isEmpty { h.readabilityHandler = nil }
            DispatchQueue.main.async { MainActor.assumeIsolated { self?.received(d, from: p) } }
        }
        p.terminationHandler = { [weak self] _ in
            DispatchQueue.main.async { MainActor.assumeIsolated { self?.ended(p) } }
        }
        buffer = Data()
        do {
            try p.run()
            proc = p
        } catch {
            Log.error("VPS : ssh impossible à lancer : \(error)")
            again()
        }
    }

    private func received(_ d: Data, from p: Process) {
        guard p === proc, !d.isEmpty else { return }
        buffer.append(d)
        while let nl = buffer.firstIndex(of: 0x0A) {
            let line = buffer[buffer.startIndex..<nl]
            buffer.removeSubrange(buffer.startIndex...nl)
            if line == Data("petitclaude-pret".utf8) { connected = true; retry = 5; continue }
            if let info = Remote.parse(Data(line)) { onEvent?(info) }
        }
        if buffer.count > 200_000 { buffer.removeAll() }
    }

    private func ended(_ p: Process) {
        guard p === proc else { return }
        proc = nil
        connected = false
        again()
    }

    // Nouvel essai dans 5 s, puis de plus en plus espacé (jusqu'à 5 min)
    private func again() {
        guard !stopped else { return }
        pending?.invalidate()
        let t = Timer(timeInterval: retry, repeats: false) { [weak self] _ in MainActor.assumeIsolated { self?.launch() } }
        RunLoop.main.add(t, forMode: .common)
        pending = t
        retry = min(retry * 2, 300)
    }
}

// ---------- Clic droit > Brancher un VPS… ----------
extension Pet {
    func setVPS(_ host: String?) {
        if let h = host, Remote.validHost(h) {
            cfg["vps"] = h
            remote.start(h)
        } else {
            cfg["vps"] = nil
            remote.stop()
        }
    }

    func linkVPS() {
        NSApp.activate(ignoringOtherApps: true)
        let a = NSAlert()
        a.messageText = "Brancher le petit Claude sur ton VPS ?"
        a.informativeText = "Sur le VPS, j'ajoute 5 petits hooks dans ~/.claude/settings.json (tes autres hooks sont gardés, et une copie de sécurité est faite) et un petit script dans ~/.petitclaude. Je lis ensuite ses événements par ssh, avec ta clé : il faut que « ssh <nom> » marche sans mot de passe.\n\nLe nom de la machine, comme dans ~/.ssh/config :"
        let field = NSTextField(frame: NSRect(x: 0, y: 0, width: 240, height: 24))
        field.stringValue = cfg["vps"] ?? Remote.configHosts().first ?? ""
        a.accessoryView = field
        a.addButton(withTitle: "Brancher")
        a.addButton(withTitle: "Annuler")
        a.window.initialFirstResponder = field
        guard a.runModal() == .alertFirstButtonReturn else { return }
        let h = field.stringValue.trimmingCharacters(in: .whitespaces)
        guard Remote.validHost(h) else { say("Ce nom de machine ne me dit rien.", 4, kind: .pense); return }
        say("Je me branche sur \(h)…", 3)
        DispatchQueue.global().async {
            var failure: String?
            do { try Remote.install(h) } catch { failure = error.localizedDescription }
            DispatchQueue.main.async {
                MainActor.assumeIsolated {
                    guard let pet = (NSApp.delegate as? AppDelegate)?.pet else { return }
                    if let e = failure {
                        Log.error("VPS : \(e)")
                        pet.say("Oups, je n'ai pas réussi à me brancher sur \(h).\n\(e)", 8, kind: .pense)
                        return
                    }
                    pet.setVPS(h)
                    pet.say("C'est branché ! Je vois aussi tes chats sur \(h) (les prochains).", 5)
                    pet.setState(.cheer, 30)
                }
            }
        }
    }

    func unlinkVPS() {
        guard let h = cfg["vps"] else { return }
        setVPS(nil)
        DispatchQueue.global().async {
            var failure: String?
            do { try Remote.uninstall(h) } catch { failure = error.localizedDescription }
            DispatchQueue.main.async {
                MainActor.assumeIsolated {
                    guard let pet = (NSApp.delegate as? AppDelegate)?.pet else { return }
                    if let e = failure {
                        Log.error("VPS : \(e)")
                        pet.say("Je ne regarde plus \(h), mais je n'ai pas pu y enlever mes hooks.\n\(e)", 8, kind: .pense)
                    } else {
                        pet.say("Débranché de \(h).", 3)
                    }
                }
            }
        }
    }
}

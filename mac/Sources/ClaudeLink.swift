// Le lien avec Claude Code : les « hooks » lancent « PetitClaude --notify <événement> »,
// qui lit le JSON envoyé par Claude Code, le transmet au petit Claude déjà lancé et s'arrête aussitôt.
import AppKit

enum ClaudeLink {
    static let notificationName = Notification.Name("fr.petitclaude.mac.notify")

    // ---------- Côté hook (processus très court) ----------
    static func sendFromHook(event: String) {
        var info: [String: String] = ["ev": event]
        let data = FileHandle.standardInput.readDataToEndOfFile()
        if let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any] {
            if let s = obj["session_id"] as? String { info["session"] = s }
            if let c = obj["cwd"] as? String { info["cwd"] = c }
            if let m = obj["message"] as? String { info["message"] = String(m.prefix(300)) }
            if let t = obj["tool_name"] as? String { info["tool"] = t }
        }
        // Où se trouve cette conversation : dans l'appli Claude (identifiant local_…) ou dans un terminal
        let env = ProcessInfo.processInfo.environment
        if let h = env["CLAUDE_CODE_HOST_SESSION_ID"], h.range(of: #"^local_[A-Za-z0-9-]{1,64}$"#, options: .regularExpression) != nil {
            info["host"] = h
        } else if let tty = controllingTTY() {
            info["tty"] = tty
        }
        if let t = env["TERM_PROGRAM"], !t.isEmpty { info["term"] = t }
        DistributedNotificationCenter.default().postNotificationName(notificationName, object: nil, userInfo: info, deliverImmediately: true)
    }

    // Le terminal de ce processus (celui de Claude Code), par exemple /dev/ttys003
    private static func controllingTTY() -> String? {
        var info = kinfo_proc()
        var size = MemoryLayout<kinfo_proc>.stride
        var mib: [Int32] = [CTL_KERN, KERN_PROC, KERN_PROC_PID, getpid()]
        guard sysctl(&mib, 4, &info, &size, nil, 0) == 0 else { return nil }
        let dev = info.kp_eproc.e_tdev
        guard dev != -1, let name = devname(dev, S_IFCHR) else { return nil }
        let s = String(cString: name)
        return s.isEmpty || s.contains("?") ? nil : "/dev/" + s
    }

    // ---------- Retourner dans la bonne conversation ----------
    struct Place {
        var host: String?   // conversation de l'appli Claude (local_…)
        var tty: String?    // onglet de terminal
        var term: String?   // TERM_PROGRAM
        var app: String?    // appli au premier plan quand tu as écrit ton message
    }

    static let termApps = ["Apple_Terminal": "com.apple.Terminal", "iTerm.app": "com.googlecode.iterm2",
                           "ghostty": "com.mitchellh.ghostty", "WarpTerminal": "dev.warp.Warp-Stable",
                           "WezTerm": "com.github.wez.wezterm", "vscode": "com.microsoft.VSCode"]

    @MainActor
    static func open(_ p: Place?, activate: (String?) -> Void) {
        if let h = p?.host, let url = URL(string: "claude://code/continue?session=\(h)") {
            NSWorkspace.shared.open(url)
            return
        }
        if let tty = p?.tty, let term = p?.term, focusTerminalTab(tty: tty, term: term) { return }
        activate(p?.app ?? p?.term.flatMap { termApps[$0] })
    }

    // Met au premier plan l'onglet du Terminal ou d'iTerm qui a ce tty
    @MainActor
    private static func focusTerminalTab(tty: String, term: String) -> Bool {
        guard tty.range(of: #"^/dev/ttys?[0-9]+$"#, options: .regularExpression) != nil else { return false }
        let script: String
        switch term {
        case "Apple_Terminal":
            script = """
            tell application "Terminal"
                repeat with w in windows
                    repeat with t in tabs of w
                        if tty of t is "\(tty)" then
                            set selected of t to true
                            set index of w to 1
                            activate
                            return true
                        end if
                    end repeat
                end repeat
            end tell
            return false
            """
        case "iTerm.app":
            script = """
            tell application "iTerm2"
                repeat with w in windows
                    repeat with t in tabs of w
                        repeat with s in sessions of t
                            if tty of s is "\(tty)" then
                                select w
                                tell t to select
                                tell s to select
                                activate
                                return true
                            end if
                        end repeat
                    end repeat
                end repeat
            end tell
            return false
            """
        default:
            return false
        }
        var err: NSDictionary?
        let r = NSAppleScript(source: script)?.executeAndReturnError(&err)
        if let err = err { Log.error("Onglet de terminal introuvable : \(err)") }
        return r?.booleanValue ?? false
    }

    // ---------- Brancher / débrancher dans ~/.claude/settings.json ----------
    static var settingsURL: URL {
        // PETITCLAUDE_CLAUDE_SETTINGS permet de tester sur une copie
        if let p = ProcessInfo.processInfo.environment["PETITCLAUDE_CLAUDE_SETTINGS"], !p.isEmpty { return URL(fileURLWithPath: p) }
        return FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".claude/settings.json")
    }

    // Événement Claude Code → argument passé au petit Claude
    private static let events: [(hook: String, arg: String, matcher: String?)] = [
        ("UserPromptSubmit", "prompt", nil),
        ("Stop", "stop", nil),
        ("Notification", "notification", nil),
        ("PreToolUse", "tool", "*"),
        ("PostToolUseFailure", "toolfail", "*"),
    ]

    private static func isOurs(_ hook: Any) -> Bool {
        guard let h = hook as? [String: Any], let cmd = h["command"] as? String else { return false }
        return cmd.contains("PetitClaude") && cmd.contains("--notify")
    }

    private static func load() throws -> [String: Any] {
        guard FileManager.default.fileExists(atPath: settingsURL.path) else { return [:] }
        let data = try Data(contentsOf: settingsURL)
        if data.isEmpty { return [:] }
        guard let obj = try JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            throw NSError(domain: "PetitClaude", code: 1, userInfo: [NSLocalizedDescriptionKey: "settings.json n'est pas un objet JSON"])
        }
        return obj
    }

    private static func save(_ obj: [String: Any]) throws {
        try FileManager.default.createDirectory(at: settingsURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        // Copie de sécurité avant de toucher au fichier
        if FileManager.default.fileExists(atPath: settingsURL.path) {
            let backup = settingsURL.deletingLastPathComponent().appendingPathComponent("settings.json.avant-petitclaude")
            try? FileManager.default.removeItem(at: backup)
            try FileManager.default.copyItem(at: settingsURL, to: backup)
        }
        let data = try JSONSerialization.data(withJSONObject: obj, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes])
        try data.write(to: settingsURL, options: .atomic)
    }

    // Enlève nos hooks d'une liste de groupes, et les groupes devenus vides
    private static func strip(_ groups: [Any]) -> [Any] {
        groups.compactMap { g -> Any? in
            guard var group = g as? [String: Any], let hooks = group["hooks"] as? [Any] else { return g }
            let kept = hooks.filter { !isOurs($0) }
            if kept.isEmpty { return nil }
            group["hooks"] = kept
            return group
        }
    }

    static var isInstalled: Bool { (try? load()).map(hasHooks) ?? false }

    // Des réglages Claude Code contiennent-ils nos hooks ? (ceux du Mac, ou ceux du VPS)
    static func hasHooks(_ obj: [String: Any]) -> Bool {
        guard let hooks = obj["hooks"] as? [String: Any] else { return false }
        return hooks.values.contains { v in
            (v as? [Any])?.contains { g in ((g as? [String: Any])?["hooks"] as? [Any])?.contains(where: isOurs) ?? false } ?? false
        }
    }

    // Ajoute nos 5 hooks (en remplaçant les anciens), sans toucher aux autres
    static func withHooks(_ obj: [String: Any], command: (String) -> String) -> [String: Any] {
        var obj = obj
        var hooks = obj["hooks"] as? [String: Any] ?? [:]
        for e in events {
            var groups = strip(hooks[e.hook] as? [Any] ?? [])
            var group: [String: Any] = ["hooks": [["type": "command", "command": command(e.arg), "timeout": 10]]]
            if let m = e.matcher { group["matcher"] = m }
            groups.append(group)
            hooks[e.hook] = groups
        }
        obj["hooks"] = hooks
        return obj
    }

    // Enlève nos hooks, et seulement eux
    static func withoutHooks(_ obj: [String: Any]) -> [String: Any] {
        var obj = obj
        guard var hooks = obj["hooks"] as? [String: Any] else { return obj }
        for (k, v) in hooks {
            guard let groups = v as? [Any] else { continue }
            let kept = strip(groups)
            if kept.isEmpty { hooks.removeValue(forKey: k) } else { hooks[k] = kept }
        }
        obj["hooks"] = hooks
        return obj
    }

    static func install() throws {
        guard let exe = Bundle.main.executablePath else { return }
        let quoted = "'" + exe.replacingOccurrences(of: "'", with: "'\\''") + "'"
        try save(withHooks(try load()) { "\(quoted) --notify \($0)" })
    }

    static func uninstall() throws {
        let obj = try load()
        guard obj["hooks"] != nil else { return }
        try save(withoutHooks(obj))
    }

    // Outil utilisé par Claude → ce qu'il tient dans les mains
    static func toolProp(_ tool: String?) -> String? {
        guard let t = tool?.lowercased(), !t.isEmpty else { return nil }
        if ["read", "grep", "glob", "ls"].contains(t) || t.hasPrefix("notebookread") { return "loupe" }
        if ["edit", "write", "multiedit", "notebookedit"].contains(t) { return "marteau" }
        if ["bash", "powershell", "monitor"].contains(t) { return "terminal" }
        if t.contains("web") || t.contains("browser") || t.contains("chrome") || t.contains("navigate") { return "jumelles" }
        return nil
    }
}

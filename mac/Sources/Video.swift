// Tu regardes YouTube, Twitch ou Crunchyroll ? On demande au navigateur l'adresse de l'onglet au premier plan.
// macOS demande une fois la permission (« Petit Claude souhaite contrôler Google Chrome »).
// On ne lit que l'adresse de l'onglet affiché, rien d'autre.
import AppKit
import IOKit.pwr_mgt

enum VideoWatch {
    // Navigateurs qui donnent l'adresse de leur onglet
    static let chromium: Set<String> = [
        "com.google.Chrome", "com.google.Chrome.beta", "com.google.Chrome.dev", "com.google.Chrome.canary",
        "com.brave.Browser", "com.microsoft.edgemac", "com.vivaldi.Vivaldi", "company.thebrowser.Browser",
        "com.operasoftware.Opera",
    ]
    static let safari: Set<String> = ["com.apple.Safari", "com.apple.SafariTechnologyPreview"]

    static func isBrowser(_ id: String) -> Bool { chromium.contains(id) || safari.contains(id) }

    // Les applis de ces sites (par exemple l'appli iPad de Crunchyroll sur un Mac M1 et plus)
    static func isVideoApp(_ id: String) -> Bool {
        let l = id.lowercased()
        return l.contains("crunchyroll") || l.contains("twitch")
    }

    // Une page où l'on regarde quelque chose (pas l'accueil ni la recherche)
    static func isVideo(_ address: String) -> Bool {
        guard let c = URLComponents(string: address), let host = c.host?.lowercased() else { return false }
        let path = c.path.lowercased()
        let parts = path.split(separator: "/").map(String.init)
        if host == "crunchyroll.com" || host.hasSuffix(".crunchyroll.com") {
            return parts.contains("watch")  // /fr/watch/GXXXX/episode
        }
        if host == "youtu.be" { return parts.count == 1 }
        if host == "youtube.com" || host.hasSuffix(".youtube.com") {
            if host.hasPrefix("music.") || host.hasPrefix("studio.") { return false }
            return path == "/watch" || ["shorts", "live", "embed"].contains(parts.first ?? "")
        }
        if host == "twitch.tv" || host.hasSuffix(".twitch.tv") {
            if host.hasPrefix("dashboard.") { return false }
            guard let first = parts.first else { return false }
            // Tout ce qui n'est pas une chaîne, une vidéo ou un clip
            let notChannel: Set<String> = ["directory", "search", "settings", "subscriptions", "inventory", "wallet",
                                           "drops", "downloads", "jobs", "p", "turbo", "messages", "friends", "prime",
                                           "store", "u", "moderator", "following", "login", "signup", "logout"]
            return !notChannel.contains(first)
        }
        return false
    }

    // Une vidéo qui joue dans un navigateur empêche l'écran de se mettre en veille (Chrome, Safari, Firefox, Arc…).
    // On ne demande l'adresse de l'onglet que dans ce cas : sinon, rien à demander au navigateur toutes les 3 secondes.
    static func somethingPlaying() -> Bool {
        var u: Unmanaged<CFDictionary>?
        guard IOPMCopyAssertionsStatus(&u) == kIOReturnSuccess, let d = u?.takeRetainedValue() as? [String: Any] else { return true }
        return ((d["PreventUserIdleDisplaySleep"] as? Int) ?? 0) + ((d["NoDisplaySleepAssertion"] as? Int) ?? 0) > 0
    }

    private struct Box: @unchecked Sendable { let value: String? }
    private static let queue = DispatchQueue(label: "fr.petitclaude.video")
    nonisolated(unsafe) private static var refusedLogged = false

    // L'adresse de l'onglet au premier plan, demandée en arrière-plan (l'animation ne s'arrête pas)
    static func frontAddress(of id: String, done: @escaping @MainActor (String?) -> Void) {
        let tab = safari.contains(id) ? "current tab" : "active tab"
        let script = """
        tell application id "\(id)"
            if (count of windows) is 0 then return ""
            return URL of \(tab) of front window
        end tell
        """
        queue.async {
            let box = Box(value: allowed(id) ? run(script) : nil)
            DispatchQueue.main.async { MainActor.assumeIsolated { done(box.value) } }
        }
    }

    // A-t-on le droit de demander l'adresse à ce navigateur ? La première fois, macOS te pose la question
    // (une seule fois par lancement, et on attend ta réponse aussi longtemps qu'il faut).
    nonisolated(unsafe) private static var asked: Set<String> = []

    private static func allowed(_ id: String) -> Bool {
        let target = NSAppleEventDescriptor(bundleIdentifier: id)
        func check(_ ask: Bool) -> OSStatus {
            AEDeterminePermissionToAutomateTarget(target.aeDesc, AEEventClass(typeWildCard), AEEventID(typeWildCard), ask)
        }
        var status = check(false)
        if status == OSStatus(errAEEventWouldRequireUserConsent) && !asked.contains(id) {
            asked.insert(id)
            status = check(true)
        }
        if status == OSStatus(errAEEventNotPermitted) && !refusedLogged {
            refusedLogged = true
            Log.error("Le navigateur refuse de donner l'adresse de l'onglet (Réglages Système > Confidentialité et sécurité > Automatisation > Petit Claude).")
        }
        return status == noErr
    }

    private static func run(_ script: String) -> String? {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
        p.arguments = ["-e", script]
        let out = Pipe(), err = Pipe()
        p.standardOutput = out
        p.standardError = err
        let finished = DispatchSemaphore(value: 0)
        p.terminationHandler = { _ in finished.signal() }
        do { try p.run() } catch { return nil }
        // Si le navigateur ne répond pas, on n'attend pas plus de 3 secondes
        if finished.wait(timeout: .now() + 3) == .timedOut { p.terminate(); return nil }
        let text = String(data: out.fileHandleForReading.readDataToEndOfFile(), encoding: .utf8)?
            .trimmingCharacters(in: .whitespacesAndNewlines)
        return p.terminationStatus == 0 ? text : nil
    }
}

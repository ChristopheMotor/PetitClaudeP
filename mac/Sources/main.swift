// Petit Claude pour Mac : point d'entrée.
// « PetitClaude --notify <événement> » : appelé par Claude Code, transmet le signal et s'arrête.
// Sinon : lance le petit Claude (une seule fois, sans icône dans le Dock).
import AppKit

let args = CommandLine.arguments
if let i = args.firstIndex(of: "--notify") {
    ClaudeLink.sendFromHook(event: i + 1 < args.count ? args[i + 1] : "stop")
    exit(0)
}
// « PetitClaude --demo plafond|bureau|fenetre|coucou|streaming|skin|balle|video|vitesse|stats|stat|ami|mot|dehors|emote|coucou-ami|coeur|rire|danse|defi|discussion|occupe » : lui demande de montrer un mouvement
if let i = args.firstIndex(of: "--demo") {
    let what = i + 1 < args.count ? args[i + 1] : "plafond"
    DistributedNotificationCenter.default().postNotificationName(ClaudeLink.notificationName, object: nil,
                                                                 userInfo: ["ev": "demo", "what": what], deliverImmediately: true)
    exit(0)
}
// « PetitClaude --apercu-skins dossier » : dessine tous ses skins dans des images PNG (sans l'afficher)
if let i = args.firstIndex(of: "--apercu-skins") {
    let dir = URL(fileURLWithPath: i + 1 < args.count ? args[i + 1] : ".")
    _ = NSApplication.shared
    do { try MainActor.assumeIsolated { try Pet.renderSkinSheets(to: dir) } } catch {
        FileHandle.standardError.write("Erreur : \(error.localizedDescription)\n".data(using: .utf8)!)
        exit(1)
    }
    exit(0)
}
// « PetitClaude --apercu-stats dossier » : le panneau des stats en images (sans l'afficher)
if let i = args.firstIndex(of: "--apercu-stats") {
    let dir = URL(fileURLWithPath: i + 1 < args.count ? args[i + 1] : ".")
    _ = NSApplication.shared
    do { try MainActor.assumeIsolated { try Pet.renderStatsSheets(to: dir) } } catch {
        FileHandle.standardError.write("Erreur : \(error.localizedDescription)\n".data(using: .utf8)!)
        exit(1)
    }
    exit(0)
}
// « PetitClaude --brainless » : vérifie le lien avec Brainless (lecture seule)
if args.contains("--brainless") {
    guard let s = Brainless.request("get_today_schedule") else { print("Brainless injoignable (il est ouvert ?)"); exit(1) }
    print("Brainless joignable.")
    for c in s["sessions"] as? [[String: Any]] ?? [] {
        print("  Cours : \(c["start"] ?? "?")–\(c["end"] ?? "?") \(c["course"] ?? "")")
    }
    print("  Devoirs en retard : \((s["assignments_overdue"] as? [Any])?.count ?? 0), aujourd'hui : \((s["assignments_due_today"] as? [Any])?.count ?? 0)")
    if let r = Brainless.request("list_routine"), let items = r["items"] as? [[String: Any]] {
        let todo = items.filter { ($0["scheduled"] as? Bool) == true && ($0["done"] as? Bool) != true }
        print("  Routine du \(r["date"] ?? "?") à faire : " + todo.map { "\($0["time"] ?? "") \($0["title"] ?? "")" }.joined(separator: ", "))
    }
    for t in ["42,90 courses leclerc", "courses 12.5 €", "8 euros kebab", "sans montant"] {
        print("  Dépense « \(t) » → \(BrainlessBuddy.parseExpense(t).map { "\($0.0) € · \($0.1)" } ?? "refusée")")
    }
    exit(0)
}
// « PetitClaude --stats » : ses statistiques telles qu'enregistrées (mises à jour chaque minute)
if args.contains("--stats") {
    MainActor.assumeIsolated { print(Stats(readOnly: true).report()) }
    exit(0)
}
// « PetitClaude --vps install [machine]|uninstall|status » : les chats de Claude Code sur ton VPS
if let i = args.firstIndex(of: "--vps") {
    let what = i + 1 < args.count ? args[i + 1] : "status"
    let saved = MainActor.assumeIsolated { Settings.shared["vps"] }
    let host = (i + 2 < args.count ? args[i + 2] : nil) ?? saved ?? (what == "install" ? Remote.configHosts().first : nil)
    func tell(_ h: String) {
        DistributedNotificationCenter.default().postNotificationName(ClaudeLink.notificationName, object: nil,
                                                                     userInfo: ["ev": "vps", "host": h], deliverImmediately: true)
    }
    guard let h = host else { print("Pas de VPS branché. Pour le brancher : --vps install <machine de ~/.ssh/config>"); exit(what == "install" ? 1 : 0) }
    do {
        switch what {
        case "install":
            try Remote.install(h)
            tell(h)
            print("Branché sur \(h) : le petit Claude lit ses événements par ssh (pour les prochaines conversations).")
        case "uninstall":
            try Remote.uninstall(h)
            tell("")
            print("Débranché de \(h).")
        default:
            print(try Remote.isInstalled(h) ? "Hooks du petit Claude installés sur \(h)." : "Pas de hooks du petit Claude sur \(h).")
        }
        exit(0)
    } catch {
        FileHandle.standardError.write("Erreur : \(error.localizedDescription)\n".data(using: .utf8)!)
        exit(1)
    }
}
// « PetitClaude --visites » : la boîte aux lettres des visites entre petits Claude.
// « statut » lit seulement la copie locale. « sync » et « envoyer <id> <visite|mot|tresor> [texte ou trésor] » synchronisent
// et lisent le courrier : à utiliser pour les essais, avec PETITCLAUDE_VISITES_REMOTE, _DOSSIER et _ID.
if let i = args.firstIndex(of: "--visites") {
    let what = i + 1 < args.count ? args[i + 1] : "statut"
    // Le direct, pour les essais : chiffrer / déchiffrer avec une clé donnée, écouter le salon, envoyer un mot en direct
    if what == "chiffre" || what == "dechiffre" {
        guard args.count > i + 3, let k = LiveLink.keys(args[i + 2]) else { print("Usage : --visites chiffre|dechiffre <clé base64> <texte>"); exit(1) }
        if what == "chiffre" { print(LiveLink.encrypt(Data(args[i + 3].utf8), enc: k.enc, mac: k.mac) ?? "échec") }
        else { print(LiveLink.decrypt(args[i + 3], enc: k.enc, mac: k.mac).map { String(decoding: $0, as: UTF8.self) } ?? "signature invalide") }
        exit(0)
    }
    if what == "ecoute" || what == "direct" {
        MainActor.assumeIsolated {
            let cfg = Settings.shared
            let id = ProcessInfo.processInfo.environment["PETITCLAUDE_VISITES_ID"] ?? cfg["visiteId"] ?? VisitBox.makeId()
            guard let salon = VisitBox.shared.localSalon() else { print("Pas de salon.json dans \(VisitBox.shared.dir.path)"); exit(1) }
            let live = LiveLink.shared
            if what == "ecoute" {
                let seconds = Double(i + 2 < args.count ? args[i + 2] : "30") ?? 30
                live.configure(topic: salon.topic, keyB64: salon.key, myId: id) { d in
                    print("Reçu en direct pour \(id) : \(d["type"] ?? "?") de \(d["deNom"] ?? "") (\(d["de"] ?? "")) \(d["texte"] ?? d["tresor"] ?? "")")
                }
                print("J'écoute le salon pendant \(Int(seconds)) s en tant que \(id)…")
                RunLoop.main.run(until: Date().addingTimeInterval(seconds))
                print(live.connected ? "Toujours connecté." : "Pas connecté au relais.")
            } else {
                guard args.count > i + 3 else { print("Usage : --visites direct <id> [mot|emote|pfc|statut] <texte>"); exit(1) }
                let type = args.count > i + 4 ? args[i + 3] : "mot", texte = args.count > i + 4 ? args[i + 4] : args[i + 3]
                live.configure(topic: salon.topic, keyB64: salon.key, myId: id) { _ in }
                let me = VisitBox.Me(id: id, nom: cfg["prenom"] ?? "", skin: cfg["skin"] ?? "classique")
                let done = DispatchSemaphore(value: 0)
                let result = SendableBox(value: NSMutableString())
                live.send(to: args[i + 2], letter: VisitBox.letter(from: me, type: type, texte: texte)) { ok in
                    result.value.setString(ok ? "envoyé en direct" : "échec")
                    done.signal()
                }
                _ = done.wait(timeout: .now() + 10)
                print("\(type) pour \(args[i + 2]) : \(result.value)")
            }
        }
        exit(0)
    }
    MainActor.assumeIsolated {
        let cfg = Settings.shared
        let id = ProcessInfo.processInfo.environment["PETITCLAUDE_VISITES_ID"] ?? cfg["visiteId"] ?? VisitBox.makeId()
        let me = VisitBox.Me(id: id, nom: cfg["prenom"] ?? "", skin: cfg["skin"] ?? "classique")
        let box = VisitBox.shared
        print("Identifiant : \(id) · dépôt : \(box.remote ?? "aucun") · dossier : \(box.dir.path)")
        var friends = box.friends(me)
        if what == "sync" || what == "envoyer" {
            if what == "envoyer" {
                guard args.count > i + 3 else { print("Usage : --visites envoyer <id> <visite|mot|tresor> [texte ou trésor]"); exit(1) }
                let type = args[i + 3], extra = args.count > i + 4 ? args[i + 4] : nil
                box.send(to: args[i + 2], from: me, type: type, texte: type == "mot" ? extra : nil, tresor: type == "tresor" ? extra : nil)
            }
            let (letters, f, error) = box.syncBlocking(me)
            friends = f
            for l in letters { print("Lettre : \(l.type) de \(l.who) (\(l.de), skin \(l.deSkin)) \(l.texte ?? l.tresor ?? "")") }
            if let e = error { print("Souci : \(e)") }
        }
        for f in friends { print("Ami : \(f.id) · \(f.name) · \(f.skin) · \(f.os) · \(f.online ? "en ligne" : "absent")") }
    }
    exit(0)
}
// « PetitClaude --hooks install|uninstall|status » : brancher Claude Code depuis le terminal
if let i = args.firstIndex(of: "--hooks") {
    let what = i + 1 < args.count ? args[i + 1] : "status"
    do {
        switch what {
        case "install": try ClaudeLink.install(); print("Branché sur Claude Code (\(ClaudeLink.settingsURL.path)).")
        case "uninstall": try ClaudeLink.uninstall(); print("Débranché de Claude Code.")
        default: print(ClaudeLink.isInstalled ? "Branché sur Claude Code." : "Pas branché sur Claude Code.")
        }
        exit(0)
    } catch {
        FileHandle.standardError.write("Erreur : \(error.localizedDescription)\n".data(using: .utf8)!)
        exit(1)
    }
}

final class AppDelegate: NSObject, NSApplicationDelegate {
    var pet: Pet?

    func applicationDidFinishLaunching(_ notification: Notification) {
        // Une seule instance
        let me = NSRunningApplication.current.processIdentifier
        if let id = Bundle.main.bundleIdentifier,
           NSRunningApplication.runningApplications(withBundleIdentifier: id).contains(where: { $0.processIdentifier != me }) {
            // Déjà lancé : on lui dit de sortir de sa cachette
            DistributedNotificationCenter.default().postNotificationName(ClaudeLink.notificationName, object: nil,
                                                                         userInfo: ["ev": "reveal"], deliverImmediately: true)
            NSApp.terminate(nil)
            return
        }
        pet = Pet()
    }

    func applicationWillTerminate(_ notification: Notification) {
        MainActor.assumeIsolated {
            pet?.stats.save()
            pet?.remote.stop()
        }
    }

    // Tu rouvres l'appli (Finder, Spotlight) alors qu'il tourne déjà : il sort de sa cachette
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        MainActor.assumeIsolated { pet?.reveal() }
        return false
    }
}

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()

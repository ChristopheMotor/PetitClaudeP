// Entre amis, en direct : les émotes (coucou, cœur, fou rire, danse), pierre-feuille-ciseaux,
// « Le petit Claude de … vient d'arriver ! », le statut « occupé » (les messages attendent en silence)
// et l'historique de la discussion (discussions.json, la fenêtre est dans ChatWindow.swift).
// Même format que la version Windows : VISITES.md, section « Émotes, jeux et statut ».
import AppKit

// Une partie de pierre-feuille-ciseaux en cours avec un ami
struct PfcGame {
    let id: String
    var mine: String?
    var theirs: String?
}

// Une ligne de la discussion (même format que discussions.json sur Windows)
struct ChatLine: Codable {
    var ami: String
    var nom: String?
    var texte: String
    var heure: String
    var moi: Bool
}

extension Pet {
    static let emoteText = ["coucou": "👋 coucou", "coeur": "❤️ un cœur", "rire": "😂 un fou rire", "danse": "💃 une petite danse"]
    static let pfcIcon = ["pierre": "✊", "feuille": "✋", "ciseaux": "✌️"]

    // Occupé : le mode streaming, une vidéo, ou une appli en plein écran où il ne te suit pas
    var iAmBusy: Bool { streaming || lurking || (frontFullScreen && !fullScreenToo) }

    // Son statut : le dernier reçu en direct s'il est plus récent que sa présence
    func friendBusy(_ f: Friend) -> Bool {
        if let d = busyFromDirect[f.id], d.at > (f.vu ?? .distantPast) { return d.busy }
        return f.occupe
    }

    // ---------- Chaque seconde ----------
    func friendsTick(_ now: Date) {
        guard visitsOn else { return }
        if fullScreenToo { frontFullScreen = false }
        else if companionCounter % 3 == 0 { frontFullScreen = WindowScan.frontIsFullScreen() }

        // Mon statut change : je préviens tout de suite mes amis qui écoutent le direct (la présence le dit aussi)
        let busy = iAmBusy
        if busy != wasBusy {
            wasBusy = busy
            for f in friends where f.online && f.can("statut") { sendTo(f, type: "statut", texte: busy ? "occupe" : "libre", directOnly: true) }
        }
        // De retour (et visible) : le récap de ce qui est arrivé pendant ce temps
        if !busy && missedWhileBusy > 0 && !hiding && !dragging && bubble == nil && onFloor {
            let n = missedWhileBusy
            missedWhileBusy = 0
            comeDown()
            say("Pendant que tu étais occupé, tu as reçu \(n) message\(n > 1 ? "s" : "").", 12, hint: "Clique pour les lire") { [weak self] in
                self?.openChat(nil)
            }
        }
    }

    // Un ami vient de passer en ligne : une bulle le dit, un clic lui fait coucou
    func noticeArrivals(_ ids: Set<String>) {
        guard !ids.isEmpty, bavard, !iAmBusy, !hiding, awaySince == nil, Date() >= silenceUntil, bubble == nil,
              let f = friends.first(where: { ids.contains($0.id) && $0.id != visitorFrom }) else { return }
        comeDown()
        let emotes = f.can("emotes")
        say("Le petit Claude de \(f.name) vient d'arriver !", 10, hint: emotes ? "Clique pour lui faire coucou" : "Clique pour lui écrire") { [weak self] in
            if emotes { self?.sendEmote(f, "coucou") } else { self?.openChat(f.id) }
        }
    }

    // ---------- Les messages spéciaux (jamais un visiteur) ----------
    func handleSpecial(_ m: VisitLetter) {
        specialsFrom.insert(m.de)   // il comprend les émotes et les jeux
        switch m.type {
        case "statut":
            busyFromDirect[m.de] = (m.texte == "occupe", Date())
            chatWindow?.reload()
        case "emote":
            guard let e = m.texte, let label = Pet.emoteText[e] else { return }
            addChat(m.de, m.who, label, moi: false)
            // Occupé, caché, ou déjà devant la discussion : pas d'animation en plus
            if iAmBusy || hiding || chatInFront { return }
            showEmote(e, from: m)
        case "pfc":
            receivePfc(m)
        default:
            break
        }
    }

    // Le petit Claude de l'ami surgit dans le coin et fait le geste ; le tien répond
    func showEmote(_ e: String, from m: VisitLetter) {
        emoteWindow?.close()
        let v = VisitorWindow(host: self, skinId: m.deSkin, name: m.who, emote: e)
        emoteWindow = v
        v.onLeft = { [weak self, weak v] in
            if let s = self, s.emoteWindow === v { s.emoteWindow = nil }
        }
        comeDown()
        let free = onFloor && [.idle, .walk, .sit].contains(st)
        switch e {
        case "coucou": if free { setState(.wave, 70) }
        case "coeur": if onFloor { hop(1.6) }
        case "rire": if free { setState(.cheer, 40) }
        case "danse": if free { danceUntil = Date().addingTimeInterval(5); setState(.dance, 160) }
        default: break
        }
    }

    @discardableResult
    func sendEmote(_ f: Friend, _ e: String) -> String? {
        guard let label = Pet.emoteText[e] else { return "émote inconnue" }
        guard f.can("emotes") else { return "Son petit Claude ne connaît pas encore les émotes." }
        // Une rafale de clics : une émote par seconde au plus (le relais refuse les rafales)
        guard Date().timeIntervalSince(lastEmoteAt) >= 1 else { return nil }
        lastEmoteAt = Date()
        // En direct, pas de boîte aux lettres si le relais refuse : une émote en retard ne sert à rien
        sendTo(f, type: "emote", texte: e, directOnly: (f.direct || directFrom.contains(f.id)) && LiveLink.shared.ready)
        addChat(f.id, f.name, label, moi: true)
        if !chatInFront && e == "coucou" && onFloor && [.idle, .walk, .sit].contains(st) { setState(.wave, 50) }
        return nil
    }

    // ---------- Pierre-feuille-ciseaux ----------
    // Un message « pfc » : texte = "<partie>|<choix>". Celui qui lance envoie son choix, l'autre répond
    // avec le sien et le même identifiant de partie ; chacun calcule le résultat.
    @discardableResult
    func playPfc(_ f: Friend, _ choice: String) -> String? {
        guard Pet.pfcIcon[choice] != nil else { return "choix inconnu" }
        guard f.can("pfc") else { return "Son petit Claude ne connaît pas encore ce jeu." }
        var g = pfcGames[f.id] ?? PfcGame(id: Pet.gameId())
        if g.mine != nil { g = PfcGame(id: Pet.gameId()) }   // la partie d'avant attendait encore : on en lance une autre
        g.mine = choice
        pfcGames[f.id] = g
        sendTo(f, type: "pfc", texte: "\(g.id)|\(choice)")
        if g.theirs == nil { addChat(f.id, f.name, "✊✋✌️ Je te défie à pierre-feuille-ciseaux !", moi: true) }
        else { finishPfc(f.id, f.name, g) }
        return nil
    }

    private static func gameId() -> String {
        String(UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased().prefix(8))
    }

    func receivePfc(_ m: VisitLetter) {
        let parts = (m.texte ?? "").split(separator: "|", omittingEmptySubsequences: false).map(String.init)
        guard parts.count == 2, !parts[0].isEmpty, Pet.pfcIcon[parts[1]] != nil else { return }
        var g = pfcGames[m.de]
        // Une nouvelle partie lancée par l'ami (si on a lancé en même temps, son choix répond au mien)
        if g == nil || (g!.id != parts[0] && !(g!.mine != nil && g!.theirs == nil)) { g = PfcGame(id: parts[0]) }
        g!.theirs = parts[1]
        pfcGames[m.de] = g
        if g!.mine == nil {
            addChat(m.de, m.who, "✊✋✌️ Je te défie à pierre-feuille-ciseaux ! À toi de choisir.", moi: false)
            if iAmBusy { missedWhileBusy += 1 }
            else if !chatInFront && !hiding {
                comeDown()
                say("Le petit Claude de \(m.who) te défie à pierre-feuille-ciseaux !", 15, hint: "Clique pour jouer") { [weak self] in
                    self?.openChat(m.de)
                }
            }
        } else {
            finishPfc(m.de, m.who, g!)
        }
    }

    func finishPfc(_ id: String, _ who: String, _ g: PfcGame) {
        pfcGames[id] = nil
        guard let mine = g.mine, let theirs = g.theirs, let a = Pet.pfcIcon[mine], let b = Pet.pfcIcon[theirs] else { return }
        let beats = ["pierre": "ciseaux", "feuille": "pierre", "ciseaux": "feuille"]
        let r = mine == theirs ? 0 : beats[mine] == theirs ? 1 : -1
        var sc = pfcScoreParts(id)
        sc[r > 0 ? 0 : r < 0 ? 1 : 2] += 1
        cfg["pfc_" + id] = sc.map(String.init).joined(separator: "-")
        let res = "\(a) contre \(b) : \(r > 0 ? "tu gagnes !" : r < 0 ? "tu perds…" : "égalité !")  (\(sc[0]) - \(sc[1]))"
        addChat(id, who, res, moi: true)
        if r > 0 && onFloor && [.idle, .walk, .sit].contains(st) { setState(.cheer, 40) }
        if !chatInFront && !iAmBusy && !hiding {
            say(res.replacingOccurrences(of: "tu gagnes", with: "on a gagné").replacingOccurrences(of: "tu perds", with: "on a perdu"), 6)
        }
    }

    // Le score contre un ami : gagné - perdu - égalité (comme sur Windows)
    func pfcScoreParts(_ id: String) -> [Int] {
        var s = [0, 0, 0]
        for (i, p) in (cfg["pfc_" + id] ?? "").split(separator: "-").prefix(3).enumerated() { s[i] = Int(p) ?? 0 }
        return s
    }

    func pfcScore(_ id: String) -> String? {
        let s = pfcScoreParts(id)
        return s.reduce(0, +) == 0 ? nil : "\(s[0]) - \(s[1])"
    }

    // ---------- La discussion ----------
    private var chatFile: URL { Paths.dir.appendingPathComponent("discussions.json") }

    var chat: [ChatLine] {
        if let c = chatLines { return c }
        let c = (try? Data(contentsOf: chatFile)).flatMap { try? JSONDecoder().decode([ChatLine].self, from: $0) } ?? []
        chatLines = c
        return c
    }

    func addChat(_ ami: String, _ nom: String, _ texte: String, moi: Bool) {
        var c = chat
        c.append(ChatLine(ami: ami, nom: nom, texte: texte, heure: VisitBox.stamp(), moi: moi))
        if c.count > 400 { c.removeFirst(c.count - 400) }
        chatLines = c
        let enc = JSONEncoder()
        enc.outputFormatting = [.withoutEscapingSlashes]
        do { try enc.encode(c).write(to: chatFile, options: .atomic) } catch { Log.error("Discussion : \(error)") }
        chatWindow?.reload()
    }

    // La discussion est ouverte devant toi : pas besoin de bulle en plus
    var chatInFront: Bool {
        guard let w = chatWindow?.window else { return false }
        return NSApp.isActive && w.isKeyWindow && w.isVisible
    }

    func openChat(_ friendId: String?) {
        if chatWindow == nil {
            chatWindow = ChatWindow(refresh: { [weak self] in self?.chatData() ?? ChatData() },
                                    send: { [weak self] action, to, texte in self?.chatSend(action, to: to, texte: texte) })
        }
        chatWindow?.show(friend: friendId, near: panel.frame)
    }

    // Ce que montre la fenêtre : les amis (en ligne d'abord), et ceux qui t'ont écrit mais ne sont plus là
    func chatData() -> ChatData {
        var list = friends.sorted { ($0.online ? 0 : 1, $0.name) < ($1.online ? 0 : 1, $1.name) }.map { chatFriend($0, online: $0.online) }
        var known = Set(list.map(\.id))
        let blocked = blockedFriends
        for l in chat.reversed() where !known.contains(l.ami) && blocked[l.ami] == nil {
            known.insert(l.ami)
            list.append(chatFriend(friend(l.ami, name: l.nom ?? ""), online: false))
        }
        return ChatData(friends: list, lines: chat.filter { blocked[$0.ami] == nil },
                        canVisit: !hiding && visitingName == nil && visitor == nil)
    }

    private func chatFriend(_ f: Friend, online: Bool) -> ChatFriend {
        let g = pfcGames[f.id]
        return ChatFriend(id: f.id, name: f.name, icon: Pet.skinIcon(Skin.named(f.skin), size: 22), online: online,
                          direct: f.direct || directFrom.contains(f.id), busy: friendBusy(f),
                          emotes: f.can("emotes"), pfc: f.can("pfc"), score: pfcScore(f.id),
                          yourTurn: g != nil && g!.mine == nil, waiting: g?.mine != nil && g?.theirs == nil)
    }

    // Un bouton de la fenêtre : un mot, une visite, une émote ou un choix de pierre-feuille-ciseaux
    func chatSend(_ action: String, to id: String, texte: String?) {
        let f = friend(id, name: chat.last { $0.ami == id && $0.nom != nil }?.nom ?? "")
        switch action {
        case "visite": goVisit(f, type: "visite")
        case "emote": if let e = sendEmote(f, texte ?? "") { Log.error("Émote : \(e)") }
        case "pfc": if let e = playPfc(f, texte ?? "") { Log.error("Pierre-feuille-ciseaux : \(e)") }
        default:
            let t = (texte ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
            if !t.isEmpty { goVisit(f, type: "mot", texte: String(t.prefix(300))) }
        }
        chatWindow?.reload()
    }
}

extension WindowScan {
    // L'appli de devant a-t-elle une fenêtre en plein écran ? (aussi grande que l'écran, barre des menus comprise)
    static func frontIsFullScreen() -> Bool {
        guard let app = NSWorkspace.shared.frontmostApplication, app.processIdentifier != ProcessInfo.processInfo.processIdentifier,
              let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] else { return false }
        let sizes = NSScreen.screens.map(\.frame.size)
        for w in list where (w[kCGWindowOwnerPID as String] as? Int32) == app.processIdentifier && (w[kCGWindowLayer as String] as? Int) == 0 {
            guard let dict = w[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: dict) else { continue }
            if sizes.contains(where: { abs($0.width - r.width) < 1 && abs($0.height - r.height) < 1 }) { return true }
        }
        return false
    }
}

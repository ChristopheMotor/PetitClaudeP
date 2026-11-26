// Il s'ambiance : quand tu es sur Spotify (ou Musique, Deezer, Tidal) et que ça joue, il danse presque tout le temps.
// Quand la musique joue en fond, il fait une petite danse de temps en temps.
// Spotify et Musique préviennent tout seuls quand un titre démarre ou s'arrête (pas besoin de permission) :
// il sait donc si ça joue vraiment, et il commente parfois le titre.
import AppKit

extension Pet {
    static let danceApps: Set<String> = ["com.spotify.client", "com.apple.music", "com.deezer.deezer-desktop", "com.tidal.desktop"]
    static let musicNotifications = ["com.spotify.client.PlaybackStateChanged", "com.apple.Music.playerInfo"]

    // Tu es sur l'appli de musique (et elle n'est pas en pause, à notre connaissance)
    var musicFront: Bool { onMusicApp && musicPlaying != false }
    // De la musique : devant toi, ou qui joue en fond
    var musicOn: Bool { musicFront || musicPlaying == true }

    func listenToMusic() {
        for name in Pet.musicNotifications {
            DistributedNotificationCenter.default().addObserver(self, selector: #selector(onMusic(_:)), name: Notification.Name(name), object: nil)
        }
        NSWorkspace.shared.notificationCenter.addObserver(self, selector: #selector(onAppQuit(_:)),
                                                          name: NSWorkspace.didTerminateApplicationNotification, object: nil)
    }

    // Toutes les secondes : l'appli au premier plan
    func checkMusicApp(_ frontID: String?) {
        let wasOn = musicOn
        onMusicApp = Pet.danceApps.contains(frontID?.lowercased() ?? "")
        if musicOn && !wasOn { startDancing() }   // tu viens d'ouvrir Spotify
    }

    func startDancing() {
        guard onFloor, [.idle, .walk, .sit, .wave].contains(st), !hiding, !dragging else { return }
        setState(.dance, Int.random(in: 300...600))
    }

    @objc func onMusic(_ n: Notification) {
        let info = n.userInfo ?? [:]
        let wasOn = musicOn
        musicPlaying = (info["Player State"] as? String) == "Playing"
        guard musicPlaying == true else { return }
        let name = (info["Name"] as? String) ?? ""
        let artist = (info["Artist"] as? String) ?? ""
        let id = (info["Track ID"] as? String) ?? (info["PersistentID"] as? NSNumber)?.stringValue ?? name + "|" + artist
        let newTrack = !id.isEmpty && id != lastTrack
        if newTrack {
            lastTrack = id
            cfg["dernierTitre"] = id
            trackStarted = Date()   // compté dans ses stats s'il joue encore dans 30 secondes (pas les titres passés)
            sayTrack(name, artist)
        }
        if !wasOn || newTrack { startDancing() }
    }

    @objc func onAppQuit(_ n: Notification) {
        let app = n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication
        if Pet.danceApps.contains(app?.bundleIdentifier?.lowercased() ?? "") { musicPlaying = false }
    }

    // De temps en temps, un mot sur le titre qui démarre
    func sayTrack(_ name: String, _ artist: String) {
        let now = Date()
        guard !name.isEmpty, canTalk, onFloor, !hiding, now.timeIntervalSince(lastTrackSaid) >= 600, Int.random(in: 0..<3) == 0 else { return }
        lastTrackSaid = now
        let t = name.count > 40 ? String(name.prefix(39)) + "…" : name
        let a = artist.count > 30 ? String(artist.prefix(29)) + "…" : artist
        let lines = buddy.taquin
            ? ["Encore « \(t) » ? Bon, je danse quand même.", "« \(t) »… tes goûts musicaux m'étonnent toujours.", "Monte le son, c'est « \(t) » !"]
            : ["Oh, « \(t) » ! J'adore ce son.", "« \(t) », ça groove !", "Allez, on danse sur « \(t) » !"]
            + (a.isEmpty ? [] : ["« \(t) » de \(a) ! Bon choix."])
        say(lines.pick(), 4)
    }

    // ---------- Le dessin de la danse ----------
    // Un temps toutes les 16 tics (environ 125 battements par minute)
    var beatIndex: Int { (frame / 16) % 4 }          // 0 : bras droit levé, 1 : bras en bas, 2 : bras gauche, 3 : les deux
    var danceHop: CGFloat { st == .dance ? CGFloat(abs(sin(Double(frame) / 16 * .pi))) * 2.5 : 0 }
    var danceSway: CGFloat { st == .dance ? CGFloat(sin(Double(frame) / 16 * .pi)) * 1.5 : 0 }

    // Des notes de couleur qui montent de chaque côté de lui
    func drawNotes(_ g: CGContext, _ ox: CGFloat, _ oy: CGFloat, top: CGFloat) {
        for k in 0..<2 {
            let t = (frame + k * 24) % 48
            let x: CGFloat = k == 0 ? -1.6 + CGFloat(t) * 0.02 : 11.4 - CGFloat(t) * 0.02
            let y0 = min(top, 0) - 0.4, y1 = 1.5 - self.top          // elle s'arrête avant le haut de sa fenêtre
            let y = y0 - max(1.2, y0 - y1) * CGFloat(t) / 47
            let c = C.rgbLeds[(frame / 48 + k) % 3]
            px(g, c, ox, oy, x, y, 0.7, 0.55)               // la tête de la note
            px(g, c, ox, oy, x + 0.5, y - 1.3, 0.2, 1.4)    // la hampe
            px(g, c, ox, oy, x + 0.5, y - 1.3, 0.6, 0.3)    // le crochet
        }
    }
}

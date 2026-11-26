// Le petit Claude : il vit en bas de l'écran, se balade, dort, grimpe aux bords,
// se fait attraper et lancer, te rappelle de boire et te prévient quand Claude Code a fini.
import AppKit

enum St { case idle, walk, sit, jump, fall, drag, sleep, yawn, cheer, sulk, climb, hang, juggle, pushups, yoyo, read, wave, ceiling, enter, monitor, leave, away, peek, dance }

@MainActor
final class Reminder {
    let key: String, label: String, minutes: Double, lines: [String]
    var next: Date
    var on: Bool {
        get { Settings.shared.bool("rappel_" + key, true) }
        set { Settings.shared.setBool("rappel_" + key, newValue) }
    }
    init(_ key: String, _ label: String, _ minutes: Double, _ lines: [String]) {
        self.key = key; self.label = label; self.minutes = minutes; self.lines = lines
        next = Date().addingTimeInterval(minutes * 60)
    }
}

// Petit outil pour les menus : un bouton qui lance une fonction
@MainActor
final class MenuAction: NSObject {
    let run: () -> Void
    init(_ run: @escaping () -> Void) { self.run = run }
    @objc func fire() { run() }
}

@MainActor
final class PetView: NSView {
    weak var pet: Pet?
    override var isFlipped: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func draw(_ dirtyRect: NSRect) {
        if let ctx = NSGraphicsContext.current?.cgContext { pet?.draw(ctx) }
    }
    override func mouseDown(with e: NSEvent) { pet?.mouseDown() }
    override func mouseDragged(with e: NSEvent) { pet?.mouseDragged() }
    override func mouseUp(with e: NSEvent) { pet?.mouseUp() }
    override func rightMouseDown(with e: NSEvent) { pet?.showMenu(e, in: self) }
}

@MainActor
final class Pet: NSObject {
    // Un « pixel » du personnage = 4 points
    let S: CGFloat = 4
    let side: CGFloat = 4   // colonnes libres de chaque côté pour les accessoires
    let top: CGFloat = 5    // lignes libres au-dessus de sa tête
    var W: CGFloat { (11 + 2 * side) * S }
    var H: CGFloat { (top + 8) * S }

    let panel: NSPanel
    let view = PetView()
    let buddy = Companion()
    let stats: Stats                   // ses statistiques (clic droit > Ses stats)
    var statsWindow: StatsWindow?
    let remote = RemoteLink()          // les chats de Claude Code sur ton VPS (Remote.swift)
    var walkedPoints: CGFloat = 0      // ses pas depuis la dernière seconde
    let cfg = Settings.shared

    // Position (coin bas-gauche de sa fenêtre) et vitesse
    var x: CGFloat = 0, y: CGFloat = 0, vx: CGFloat = 0, vy: CGFloat = 0
    let gravity: CGFloat = 0.75
    var st: St = .fall
    var stTicks = 0
    var frame = 0
    var dir: CGFloat = 1
    var squash: CGFloat = 0
    // Sa vitesse (clic droit > Vitesse) : marche, escalade, plafond, pas, et lancers en mode balle
    var speed = CGFloat(Double(Settings.shared["vitesse"] ?? "") ?? 1)
    var moveClock: CGFloat = 0        // avance de « speed » à chaque tic : le rythme de ses pas
    var moveFrame: Int { Int(moveClock) }
    static let speeds: [(value: CGFloat, label: String)] = [(1, "Normale"), (1.5, "Rapide (×1,5)"), (2, "Très rapide (×2)"), (3, "Turbo (×3)")]
    var bouncing = false              // mode balle : il rebondit après un lancer
    var bounces = 0, lastBoing = 0, dizzyTicks = 0
    var wallSquash: CGFloat = 0
    var blink = 0
    var lookX: CGFloat = 0
    var hover = false
    var dust: [(x: CGFloat, y: CGFloat, vx: CGFloat, life: Int)] = []
    var area: NSRect = .zero       // zone utile de l'écran (sans la barre de menus ni le Dock)
    var screenFull: NSRect = .zero

    // Le sol : le bas de l'écran, ou le haut de la fenêtre où il est posé
    var ground: CGFloat { platform?.frame.maxY ?? area.minY }
    var wallMinX: CGFloat { area.minX - side * S }
    var wallMaxX: CGFloat { area.maxX - (side + 11) * S }
    var minX: CGFloat { platform.map { max(wallMinX, $0.frame.minX - (side + 1) * S) } ?? wallMinX }
    var maxX: CGFloat { platform.map { min(wallMaxX, $0.frame.maxX - (side + 10) * S) } ?? wallMaxX }
    var feetX: CGFloat { x + (side + 5.5) * S }
    var ceilingY: CGFloat { area.maxY - H + (top + skin.ceilingRow) * S }   // ses mains touchent le haut de l'écran

    // Souris
    var mouseIsDown = false, dragging = false
    var downAt = NSPoint.zero, grab = NSPoint.zero
    var samples: [(p: NSPoint, t: TimeInterval)] = []
    var hardThrows: [Date] = []
    var sulkPending = false
    var lastTouch = Date(), lastBored = Date(), lastChat = Date()

    // Présence
    var awaySince: Date?
    var sleepingBecauseAway = false
    var napTicks = 900
    var climbSide: CGFloat = 0
    var platform: OtherWindow?        // la fenêtre sur laquelle il est posé
    var windows: [OtherWindow] = []
    var windowsFrame = -100
    var lastWindowJump = Date()
    var lastSpace: Int?
    var enterTargetX: CGFloat = 0
    var sessionTools: [String: String] = [:]   // l'outil de chaque conversation (pour ses écrans)

    // Ce que tu fais (accessoires)
    var activity: String?

    // La musique : il danse dessus (Music.swift)
    var musicPlaying: Bool?           // nil : on ne sait pas encore si Spotify joue
    var onMusicApp = false            // Spotify (ou Musique…) est au premier plan
    var lastTrack = Settings.shared["dernierTitre"] ?? ""
    var trackStarted: Date?           // le titre en cours compte comme écouté après 30 secondes
    var lastTrackSaid = Date.distantPast
    var danceFrames = 0               // ses tics de danse depuis la dernière seconde

    // Les visites entre petits Claude (Visits.swift)
    var friends: [Friend] = []
    var visitor: VisitorWindow?       // le petit Claude d'un ami, venu le voir
    var visitorName: String?
    var visitorFrom: String?          // son identifiant
    var pendingLetters: [VisitLetter] = []
    var visitingName: String?         // il est parti chez le petit Claude de…
    var visitAwayUntil: Date?
    var nextVisitSync = Date().addingTimeInterval(40)
    var nextAutoVisit = Date().addingTimeInterval(Double.random(in: 60...150) * 60)
    var visitSyncing = false
    var lastVisitError: String?
    var chatUntil = Date.distantPast   // on se parle : la boîte aux lettres est relevée toutes les 20 s
    var awayFor: TimeInterval = 120    // la durée de sa visite (75 s pour porter un trésor)

    // Entre amis (Friends.swift) et la fenêtre de discussion (ChatWindow.swift)
    var chatWindow: ChatWindow?
    var chatLines: [ChatLine]?        // lu dans discussions.json au premier besoin
    var emoteWindow: VisitorWindow?   // le petit Claude d'un ami qui fait coucou dans le coin
    var pfcGames: [String: PfcGame] = [:]
    var busyFromDirect: [String: (busy: Bool, at: Date)] = [:]
    var directFrom: Set<String> = []  // ceux qui nous ont écrit en direct depuis le lancement
    var specialsFrom: Set<String> = []   // ceux qui nous ont envoyé une émote, un jeu ou un statut
    var missedWhileBusy = 0           // messages arrivés pendant que tu étais occupé
    var wasBusy = false
    var frontFullScreen = false       // l'appli de devant est en plein écran
    var onlineFriends: Set<String>?   // qui était en ligne à la synchronisation d'avant
    var onlineCheckedAt = Date.distantPast
    var danceUntil = Date.distantPast // une danse demandée par un ami, même sans musique
    var lastEmoteAt = Date.distantPast

    // Son skin (clic droit > Son skin)
    var skin = Skin.named(Settings.shared["skin"])

    // Sa cachette : pendant tes vidéos ou en mode streaming, il sort de l'écran
    var streaming = false
    var videoNow = false              // tu regardes YouTube, Twitch ou Crunchyroll
    var videoOffSince: Date?
    var videoChecking = false
    var ignoreVideo = false           // tu l'as fait revenir pendant la vidéo
    var peekSession: String?          // la conversation à ouvrir si tu cliques sur sa tête
    var peekBase: CGFloat = 0         // le bord d'où il dépasse
    var peekRise: CGFloat = 0         // 0 : caché, 1 : la tête dépasse
    var waveTicks = 0                 // il te fait coucou de la main
    var fakeVideoUntil = Date.distantPast   // « --demo video »
    var statusItem: NSStatusItem?
    var hideForVideo: Bool {
        get { cfg.bool("cacheVideo", true) }
        set { cfg.setBool("cacheVideo", newValue) }
    }
    // Il te suit aussi dans les applis en plein écran (ça se coupe dans le clic droit)
    var fullScreenToo: Bool {
        get { cfg.bool("pleinEcran", true) }
        set { cfg.setBool("pleinEcran", newValue) }
    }
    var baseBehavior: NSWindow.CollectionBehavior {
        fullScreenToo ? Pet.normalBehavior.union(.fullScreenAuxiliary) : Pet.normalBehavior
    }
    var wantHidden: Bool { streaming || (hideForVideo && videoNow && !ignoreVideo) || visitAwayUntil != nil }
    var hiding: Bool { st == .leave || st == .away || st == .peek }

    // Claude Code
    var thinking: [String: Date] = [:], lastSeen: [String: Date] = [:], stoppedAt: [String: Date] = [:]
    var places: [String: ClaudeLink.Place] = [:]
    var lastPromptSession: String?
    var claudeTool: String?
    var toolUntil = Date.distantPast
    var scratchTicks = 0, worriedTicks = 0, alertTicks = 0

    // Bulles et réglages
    var bubble: Bubble?
    var silenceUntil = Date.distantPast
    var bavard: Bool {
        get { cfg.bool("bavard", true) }
        set { cfg.setBool("bavard", newValue) }
    }
    var greetPending = true
    var timer: Timer?
    var brainless: BrainlessBuddy!

    let reminders: [Reminder] = [
        Reminder("eau", "Boire de l'eau", 45, ["Hop, un verre d'eau !", "Petite gorgée ? Ton cerveau te dira merci.", "C'est l'heure de l'hydratation !"]),
        Reminder("yeux", "Reposer les yeux", 30, ["Regarde au loin pendant 20 secondes. Tes yeux te diront merci.", "Pause écran : fixe un point loin de toi quelques secondes.", "Cligne des yeux 10 fois, ça les hydrate !"]),
        Reminder("bouger", "Bouger", 60, ["Lève-toi et étire-toi une minute !", "Petit tour de la pièce ? Je garde l'écran.", "Debout ! Tes jambes s'ennuient."]),
        Reminder("posture", "Posture", 80, ["Dos droit, épaules relâchées.", "Vérification posture : tu es avachi ? Moi aussi un peu.", "Décrispe la mâchoire et baisse les épaules."]),
    ]

    static let linesOpen = ["J'ouvre Claude !", "C'est parti, j'appelle le grand frère.", "Une question ? Je t'ouvre Claude."]
    static let linesDrag = ["Hé ! Où on va ?", "Wiii !", "Doucement, j'ai le vertige !"]
    static let linesOuch = ["Aïe ! Encore !", "Atterrissage réussi… presque.", "Wouah ! On recommence ?"]
    static let linesChat = ["Je fais ma ronde, tout est calme.", "Psst : clic droit pour mes réglages.",
                            "Tu peux m'attraper et me lancer, j'adore voler.", "Je surveille le bas de l'écran. Rien à signaler.",
                            "Si tu bloques sur un truc, clique-moi !"]
    static let linesBravo = ["Bravo !", "Parfait, merci de prendre soin de toi.", "Top, je note !"]
    static let linesBack = ["Re ! Tu m'as manqué.", "Ah, te revoilà !", "Oh ! Je dormais pas, hein."]

    override init() {
        panel = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        stats = Stats()
        super.init()
        panel.setContentSize(NSSize(width: W, height: H))
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.level = .floating
        // Sur tous les bureaux, et par-dessus les applis en plein écran (sauf si tu le coupes)
        panel.collectionBehavior = baseBehavior
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.acceptsMouseMovedEvents = true
        view.frame = NSRect(x: 0, y: 0, width: W, height: H)
        view.pet = self
        panel.contentView = view

        updateScreen(NSScreen.main)
        // Il tombe du ciel en arrivant
        x = CGFloat.random(in: (minX + 100)...(maxX - 100))
        y = ground + 260
        st = .fall
        applyPosition()
        panel.orderFrontRegardless()

        let t = Timer(timeInterval: 0.03, target: self, selector: #selector(tick), userInfo: nil, repeats: true)
        RunLoop.main.add(t, forMode: .common)
        timer = t

        brainless = BrainlessBuddy(pet: self)

        // Changement de bureau : il arrive en marchant du côté d'où tu viens
        lastSpace = Spaces.index()
        NSWorkspace.shared.notificationCenter.addObserver(self, selector: #selector(spaceChanged),
                                                          name: NSWorkspace.activeSpaceDidChangeNotification, object: nil)

        DistributedNotificationCenter.default().addObserver(self, selector: #selector(onClaude(_:)),
                                                            name: ClaudeLink.notificationName, object: nil, suspensionBehavior: .deliverImmediately)
        listenToMusic()

        // Les chats de Claude Code sur ton VPS, lus en direct par ssh
        RemoteLink.closeLeftovers()
        remote.onEvent = { [weak self] info in self?.handleClaude(info) }
        if let h = cfg["vps"], !h.isEmpty { remote.start(h) }
    }

    // Pour dessiner des aperçus sans l'afficher (« --apercu-skins »)
    init(apercu: Void) {
        panel = NSPanel(contentRect: .zero, styleMask: [.borderless], backing: .buffered, defer: true)
        stats = Stats(readOnly: true)
        super.init()
    }

    static let normalBehavior: NSWindow.CollectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]

    // ---------- L'écran ----------
    func updateScreen(_ preferred: NSScreen? = nil) {
        let center = NSPoint(x: x + W / 2, y: y + H / 2)
        let scr = preferred ?? NSScreen.screens.first { $0.frame.contains(center) } ?? NSScreen.main ?? NSScreen.screens[0]
        area = scr.visibleFrame
        screenFull = scr.frame
    }

    func applyPosition() {
        let o = NSPoint(x: (x * 2).rounded() / 2, y: (y * 2).rounded() / 2)
        if panel.frame.origin != o { panel.setFrameOrigin(o) }
    }

    // Le rectangle de son corps à l'écran
    func bodyRect() -> NSRect {
        let r = NSRect(x: x + side * S, y: y, width: 11 * S, height: (8 - skin.topRow) * S)
        if st == .away { return .null }
        // Quand il dépasse du bord, seule la partie visible (avec ses mains) est cliquable
        if st == .peek { return NSRect(x: r.minX - S, y: peekBase, width: r.width + 2 * S, height: max(0, r.maxY - peekBase)) }
        return r
    }

    var onFloor: Bool {
        y <= ground + 0.5 && ![.fall, .jump, .climb, .hang, .ceiling, .drag, .leave, .away, .peek].contains(st)
    }

    var canTalk: Bool { bavard && bubble == nil && Date() >= silenceUntil }

    // Rien ne bouge vite : il peut se redessiner moins souvent (moins de travail pour le Mac)
    var calm: Bool {
        guard squash == 0, wallSquash == 0, dust.isEmpty, dizzyTicks == 0, !dragging, !bouncing else { return false }
        switch st {
        case .idle, .sit, .sleep, .yawn, .monitor, .hang, .read, .sulk: return true
        case .peek: return stTicks == 0 && waveTicks == 0 && abs(peekRise - (lurking ? skin.lurkRise : 0)) < 0.02   // il fait le guet sans bouger
        default: return false
        }
    }

    func setState(_ s: St, _ ticks: Int) { st = s; stTicks = ticks }

    // ---------- Toutes les 30 ms ----------
    @objc func tick() {
        frame += 1
        let now = Date()
        if frame % 30 == 0 && !hiding { updateScreen() }

        let mouse = NSEvent.mouseLocation
        let body = bodyRect()
        hover = body.insetBy(dx: -2, dy: -2).contains(mouse) && !dragging
        // Les clics passent à travers sa fenêtre, sauf sur lui
        let catchMouse = hover || dragging || mouseIsDown
        if panel.ignoresMouseEvents == catchMouse { panel.ignoresMouseEvents = !catchMouse }

        // Ses yeux suivent le curseur
        let dx = mouse.x - body.midX
        lookX = dx < -40 ? -0.5 : dx > 40 ? 0.5 : 0
        if blink > 0 { blink -= 1 } else if Int.random(in: 0..<160) == 0 { blink = 5 }
        if squash != 0 { squash *= 0.82; if abs(squash) < 0.03 { squash = 0 } }
        if wallSquash != 0 { wallSquash *= 0.75; if wallSquash < 0.03 { wallSquash = 0 } }
        if dizzyTicks > 0 { dizzyTicks -= 1 }
        moveClock += speed
        dust = dust.compactMap { d in d.life <= 1 ? nil : (d.x + d.vx, d.y - 0.03, d.vx * 0.95, d.life - 1) }
        if scratchTicks > 0 { scratchTicks -= 1 }
        if worriedTicks > 0 { worriedTicks -= 1 }
        if alertTicks > 0 { alertTicks -= 1 }
        if frame % 30 == 0 { slowTick(now) }
        if st == .dance { danceFrames += 1 }

        if !dragging {
            if platform != nil && st != .jump && st != .fall { trackPlatform() }
            let ox = x, oy = y
            step()
            if [.walk, .enter, .ceiling, .climb].contains(st) { walkedPoints += hypot(x - ox, y - oy) }
        }
        applyPosition()
        // Il se redessine à chaque tic quand il bouge, 1 tic sur 3 quand il est calme, presque jamais quand il est caché
        if st == .away ? frame % 30 == 0 : !calm || frame % 3 == 0 { view.needsDisplay = true }
        bubble?.follow(pet: panel.frame, headTop: panel.frame.maxY - top * S, visible: onFloor || st == .sulk, screen: area)
    }

    func step() {
        switch st {
        case .fall, .jump:
            if bouncing { stepBounce(); break }
            let prevY = y
            vy -= gravity
            x += vx; y += vy
            if x < wallMinX { x = wallMinX; vx = -vx * 0.6 }
            if x > wallMaxX { x = wallMaxX; vx = -vx * 0.6 }
            let roof = screenFull.maxY - H
            if y > roof { y = roof; vy = -abs(vy) * 0.5 }
            // Il se pose sur le haut d'une fenêtre s'il passe dessus
            if let w = windowLanding(prevY: prevY) { platform = w; stats.add("fenetres"); land() }
            else if y <= ground { land() }
        case .climb:
            // Il grimpe tout en haut de l'écran
            y += 2.6 * speed
            if y >= ceilingY {
                y = ceilingY
                if Int.random(in: 0..<100) < 65 {
                    // Puis il s'accroche au plafond et avance une main après l'autre
                    dir = -climbSide
                    setState(.ceiling, Int.random(in: 150...450))
                } else {
                    setState(.hang, Int.random(in: 60...150)) // ou il reste un peu dans le coin, puis saute
                }
            }
        case .hang:
            stTicks -= 1
            if stTicks <= 0 { jumpOffWall() }
        case .ceiling:
            // Suspendu par les mains, il avance une main après l'autre
            y = ceilingY
            if (moveFrame / 10) % 2 == 0 { x += dir * speed }
            stTicks -= 1
            if stTicks <= 0 || (dir < 0 && x <= wallMinX + 20) || (dir > 0 && x >= wallMaxX - 20) {
                st = .fall; vx = 0; vy = 0; squash = -0.3 // il lâche prise
            }
        case .walk, .enter:
            let entering = st == .enter
            if !hover || entering { x += dir * (entering ? 2.0 : 1.1) * speed }
            if entering {
                if (dir > 0 && x >= enterTargetX) || (dir < 0 && x <= enterTargetX) { setState(.idle, 60) }
            } else if x <= minX || x >= maxX {
                x = clamp(x, minX, maxX)
                if platform != nil {
                    // Au bord de la fenêtre : demi-tour, ou il saute en bas
                    if Int.random(in: 0..<3) == 0 { leavePlatform(jump: true) } else { dir = -dir }
                } else if Int.random(in: 0..<3) == 0 && bubble == nil { startClimb() } else { dir = -dir }
            }
            if st == .walk { stTicks -= 1; if stTicks <= 0 { next() } }
        case .monitor:
            if thinking.count < 2 { setState(.idle, 60) }
        case .dance:
            stTicks -= 1
            if stTicks <= 0 || (!musicOn && Date() > danceUntil) { next() }
        case .leave:
            // Il part en marchant vers le bord le plus proche (et descend s'il était en hauteur)
            if y > ground + 0.5 { vy -= gravity; y = max(ground, y + vy) } else { y = ground; vy = 0 }
            x += dir * 3 * speed
            if x + side * S >= screenFull.maxX || x + (side + 11) * S <= screenFull.minX { goAway() }
        case .away:
            break
        case .peek:
            stepPeek()
        case .sleep:
            if sleepingBecauseAway {
                if idleSeconds() < 2 { wakeUp() }
            } else {
                stTicks -= 1
                if stTicks <= 0 { wakeUp() }
            }
        case .yawn:
            stTicks -= 1
            if stTicks <= 0 { setState(.sleep, napTicks); stats.add("siestes") }
        case .drag:
            break
        default:
            stTicks -= 1
            if stTicks <= 0 { next() }
        }
        // Le sol a bougé (Dock, fenêtre, autre écran) : il suit ou il tombe
        if ![.fall, .jump, .climb, .hang, .ceiling, .drag, .leave, .away, .peek].contains(st) {
            if platform != nil { y = ground }
            else if y > ground + 0.5 { st = .fall; vx = 0; vy = 0 }
            else if y < ground { y = ground }
            if st != .enter { x = clamp(x, minX, maxX) }
        }
    }

    func land() {
        let impact = -vy
        // Fin d'une partie de balle : il a la tête qui tourne
        let bounced = bouncing && bounces >= 3
        bouncing = false
        let hard = st == .fall && impact > S * 4
        squash = min(1, 0.4 + impact / (S * 5)) // il s'écrase d'autant plus que la chute est forte
        spawnDust()
        y = ground; vx = 0; vy = 0
        if sulkPending {
            sulkPending = false
            stats.add("bouderies")
            setState(.sulk, 33 * 60)
            say(["Hmph ! Je boude.", "Ça suffit, je boude !", "Tu me lances trop fort !"].pick(), 4, kind: .enerve)
            return
        }
        setState(.idle, Int.random(in: 30...90))
        if bounced {
            dizzyTicks = 90
            if bubble == nil && bavard { say(Pet.linesBounced.pick(), 3) }
            return
        }
        if greetPending { greetPending = false; greet(); return }
        if hard && bubble == nil && bavard && Bool.random() { say(Pet.linesOuch.pick(), 3) }
    }

    func spawnDust() {
        for _ in 0..<7 {
            let c = CGFloat.random(in: 1...10)
            dust.append((c, CGFloat.random(in: 7.2...7.8), (c - 5.5) * 0.04, Int.random(in: 14...22)))
        }
    }

    func hop(_ power: CGFloat = 2) {
        guard onFloor else { return }
        st = .jump
        vy = power * S
        vx = 0
        squash = -0.6 // il s'étire au décollage
    }

    func startClimb() {
        climbSide = x <= minX + 1 ? -1 : 1
        setState(.climb, 0)
        stats.add("escalades")
    }

    func jumpOffWall() {
        st = .fall
        vx = -climbSide * 2.2
        vy = 2
        squash = -0.4
    }

    // ---------- Les fenêtres ----------
    func refreshWindows() { windows = WindowScan.visible(); windowsFrame = frame }

    // Pendant une chute : se pose-t-il sur le haut d'une fenêtre ?
    func windowLanding(prevY: CGFloat) -> OtherWindow? {
        guard vy < 0 else { return nil }
        if frame - windowsFrame > 4 { refreshWindows() }
        let fx = feetX
        var best: OtherWindow?
        for w in windows {
            let t = w.frame.maxY
            guard prevY >= t - 0.5, y <= t, fx >= w.frame.minX + 2 * S, fx <= w.frame.maxX - 2 * S,
                  t > area.minY + 30, t + H - top * S <= area.maxY,
                  WindowScan.edgeVisible(w, atX: fx, in: windows) else { continue }
            if best == nil || t > best!.frame.maxY { best = w }
        }
        return best
    }

    // Il suit la fenêtre où il est posé, et tombe si elle disparaît ou se fait recouvrir
    func trackPlatform() {
        guard let p = platform else { return }
        if frame % 3 == 0 {
            guard let f = WindowScan.frame(of: p.id), f.maxY + H - top * S <= area.maxY + 2 else { leavePlatform(jump: false); return }
            if f != p.frame {
                x += f.minX - p.frame.minX
                platform = OtherWindow(id: p.id, frame: f)
                y = f.maxY
            }
        }
        if frame % 15 == 0 {
            refreshWindows()
            guard let w = windows.first(where: { $0.id == p.id }), WindowScan.edgeVisible(w, atX: feetX, in: windows) else {
                leavePlatform(jump: false)
                if bubble == nil && bavard && Int.random(in: 0..<3) == 0 { say("Oups !", 2) }
                return
            }
        }
    }

    func leavePlatform(jump: Bool) {
        platform = nil
        st = .fall
        vx = jump ? dir * 2 : 0
        vy = jump ? 3 : 0
        if jump { squash = -0.4 }
    }

    // Saute sur le haut d'une fenêtre dont le bord est bien visible
    func jumpToWindow() -> Bool {
        guard onFloor else { return false }
        refreshWindows()
        let fx = feetX
        var options: [(vx: CGFloat, vy: CGFloat)] = []
        for w in windows where w.id != platform?.id {
            let t = w.frame.maxY, h = t - y
            guard h > 40, h < 650, t + H - top * S <= area.maxY else { continue }
            let lo = w.frame.minX + 4 * S, hi = w.frame.maxX - 4 * S
            guard hi > lo else { continue }
            let tx = clamp(fx + CGFloat.random(in: -200...200), lo, hi)
            guard [tx - 3 * S, tx, tx + 3 * S].allSatisfy({ WindowScan.edgeVisible(w, atX: $0, in: windows) }) else { continue }
            let v0 = (2 * gravity * (h + 50)).squareRoot()
            let flight = (v0 + (v0 * v0 - 2 * gravity * h).squareRoot()) / gravity
            let v = (tx - fx) / flight
            if abs(v) <= 9 { options.append((v, v0)) }
        }
        guard let o = options.randomElement() else { return false }
        platform = nil
        st = .jump
        vx = o.vx; vy = o.vy
        squash = -0.6
        return true
    }

    // ---------- Changement de bureau ----------
    @objc func spaceChanged() {
        let idx = Spaces.index()
        var from: CGFloat = Bool.random() ? -1 : 1   // -1 : il arrive par la gauche
        if let i = idx, let o = lastSpace, i != o { from = i > o ? -1 : 1 }
        lastSpace = idx
        guard !dragging, ![.sleep, .yawn, .sulk, .monitor].contains(st), !hiding else { return }
        updateScreen()
        enter(from: from)
    }

    // Il arrive en marchant depuis un bord (-1 : la gauche)
    func enter(from: CGFloat) {
        platform = nil
        y = area.minY; vx = 0; vy = 0
        dir = -from
        let walkIn = CGFloat.random(in: 80...260)
        if from < 0 { x = area.minX - (side + 11) * S - 4; enterTargetX = wallMinX + walkIn }
        else { x = area.maxX - side * S + 4; enterTargetX = wallMaxX - walkIn }
        setState(.enter, 0)
        applyPosition()
    }

    // Démonstration d'un mouvement (« PetitClaude --demo … »)
    func demo(_ what: String) {
        bubble?.close()
        switch what {
        case "plafond":
            platform = nil
            x = Bool.random() ? wallMinX : wallMaxX
            y = area.minY
            climbSide = x <= wallMinX + 1 ? -1 : 1
            setState(.climb, 0)
        case "bureau":
            spaceChanged()
        case "fenetre":
            if !jumpToWindow() { say("Pas de fenêtre où me poser ici.", 3, kind: .pense) }
        case "coucou":
            if !hiding { goAway() }
            peek(nil, worried: false)
        case "streaming":
            setStreaming(!streaming)
        case "video":
            // Comme si tu regardais une vidéo pendant 45 secondes
            fakeVideoUntil = Date().addingTimeInterval(45)
            ignoreVideo = false
            setVideo(true, Date())
        case "vitesse":
            // La vitesse suivante de la liste
            let i = Pet.speeds.firstIndex { abs($0.value - speed) < 0.01 } ?? 0
            setSpeed(Pet.speeds[(i + 1) % Pet.speeds.count].value)
        case "balle":
            // Lancé du milieu de l'écran, dans un sens au hasard
            comeDown()
            x = area.midX - W / 2
            y = area.midY
            vx = CGFloat.random(in: 12...20) * (Bool.random() ? 1 : -1) * speed
            vy = CGFloat.random(in: 10...18) * speed
            startBouncing()
        case "ami":
            // Comme si le petit Claude d'un ami venait le voir (sans rien envoyer)
            pendingLetters.append(VisitLetter(file: "demo", de: "demo", deNom: "Alex", deSkin: "citrouille",
                                              type: "visite", texte: nil, tresor: nil))
        case "mot":
            // Comme si un ami envoyait un petit mot (sans rien envoyer)
            pendingLetters.append(VisitLetter(file: "demo", de: "demo", deNom: "Alex", deSkin: "citrouille",
                                              type: "mot", texte: "Coucou de la part de mon petit Claude !", tresor: nil))
        case "dehors":
            kickVisitor()   // l'ami en visite repart en courant
        case "emote", "coucou-ami", "coeur", "rire", "danse":
            // Comme si un ami envoyait une émote (sans rien envoyer)
            let e = ["coucou-ami": "coucou", "emote": ["coucou", "coeur", "rire", "danse"].randomElement()!][what] ?? what
            pendingLetters.append(VisitLetter(file: "demo", de: "demo", deNom: "Alex", deSkin: "citrouille",
                                              type: "emote", texte: e, tresor: nil))
        case "defi":
            // Comme si un ami te défiait à pierre-feuille-ciseaux (sans rien envoyer)
            pendingLetters.append(VisitLetter(file: "demo", de: "demo", deNom: "Alex", deSkin: "citrouille",
                                              type: "pfc", texte: "demo\(Int.random(in: 1000...9999))|" + ["pierre", "feuille", "ciseaux"].randomElement()!, tresor: nil))
        case "discussion":
            openChat(nil)
        case "occupe":
            // Comme si tu revenais après avoir reçu 2 messages en étant occupé
            missedWhileBusy += 2
        case "stats":
            showStatsPanel()
        case "stat":
            tellStat()
        case "skin":
            // Le skin suivant de la liste
            let i = Skin.all.firstIndex { $0.id == skin.id } ?? 0
            setSkin(Skin.all[(i + 1) % Skin.all.count])
        default:
            break
        }
    }

    // ---------- Plusieurs Claude au travail ----------
    func checkMonitors() {
        if thinking.count >= 2 && [.idle, .walk, .sit].contains(st) && onFloor { setState(.monitor, 1) }
    }

    // Redescend pour un message important
    func comeDown() {
        if st == .climb || st == .hang || st == .ceiling { vx = st == .ceiling ? 0 : -climbSide * 1.5; vy = 0; st = .fall }
        if st == .sleep || st == .yawn { sleepingBecauseAway = false; setState(.idle, 60) }
    }

    func wakeUp() {
        sleepingBecauseAway = false
        setState(.idle, 60)
        alertTicks = 30
        hop(2.2)
    }

    // Que faire maintenant ?
    func next() {
        let now = Date()
        if awaySince != nil { sleepingBecauseAway = true; setState(.yawn, 60); return }
        // Le petit Claude d'un ami est là : il reste avec lui
        if visitor != nil { setState(.idle, Int.random(in: 30...60)); return }
        let hour = Calendar.current.component(.hour, from: now)
        // La nuit, il pique du nez
        if (hour >= 23 || hour < 6) && Int.random(in: 0..<4) == 0 {
            napTicks = Int.random(in: 600...1800)
            setState(.yawn, 60)
            return
        }
        // Plusieurs Claude au travail : il s'assoit devant ses écrans
        if thinking.count >= 2 { setState(.monitor, 1); return }
        // De la musique : il s'ambiance (presque tout le temps quand tu es sur Spotify, de temps en temps sinon)
        if musicOn && Int.random(in: 0..<100) < (musicFront ? 80 : 12) { setState(.dance, Int.random(in: 250...500)); return }
        // Les fenêtres : il redescend parfois, ou saute sur une autre
        if platform != nil && Int.random(in: 0..<100) < 15 { dir = Bool.random() ? 1 : -1; leavePlatform(jump: true); return }
        if Int.random(in: 0..<100) < 14 && now.timeIntervalSince(lastWindowJump) > 12 && jumpToWindow() { lastWindowJump = now; return }
        // Personne ne s'occupe de lui depuis 10 min : il s'occupe tout seul
        if now.timeIntervalSince(lastTouch) > 600 && now.timeIntervalSince(lastBored) > 180 && Int.random(in: 0..<3) == 0 {
            lastBored = now
            setState([.juggle, .pushups, .yoyo, .read].pick(), Int.random(in: 200...330))
            return
        }
        switch Int.random(in: 0..<100) {
        case 0..<45:
            dir = Bool.random() ? 1 : -1
            setState(.walk, Int.random(in: 60...220))
        case 45..<68:
            setState(.idle, Int.random(in: 60...150))
        case 68..<84:
            setState(.sit, Int.random(in: 120...300))
        case 84..<93:
            hop(CGFloat.random(in: 2...3))
        case 93..<96:
            setState(.wave, 50)
        default:
            setState(.idle, 90)
            if canTalk && now.timeIntervalSince(lastChat) > 300 {
                lastChat = now
                say(Pet.linesChat.pick(), 4)
            }
        }
    }

    // ---------- Toutes les secondes ----------
    var companionCounter = 0

    func slowTick(_ now: Date) {
        // Tu es parti ? Il s'endort. Tu reviens ? Il se réveille.
        let idle = idleSeconds()
        if idle > 300 && awaySince == nil {
            awaySince = now.addingTimeInterval(-idle)
            if [.idle, .walk, .sit].contains(st) { sleepingBecauseAway = true; setState(.yawn, 60) }
        } else if idle < 2, let since = awaySince {
            awaySince = nil
            stats.add("pauses")   // une pause de plus de 5 minutes
            welcomeBack(now.timeIntervalSince(since), now)
        }

        // Les Claude qui ne donnent plus signe de vie depuis 3 min (réponse interrompue)
        for (k, seen) in lastSeen where now.timeIntervalSince(seen) > 180 { thinking[k] = nil; lastSeen[k] = nil; sessionTools[k] = nil }
        if thinking.isEmpty { claudeTool = nil }
        checkMonitors()

        // Rappels
        if awaySince == nil && now >= silenceUntil {
            for r in reminders where r.on && now >= r.next {
                if bubble != nil || !onFloor { r.next = now.addingTimeInterval(30); continue }
                r.next = now.addingTimeInterval(r.minutes * 60)
                comeDown()
                say(r.lines.pick(), 15, hint: "Clique quand c'est fait") { [weak self] in self?.reminderDone(r) }
                break
            }
        } else if awaySince != nil {
            for r in reminders where now >= r.next { r.next = now.addingTimeInterval(60) }
        }

        // Cours, routine et devoirs de Brainless
        brainless.tick(now)

        // Les visites entre petits Claude, et ce qui se passe entre amis (statut occupé, récap)
        visitsTick(now)
        friendsTick(now)

        // Une vidéo à l'écran ? Toutes les 3 secondes
        if companionCounter % 3 == 0 { checkVideo(now) }
        if wantHidden && !hiding && !dragging { startLeaving() }
        else if !wantHidden && hiding { comeBack() }
        else if st == .away && lurking { lurk() }                       // le mode streaming vient de s'éteindre
        else if st == .peek && stTicks == 0 && companionCounter % 3 == 0 { placePeek() }   // plein écran, Dock…

        // Ce que tu fais : ses stats chaque seconde, ses remarques toutes les 2 secondes
        let front = NSWorkspace.shared.frontmostApplication
        var cat = Companion.category(of: front)
        if videoNow { cat = "film" }  // YouTube, Twitch ou Crunchyroll comptent comme des vidéos dans ta journée
        stats.tick(now, active: awaySince == nil, cat: cat)
        if walkedPoints > 0 { stats.walked(walkedPoints, on: panel.screen); walkedPoints = 0 }
        if danceFrames > 0 { stats.add("danse", Double(danceFrames) * 0.03); danceFrames = 0 }
        checkMusicApp(front?.bundleIdentifier)
        if let t = trackStarted, musicPlaying == true, now.timeIntervalSince(t) >= 30 { trackStarted = nil; stats.add("titres") }
        companionCounter += 1
        if companionCounter % 2 == 0 {
            activity = ["code", "film", "jeu", "musique"].contains(cat ?? "") ? cat : nil
            if awaySince == nil, let r = buddy.tick(now, cat: cat, seconds: 2, canTalk: canTalk && onFloor) {
                say(r.text, r.seconds, kind: r.kind)
            } else if awaySince == nil && !hiding && canTalk && onFloor, let r = stats.remark(now) {
                say(r.text, r.seconds, kind: r.kind)   // un palier, un record, le bilan du soir ou une stat
            }
        }
    }

    func welcomeBack(_ away: TimeInterval, _ now: Date) {
        if st == .sleep || st == .yawn { wakeUp() }
        if away >= 600 { for r in reminders { r.next = now.addingTimeInterval(r.minutes * 60) } }
        guard bavard, now >= silenceUntil else { return }
        if let r = buddy.onReturn(away: away, now: now) { say(r.text, r.seconds, kind: r.kind) }
        else if away > 300 && bubble == nil { say(Pet.linesBack.pick(), 3) }
    }

    func greet() {
        let today = todayString()
        if cfg["dejaVu"] == nil {
            cfg["dejaVu"] = "1"
            cfg["bonjourJour"] = today
            say("Salut ! Je suis le petit Claude.\nClique-moi pour ouvrir Claude, clic droit pour mes réglages.", 10)
        } else if cfg["bonjourJour"] != today {
            cfg["bonjourJour"] = today
            var hello = buddy.greeting(Date())
            if let y = stats.yesterdayLine() { hello += "\n" + y }
            if let day = brainless.greetingLine() { hello += "\n" + day }
            say(hello, 9)
        } else {
            say(["Me revoilà !", "Coucou !", "Je suis là !"].pick(), 3)
        }
    }

    func reminderDone(_ r: Reminder) {
        stats.add("rappels")
        if r.key == "eau" {
            let n = drankWater(silent: true)
            say(Pet.linesBravo.pick() + " (\(n) verre\(n > 1 ? "s" : "") aujourd'hui)", 3)
        } else {
            say(Pet.linesBravo.pick(), 3)
        }
        setState(.cheer, 30)
    }

    func waterToday() -> Int { cfg["verresJour"] == todayString() ? cfg.int("verres") : 0 }

    @discardableResult
    func drankWater(silent: Bool = false) -> Int {
        let n = waterToday() + 1
        stats.add("eau")
        cfg.set(["verresJour": todayString(), "verres": String(n)])
        if let r = reminders.first(where: { $0.key == "eau" }) { r.next = Date().addingTimeInterval(r.minutes * 60) }
        if !silent { say("Glou glou ! \(n) verre\(n > 1 ? "s" : "") aujourd'hui.", 3); setState(.cheer, 30) }
        return n
    }

    // ---------- Bulles ----------
    func say(_ text: String, _ seconds: Double = 4, hint: String? = nil, kind: BubbleKind = .parle, onClick: (() -> Void)? = nil) {
        if hiding { return }
        bubble?.close()
        let b = Bubble(text: text, hint: hint, seconds: seconds, kind: kind, onClick: onClick)
        b.panel.collectionBehavior = panel.collectionBehavior   // la bulle va là où il va (plein écran compris)
        b.onClose = { [weak self, weak b] in
            if let s = self, s.bubble === b { s.bubble = nil }
        }
        bubble = b
        b.follow(pet: panel.frame, headTop: panel.frame.maxY - top * S, visible: onFloor || st == .sulk, screen: area)
        b.show()
        Beeps.chatter(text)
    }

    // Prévient avec un son, une bulle et un saut
    func notice(_ text: String, _ seconds: Double, hint: String?, onClick: (() -> Void)?) {
        if hiding { return }
        NSSound(named: "Glass")?.play()
        comeDown()
        say(text, seconds, hint: hint, onClick: onClick)
        alertTicks = 60
        if onFloor { setState(.cheer, 30) }
    }

    // ---------- Souris ----------
    func mouseDown() {
        mouseIsDown = true
        downAt = NSEvent.mouseLocation
        grab = NSPoint(x: downAt.x - x, y: downAt.y - y)
        samples = [(downAt, ProcessInfo.processInfo.systemUptime)]
        lastTouch = Date()
    }

    func mouseDragged() {
        if hiding { return }
        let m = NSEvent.mouseLocation
        if !dragging && hypot(m.x - downAt.x, m.y - downAt.y) > 3 {
            dragging = true
            platform = nil
            bouncing = false
            sleepingBecauseAway = false
            st = .drag
            if bubble == nil && bavard && Int.random(in: 0..<3) == 0 { say(Pet.linesDrag.pick(), 2) }
        }
        guard dragging else { return }
        x = m.x - grab.x
        y = m.y - grab.y
        samples.append((m, ProcessInfo.processInfo.systemUptime))
        if samples.count > 6 { samples.removeFirst(samples.count - 6) }
        applyPosition()
        updateScreen()
    }

    func mouseUp() {
        mouseIsDown = false
        lastTouch = Date()
        if st == .peek {
            // Clic sur sa tête : la conversation qui a fini, puis il redescend ; s'il faisait le guet, il sort
            if let s = peekSession { goTo(s); peekSession = nil; stTicks = 0 }
            else if stTicks > 0 { activateApp(Companion.claudeBundle); stTicks = 0 }
            else { reveal() }
            return
        }
        if dragging {
            dragging = false
            // Vitesse du lancer, en points par tic de 30 ms
            let nowT = ProcessInfo.processInfo.systemUptime
            let recent = samples.filter { nowT - $0.t < 0.12 }
            if let a = recent.first, let b = recent.last, b.t - a.t > 0.005 {
                let ticks = (b.t - a.t) / 0.03
                vx = (b.p.x - a.p.x) / ticks
                vy = (b.p.y - a.p.y) / ticks
            } else { vx = 0; vy = 0 }
            if hypot(vx, vy) > S * 1.5 { stats.add("lancers") }
            // Trois lancers trop forts en deux minutes : il boude (sauf en mode balle : il adore ça)
            if !bouncy && hypot(vx, vy) > S * 5 {
                let now = Date()
                hardThrows.append(now)
                hardThrows.removeAll { now.timeIntervalSince($0) > 120 }
                if hardThrows.count >= 3 { hardThrows.removeAll(); sulkPending = true }
            }
            vx = clamp(vx, -S * 6, S * 6)
            vy = clamp(vy, -S * 6, S * 8)
            st = .fall
            updateScreen()
            if bouncy { vx *= speed; vy *= speed; startBouncing() }   // plus il est rapide, plus il file
        } else if st == .sulk {
            say(["Hmph.", "Je boude, je t'ai dit.", "…"].pick(), 2, kind: .enerve)
        } else if st == .sleep || st == .yawn {
            wakeUp()
            say(["Hein ? Quoi ? Je dormais pas !", "Mmh… déjà le matin ?"].pick(), 3)
        } else {
            openClaude()
        }
    }

    // ---------- Applis ----------
    func openClaude() {
        stats.add("clics")
        say(Pet.linesOpen.pick(), 2)
        hop(1.6)
        activateApp(Companion.claudeBundle)
    }

    func activateApp(_ bundleID: String?) {
        let id = bundleID ?? Companion.claudeBundle
        guard let url = NSWorkspace.shared.urlForApplication(withBundleIdentifier: id) else { return }
        NSWorkspace.shared.openApplication(at: url, configuration: NSWorkspace.OpenConfiguration(), completionHandler: nil)
    }

    // ---------- Claude Code ----------
    // Ouvre la conversation qui a fini (ou qui attend ton accord)
    func goTo(_ session: String) {
        ClaudeLink.open(places[session]) { [weak self] app in self?.activateApp(app) }
    }

    static func duration(_ t: TimeInterval) -> String {
        if t < 60 { return "\(Int(t)) s" }
        let s = Int(t) % 60
        return "\(Int(t) / 60) min" + (s > 0 ? " \(s) s" : "")
    }

    @objc func onClaude(_ n: Notification) {
        var info = [String: String]()
        for (k, v) in n.userInfo ?? [:] { if let k = k as? String, let v = v as? String { info[k] = v } }
        // « PetitClaude --vps install|uninstall » : brancher ou débrancher le VPS
        if info["ev"] == "vps" { setVPS(info["host"]); return }
        info["machine"] = nil   // seuls les événements lus sur le VPS sont marqués VPS
        handleClaude(info)
    }

    // Un événement de Claude Code : d'un chat en local (hook), ou du VPS (machine : son nom)
    func handleClaude(_ info: [String: String]) {
        let ev = info["ev"] ?? ""
        let session = info["session"] ?? "?"
        let remote = info["machine"] != nil
        // Le nom du dossier, sauf les dossiers temporaires de l'appli Claude
        let project = info["cwd"].map { URL(fileURLWithPath: $0).lastPathComponent }.flatMap { $0.hasPrefix("scratch-") || $0.isEmpty ? nil : $0 }
        let place = project.map { " (\($0)\(remote ? ", VPS" : ""))" } ?? (remote ? " (VPS)" : "")
        let now = Date()
        // Où est cette conversation, pour y retourner au clic
        var p = places[session] ?? ClaudeLink.Place()
        if let h = info["host"] { p.host = h }
        if let t = info["tty"] { p.tty = t }
        if let t = info["term"] { p.term = t }
        places[session] = p
        switch ev {
        case "prompt":
            thinking[session] = now; lastSeen[session] = now; stoppedAt[session] = nil
            // L'appli où tu as écrit ton message : c'est là qu'on te ramènera si on ne trouve pas mieux
            places[session]?.app = NSWorkspace.shared.frontmostApplication?.bundleIdentifier
            lastPromptSession = session
            stats.add("messages")
            if remote { stats.add("messages_vps") }
            checkMonitors()
            if let r = buddy.onPrompt(project: project.map { remote ? $0 + " (VPS)" : $0 }, now: now, canTalk: canTalk && onFloor) {
                say(r.text, r.seconds, kind: r.kind)
            }
        case "tool":
            // Signal en retard arrivé juste après la fin : on l'ignore
            if let s0 = stoppedAt[session], now.timeIntervalSince(s0) < 5 { return }
            if thinking[session] == nil { thinking[session] = now }
            lastSeen[session] = now
            claudeTool = ClaudeLink.toolProp(info["tool"])
            stats.tool(claudeTool)
            if remote { stats.add("outils_vps") }
            sessionTools[session] = claudeTool
            toolUntil = now.addingTimeInterval(10)
            checkMonitors()
        case "demo":
            demo(info["what"] ?? "")
        case "reveal":
            // Tu as relancé l'appli : il sort de sa cachette
            streaming = false
            if videoNow { ignoreVideo = true }
            if hiding { comeBack() }
        case "toolfail":
            scratchTicks = 120 // il se gratte la tête
            stats.add("echecs")
        case "notification":
            // Seulement quand Claude attend ton accord
            guard let m = info["message"], m.lowercased().contains("permission") else { return }
            worriedTicks = 120
            stats.add("accords")
            if hiding { stats.add("coucous"); peek(session, worried: true); return }
            notice("Claude a besoin de ton accord pour continuer\(place).", 25, hint: "Clique pour y aller") { [weak self] in self?.goTo(session) }
        case "stop":
            let since = thinking[session]
            thinking[session] = nil; lastSeen[session] = nil; stoppedAt[session] = now; sessionTools[session] = nil
            if thinking.isEmpty { claudeTool = nil }
            let dur = since.map { now.timeIntervalSince($0) } ?? 0
            let note = stats.claudeReplied(thought: since != nil ? dur : nil, remote: remote)   // « sa plus longue réflexion », « sa 25e réponse »…
            // C'est la conversation où tu viens d'écrire, tu as encore les yeux dessus et c'était rapide : un petit saut suffit
            if session == lastPromptSession, let a = places[session]?.app,
               NSWorkspace.shared.frontmostApplication?.bundleIdentifier == a, dur < 30 { hop(); return }
            if hiding { stats.add("coucous"); peek(session, worried: false); return }
            notice("Claude a fini de répondre\(place) !" + (since != nil && dur >= 5 ? "\nIl a réfléchi \(Pet.duration(dur))." : "")
                   + (note.map { "\n" + $0 } ?? ""), 30,
                   hint: "Clique pour y retourner") { [weak self] in self?.goTo(session) }
        default:
            break
        }
    }

    // ---------- Menu clic droit ----------
    func item(_ title: String, checked: Bool? = nil, _ run: @escaping () -> Void) -> NSMenuItem {
        let a = MenuAction(run)
        let it = NSMenuItem(title: title, action: #selector(MenuAction.fire), keyEquivalent: "")
        it.target = a
        it.representedObject = a
        if let c = checked { it.state = c ? .on : .off }
        return it
    }

    func showMenu(_ e: NSEvent, in v: NSView) {
        NSMenu.popUpContextMenu(buildMenu(), with: e, for: v)
    }

    // Les réglages de sa cachette (et du plein écran)
    private func addHideItems(_ m: NSMenu) {
        m.addItem(item("Visible en plein écran", checked: fullScreenToo) { [weak self] in
            guard let s = self else { return }
            s.fullScreenToo.toggle()
            if !s.hiding {
                s.panel.collectionBehavior = s.baseBehavior
                s.bubble?.panel.collectionBehavior = s.baseBehavior
                s.panel.orderFrontRegardless()
            }
        })
        m.addItem(item("Mode streaming (il reste caché)", checked: streaming) { [weak self] in
            guard let s = self else { return }
            s.setStreaming(!s.streaming)
        })
        m.addItem(item("Se cacher pendant YouTube, Twitch et Crunchyroll", checked: hideForVideo) { [weak self] in
            self?.hideForVideo.toggle()
        })
    }

    func buildMenu() -> NSMenu {
        let m = NSMenu()
        m.autoenablesItems = false
        // Caché : un menu court
        if hiding {
            m.addItem(item(visitingName.map { "Revenir de chez \($0)" } ?? "Sortir de sa cachette") { [weak self] in self?.reveal() })
            m.addItem(item("Ses stats…") { [weak self] in self?.showStatsPanel() })
            m.addItem(.separator())
            addHideItems(m)
            m.addItem(.separator())
            m.addItem(item("Ouvrir Claude") { [weak self] in self?.activateApp(Companion.claudeBundle) })
            m.addItem(item("Au revoir (quitter)") { NSApp.terminate(nil) })
            return m
        }
        // Un ami en visite : on peut le faire partir
        if let who = visitorName, visitor?.kicked == false {
            m.addItem(item("Faire partir le petit Claude de \(who)") { [weak self] in self?.kickVisitor() })
            m.addItem(.separator())
        }
        m.addItem(item("Ouvrir Claude") { [weak self] in self?.openClaude() })
        let w = waterToday()
        m.addItem(item("J'ai bu un verre d'eau" + (w > 0 ? " (\(w) aujourd'hui)" : "")) { [weak self] in self?.drankWater() })
        let statsItem = NSMenuItem(title: "Ses stats", action: nil, keyEquivalent: "")
        statsItem.submenu = statsMenu()
        m.addItem(statsItem)
        if visitsOn { m.addItem(item("Discuter avec mes amis…") { [weak self] in self?.openChat(nil) }) }
        let friendsItem = NSMenuItem(title: "Ses amis", action: nil, keyEquivalent: "")
        friendsItem.submenu = friendsMenu()
        m.addItem(friendsItem)
        m.addItem(.separator())
        addHideItems(m)
        m.addItem(.separator())

        let rem = NSMenu()
        for r in reminders {
            rem.addItem(item("\(r.label) (toutes les \(Int(r.minutes)) min)", checked: r.on) {
                r.on.toggle()
                r.next = Date().addingTimeInterval(r.minutes * 60)
            })
        }
        let remItem = NSMenuItem(title: "Rappels", action: nil, keyEquivalent: "")
        remItem.submenu = rem
        m.addItem(remItem)

        if Date() < silenceUntil {
            let f = DateFormatter(); f.dateFormat = "HH:mm"
            m.addItem(item("Fin du silence (prévu à \(f.string(from: silenceUntil)))") { [weak self] in
                self?.silenceUntil = .distantPast
                self?.say("Je peux reparler ? Super !", 3)
            })
        } else {
            m.addItem(item("Silence pendant 1 h") { [weak self] in
                self?.say("Chut, je ne dis plus rien pendant une heure.", 3)
                self?.silenceUntil = Date().addingTimeInterval(3600)
            })
        }
        m.addItem(item("Bavard", checked: bavard) { [weak self] in self?.bavard.toggle() })

        let who = NSMenu()
        who.addItem(item("Raconte-moi ma journée") { [weak self] in
            guard let s = self else { return }
            s.comeDown()
            let x = s.stats.dayExtras(s.stats.today)
            s.say(s.buddy.daySummary(Date(), top: x.top, bottom: x.bottom), 15)
        })
        who.addItem(item("Comment je t'appelle ?") { [weak self] in self?.askName() })
        who.addItem(.separator())
        who.addItem(item("Gentil", checked: !buddy.taquin) { [weak self] in
            self?.buddy.taquin = false
            self?.say("Je serai tout doux.", 3)
        })
        who.addItem(item("Taquin", checked: buddy.taquin) { [weak self] in
            self?.buddy.taquin = true
            self?.say("Hé hé. Prépare-toi.", 3)
        })
        let whoItem = NSMenuItem(title: "Sa personnalité", action: nil, keyEquivalent: "")
        whoItem.submenu = who
        m.addItem(whoItem)
        let skinItem = NSMenuItem(title: "Son skin (\(skin.name))", action: nil, keyEquivalent: "")
        skinItem.submenu = skinMenu()
        m.addItem(skinItem)
        m.addItem(item("Petits bips quand il parle", checked: Beeps.on) { Beeps.on.toggle() })
        m.addItem(item("Mode balle rebondissante", checked: bouncy) { [weak self] in
            guard let s = self else { return }
            s.bouncy.toggle()
            s.say(s.bouncy ? "Lance-moi, je rebondis partout !" : "D'accord, j'arrête de rebondir.", 3)
        })
        let sp = NSMenu()
        for (v, label) in Pet.speeds {
            sp.addItem(item(label, checked: abs(speed - v) < 0.01) { [weak self] in self?.setSpeed(v) })
        }
        let spItem = NSMenuItem(title: "Vitesse", action: nil, keyEquivalent: "")
        spItem.submenu = sp
        m.addItem(spItem)
        m.addItem(.separator())

        let bl = NSMenu()
        bl.addItem(item("Ma journée (cours, devoirs)") { [weak self] in self?.brainless.showDay() })
        bl.addItem(item("Ma routine") { [weak self] in self?.brainless.showRoutine() })
        bl.addItem(item("Ajouter une dépense…") { [weak self] in self?.brainless.addExpense() })
        bl.addItem(.separator())
        bl.addItem(item("Ouvrir Brainless") { [weak self] in self?.activateApp(Brainless.bundleID) })
        bl.addItem(item("Rappels de Brainless (cours, routine, devoirs)", checked: brainless.on) { [weak self] in
            guard let b = self?.brainless else { return }
            b.on.toggle()
            self?.say(b.on ? "Je garde un œil sur ta journée Brainless." : "D'accord, je ne regarde plus Brainless.", 3)
        })
        let blItem = NSMenuItem(title: "Brainless", action: nil, keyEquivalent: "")
        blItem.submenu = bl
        m.addItem(blItem)

        if ClaudeLink.isInstalled {
            m.addItem(item("Débrancher de Claude Code") { [weak self] in self?.unlinkClaudeCode() })
        } else {
            m.addItem(item("Brancher sur Claude Code…") { [weak self] in self?.linkClaudeCode() })
        }
        if let h = cfg["vps"] {
            let vm = NSMenu()
            vm.autoenablesItems = false
            let state = NSMenuItem(title: remote.connected ? "Connecté : il voit tes chats sur \(h)" : "Connexion à \(h)…", action: nil, keyEquivalent: "")
            state.isEnabled = false
            vm.addItem(state)
            vm.addItem(item("Débrancher le VPS") { [weak self] in self?.unlinkVPS() })
            let vi = NSMenuItem(title: "VPS (\(h))", action: nil, keyEquivalent: "")
            vi.submenu = vm
            m.addItem(vi)
        } else {
            m.addItem(item("Brancher un VPS…") { [weak self] in self?.linkVPS() })
        }
        m.addItem(item("Lancer à l'ouverture de session", checked: Autostart.isOn) { Autostart.set(!Autostart.isOn) })
        m.addItem(.separator())
        m.addItem(item("Au revoir (quitter)") { [weak self] in self?.quit() })
        return m
    }

    // Clic droit > Ses stats : l'essentiel (un clic sur une ligne et il te la dit), puis le panneau complet
    func statsMenu() -> NSMenu {
        let s = stats, t = s.today
        let m = NSMenu()
        m.autoenablesItems = false
        func info(_ text: String) {
            m.addItem(item(text) { [weak self] in self?.comeDown(); self?.say(text, 5) })
        }
        m.addItem(NSMenuItem.sectionHeader(title: "Aujourd'hui"))
        info("Devant l'écran : \(Stats.dur(t["ecran"] ?? 0))" + (t["arrivee"].flatMap { $0 >= 0 ? ", depuis \(Stats.clock($0))" : nil } ?? ""))
        if let top = s.topActivity(t) { info("Surtout : \(Companion.verb(top.cat)) (\(Stats.dur(top.seconds)))") }
        info("Messages à Claude : \(Stats.num(t["messages"] ?? 0))" + ((t["messages_vps"] ?? 0) > 0 ? " (dont \(Stats.num(t["messages_vps"]!)) sur le VPS)" : ""))
        info("Réponses de Claude : \(Stats.num(t["reponses"] ?? 0))" + ((t["reflexion"] ?? 0) >= 1 ? " (\(Stats.dur(t["reflexion"]!)) de réflexion)" : ""))
        info("Verres d'eau : \(Stats.num(t["eau"] ?? 0))")
        info("Lancers : \(Stats.num(t["lancers"] ?? 0)) · balade : \(Stats.distance(t["trajetMM"] ?? 0))")
        m.addItem(.separator())
        let n = s.daysTogether
        m.addItem(NSMenuItem.sectionHeader(title: "Depuis le début (\(n) jour\(n > 1 ? "s" : "") ensemble)"))
        info("Messages à Claude : \(Stats.num(s.totals["messages"] ?? 0)) · réponses : \(Stats.num(s.totals["reponses"] ?? 0))")
        info("Devant l'écran : \(Stats.dur(s.totals["ecran"] ?? 0)) · verres d'eau : \(Stats.num(s.totals["eau"] ?? 0))")
        m.addItem(.separator())
        m.addItem(item("Ouvrir le panneau des stats…") { [weak self] in self?.showStatsPanel() })
        m.addItem(item("Dis-moi une stat") { [weak self] in self?.tellStat() })
        return m
    }

    func tellStat() {
        comeDown()
        say(stats.randomFact() ?? "Pas encore assez de stats. Reviens dans un moment !", 6)
    }

    func setSpeed(_ v: CGFloat) {
        let faster = v > speed
        speed = v
        cfg["vitesse"] = String(Double(v))
        guard !hiding else { return }
        say(v == 1 ? "Je reprends mon rythme." : faster ? ["Vroum !", "Accrochez-vous !", "Plus vite, plus vite !"].pick() : "Je ralentis un peu.", 2)
        if onFloor { hop(1.6) }
    }

    func askName() {
        NSApp.activate(ignoringOtherApps: true)
        let a = NSAlert()
        a.messageText = "Comment je t'appelle ?"
        a.informativeText = "Je l'utiliserai de temps en temps."
        let field = NSTextField(frame: NSRect(x: 0, y: 0, width: 220, height: 24))
        field.stringValue = buddy.name
        a.accessoryView = field
        a.addButton(withTitle: "OK")
        a.addButton(withTitle: "Annuler")
        a.window.initialFirstResponder = field
        if a.runModal() == .alertFirstButtonReturn {
            buddy.name = field.stringValue
            let n = buddy.name
            say(n.isEmpty ? "D'accord, pas de prénom." : "Enchanté, \(n) !", 3)
            setState(.cheer, 30)
        }
    }

    func linkClaudeCode() {
        NSApp.activate(ignoringOtherApps: true)
        let a = NSAlert()
        a.messageText = "Brancher le petit Claude sur Claude Code ?"
        a.informativeText = "J'ajoute 5 petits « hooks » dans ~/.claude/settings.json pour savoir quand Claude réfléchit, quel outil il utilise et quand il a fini. Tes réglages actuels sont gardés, et une copie de sécurité est faite (settings.json.avant-petitclaude).\n\nÇa marche pour les prochaines conversations de Claude Code."
        a.addButton(withTitle: "Brancher")
        a.addButton(withTitle: "Annuler")
        guard a.runModal() == .alertFirstButtonReturn else { return }
        do {
            try ClaudeLink.install()
            say("C'est branché ! Je te préviens quand Claude a fini.", 5)
            setState(.cheer, 30)
        } catch {
            Log.error("Branchement Claude Code : \(error)")
            say("Oups, je n'ai pas réussi à me brancher.\n\(error.localizedDescription)", 8, kind: .pense)
        }
    }

    func unlinkClaudeCode() {
        do {
            try ClaudeLink.uninstall()
            say("Débranché. Je ne regarde plus Claude Code.", 4)
        } catch {
            Log.error("Débranchement Claude Code : \(error)")
            say("Oups, je n'ai pas réussi à me débrancher.", 5, kind: .pense)
        }
    }

    func quit() {
        stats.save()
        comeDown()
        say("À bientôt !", 2)
        setState(.wave, 60)
        Timer.scheduledTimer(timeInterval: 1.3, target: NSApp!, selector: #selector(NSApplication.terminate(_:)), userInfo: nil, repeats: false)
    }
}

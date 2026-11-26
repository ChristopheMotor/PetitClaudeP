// Sa cachette : pendant que tu regardes YouTube, Twitch ou Crunchyroll (ou en mode streaming),
// il sort de l'écran en marchant. Pendant une vidéo, il fait le guet : le haut de sa tête, ses yeux et ses doigts
// dépassent du coin en bas à droite (en mode streaming, il disparaît complètement).
// Quand Claude a fini, il monte un peu plus et te fait coucou de la main : un clic sur sa tête ouvre la bonne
// conversation. Une petite icône dans la barre des menus permet de le rappeler.
import AppKit

extension Pet: NSMenuDelegate {
    // ---------- Vidéo à l'écran ? ----------
    func checkVideo(_ now: Date) {
        if now < fakeVideoUntil { setVideo(true, now); return }   // « --demo video »
        guard let id = NSWorkspace.shared.frontmostApplication?.bundleIdentifier else { setVideo(false, now); return }
        if VideoWatch.isVideoApp(id) { setVideo(true, now); return }
        guard VideoWatch.isBrowser(id) else { setVideo(false, now); return }
        guard hideForVideo, !videoChecking else { return }
        guard VideoWatch.somethingPlaying() else { setVideo(false, now); return }   // pas de vidéo qui joue : pas la peine de demander
        videoChecking = true
        VideoWatch.frontAddress(of: id) { [weak self] address in
            guard let s = self else { return }
            s.videoChecking = false
            s.setVideo(address.map(VideoWatch.isVideo) ?? false, Date())
            if s.wantHidden && !s.hiding && !s.dragging { s.startLeaving() }
        }
    }

    func setVideo(_ on: Bool, _ now: Date) {
        if on { videoNow = true; videoOffSince = nil; return }
        guard videoNow else { return }
        // Il attend un peu avant de revenir, au cas où tu changes d'onglet juste un instant
        let since = videoOffSince ?? now
        videoOffSince = since
        if now.timeIntervalSince(since) >= 2.5 { videoNow = false; videoOffSince = nil; ignoreVideo = false }
    }

    func setStreaming(_ on: Bool) {
        streaming = on
        if on { if !hiding && !dragging { startLeaving() } }
        else if hiding && !wantHidden { comeBack(); say("Me revoilà !", 2) }
    }

    // « Sortir de sa cachette » (menu, ou appli relancée)
    func reveal() {
        // En visite chez un ami : il rentre tout de suite
        if visitingName != nil || visitAwayUntil != nil { finishVisit(); return }
        streaming = false
        if videoNow { ignoreVideo = true }
        if hiding { comeBack(); say("Coucou, me revoilà !", 2) }
    }

    // ---------- Partir et revenir ----------
    func startLeaving() {
        bouncing = false
        bubble?.close()
        platform = nil
        mouseIsDown = false
        sleepingBecauseAway = false
        updateScreen()
        dir = x + W / 2 < screenFull.midX ? -1 : 1   // vers le bord le plus proche
        vx = 0; vy = 0
        setState(.leave, 0)
    }

    func goAway() {
        setState(.away, 0)
        vx = 0; vy = 0
        peekRise = 0
        panel.orderOut(nil)
        panel.collectionBehavior = baseBehavior
        showStatusItem()
        if lurking { lurk() }
    }

    // Pendant une vidéo (pas en mode streaming), il ne disparaît pas tout à fait
    var lurking: Bool { hideForVideo && videoNow && !ignoreVideo && !streaming && visitAwayUntil == nil }

    // Il fait le guet dans le coin : seuls le haut de sa tête, ses yeux et ses doigts dépassent
    func lurk() {
        peekSession = nil
        alertTicks = 0; worriedTicks = 0; waveTicks = 0
        placePeek()
        setState(.peek, 0)
        stepPeek()
        applyPosition()
        panel.orderFrontRegardless()
    }

    func comeBack() {
        hideStatusItem()
        panel.collectionBehavior = baseBehavior
        peekRise = 0; worriedTicks = 0; alertTicks = 0
        if st == .leave {
            // Il n'était pas encore sorti : demi-tour
            dir = -dir
            enterTargetX = dir > 0 ? wallMinX + 120 : wallMaxX - 120
            setState(.enter, 0)
            return
        }
        updateScreen(NSScreen.main)
        enter(from: Bool.random() ? -1 : 1)
        panel.orderFrontRegardless()
        if videoNow == false && !streaming && bavard && Int.random(in: 0..<3) == 0 {
            say(["Alors, c'était bien ?", "Fini, l'épisode ?", "Me revoilà !"].pick(), 3)
        }
    }

    // ---------- Il dépasse un peu du bord ----------
    func peek(_ session: String?, worried: Bool) {
        if st == .leave { goAway() }
        peekSession = session
        placePeek()
        if st != .peek { peekRise = 0 }
        setState(.peek, 600)        // environ 20 secondes
        alertTicks = 600
        worriedTicks = worried ? 600 : 0
        waveTicks = 100             // un petit coucou de la main (3 secondes)
        stepPeek()
        applyPosition()
        panel.orderFrontRegardless()
        if !streaming { NSSound(named: "Glass")?.play() }
    }

    // Dans le coin en bas à droite, au bord de l'écran
    func placePeek() {
        let scr = NSScreen.main ?? NSScreen.screens[0]
        // En plein écran, il sort du bas de l'écran ; sinon, juste au-dessus du Dock
        refreshWindows()
        let full = windows.first.map {
            abs($0.frame.minX - scr.frame.minX) < 2 && abs($0.frame.maxX - scr.frame.maxX) < 2 &&
            abs($0.frame.minY - scr.frame.minY) < 2 && abs($0.frame.maxY - scr.frame.maxY) < 2
        } ?? false
        let zone = full ? scr.frame : scr.visibleFrame
        area = scr.visibleFrame
        screenFull = scr.frame
        peekBase = zone.minY
        x = zone.maxX - W - 3 * S   // dans le coin en bas à droite
        // Visible aussi par-dessus une vidéo en plein écran
        panel.collectionBehavior = Pet.normalBehavior.union(.fullScreenAuxiliary)
    }

    func stepPeek() {
        let up = stTicks > 0
        if up { stTicks -= 1 }
        if waveTicks > 0 { waveTicks -= 1 }
        // Il monte vite, puis redescend : jusqu'au guet pendant une vidéo, sinon il disparaît
        let rest = lurking ? skin.lurkRise : 0
        let target: CGFloat = up ? 1 : rest
        peekRise += (target - peekRise) * (peekRise < target ? 0.16 : 0.2)
        if !up && rest == 0 && peekRise < 0.03 { goAway(); return }
        if !up && abs(peekRise - rest) < 0.02 { peekSession = nil }   // redescendu : la conversation est vue
        // Une fois sorti, il se balance un tout petit peu
        let bob = up && peekRise > 0.9 ? CGFloat(sin(Double(frame) / 9)) * 0.25 : 0
        // Le bord passe du haut de sa tête (caché) à juste sous sa bouche (sorti)
        y = peekBase - H + (top + skin.topRow + (skin.peekRow - skin.topRow) * peekRise + bob) * S
    }

    // ---------- L'icône de la barre des menus (seulement quand il est caché) ----------
    func showStatusItem() {
        guard statusItem == nil else { return }
        let it = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        it.button?.image = Pet.statusIcon(skin)
        it.button?.toolTip = visitingName.map { "Petit Claude est chez \($0)" } ?? "Petit Claude est caché"
        let m = NSMenu()
        m.delegate = self
        it.menu = m
        statusItem = it
    }

    func hideStatusItem() {
        if let it = statusItem { NSStatusBar.system.removeStatusItem(it) }
        statusItem = nil
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        let src = buildMenu()
        let items = src.items
        src.removeAllItems()
        for it in items { menu.addItem(it) }
    }

    // Le petit Claude en pixels, pour la barre des menus (avec son skin, s'il en a un)
    static func statusIcon(_ skin: Skin) -> NSImage {
        if skin.look != nil { return skinIcon(skin, size: 18) }
        return NSImage(size: NSSize(width: 18, height: 18), flipped: true) { _ in
            guard let g = NSGraphicsContext.current?.cgContext else { return false }
            g.setShouldAntialias(false)
            let p: CGFloat = 1.5, ox: CGFloat = 0.75, oy: CGFloat = 3
            func dot(_ c: CGFloat, _ r: CGFloat, _ w: CGFloat, _ h: CGFloat) {
                g.fill(CGRect(x: ox + c * p, y: oy + r * p, width: w * p, height: h * p))
            }
            g.setFillColor(CGColor(srgbRed: 217 / 255, green: 119 / 255, blue: 87 / 255, alpha: 1))
            for (r, row) in Pet.body.enumerated() {
                for (c, ch) in row.enumerated() where ch == "X" { dot(CGFloat(c), CGFloat(r), 1, 1) }
            }
            for i in 0..<4 { dot(CGFloat(2 + 2 * i), 6, 1, 2) }
            g.setFillColor(CGColor(srgbRed: 26 / 255, green: 23 / 255, blue: 22 / 255, alpha: 1))
            dot(3, 1, 1, 2); dot(7, 1, 1, 2)
            return true
        }
    }
}

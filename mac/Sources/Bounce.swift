// Mode balle rebondissante (clic droit) : quand tu le lances, il rebondit partout — sur le sol, les bords
// et le haut de l'écran, et le haut des fenêtres — en perdant un peu d'élan à chaque fois.
// Il s'étire en vol, s'écrase à chaque choc, et finit avec des étoiles autour de la tête.
import AppKit

extension Pet {
    var bouncy: Bool {
        get { cfg.bool("balle", false) }
        set { cfg.setBool("balle", newValue) }
    }

    // Lance-le comme une balle (lancer à la souris, ou « --demo balle »)
    func startBouncing() {
        bouncing = true
        bounces = 0
        platform = nil
        st = .fall
    }

    func stepBounce() {
        let prevY = y
        vy -= gravity
        x += vx; y += vy
        var hit: CGFloat = 0
        // Les bords de l'écran
        if x < wallMinX { x = wallMinX; hit = abs(vx); vx = abs(vx) * 0.85; wallSquash = min(1, abs(vx) / (S * 4)) }
        if x > wallMaxX { x = wallMaxX; hit = abs(vx); vx = -abs(vx) * 0.85; wallSquash = min(1, abs(vx) / (S * 4)) }
        // Le haut de l'écran : le haut de sa tête le touche
        let roof = area.maxY - H + (top + skin.topRow) * S
        if y > roof { y = roof; hit = max(hit, abs(vy)); vy = -abs(vy) * 0.8; squash = min(1, abs(vy) / (S * 6)) }
        // Le sol, ou le haut d'une fenêtre
        var floorY: CGFloat?
        var floorWindow: OtherWindow?
        if vy < 0, let w = windowLanding(prevY: prevY) { floorY = w.frame.maxY; floorWindow = w }
        else if y <= area.minY { floorY = area.minY }
        if let fy = floorY {
            y = fy
            let impact = -vy
            if impact > 4 {
                vy = impact * 0.78
                vx *= 0.9
                hit = max(hit, impact)
                squash = min(1, 0.3 + impact / (S * 6))
                spawnDust()
            } else {
                platform = floorWindow
                if floorWindow != nil { stats.add("fenetres") }
                land()   // plus assez d'élan : il se pose
                return
            }
        }
        if hit > 0.5 { bounces += 1; stats.add("rebonds") }
        if hit > 7 && frame - lastBoing > 4 && !streaming {
            lastBoing = frame
            Pet.boingSound?.stop()
            Pet.boingSound?.volume = Float(min(0.35, 0.1 + hit / 120))
            Pet.boingSound?.play()
        }
    }

    // En vol, il s'étire dans le sens de sa vitesse ; contre un mur, il s'aplatit
    func bounceScale() -> (x: CGFloat, y: CGFloat) {
        var sx: CGFloat = 1, sy: CGFloat = 1
        if bouncing && st == .fall {
            let s = min(0.22, abs(vy) / 80)
            sy += s; sx -= s * 0.6
        }
        if wallSquash > 0 { sx *= 1 - 0.3 * wallSquash; sy *= 1 + 0.2 * wallSquash }
        return (sx, sy)
    }

    // Des étoiles qui tournent autour de sa tête
    func drawDizzy(_ g: CGContext) {
        guard dizzyTicks > 0 else { return }
        let ox = side * S, oy = top * S
        let cy = skin.topRow - 0.9
        for i in 0..<3 {
            let a = Double(frame) * 0.16 + Double(i) * 2.094
            let sx = 5.5 + CGFloat(cos(a)) * 4.2, sy = cy + CGFloat(sin(a)) * 0.7
            px(g, C.alert, ox, oy, sx - 0.15, sy - 0.55, 0.3, 1.1)
            px(g, C.alert, ox, oy, sx - 0.55, sy - 0.15, 1.1, 0.3)
        }
    }

    static let boingSound: NSSound? = NSSound(named: "Pop")
    static let linesBounced = ["Wouhou ! Encore !", "J'ai la tête qui tourne…", "Boing boing boing !", "Strike !", "On recommence ?"]
}

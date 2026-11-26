// Le dessin du petit Claude, pixel par pixel (même sprite que la version Windows).
import AppKit

private func rgb(_ r: Int, _ g: Int, _ b: Int) -> CGColor {
    CGColor(srgbRed: CGFloat(r) / 255, green: CGFloat(g) / 255, blue: CGFloat(b) / 255, alpha: 1)
}

enum C {
    static let orange = rgb(217, 119, 87)
    static let eye = rgb(26, 23, 22)
    static let z = rgb(140, 150, 170)
    static let alert = rgb(234, 182, 76)
    static let paper = rgb(245, 242, 236)
    static let line = rgb(140, 145, 152)
    static let wood = rgb(150, 100, 60)
    static let dust = rgb(170, 170, 170)
    static let blush = rgb(240, 140, 150)
    static let sweat = rgb(110, 170, 225)
    static let glass = rgb(30, 30, 34)
    static let shine = rgb(230, 230, 240)
    static let headset = rgb(55, 58, 66)
    static let popRed = rgb(210, 50, 50)
    static let pop = rgb(255, 240, 190)
    static let book = rgb(70, 110, 170)
    static let cloud = rgb(90, 90, 100)
    static let green = rgb(90, 220, 120)
    static let balls = [rgb(230, 80, 80), rgb(80, 150, 230), rgb(240, 200, 60)]
    static let purple = rgb(160, 110, 220)
    static let rgbLeds = [rgb(255, 60, 90), rgb(60, 220, 120), rgb(70, 140, 255)]
}

extension Pet {
    static let body = ["..XXXXXXX..", "..XXXXXXX..", "..XXXXXXX..", "XXXXXXXXXXX", "..XXXXXXX..", "..XXXXXXX.."]

    // Un « pixel » du personnage, en colonnes et lignes (fractions permises)
    func px(_ g: CGContext, _ c: CGColor, _ ox: CGFloat, _ oy: CGFloat,
            _ col: CGFloat, _ row: CGFloat, _ w: CGFloat, _ h: CGFloat) {
        g.setFillColor(c)
        g.fill(CGRect(x: ox + col * S, y: oy + row * S, width: w * S, height: h * S))
    }

    func draw(_ g: CGContext) {
        g.setShouldAntialias(false)
        if st == .away { return }
        // Les skins de Peep ont leur propre dessin (Skins.swift)
        if skin.look != nil { drawSprite(g); return }
        if st == .peek { drawPeek(g); return }
        let f = frame
        let pushDown = st == .pushups && (f / 12) % 2 == 0
        let ox = side * S
        let oy = top * S + ((st == .sit || st == .monitor || pushDown) ? S : 0)
        let sleep = st == .sleep, sulk = st == .sulk
        let yawnOpen = st == .yawn && stTicks < 45 && stTicks > 10
        let armsUp = dragging || st == .fall || st == .cheer || (st == .jump && alertTicks > 0) || st == .juggle
            || (st == .yawn && stTicks < 38 && stTicks > 18)
        let dancing = st == .dance
        // En dansant : bras droit, bras en bas, bras gauche, les deux (un geste par temps)
        let leftUp = armsUp || (dancing && (beatIndex == 2 || beatIndex == 3))
        let rightUp = armsUp || (dancing && (beatIndex == 0 || beatIndex == 3))
        let worried = worriedTicks > 0 || pushDown
        let busyFace = sleep || sulk || st == .yawn
        let eyes: String
        if sulk { eyes = "none" }
        else if dancing { eyes = beatIndex == 3 ? "closed" : "up" }
        else if sleep || st == .yawn || blink > 0 || dragging || pushDown || st == .read { eyes = "closed" }
        else if hover || st == .cheer || st == .jump || st == .wave || st == .hang || st == .ceiling { eyes = "up" }
        else if st == .monitor && (f / 45) % max(1, min(4, thinking.count)) >= 2 { eyes = "up" }
        else if activity == "code" { eyes = "focus" }
        else { eyes = "open" }

        // Écrasé à l'atterrissage, étiré au décollage, et il respire au repos (ancré sous ses pattes)
        var sx: CGFloat = 1, sy: CGFloat = 1
        if squash > 0 { sy = 1 - 0.28 * squash; sx = 1 + 0.2 * squash }
        else if squash < 0 { sy = 1 - 0.25 * squash; sx = 1 + 0.15 * squash }
        if [.idle, .sit, .sleep, .hang].contains(st) { sy *= 1 + 0.03 * CGFloat(sin(Double(f) / (sleep ? 30.0 : 18.0))) }
        let b = bounceScale()
        sx *= b.x; sy *= b.y
        if dancing { sy *= 1 - 0.06 * (1 - danceHop / 2.5) }   // il se tasse un peu à chaque temps
        let ax = ox + 5.5 * S, ay = oy + 8 * S
        g.saveGState()
        g.translateBy(x: ax + danceSway, y: ay - danceHop)
        g.scaleBy(x: sx, y: sy)
        g.translateBy(x: -ax, y: -ay)

        // Corps
        let climbing = st == .climb || st == .hang || st == .ceiling
        for (r, rowStr) in Pet.body.enumerated() {
            for (c, ch) in rowStr.enumerated() where ch == "X" {
                if r == 3 && ((c < 2 && (leftUp || climbing)) || (c > 8 && (rightUp || climbing))) { continue }
                px(g, C.orange, ox, oy, CGFloat(c), CGFloat(r), 1, 1)
            }
        }

        // Yeux (qui suivent le curseur)
        // Devant ses écrans, il regarde celui de gauche, puis celui de droite, puis ceux du haut
        let look: CGFloat = eyes == "closed" ? 0
            : st == .monitor ? ((f / 45) % max(1, min(4, thinking.count)) % 2 == 0 ? -0.5 : 0.5) : lookX
        if eyes != "none" {
            for ec in [3.0, 7.0] as [CGFloat] {
                switch eyes {
                case "closed": px(g, C.eye, ox, oy, ec, 2, 1, 1)
                case "up": px(g, C.eye, ox, oy, ec + look, 1, 1, 1)
                case "focus": px(g, C.eye, ox, oy, ec + look, 1.5, 1, 0.8)
                default: px(g, C.eye, ox, oy, ec + look, 1, 1, 2)
                }
            }
        }
        // Il rougit quand tu passes la souris sur lui
        if hover && !sleep && !worried && !sulk { px(g, C.blush, ox, oy, 2.2, 3.2, 0.9, 0.5); px(g, C.blush, ox, oy, 7.9, 3.2, 0.9, 0.5) }
        if worried { px(g, C.sweat, ox, oy, 9.2, 0.3, 0.6, 0.9); px(g, C.sweat, ox, oy, 9.35, 1.1, 0.3, 0.3) }
        if sulk {
            // Petit nuage noir de mauvaise humeur au-dessus de sa tête
            px(g, C.cloud, ox, oy, 3, -2.6, 5, 1.2); px(g, C.cloud, ox, oy, 3.8, -3.2, 2, 0.8); px(g, C.cloud, ox, oy, 5.6, -3.0, 1.6, 0.8)
            if (f / 10) % 2 == 0 { px(g, C.alert, ox, oy, 5.2, -1.4, 0.4, 0.9) }
        }

        // Accessoires selon ce que tu fais
        if !busyFace && activity == "code" {
            for ec in [3.0, 7.0] as [CGFloat] {
                px(g, C.glass, ox, oy, ec - 0.45, 0.6, 1.9, 0.3); px(g, C.glass, ox, oy, ec - 0.45, 2.3, 1.9, 0.3)
                px(g, C.glass, ox, oy, ec - 0.45, 0.6, 0.3, 2); px(g, C.glass, ox, oy, ec + 1.15, 0.6, 0.3, 2)
            }
            px(g, C.glass, ox, oy, 4.45, 1.2, 2.1, 0.3)
        } else if !busyFace && activity == "musique" {
            for ec in [3.0, 7.0] as [CGFloat] { px(g, C.glass, ox, oy, ec - 0.55, 0.7, 2.1, 1.6); px(g, C.shine, ox, oy, ec - 0.25, 0.9, 0.45, 0.3) }
            px(g, C.glass, ox, oy, 4.5, 1.1, 2, 0.35)
            if (f / 25) % 3 == 0 && !dancing {
                let ny = -1.5 - CGFloat(f % 25) / 12
                px(g, C.glass, ox, oy, 10.6, ny, 0.5, 0.5); px(g, C.glass, ox, oy, 11, ny - 1.2, 0.2, 1.3)
            }
        } else if !busyFace && activity == "jeu" {
            px(g, C.headset, ox, oy, 1.4, -0.9, 8.2, 0.5)
            px(g, C.headset, ox, oy, 1.0, -0.6, 0.6, 1.0); px(g, C.headset, ox, oy, 9.4, -0.6, 0.6, 1.0)
            px(g, C.headset, ox, oy, 0.6, 0.3, 1.5, 2.2); px(g, C.headset, ox, oy, 8.9, 0.3, 1.5, 2.2)
            px(g, C.rgbLeds[(f / 15) % 3], ox, oy, 0.9, 1.0, 0.6, 0.7)
            px(g, C.headset, ox, oy, 1.8, 2.4, 2.2, 0.3); px(g, C.headset, ox, oy, 3.8, 2.25, 0.6, 0.6)
        } else if !busyFace && activity == "film" && !armsUp {
            // Pot de pop-corn, et de temps en temps un grain qui file dans sa bouche
            px(g, C.popRed, ox, oy, 9.6, 2.4, 2.4, 3); px(g, C.shine, ox, oy, 10.1, 2.4, 0.4, 3); px(g, C.shine, ox, oy, 11.0, 2.4, 0.4, 3)
            px(g, C.pop, ox, oy, 9.7, 1.7, 0.8, 0.8); px(g, C.pop, ox, oy, 10.4, 1.3, 0.9, 0.9); px(g, C.pop, ox, oy, 11.2, 1.7, 0.8, 0.8)
            let t = CGFloat(f % 70)
            if t < 16 {
                px(g, C.pop, ox, oy, 10.4 - (10.4 - 5.2) * t / 16, 1.3 + (3.6 - 1.3) * t / 16 - CGFloat(sin(Double(t) / 16 * .pi)) * 1.5, 0.6, 0.6)
            } else if t < 34 && (f / 5) % 2 == 0 {
                px(g, C.eye, ox, oy, 4.6, 3.6, 1.8, 0.8)
            }
        }

        // Bouche qui bâille
        if yawnOpen { px(g, C.eye, ox, oy, 4.2, 3.3, 2.6, 1.6) }

        // Bras
        if armsUp || dancing {
            if leftUp { px(g, C.orange, ox, oy, 1, 3, 1, 1); px(g, C.orange, ox, oy, 0, 1, 1, 3) }
            if rightUp { px(g, C.orange, ox, oy, 9, 3, 1, 1); px(g, C.orange, ox, oy, 10, 1, 1, 3) }
        } else if st == .ceiling {
            // Bras tendus jusqu'au plafond, une main après l'autre
            let k = CGFloat((moveFrame / 10) % 2) * 0.7
            px(g, C.orange, ox, oy, 1, 3, 1, 1); px(g, C.orange, ox, oy, 0, -1 + k, 1, 4 - k)
            px(g, C.orange, ox, oy, 9, 3, 1, 1); px(g, C.orange, ox, oy, 10, -0.3 - k, 1, 3.3 + k)
        } else if st == .climb || st == .hang {
            let k = CGFloat(st == .climb ? (moveFrame / 8) % 2 : 0)
            px(g, C.orange, ox, oy, 1, 3, 1, 1); px(g, C.orange, ox, oy, 0, 1 + k, 1, 3 - k)
            px(g, C.orange, ox, oy, 9, 3, 1, 1); px(g, C.orange, ox, oy, 10, 2 - k, 1, 2 + k)
        }

        // Pattes
        let moving = (st == .walk && !hover) || st == .climb || st == .enter || st == .leave
        for i in 0..<4 {
            var len: CGFloat = 2
            if st == .sit || st == .monitor || pushDown { len = 1 }
            else if st == .ceiling { len = (i + moveFrame / 14) % 2 == 0 ? 2 : 1.4 } // les pattes pendent
            else if dragging { len = (i + f / 4) % 2 == 0 ? 2 : 1 }
            else if dancing { len = (i / 2 + f / 16) % 2 == 0 ? 2 : 1.4 }   // il change de pied à chaque temps
            else if st == .hang { len = (i + f / 18) % 2 == 0 ? 2 : 1 }
            else if moving && (i + moveFrame / 6) % 2 == 0 { len = 1 }   // ses pas suivent sa vitesse
            else if st == .idle && i == 3 && f % 400 < 90 && (f / 5) % 2 == 0 { len = 1 } // il tape du pied
            px(g, C.orange, ox, oy, CGFloat(2 + 2 * i), 6, 1, len)
        }

        if dancing { drawNotes(g, ox, oy, top: 0) }

        // Bulle de pensée pendant que Claude réfléchit
        if !thinking.isEmpty && !sleep && !sulk && st != .monitor {
            px(g, C.shine, ox, oy, 9.3, -0.7, 0.6, 0.6)
            px(g, C.shine, ox, oy, 10.1, -1.8, 0.9, 0.9)
            px(g, C.shine, ox, oy, 10.6, -3.8, 3.6, 1.8)
            px(g, C.shine, ox, oy, 10.9, -4.0, 3.0, 2.2)
            let dots = (f / 12) % 4
            for i in 0..<dots { px(g, C.glass, ox, oy, 11.3 + CGFloat(i) * 0.85, -3.1, 0.5, 0.5) }
        }

        // L'outil que Claude utilise en ce moment
        let tool = !thinking.isEmpty && Date() < toolUntil && !sleep && !sulk && !armsUp && st != .monitor ? claudeTool : nil
        switch tool {
        case "loupe":
            px(g, C.wood, ox, oy, 9.4, 3.2, 0.6, 1.6); px(g, C.wood, ox, oy, 9.9, 2.9, 0.5, 0.6)
            px(g, C.headset, ox, oy, 9.8, 0.4, 2.6, 2.6)
            px(g, C.sweat, ox, oy, 10.2, 0.8, 1.8, 1.8)
            px(g, C.shine, ox, oy, 10.4, 1.0, 0.5, 0.5)
        case "marteau":
            if (f / 8) % 2 == 0 { px(g, C.wood, ox, oy, 10.4, 1.4, 0.5, 2.4); px(g, C.headset, ox, oy, 9.7, 0.5, 2.0, 1.0) }
            else {
                px(g, C.wood, ox, oy, 10.0, 3.2, 1.8, 0.5); px(g, C.headset, ox, oy, 11.6, 2.6, 1.0, 2.0)
                px(g, C.alert, ox, oy, 12.8, 4.6, 0.5, 0.5); px(g, C.alert, ox, oy, 12.4, 5.3, 0.4, 0.4) // étincelles
            }
        case "terminal":
            px(g, C.headset, ox, oy, 2.6, 3.3, 5.8, 3.4)
            px(g, C.glass, ox, oy, 2.9, 3.6, 5.2, 2.6)
            for i in 0..<3 {
                let w = 1.2 + CGFloat((f / 6 + i * 3) % 5) * 0.7
                px(g, C.green, ox, oy, 3.2, 3.9 + CGFloat(i) * 0.7, min(w, 4.4), 0.35)
            }
            if (f / 10) % 2 == 0 { px(g, C.shine, ox, oy, 7.5, 5.3, 0.4, 0.5) } // curseur qui clignote
        case "jumelles":
            px(g, C.orange, ox, oy, 1.4, 2.0, 1, 1.4); px(g, C.orange, ox, oy, 8.6, 2.0, 1, 1.4)
            for ec in [2.4, 6.4] as [CGFloat] {
                px(g, C.glass, ox, oy, ec, 0.4, 2.2, 2.2); px(g, C.sweat, ox, oy, ec + 0.4, 0.8, 1.4, 1.4); px(g, C.shine, ox, oy, ec + 0.5, 0.9, 0.4, 0.4)
            }
            px(g, C.glass, ox, oy, 4.6, 1.1, 1.8, 0.6)
        default:
            break
        }
        // Une commande de Claude a échoué : il se gratte la tête
        if scratchTicks > 0 && !sleep {
            px(g, C.orange, ox, oy, 9.4, -0.6 + CGFloat((f / 5) % 2) * 0.4, 1, 1.4)
            px(g, C.alert, ox, oy, 4.6, -4, 1.6, 0.5); px(g, C.alert, ox, oy, 5.8, -3.6, 0.5, 0.9)
            px(g, C.alert, ox, oy, 5.2, -2.8, 0.6, 0.6); px(g, C.alert, ox, oy, 5.2, -2.1, 0.5, 0.6); px(g, C.alert, ox, oy, 5.2, -1.2, 0.5, 0.5)
        }

        // Il fait au revoir
        if st == .wave { px(g, C.orange, ox, oy, 10 + CGFloat((f / 6) % 2) * 0.6, 0.2, 1, 2.6) }

        // Quand il s'ennuie : jonglage, yo-yo, lecture
        if st == .juggle {
            for i in 0..<3 {
                let a = Double(f) * 0.12 + Double(i) * 2.094
                px(g, C.balls[i], ox, oy, 4.8 + CGFloat(cos(a)) * 3.4, -1.8 - CGFloat(abs(sin(a))) * 2, 0.9, 0.9)
            }
        }
        if st == .yoyo {
            let yy = 4 + (1 + CGFloat(sin(Double(f) * 0.15))) * 1.6
            px(g, C.line, ox, oy, 10.4, 3.6, 0.15, yy - 3.6)
            px(g, C.balls[0], ox, oy, 10, yy, 1, 1)
        }
        if st == .read {
            px(g, C.book, ox, oy, 2.6, 2.3, 5.8, 2.9)
            px(g, C.paper, ox, oy, 2.9, 2.5, 2.5, 2.4); px(g, C.paper, ox, oy, 5.6, 2.5, 2.5, 2.4)
            for i in 0..<3 {
                px(g, C.line, ox, oy, 3.2, 3.0 + CGFloat(i) * 0.6, 1.9, 0.18); px(g, C.line, ox, oy, 5.9, 3.0 + CGFloat(i) * 0.6, 1.9, 0.18)
            }
            if f % 200 < 12 { px(g, C.paper, ox, oy, 5.4 - CGFloat(f % 200) / 4, 2.4, 0.4, 2.6) } // il tourne la page
        }

        // Zzz
        if sleep {
            let n = (f / 20) % 3
            for k in 0...n { drawZ(g, ox + CGFloat(9 + k) * S, top * S - CGFloat(k + 1) * S - S / 2, S / 3) }
        }

        // Point d'exclamation quand il te prévient
        if alertTicks > 0 && (f / 8) % 2 == 0 {
            px(g, C.alert, ox, top * S, 5, -4, 1, 1.6)
            px(g, C.alert, ox, top * S, 5, -2, 1, 0.7)
        }
        g.restoreGState()

        // Ses écrans quand plusieurs Claude travaillent
        if st == .monitor { drawMonitors(g, ox, top * S, f) }

        // La poussière au sol ne s'écrase pas avec lui
        for d in dust {
            let sz = 0.5 * CGFloat(d.life) / 20 + 0.15
            px(g, C.dust, ox, top * S, d.x, d.y, sz, sz)
        }
        drawDizzy(g)
    }

    // Caché : seuls le haut de sa tête et ses mains dépassent du bord
    private func drawPeek(_ g: CGContext) {
        let f = frame
        let ox = side * S, oy = top * S
        let edge = (y + H) - peekBase   // le bord de l'écran, dans la vue (compté depuis le haut)
        // Ses mains agrippées au bord, de chaque côté de sa tête
        let hand = min(1, peekRise * 3)
        if hand > 0.05 {
            px(g, C.orange, ox, edge, 0.3, -0.9 * hand, 1.4, 0.9 * hand)
            if waveTicks > 0 && peekRise > 0.5 {
                // Coucou ! Sa main droite s'agite au-dessus du bord
                px(g, C.orange, ox, edge, 9.4 + CGFloat((f / 6) % 2) * 0.7, -3.2, 1.1, 3.2)
            } else {
                px(g, C.orange, ox, edge, 9.3, -0.9 * hand, 1.4, 0.9 * hand)
            }
        }
        // Le reste de son corps est caché sous le bord
        g.saveGState()
        g.clip(to: CGRect(x: 0, y: 0, width: W, height: max(0, edge)))
        for (r, rowStr) in Pet.body.enumerated() {
            for (c, ch) in rowStr.enumerated() where ch == "X" {
                if r == 3 && (c < 2 || c > 8) { continue }
                px(g, C.orange, ox, oy, CGFloat(c), CGFloat(r), 1, 1)
            }
        }
        // Il regarde à gauche, à droite… ou ta souris si elle passe sur lui
        let look: CGFloat = hover ? lookX : [-0.5, 0, 0.5, 0][(f / 40) % 4]
        for ec in [3.0, 7.0] as [CGFloat] {
            if blink > 0 { px(g, C.eye, ox, oy, ec, 2, 1, 1) } else { px(g, C.eye, ox, oy, ec + look, 1, 1, 2) }
        }
        if hover { px(g, C.blush, ox, oy, 2.2, 3.2, 0.9, 0.5); px(g, C.blush, ox, oy, 7.9, 3.2, 0.9, 0.5) }
        if worriedTicks > 0 { px(g, C.sweat, ox, oy, 9.2, 0.3, 0.6, 0.9); px(g, C.sweat, ox, oy, 9.35, 1.1, 0.3, 0.3) }
        g.restoreGState()
        // Point d'exclamation une fois sorti
        if alertTicks > 0 && peekRise > 0.85 && (f / 8) % 2 == 0 {
            px(g, C.alert, ox, oy, 5, -4, 1, 1.6)
            px(g, C.alert, ox, oy, 5, -2, 1, 0.7)
        }
    }

    // Un petit écran par conversation de Claude Code en cours (4 au maximum)
    func drawMonitors(_ g: CGContext, _ ox: CGFloat, _ gy: CGFloat, _ f: Int) {
        let tools = thinking.keys.sorted().prefix(4).map { sessionTools[$0] ?? "" }
        let spots: [(c: CGFloat, r: CGFloat, stand: Bool)] = [(-3.9, 3.2, true), (11.7, 3.2, true), (-3.4, -1.6, false), (11.2, -1.6, false)]
        let watched = (f / 45) % max(1, tools.count)
        for (i, tool) in tools.enumerated() {
            let p = spots[i]
            px(g, C.headset, ox, gy, p.c, p.r, 3.2, 2.5)
            px(g, C.glass, ox, gy, p.c + 0.25, p.r + 0.25, 2.7, 2.0)
            let color = tool == "terminal" ? C.green : tool == "marteau" ? C.orange : tool == "loupe" ? C.sweat
                      : tool == "jumelles" ? C.purple : C.line
            for k in 0..<3 {
                let w = 0.6 + CGFloat((f / 7 + k * 2 + i * 3) % 4) * 0.5
                px(g, color, ox, gy, p.c + 0.45, p.r + 0.5 + CGFloat(k) * 0.55, min(w, 2.3), 0.3)
            }
            if p.stand {
                px(g, C.headset, ox, gy, p.c + 1.4, p.r + 2.5, 0.4, 7.6 - (p.r + 2.5))
                px(g, C.headset, ox, gy, p.c + 0.6, 7.6, 2.0, 0.4)
            }
            if i == watched { px(g, C.shine, ox, gy, p.c + 2.55, p.r + 0.35, 0.3, 0.3) } // l'écran qu'il regarde
        }
    }

    func drawZ(_ g: CGContext, _ gx: CGFloat, _ gy: CGFloat, _ p: CGFloat) {
        g.setFillColor(C.z)
        for (a, b) in [(0, 0), (1, 0), (2, 0), (1, 1), (0, 2), (1, 2), (2, 2)] {
            g.fill(CGRect(x: gx + CGFloat(a) * p, y: gy + CGFloat(b) * p, width: p, height: p))
        }
    }
}

// Ses skins : le petit Claude classique, ou un des personnages de Peep (PeepSprites.swift), dessinés tels quels.
// Ils gardent ses mouvements à lui : ils sautillent en marchant, sortent des bras pour grimper et se tenir
// au plafond, dépassent du bord quand il est caché, suivent ta souris des yeux, mettent des lunettes pour coder…
import AppKit

struct Skin {
    // Où est le personnage dans son sprite de 32 × 32 (calculé une fois)
    struct Geo {
        var groundPx = 0          // la dernière ligne visible, posée sur le sol
        var topPx = 0             // la première ligne visible (contour compris)
        var armL = 0, armR = 0    // les bords de son corps, à la hauteur des bras
        var armColorL: UInt32 = 0, armColorR: UInt32 = 0
        var peekL = 0, peekR = 0  // les bords de sa tête, là où il s'agrippe quand il dépasse
        var peekColorL: UInt32 = 0, peekColorR: UInt32 = 0
    }

    let id: String
    let name: String
    let theme: String
    let line: String                                // ce qu'il dit quand tu le choisis
    var look: Peep.Look? = nil                      // nil : le petit Claude classique
    var face: (l: Int, r: Int, y: Int, h: Int)? = nil   // ses yeux dans le sprite (lunettes, bouche, cachette)
    var shoulder = 18                               // la ligne du sprite d'où sortent ses bras
    var peekPx = 0                                  // la ligne qui arrive au bord quand il dépasse
    var geo = Geo()

    // En lignes du petit Claude (0 : le haut de sa tête classique, 8 : le sol)
    var topRow: CGFloat { look == nil ? 0 : 8 - CGFloat(geo.groundPx + 1 - geo.topPx) * Skin.scale / 4 }
    var peekRow: CGFloat { look == nil ? 3.2 : 8 - CGFloat(geo.groundPx + 1 - peekPx) * Skin.scale / 4 }
    var ceilingRow: CGFloat { look == nil ? -1 : topRow - 2 * Skin.scale / 4 }   // ses mains, 2 pixels au-dessus
    // Quand il fait le guet : le bord passe juste sous ses yeux
    var lurkRow: CGFloat {
        look == nil ? 2.6 : 8 - CGFloat(geo.groundPx + 1 - (face.map { $0.y + $0.h } ?? 17)) * Skin.scale / 4
    }
    var lurkRise: CGFloat { (lurkRow - topRow) / (peekRow - topRow) }

    static let scale: CGFloat = 1.5   // un pixel de Peep = 1,5 point (à peu près la taille du petit Claude)

    static func named(_ id: String?) -> Skin { all.first { $0.id == id } ?? all[0] }

    static let themes = ["", "Rêveur", "Mignon", "Cyber", "Fantastique", "Scientifique", "Saisons"]

    static let all: [Skin] = [
        Skin(id: "classique", name: "Classique", theme: "", line: "Retour aux sources !"),
        peep("nuage", "Nuage", "Nimbus", "Rêveur", "Je suis sur mon petit nuage.", face: (11, 19, 16, 3), shoulder: 18, ground: 31),
        peep("champignon", "Champignon", "Truffle", "Rêveur", "Je pousse, je pousse !", face: (12, 18, 17, 3), shoulder: 14),
        peep("lapin", "Lapin", "Hop", "Mignon", "Hop, hop, hop !", face: (11, 19, 16, 3), shoulder: 19),
        peep("robot", "Robot", "Visor", "Cyber", "Bip boup. Mise à jour terminée.", face: (11, 19, 11, 3), shoulder: 13, peek: 18),
        peep("orbite", "Orbite", "Orbit", "Cyber", "Décollage imminent !", face: nil, shoulder: 17, ground: 29, peek: 21),
        peep("dragon", "Dragon", "Ember", "Fantastique", "Grrr ! Mais je suis gentil, hein.", face: (11, 19, 15, 3), shoulder: 19),
        peep("sorcier", "Sorcier", "Merlin", "Fantastique", "Abracadabra !", face: (11, 19, 20, 3), shoulder: 20),
        peep("atome", "Atome", "Atomo", "Scientifique", "Je déborde d'énergie !", face: (12, 18, 13, 3), shoulder: 16, ground: 28),
        peep("fiole", "Fiole", "Fizz", "Scientifique", "Ça pétille !", face: (11, 19, 20, 3), shoulder: 22),
        peep("citrouille", "Citrouille", "Jack", "Saisons", "Bouh ! Je t'ai fait peur ?", face: (11, 19, 16, 3), shoulder: 19),
        peep("bonhomme", "Bonhomme de neige", "Frost", "Saisons", "Brrr, il fait frais.", face: (12, 18, 10, 2), shoulder: 21),
        peep("sapin", "Sapin", "Spruce", "Saisons", "Mon beau sapin !", face: (11, 19, 16, 3), shoulder: 20),
        peep("flocon", "Flocon", "Flurry", "Saisons", "Je suis unique, comme tous les flocons.", face: (12, 18, 14, 3), shoulder: 16),
    ]

    // Un skin de Peep, avec sa géométrie lue directement dans son dessin
    private static func peep(_ id: String, _ name: String, _ peepName: String, _ theme: String, _ line: String,
                             face: (l: Int, r: Int, y: Int, h: Int)?, shoulder: Int, ground: Int? = nil, peek: Int? = nil) -> Skin {
        let look = Peep.looks.first { $0.name == peepName }!
        var a = Peep.Px()
        look.draw(&a, 0, false)
        let n = Peep.W
        func row(_ y: Int) -> [Int] { (0..<n).filter { a.a[y * n + $0] != 0 } }
        let rows = (0..<n).filter { !row($0).isEmpty }
        var s = Skin(id: id, name: name, theme: theme, line: line, look: look, face: face, shoulder: shoulder)
        s.peekPx = peek ?? (face.map { $0.y + $0.h + 3 } ?? 20)
        s.geo.groundPx = ground ?? (rows.last ?? 29) + 1
        s.geo.topPx = (rows.first ?? 2) - 2
        let arm = row(shoulder)
        s.geo.armL = arm.first ?? 8; s.geo.armR = arm.last ?? 23
        s.geo.armColorL = a.a[shoulder * n + s.geo.armL]; s.geo.armColorR = a.a[shoulder * n + s.geo.armR]
        let head = row(s.peekPx - 1)
        s.geo.peekL = head.first ?? 8; s.geo.peekR = head.last ?? 23
        s.geo.peekColorL = a.a[(s.peekPx - 1) * n + s.geo.peekL]; s.geo.peekColorR = a.a[(s.peekPx - 1) * n + s.geo.peekR]
        return s
    }
}

private func cg(_ v: UInt32) -> CGColor {
    CGColor(srgbRed: CGFloat((v >> 16) & 0xFF) / 255, green: CGFloat((v >> 8) & 0xFF) / 255, blue: CGFloat(v & 0xFF) / 255, alpha: 1)
}

extension Peep.Px {
    func image() -> CGImage? {
        let n = Peep.W
        var bytes = [UInt8](repeating: 0, count: n * n * 4)
        for (i, v) in a.enumerated() {
            bytes[i * 4] = UInt8((v >> 16) & 0xFF); bytes[i * 4 + 1] = UInt8((v >> 8) & 0xFF)
            bytes[i * 4 + 2] = UInt8(v & 0xFF); bytes[i * 4 + 3] = UInt8(v >> 24)
        }
        guard let provider = CGDataProvider(data: Data(bytes) as CFData) else { return nil }
        return CGImage(width: n, height: n, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: n * 4,
                       space: CGColorSpace(name: CGColorSpace.sRGB)!,
                       bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.premultipliedLast.rawValue),
                       provider: provider, decode: nil, shouldInterpolate: false, intent: .defaultIntent)
    }
}

extension Pet {
    // Le sprite dans sa vue, posé sur le sol
    func spriteRect() -> CGRect {
        let k = Skin.scale
        return CGRect(x: (side + 5.5) * S - 16 * k, y: (top + 8) * S - CGFloat(skin.geo.groundPx + 1) * k, width: 32 * k, height: 32 * k)
    }

    // Les pixels du sprite pour cette image : ses yeux, sa bouche, ses lunettes…
    func spritePixels(_ look: Peep.Look, closed: Bool, lookPx: Int, yawn: Bool = false, worried: Bool = false,
                      eyewear: String? = nil) -> Peep.Px {
        let t = frame / 3   // Peep anime à 10 images par seconde
        var a = Peep.Px()
        a.look = lookPx
        look.draw(&a, t, closed)
        if yawn, let fc = skin.face { a.r(14, fc.y + fc.h, 4, 3, Peep.Col.k) }
        var o = a.outlined()
        look.overlay?(&o, t)
        if worried {   // la goutte de sueur de Peep
            let y = 3 + (t / 4) % 2, drop = Peep.rgb(0x85B7EB)
            o.r(4, y + 1, 3, 2, drop); o.p(5, Double(y), drop); o.p(4, Double(y + 1), Peep.Col.w)
        }
        if let fc = skin.face, let wear = eyewear {
            let k = Peep.Col.k
            for ex in [fc.l, fc.r] {
                switch wear {
                case "lunettes":   // pour coder
                    o.r(ex - 1, fc.y - 1, 4, 1, k); o.r(ex - 1, fc.y + fc.h, 4, 1, k)
                    o.r(ex - 1, fc.y - 1, 1, fc.h + 2, k); o.r(ex + 2, fc.y - 1, 1, fc.h + 2, k)
                case "soleil":     // pour la musique
                    o.r(ex - 1, fc.y, 4, fc.h, k); o.p(Double(ex), Double(fc.y), Peep.rgb(0xE6E6F0))
                default:           // les jumelles de Claude qui cherche sur le web
                    o.r(ex - 1, fc.y - 1, 4, fc.h + 2, k); o.r(ex, fc.y, 2, fc.h, Peep.rgb(0x6EAAE1))
                    o.p(Double(ex), Double(fc.y), Peep.Col.w)
                }
            }
            o.r(fc.l + 3, fc.y + (wear == "lunettes" ? 0 : 1), fc.r - fc.l - 3, 1, k)
        }
        return o
    }

    private func drawImage(_ g: CGContext, _ img: CGImage, _ r: CGRect) {
        g.saveGState()
        g.translateBy(x: r.minX, y: r.maxY)
        g.scaleBy(x: 1, y: -1)
        g.interpolationQuality = .none
        g.draw(img, in: CGRect(origin: .zero, size: r.size))
        g.restoreGState()
    }

    // Un rectangle en pixels du sprite (même hors de ses 32 × 32), avec un contour sombre
    private func spriteBox(_ g: CGContext, _ r: CGRect, _ c: UInt32, _ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat) {
        let k = Skin.scale
        g.setFillColor(cg(Peep.Col.k))
        g.fill(CGRect(x: r.minX + (x - 1) * k, y: r.minY + (y - 1) * k, width: (w + 2) * k, height: (h + 2) * k))
        g.setFillColor(cg(c))
        g.fill(CGRect(x: r.minX + x * k, y: r.minY + y * k, width: w * k, height: h * k))
    }

    // ---------- Un skin de Peep, avec tous ses mouvements ----------
    func drawSprite(_ g: CGContext) {
        guard let look = skin.look else { return }
        if st == .peek { drawSpritePeek(g, look); return }
        let f = frame
        let ox = side * S, oy = top * S
        let geo = skin.geo
        let pushDown = st == .pushups && (f / 12) % 2 == 0
        let sleep = st == .sleep, sulk = st == .sulk
        let yawnOpen = st == .yawn && stTicks < 45 && stTicks > 10
        let armsUp = dragging || st == .fall || st == .cheer || (st == .jump && alertTicks > 0) || st == .juggle
            || (st == .yawn && stTicks < 38 && stTicks > 18)
        let worried = worriedTicks > 0 || pushDown
        let busyFace = sleep || sulk || st == .yawn
        let dancing = st == .dance
        let closed = sulk || sleep || st == .yawn || blink > 0 || dragging || pushDown || st == .read || (dancing && beatIndex == 3)
        let moving = (st == .walk && !hover) || st == .enter || st == .leave
        let lookPx = closed ? 0 : st == .monitor ? ((f / 45) % max(1, min(4, thinking.count)) % 2 == 0 ? -1 : 1)
                   : Int((lookX * 2).rounded())
        let tool = !thinking.isEmpty && Date() < toolUntil && !sleep && !sulk && !armsUp && st != .monitor ? claudeTool : nil
        let eyewear: String? = busyFace ? nil : tool == "jumelles" ? "jumelles"
                             : activity == "code" ? "lunettes" : activity == "musique" ? "soleil" : nil

        // Écrasé à l'atterrissage, étiré au décollage, il respire au repos, s'assoit en se tassant
        // et sautille en marchant (ancré sur le sol)
        var sx: CGFloat = 1, sy: CGFloat = 1
        if squash > 0 { sy = 1 - 0.28 * squash; sx = 1 + 0.2 * squash }
        else if squash < 0 { sy = 1 - 0.25 * squash; sx = 1 + 0.15 * squash }
        if [.idle, .sit, .sleep, .hang].contains(st) { sy *= 1 + 0.03 * CGFloat(sin(Double(f) / (sleep ? 30.0 : 18.0))) }
        if st == .sit || st == .monitor || pushDown { sy *= 0.9; sx *= 1.05 }
        let b = bounceScale()
        sx *= b.x; sy *= b.y
        let hopUp = moving ? CGFloat(abs(sin(Double(moveClock) * 0.32))) * 2.5 : danceHop   // au rythme de sa vitesse, ou de la musique
        if dancing { sy *= 1 - 0.06 * (1 - danceHop / 2.5) }   // il se tasse un peu à chaque temps
        let ax = ox + 5.5 * S, ay = oy + 8 * S
        g.saveGState()
        g.translateBy(x: ax + danceSway, y: ay - hopUp)
        g.scaleBy(x: sx, y: sy)
        g.translateBy(x: -ax, y: -ay)

        let r = spriteRect()
        let pixels = spritePixels(look, closed: closed, lookPx: lookPx, yawn: yawnOpen, worried: worried, eyewear: eyewear)
        if let img = pixels.image() { drawImage(g, img, r) }

        // Ses bras sortent de ses côtés quand il en a besoin
        let L = CGFloat(geo.armL), R = CGFloat(geo.armR), sh = CGFloat(skin.shoulder)
        let cl = geo.armColorL, cr = geo.armColorR
        if armsUp {
            spriteBox(g, r, cl, L - 2, sh - 7, 2, 8); spriteBox(g, r, cr, R + 1, sh - 7, 2, 8)
        } else if dancing {
            // Un geste par temps : bras droit levé, bras en bas, bras gauche levé, les deux
            let b = beatIndex
            if b == 2 || b == 3 { spriteBox(g, r, cl, L - 2, sh - 7, 2, 8) } else { spriteBox(g, r, cl, L - 2, sh, 2, 4) }
            if b == 0 || b == 3 { spriteBox(g, r, cr, R + 1, sh - 7, 2, 8) } else { spriteBox(g, r, cr, R + 1, sh, 2, 4) }
        } else if st == .ceiling {
            // Bras tendus jusqu'au plafond, une main après l'autre
            let ceil = CGFloat(geo.topPx - 2), k: CGFloat = (moveFrame / 10) % 2 == 0 ? 0 : 2
            spriteBox(g, r, cl, L - 2, ceil + k, 2, sh + 1 - ceil - k); spriteBox(g, r, cr, R + 1, ceil + 2 - k, 2, sh - 1 - ceil + k)
        } else if st == .climb || st == .hang {
            let k: CGFloat = st == .climb && (moveFrame / 8) % 2 == 1 ? 2 : 0
            spriteBox(g, r, cl, L - 2, sh - 6 + k, 2, 7 - k); spriteBox(g, r, cr, R + 1, sh - 4 - k, 2, 5 + k)
        } else if st == .wave {
            spriteBox(g, r, cr, R + 1 + CGFloat((f / 6) % 2), sh - 7, 2, 8)
        } else if scratchTicks > 0 && !sleep {
            spriteBox(g, r, cr, R + 1, CGFloat(geo.topPx) + 4 + CGFloat((f / 5) % 2), 2, sh - CGFloat(geo.topPx) - 3)
        }
        g.restoreGState()

        // Ce qu'il tient ou ce qui flotte autour de lui (à droite de son sprite)
        let top0 = skin.topRow
        if sulk {
            let dy = min(0, top0 - 0.4)
            px(g, C.cloud, ox, oy, 3, -2.6 + dy, 5, 1.2); px(g, C.cloud, ox, oy, 3.8, -3.2 + dy, 2, 0.8); px(g, C.cloud, ox, oy, 5.6, -3.0 + dy, 1.6, 0.8)
            if (f / 10) % 2 == 0 { px(g, C.alert, ox, oy, 5.2, -1.4 + dy, 0.4, 0.9) }
        }
        if dancing { drawNotes(g, ox, oy, top: top0) }
        else if !busyFace && activity == "musique" && (f / 25) % 3 == 0 {
            let ny = -1.5 - CGFloat(f % 25) / 12
            px(g, C.glass, ox, oy, 11.4, ny, 0.5, 0.5); px(g, C.glass, ox, oy, 11.8, ny - 1.2, 0.2, 1.3)
        }
        if !busyFace && activity == "film" && !armsUp {
            px(g, C.popRed, ox, oy, 10.4, 4.6, 2.4, 3); px(g, C.shine, ox, oy, 10.9, 4.6, 0.4, 3); px(g, C.shine, ox, oy, 11.8, 4.6, 0.4, 3)
            px(g, C.pop, ox, oy, 10.5, 3.9, 0.8, 0.8); px(g, C.pop, ox, oy, 11.2, 3.5, 0.9, 0.9); px(g, C.pop, ox, oy, 12.0, 3.9, 0.8, 0.8)
            let t = CGFloat(f % 70)
            if t < 16 { px(g, C.pop, ox, oy, 11.3 + t * 0.06, 3.3 - CGFloat(sin(Double(t) / 16 * .pi)) * 1.6, 0.6, 0.6) }   // un grain qui saute
        }
        if !thinking.isEmpty && !sleep && !sulk && st != .monitor {
            px(g, C.shine, ox, oy, 10.1, -0.7, 0.6, 0.6)
            px(g, C.shine, ox, oy, 10.9, -1.8, 0.9, 0.9)
            px(g, C.shine, ox, oy, 11.0, -3.8, 3.6, 1.8)
            px(g, C.shine, ox, oy, 11.3, -4.0, 3.0, 2.2)
            for i in 0..<((f / 12) % 4) { px(g, C.glass, ox, oy, 11.7 + CGFloat(i) * 0.85, -3.1, 0.5, 0.5) }
        }
        switch tool {
        case "loupe":
            px(g, C.wood, ox, oy, 10.4, 3.2, 0.6, 1.6); px(g, C.wood, ox, oy, 10.9, 2.9, 0.5, 0.6)
            px(g, C.headset, ox, oy, 10.8, 0.4, 2.6, 2.6); px(g, C.sweat, ox, oy, 11.2, 0.8, 1.8, 1.8); px(g, C.shine, ox, oy, 11.4, 1.0, 0.5, 0.5)
        case "marteau":
            if (f / 8) % 2 == 0 { px(g, C.wood, ox, oy, 11.4, 1.4, 0.5, 2.4); px(g, C.headset, ox, oy, 10.7, 0.5, 2.0, 1.0) }
            else {
                px(g, C.wood, ox, oy, 11.0, 3.2, 1.8, 0.5); px(g, C.headset, ox, oy, 12.6, 2.6, 1.0, 2.0)
                px(g, C.alert, ox, oy, 13.8, 4.6, 0.5, 0.5); px(g, C.alert, ox, oy, 13.4, 5.3, 0.4, 0.4)
            }
        case "terminal":   // un petit ordinateur posé à côté de lui
            px(g, C.headset, ox, oy, 10.2, 4.8, 4.4, 2.8); px(g, C.glass, ox, oy, 10.45, 5.05, 3.9, 2.0)
            for i in 0..<3 { px(g, C.green, ox, oy, 10.7, 5.3 + CGFloat(i) * 0.55, min(1 + CGFloat((f / 6 + i * 3) % 5) * 0.6, 3.3), 0.3) }
            px(g, C.headset, ox, oy, 9.8, 7.6, 5.2, 0.4)
        default:
            break
        }
        if scratchTicks > 0 && !sleep {   // des points d'interrogation à gauche
            px(g, C.alert, ox, oy, -1.8, -4, 1.6, 0.5); px(g, C.alert, ox, oy, -0.6, -3.6, 0.5, 0.9)
            px(g, C.alert, ox, oy, -1.2, -2.8, 0.6, 0.6); px(g, C.alert, ox, oy, -1.2, -2.1, 0.5, 0.6); px(g, C.alert, ox, oy, -1.2, -1.2, 0.5, 0.5)
        }
        if st == .juggle {
            let base = max(top0 - 0.6, -3.2)
            for i in 0..<3 {
                let a = Double(f) * 0.12 + Double(i) * 2.094
                px(g, C.balls[i], ox, oy, 4.8 + CGFloat(cos(a)) * 4.2, base - CGFloat(abs(sin(a))) * 1.6, 0.9, 0.9)
            }
        }
        if st == .yoyo {
            let yy = 4 + (1 + CGFloat(sin(Double(f) * 0.15))) * 1.6
            px(g, C.line, ox, oy, 11.2, 3.6, 0.15, yy - 3.6); px(g, C.balls[0], ox, oy, 10.8, yy, 1, 1)
        }
        if st == .read {   // un livre ouvert à côté de lui
            px(g, C.book, ox, oy, 10.0, 4.0, 4.4, 2.6)
            px(g, C.paper, ox, oy, 10.2, 4.2, 1.9, 2.2); px(g, C.paper, ox, oy, 12.3, 4.2, 1.9, 2.2)
            for i in 0..<3 {
                px(g, C.line, ox, oy, 10.4, 4.6 + CGFloat(i) * 0.55, 1.5, 0.18); px(g, C.line, ox, oy, 12.5, 4.6 + CGFloat(i) * 0.55, 1.5, 0.18)
            }
        }
        if sleep {
            let n = (f / 20) % 3
            for k in 0...n { drawZ(g, ox + CGFloat(10 + k) * S, oy - CGFloat(k + 1) * S - S / 2, S / 3) }
        }
        if alertTicks > 0 && (f / 8) % 2 == 0 {   // en haut à droite, comme le badge de Peep
            px(g, C.alert, ox, oy, 11.3, -3.2, 1, 1.6); px(g, C.alert, ox, oy, 11.3, -1.2, 1, 0.7)
        }
        if st == .monitor { drawMonitors(g, ox, oy, f) }
        for d in dust {
            let sz = 0.5 * CGFloat(d.life) / 20 + 0.15
            px(g, C.dust, ox, oy, d.x, d.y, sz, sz)
        }
        drawDizzy(g)
    }

    // Caché : seul le haut du sprite dépasse, et ses mains s'agrippent au bord
    private func drawSpritePeek(_ g: CGContext, _ look: Peep.Look) {
        let f = frame
        let ox = side * S, oy = top * S
        let edge = (y + H) - peekBase
        let r = spriteRect()
        let lookPx = hover ? Int((lookX * 2).rounded()) : [-1, 0, 1, 0][(f / 40) % 4]
        g.saveGState()
        g.clip(to: CGRect(x: 0, y: 0, width: W, height: max(0, edge)))
        if let img = spritePixels(look, closed: blink > 0, lookPx: lookPx, worried: worriedTicks > 0).image() { drawImage(g, img, r) }
        g.restoreGState()
        let hand = min(1, peekRise * 3)
        if hand > 0.05 {
            let k = Skin.scale, geo = skin.geo
            let hy = (edge - r.minY) / k   // le bord, en pixels du sprite
            spriteBox(g, r, geo.peekColorL, CGFloat(geo.peekL) - 1.5, hy - 2.4 * hand, 2.5, 2.4 * hand)
            if waveTicks > 0 && peekRise > 0.5 {
                // Coucou ! Sa main droite s'agite au-dessus du bord
                let w: CGFloat = (f / 6) % 2 == 0 ? 0 : 1.5
                spriteBox(g, r, geo.peekColorR, CGFloat(geo.peekR) + w, hy - 8, 2, 8)
            } else {
                spriteBox(g, r, geo.peekColorR, CGFloat(geo.peekR) - 0.5, hy - 2.4 * hand, 2.5, 2.4 * hand)
            }
        }
        if alertTicks > 0 && peekRise > 0.85 && (f / 8) % 2 == 0 {
            px(g, C.alert, ox, oy, 11.3, skin.peekRow - 3.4, 1, 1.6); px(g, C.alert, ox, oy, 11.3, skin.peekRow - 1.4, 1, 0.7)
        }
    }

    // ---------- Choisir son skin ----------
    func setSkin(_ s: Skin) {
        comeDown()   // il lâche le plafond ou le mur : sa taille change
        skin = s
        cfg["skin"] = s.id
        statusItem?.button?.image = Pet.statusIcon(s)
        guard !hiding else { return }
        say(s.line, 3)
        if onFloor { setState(.cheer, 30) }
    }

    func skinMenu() -> NSMenu {
        let m = NSMenu()
        m.autoenablesItems = false
        for theme in Skin.themes {
            if !theme.isEmpty { m.addItem(.sectionHeader(title: theme)) }
            for s in Skin.all where s.theme == theme {
                let a = MenuAction { [weak self] in self?.setSkin(s) }
                let it = NSMenuItem(title: s.name, action: #selector(MenuAction.fire), keyEquivalent: "")
                it.target = a
                it.representedObject = a
                it.state = s.id == skin.id ? .on : .off
                it.image = Pet.skinIcon(s, size: 22)
                m.addItem(it)
            }
        }
        m.addItem(.separator())
        let a = MenuAction { [weak self] in
            guard let me = self else { return }
            me.setSkin(Skin.all.filter { $0.id != me.skin.id }.randomElement() ?? Skin.all[0])
        }
        let it = NSMenuItem(title: "Un skin au hasard", action: #selector(MenuAction.fire), keyEquivalent: "")
        it.target = a
        it.representedObject = a
        m.addItem(it)
        return m
    }

    // Une vignette du skin (menu des skins, barre des menus)
    static func skinIcon(_ s: Skin, size: CGFloat) -> NSImage {
        guard let look = s.look else { return statusIcon(s) }
        var a = Peep.Px()
        look.draw(&a, 0, false)
        var o = a.outlined()
        look.overlay?(&o, 0)
        let n = Peep.W
        let used = (0..<(n * n)).filter { o.a[$0] != 0 }
        let xs = used.map { $0 % n }, ys = used.map { $0 / n }
        let x0 = xs.min() ?? 0, x1 = (xs.max() ?? n - 1) + 1, y0 = ys.min() ?? 0, y1 = (ys.max() ?? n - 1) + 1
        let side = max(x1 - x0, y1 - y0)
        guard let full = o.image(),
              let crop = full.cropping(to: CGRect(x: x0, y: y0, width: x1 - x0, height: y1 - y0)) else { return NSImage() }
        let k = size / CGFloat(side)
        let w = CGFloat(x1 - x0) * k, h = CGFloat(y1 - y0) * k
        return NSImage(size: NSSize(width: size, height: size), flipped: false) { _ in
            guard let g = NSGraphicsContext.current?.cgContext else { return false }
            g.interpolationQuality = .high
            g.draw(crop, in: CGRect(x: (size - w) / 2, y: (size - h) / 2, width: w, height: h))
            return true
        }
    }

    // ---------- Aperçu (« PetitClaude --apercu-skins dossier ») ----------
    // Dessine chaque skin dans plusieurs poses, sur fond clair et sur fond sombre, sans l'afficher à l'écran.
    // Les traits gris marquent le haut de l'écran (plafond) et le bord d'où il dépasse.
    static func renderSkinSheets(to dir: URL) throws {
        let pet = Pet(apercu: ())
        let poses: [(String, (Pet) -> Void)] = [
            ("debout", { $0.st = .idle; $0.frame = 7 }),
            ("marche", { $0.st = .walk; $0.frame = 5 }),
            ("bras levés", { $0.st = .cheer; $0.frame = 20 }),
            ("assis", { $0.st = .sit; $0.frame = 40 }),
            ("plafond", { $0.st = .ceiling; $0.frame = 14 }),
            ("grimpe", { $0.st = .climb; $0.frame = 8 }),
            ("dort", { $0.st = .sleep; $0.frame = 30 }),
            ("code", { $0.st = .idle; $0.frame = 7; $0.activity = "code" }),
            ("danse", { $0.st = .dance; $0.frame = 8 }),
            ("danse 2", { $0.st = .dance; $0.frame = 40; $0.activity = "musique" }),
            ("dépasse", { p in p.st = .peek; p.frame = 50; p.stTicks = 300; p.peekRise = 1; p.y = 0
                p.peekBase = p.H - (p.top + p.skin.peekRow) * p.S }),
            ("coucou", { p in p.st = .peek; p.frame = 50; p.stTicks = 300; p.peekRise = 1; p.waveTicks = 50; p.y = 0
                p.peekBase = p.H - (p.top + p.skin.peekRow) * p.S }),
            ("guet", { p in p.st = .peek; p.frame = 50; p.peekRise = p.skin.lurkRise; p.y = 0
                p.peekBase = p.H - (p.top + p.skin.lurkRow) * p.S }),
            ("balle", { p in p.st = .fall; p.frame = 9; p.bouncing = true; p.vy = -16 }),
            ("étourdi", { p in p.st = .idle; p.frame = 9; p.dizzyTicks = 40 }),
        ]
        let scale: CGFloat = 4
        let cw = pet.W, ch = pet.H
        let width = Int(cw * CGFloat(poses.count) * scale), height = Int(ch * CGFloat(Skin.all.count) * scale)
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        for (bgName, bg) in [("clair", CGColor(gray: 1, alpha: 1)), ("sombre", CGColor(gray: 0.13, alpha: 1))] {
            guard let g = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0,
                                    space: CGColorSpace(name: CGColorSpace.sRGB)!,
                                    bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { continue }
            g.setFillColor(bg)
            g.fill(CGRect(x: 0, y: 0, width: width, height: height))
            g.scaleBy(x: scale, y: scale)
            let total = ch * CGFloat(Skin.all.count)
            for (r, s) in Skin.all.enumerated() {
                pet.skin = s
                for (c, pose) in poses.enumerated() {
                    pet.st = .idle; pet.stTicks = 0; pet.alertTicks = 0; pet.blink = 0; pet.peekRise = 0; pet.activity = nil
                    pet.waveTicks = 0; pet.bouncing = false; pet.vy = 0; pet.dizzyTicks = 0
                    pose.1(pet)
                    g.saveGState()
                    g.translateBy(x: cw * CGFloat(c), y: total - ch * CGFloat(r))
                    g.scaleBy(x: 1, y: -1)   // la vue du petit Claude compte de haut en bas
                    g.clip(to: CGRect(x: 0, y: 0, width: cw, height: ch))
                    pet.draw(g)
                    let mark: CGFloat? = pose.0 == "plafond" ? (pet.top + s.ceilingRow) * pet.S
                                       : pose.0 == "dépasse" || pose.0 == "coucou" ? (pet.top + s.peekRow) * pet.S
                                       : pose.0 == "guet" ? (pet.top + s.lurkRow) * pet.S : nil
                    if let m = mark {
                        g.setFillColor(CGColor(gray: 0.55, alpha: 1))
                        g.fill(CGRect(x: 0, y: m - 0.25, width: cw, height: 0.5))
                    }
                    g.restoreGState()
                }
            }
            guard let img = g.makeImage(),
                  let dest = CGImageDestinationCreateWithURL(dir.appendingPathComponent("skins-\(bgName).png") as CFURL,
                                                             "public.png" as CFString, 1, nil) else { continue }
            CGImageDestinationAddImage(dest, img, nil)
            CGImageDestinationFinalize(dest)
        }
        print("Aperçus dans \(dir.path) : une ligne par skin (\(Skin.all.map(\.name).joined(separator: ", "))), "
              + "une colonne par pose (\(poses.map(\.0).joined(separator: ", "))).")
    }
}

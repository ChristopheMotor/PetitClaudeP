// Les trois bulles de BD au-dessus du petit Claude : il parle, il réfléchit, il est énervé.
import AppKit

enum BubbleKind { case parle, pense, enerve }

@MainActor
final class Bubble: NSObject {
    let panel: NSPanel
    private let view: BubbleView
    private var life: Timer?
    private let onClick: (() -> Void)?
    var onClose: (() -> Void)?
    private(set) var closed = false

    init(text: String, hint: String?, seconds: Double, kind: BubbleKind, onClick: (() -> Void)?) {
        self.onClick = onClick
        view = BubbleView(text: text, hint: hint, kind: kind)
        panel = NSPanel(contentRect: NSRect(origin: .zero, size: view.frame.size),
                        styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        super.init()
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.contentView = view
        view.clicked = { [weak self] in self?.click() }
        life = Timer.scheduledTimer(timeInterval: max(1, seconds), target: self, selector: #selector(expire), userInfo: nil, repeats: false)
    }

    func show() { panel.orderFrontRegardless() }

    @objc private func expire() { close() }

    private func click() {
        let cb = onClick
        close()
        cb?()
    }

    func close() {
        guard !closed else { return }
        closed = true
        life?.invalidate()
        panel.orderOut(nil)
        onClose?()
    }

    // Se place au-dessus de sa tête (ou en dessous s'il n'y a pas la place)
    func follow(pet: NSRect, headTop: CGFloat, visible: Bool, screen: NSRect) {
        let size = panel.frame.size
        var bx = pet.midX - size.width / 2
        bx = clamp(bx, screen.minX, screen.maxX - size.width)
        var by = headTop + view.S
        if by + size.height > screen.maxY { by = max(screen.minY, pet.minY - size.height) }
        let tx = clamp(pet.midX - bx, view.body.minX + 3 * view.S, view.body.maxX - 3 * view.S)
        if abs(tx - view.tailX) > 0.5 { view.tailX = tx; view.needsDisplay = true }
        let o = NSPoint(x: round(bx), y: round(by))
        if panel.frame.origin != o { panel.setFrameOrigin(o) }
        // Visible seulement quand il est par terre
        let a: CGFloat = visible ? 1 : 0
        if panel.alphaValue != a { panel.alphaValue = a; panel.ignoresMouseEvents = !visible }
    }
}

@MainActor
final class BubbleView: NSView {
    let S: CGFloat = 4
    let text: String, hint: String?
    let kind: BubbleKind
    var tailX: CGFloat
    var clicked: (() -> Void)?
    let body: NSRect
    private let ow: CGFloat, pad: CGFloat, tail: CGFloat
    private let textAttr: [NSAttributedString.Key: Any], hintAttr: [NSAttributedString.Key: Any]
    private let textSize: NSSize, hintSize: NSSize

    static let ink = NSColor(srgbRed: 25/255, green: 24/255, blue: 28/255, alpha: 1)
    static let muted = NSColor(srgbRed: 105/255, green: 100/255, blue: 96/255, alpha: 1)
    static let white = NSColor(srgbRed: 1, green: 254/255, blue: 250/255, alpha: 1)
    static let angry = NSColor(srgbRed: 1, green: 232/255, blue: 120/255, alpha: 1)
    static let angryEdge = NSColor(srgbRed: 205/255, green: 40/255, blue: 35/255, alpha: 1)
    static let angryInk = NSColor(srgbRed: 150/255, green: 20/255, blue: 20/255, alpha: 1)

    init(text: String, hint: String?, kind: BubbleKind) {
        self.text = text; self.hint = hint; self.kind = kind
        // Police façon BD (Comic Sans est livrée avec macOS), en gras quand il est énervé
        let size: CGFloat = kind == .enerve ? 14 : 13.5
        let font = NSFont(name: kind == .enerve ? "ComicSansMS-Bold" : "ComicSansMS", size: size)
            ?? NSFont.systemFont(ofSize: size, weight: kind == .enerve ? .bold : .regular)
        let hfont = NSFontManager.shared.convert(NSFont(name: "ComicSansMS", size: 11) ?? .systemFont(ofSize: 11), toHaveTrait: .italicFontMask)
        let para = NSMutableParagraphStyle()
        para.alignment = .center
        para.lineBreakMode = .byWordWrapping
        textAttr = [.font: font, .foregroundColor: kind == .enerve ? BubbleView.angryInk : BubbleView.ink, .paragraphStyle: para]
        hintAttr = [.font: hfont, .foregroundColor: BubbleView.muted, .paragraphStyle: para]
        let maxW = 60 * S
        let tb = (text as NSString).boundingRect(with: NSSize(width: maxW, height: 2000), options: [.usesLineFragmentOrigin], attributes: textAttr)
        textSize = NSSize(width: ceil(tb.width), height: ceil(tb.height))
        if let h = hint {
            let hb = (h as NSString).boundingRect(with: NSSize(width: maxW, height: 200), options: [.usesLineFragmentOrigin], attributes: hintAttr)
            hintSize = NSSize(width: ceil(hb.width), height: ceil(hb.height))
        } else { hintSize = .zero }
        ow = max(2, S / 2)
        pad = 3 * S
        let marg: CGFloat = kind == .pense ? 2 * S + ow : kind == .enerve ? 3 * S : ow
        tail = kind == .pense ? 5 * S : 4 * S
        let bw = max(textSize.width, hintSize.width) + 2 * pad
        let bh = textSize.height + (hint == nil ? 0 : hintSize.height + S / 2) + 2 * pad
        body = NSRect(x: marg, y: marg, width: bw, height: bh)
        let w = bw + 2 * marg, h = bh + 2 * marg + tail
        tailX = w / 2
        super.init(frame: NSRect(x: 0, y: 0, width: w, height: h))
    }
    required init?(coder: NSCoder) { fatalError() }

    override var isFlipped: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func resetCursorRects() { addCursorRect(bounds, cursor: .pointingHand) }
    override func mouseDown(with event: NSEvent) {}
    override func mouseUp(with event: NSEvent) { clicked?() }

    private func circle(_ ctx: CGContext, _ c: NSColor, _ x: CGFloat, _ y: CGFloat, _ r: CGFloat) {
        ctx.setFillColor(c.cgColor)
        ctx.fillEllipse(in: CGRect(x: x - r, y: y - r, width: 2 * r, height: 2 * r))
    }

    private func poly(_ ctx: CGContext, _ c: NSColor, _ pts: [CGPoint]) {
        ctx.setFillColor(c.cgColor)
        ctx.beginPath()
        ctx.addLines(between: pts)
        ctx.closePath()
        ctx.fillPath()
    }

    // Bordure en dents de scie (bulle « énervé ») autour d'un rectangle
    private func spikes(_ r: NSRect, _ inner: CGFloat, _ outer: CGFloat) -> [CGPoint] {
        var pts = [CGPoint]()
        let step = 2.4 * S
        let corners = [CGPoint(x: r.minX, y: r.minY), CGPoint(x: r.maxX, y: r.minY), CGPoint(x: r.maxX, y: r.maxY), CGPoint(x: r.minX, y: r.maxY)]
        let normals = [CGPoint(x: 0, y: -1), CGPoint(x: 1, y: 0), CGPoint(x: 0, y: 1), CGPoint(x: -1, y: 0)]
        var tip = false
        for side in 0..<4 {
            let a = corners[side], b = corners[(side + 1) % 4], n = normals[side]
            let len = hypot(b.x - a.x, b.y - a.y)
            let count = max(2, Int(len / step))
            for i in 0..<count {
                let t = CGFloat(i) / CGFloat(count), off = tip ? outer : inner
                pts.append(CGPoint(x: a.x + (b.x - a.x) * t + n.x * off, y: a.y + (b.y - a.y) * t + n.y * off))
                tip.toggle()
            }
        }
        return pts
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let ctx = NSGraphicsContext.current?.cgContext else { return }
        let H = bounds.height
        let bottom = body.maxY
        switch kind {
        case .parle:
            // Bulle arrondie, queue pointue vers sa tête
            let rad = min(body.height / 2, 6 * S)
            let tailOut = [CGPoint(x: tailX - 2 * S, y: bottom - 2 * ow), CGPoint(x: tailX + S, y: bottom - 2 * ow), CGPoint(x: tailX - S, y: H - 1)]
            let tailIn = [CGPoint(x: tailX - 2 * S + ow + 1, y: bottom - 3 * ow), CGPoint(x: tailX + S - ow - 1, y: bottom - 3 * ow), CGPoint(x: tailX - S, y: H - 1 - 2 * ow)]
            BubbleView.ink.setFill()
            NSBezierPath(roundedRect: body, xRadius: rad, yRadius: rad).fill()
            poly(ctx, BubbleView.ink, tailOut)
            BubbleView.white.setFill()
            NSBezierPath(roundedRect: body.insetBy(dx: ow, dy: ow), xRadius: rad - ow, yRadius: rad - ow).fill()
            poly(ctx, BubbleView.white, tailIn)
        case .pense:
            // Nuage : des ronds tout autour, puis deux petites bulles vers sa tête
            let r = 1.7 * S, step = 2.3 * S
            var centers = [CGPoint]()
            var x0 = body.minX
            while x0 <= body.maxX { centers.append(CGPoint(x: x0, y: body.minY)); centers.append(CGPoint(x: x0, y: body.maxY)); x0 += step }
            var y0 = body.minY
            while y0 <= body.maxY { centers.append(CGPoint(x: body.minX, y: y0)); centers.append(CGPoint(x: body.maxX, y: y0)); y0 += step }
            let c1y = bottom + r + 1.4 * S, c2y = H - 0.8 * S
            for c in centers { circle(ctx, BubbleView.ink, c.x, c.y, r + ow) }
            ctx.setFillColor(BubbleView.ink.cgColor); ctx.fill(body)
            circle(ctx, BubbleView.ink, tailX, c1y, 1.1 * S + ow)
            circle(ctx, BubbleView.ink, tailX - 0.8 * S, c2y, 0.6 * S + ow)
            for c in centers { circle(ctx, BubbleView.white, c.x, c.y, r) }
            ctx.setFillColor(BubbleView.white.cgColor); ctx.fill(body)
            circle(ctx, BubbleView.white, tailX, c1y, 1.1 * S)
            circle(ctx, BubbleView.white, tailX - 0.8 * S, c2y, 0.6 * S)
        case .enerve:
            // Explosion rouge et jaune, avec un éclair vers sa tête
            let bolt = [CGPoint(x: tailX - 2 * S, y: bottom), CGPoint(x: tailX + S, y: bottom), CGPoint(x: tailX, y: bottom + 2 * S),
                        CGPoint(x: tailX + S, y: bottom + 2 * S), CGPoint(x: tailX - S, y: H - 1),
                        CGPoint(x: tailX - S / 2, y: bottom + 2.5 * S), CGPoint(x: tailX - 2 * S, y: bottom + 2.5 * S)]
            poly(ctx, BubbleView.angryEdge, spikes(body, 0.4 * S, 2.6 * S))
            poly(ctx, BubbleView.angryEdge, bolt)
            poly(ctx, BubbleView.angry, spikes(body, 0.4 * S - ow, 2.6 * S - 2 * ow))
            ctx.setFillColor(BubbleView.angry.cgColor); ctx.fill(body)
        }
        let tr = NSRect(x: body.minX + pad, y: body.minY + pad, width: body.width - 2 * pad, height: textSize.height)
        (text as NSString).draw(with: tr, options: [.usesLineFragmentOrigin], attributes: textAttr)
        if let h = hint {
            let hr = NSRect(x: body.minX + pad, y: tr.maxY + S / 2, width: body.width - 2 * pad, height: hintSize.height)
            (h as NSString).draw(with: hr, options: [.usesLineFragmentOrigin], attributes: hintAttr)
        }
    }
}

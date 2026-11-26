// La fenêtre de discussion avec tes amis (clic droit > Discuter avec mes amis…), comme chat.html sur Windows :
// les amis en haut, les bulles au milieu, les émotes et pierre-feuille-ciseaux, puis la case pour écrire.
import AppKit
import SwiftUI

struct ChatFriend: Identifiable {
    let id: String
    let name: String
    let icon: NSImage
    let online: Bool
    let direct: Bool
    let busy: Bool
    let emotes: Bool
    let pfc: Bool
    let score: String?
    let yourTurn: Bool       // il t'a défié : à toi de choisir
    let waiting: Bool        // tu as choisi : on attend le sien
}

struct ChatData {
    var friends: [ChatFriend] = []
    var lines: [ChatLine] = []
    var canVisit = false
}

@MainActor
final class ChatModel: ObservableObject {
    @Published var data = ChatData()
    @Published var current: String?
    @Published var draft = ""
    @Published var picking = false
    @Published var focusTick = 0
    var send: ((String, String, String?) -> Void)?   // action (mot, visite, emote, pfc), ami, texte
}

// La fenêtre (une seule, réutilisée)
@MainActor
final class ChatWindow: NSObject, NSWindowDelegate {
    let window: NSWindow
    let model = ChatModel()
    private var timer: Timer?
    private let refresh: () -> ChatData

    init(refresh: @escaping () -> ChatData, send: @escaping (String, String, String?) -> Void) {
        self.refresh = refresh
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 380, height: 540),
                          styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        super.init()
        window.title = "Discussion"
        window.isReleasedWhenClosed = false
        window.collectionBehavior = [.moveToActiveSpace, .fullScreenAuxiliary]   // elle s'ouvre là où tu es
        window.minSize = NSSize(width: 330, height: 420)
        window.delegate = self
        model.send = { [weak self] action, to, texte in
            send(action, to, texte)
            self?.reload()
        }
        window.contentView = NSHostingView(rootView: ChatView(model: model))
    }

    func reload() {
        model.data = refresh()
        if model.current == nil || !model.data.friends.contains(where: { $0.id == model.current }) {
            model.current = (model.data.friends.first { $0.online } ?? model.data.friends.first)?.id
        }
    }

    // Juste au-dessus du petit Claude
    func show(friend: String?, near pet: NSRect) {
        if let f = friend { model.current = f; model.picking = false }
        reload()
        if !window.isVisible {
            let scr = (NSScreen.screens.first { $0.frame.intersects(pet) } ?? NSScreen.main ?? NSScreen.screens[0]).visibleFrame
            let size = window.frame.size
            let x = min(max(scr.minX + 8, pet.midX - size.width / 2), scr.maxX - size.width - 8)
            let y = min(max(scr.minY + 8, pet.maxY + 6), scr.maxY - size.height - 8)
            window.setFrameOrigin(NSPoint(x: x, y: y))
        }
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
        model.focusTick += 1
        timer?.invalidate()
        // Qui est en ligne change sans prévenir : un coup d'œil toutes les 3 secondes, tant qu'elle est visible
        let t = Timer(timeInterval: 3, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                if let s = self, s.window.occlusionState.contains(.visible) { s.reload() }
            }
        }
        RunLoop.main.add(t, forMode: .common)
        timer = t
    }

    func windowWillClose(_ notification: Notification) {
        timer?.invalidate()
        timer = nil
        model.picking = false
    }
}

// ---------- Le contenu ----------
private struct ChatRow: Identifiable {
    let id: Int
    let texte: String
    let moi: Bool
    let day: String?         // un séparateur avant le premier message du jour
    let time: String
}

struct ChatView: View {
    @ObservedObject var model: ChatModel
    @FocusState private var typing: Bool

    private static let emotes = [("coucou", "👋", "Coucou"), ("coeur", "❤️", "Un cœur"), ("rire", "😂", "Fou rire"), ("danse", "💃", "Petite danse")]
    private static let choices = [("pierre", "✊"), ("feuille", "✋"), ("ciseaux", "✌️")]
    private static let iso: ISO8601DateFormatter = {
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return f
    }()
    private static let dayFormat: DateFormatter = {
        let f = DateFormatter()
        f.locale = Locale(identifier: "fr_FR")
        f.dateFormat = "EEEE d MMMM"
        return f
    }()
    private static let timeFormat: DateFormatter = {
        let f = DateFormatter()
        f.dateFormat = "HH:mm"
        return f
    }()

    private var friend: ChatFriend? { model.data.friends.first { $0.id == model.current } }

    private var rows: [ChatRow] {
        var out: [ChatRow] = []
        var lastDay = ""
        for (i, l) in model.data.lines.enumerated() where l.ami == model.current {
            let d = ChatView.iso.date(from: l.heure) ?? VisitBox.parse(l.heure) ?? Date()
            let day = ChatView.dayFormat.string(from: d)
            out.append(ChatRow(id: i, texte: l.texte, moi: l.moi, day: day == lastDay ? nil : day, time: ChatView.timeFormat.string(from: d)))
            lastDay = day
        }
        return out
    }

    private var stateText: String {
        guard let f = friend else { return "" }
        let s = !f.online ? "absent : il le lira en revenant" : f.busy ? "occupé : il le lira plus tard" : f.direct ? "en ligne · instantané" : "en ligne"
        return s + (f.score.map { " · ✊ " + $0 } ?? "")
    }

    var body: some View {
        VStack(spacing: 0) {
            if model.data.friends.count > 1 { pills }
            header
            Divider()
            messages
            if friend != nil {
                tools
                pfcRow
            }
            input
        }
        .frame(minWidth: 330, minHeight: 420)
        .background(Color(nsColor: .windowBackgroundColor))
        .onAppear { typing = true }
        .onChange(of: model.focusTick) { typing = true }
        .onChange(of: model.current) { model.picking = false }
    }

    // Les amis : un seul ? pas besoin de choisir
    private var pills: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            HStack(spacing: 8) {
                ForEach(model.data.friends) { f in
                    let on = f.id == model.current
                    Button {
                        model.current = f.id
                        typing = true
                    } label: {
                        HStack(spacing: 6) {
                            Image(nsImage: f.icon).interpolation(.none)
                            Text(f.name).lineLimit(1)
                            Circle().fill(f.online ? Color.green : Color.primary.opacity(0.18)).frame(width: 7, height: 7)
                        }
                        .padding(.leading, 4).padding(.trailing, 10).padding(.vertical, 4)
                        .background(Capsule().fill(Color.card))
                        .overlay(Capsule().strokeBorder(on ? Color.claude : Color.primary.opacity(0.12), lineWidth: on ? 1.5 : 1))
                    }
                    .buttonStyle(.plain)
                }
            }
            .padding(.horizontal, 14).padding(.vertical, 10)
        }
    }

    private var header: some View {
        HStack(spacing: 10) {
            if let f = friend { Image(nsImage: f.icon).interpolation(.none) }
            VStack(alignment: .leading, spacing: 1) {
                Text(friend.map { "Le petit Claude de \($0.name)" } ?? "Discussion").font(.headline).lineLimit(1)
                if !stateText.isEmpty { Text(stateText).font(.caption).foregroundStyle(.secondary).lineLimit(1) }
            }
            Spacer()
            Button("Visite") { act("visite") }
                .disabled(friend == nil || friend?.online != true || !model.data.canVisit)
                .help("Ton petit Claude va le voir")
        }
        .padding(.horizontal, 16).padding(.vertical, 10)
    }

    private var messages: some View {
        ScrollViewReader { proxy in
            ScrollView {
                LazyVStack(spacing: 6) {
                    if model.data.friends.isEmpty {
                        Text("Pas encore d'ami ici. Il faut que ton ami ait la même version.")
                            .foregroundStyle(.secondary).multilineTextAlignment(.center).padding(.top, 80).padding(.horizontal, 20)
                    } else if rows.isEmpty, let f = friend {
                        Text("Dis bonjour au petit Claude de \(f.name) !").foregroundStyle(.secondary).padding(.top, 80)
                    }
                    ForEach(rows) { r in
                        if let d = r.day { Text(d).font(.caption).foregroundStyle(.secondary).padding(.top, 8).padding(.bottom, 2) }
                        HStack {
                            if r.moi { Spacer(minLength: 56) }
                            Text(r.texte)
                                .textSelection(.enabled)
                                .padding(.horizontal, 12).padding(.vertical, 8)
                                .foregroundStyle(r.moi ? Color.white : Color.primary)
                                .background(UnevenRoundedRectangle(topLeadingRadius: 16, bottomLeadingRadius: r.moi ? 16 : 4,
                                                                   bottomTrailingRadius: r.moi ? 4 : 16, topTrailingRadius: 16)
                                    .fill(r.moi ? Color.claude : Color(nsColor: .controlBackgroundColor))
                                    .shadow(color: .black.opacity(0.06), radius: 3, y: 1))
                                .help(r.time)
                            if !r.moi { Spacer(minLength: 56) }
                        }
                    }
                    Color.clear.frame(height: 1).id("fin")
                }
                .padding(.horizontal, 14).padding(.vertical, 12)
            }
            .onAppear { proxy.scrollTo("fin") }
            .onChange(of: rows.count) { proxy.scrollTo("fin") }
            .onChange(of: model.current) { proxy.scrollTo("fin") }
        }
    }

    // Les émotes et le jeu (grisés si son petit Claude ne les connaît pas encore)
    private var tools: some View {
        let f = friend
        return HStack(spacing: 6) {
            ForEach(ChatView.emotes, id: \.0) { e in
                Button(e.1) { act("emote", e.0) }
                    .font(.system(size: 16))
                    .buttonStyle(.bordered).buttonBorderShape(.capsule)
                    .disabled(f?.emotes != true)
                    .help(f?.emotes == true ? e.2 : "Son petit Claude doit être mis à jour")
            }
            Spacer()
            Button("✊✋✌️ Jouer") { model.picking = true }
                .buttonStyle(.bordered).buttonBorderShape(.capsule)
                .disabled(f?.pfc != true)
                .help(f?.pfc == true ? "Pierre-feuille-ciseaux" : "Son petit Claude doit être mis à jour")
        }
        .padding(.horizontal, 12).padding(.top, 8)
    }

    @ViewBuilder private var pfcRow: some View {
        if let f = friend, model.picking || f.yourTurn {
            HStack(spacing: 8) {
                Text(f.yourTurn ? "À toi :" : "Choisis :").foregroundStyle(.secondary)
                ForEach(ChatView.choices, id: \.0) { c in
                    Button(c.1) {
                        model.picking = false
                        act("pfc", c.0)
                    }
                    .font(.system(size: 22))
                    .buttonStyle(.bordered)
                    .help(c.0)
                }
            }
            .padding(.top, 8)
        } else if friend?.waiting == true {
            Text("En attente de son choix…").font(.callout).foregroundStyle(.secondary).padding(.top, 8)
        }
    }

    private var input: some View {
        HStack(spacing: 8) {
            TextField("Écris un message…", text: $model.draft)
                .textFieldStyle(.plain)
                .focused($typing)
                .onSubmit(sendText)
                .padding(.horizontal, 14).padding(.vertical, 8)
                .background(Capsule().fill(Color(nsColor: .textBackgroundColor)))
                .overlay(Capsule().strokeBorder(typing ? Color.claude : Color.primary.opacity(0.15)))
            Button("Envoyer", action: sendText)
                .buttonStyle(.borderedProminent).tint(Color.claude)
                .disabled(friend == nil || model.draft.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
        }
        .padding(12)
        .onChange(of: model.draft) { if model.draft.count > 300 { model.draft = String(model.draft.prefix(300)) } }
    }

    private func sendText() {
        let t = model.draft.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !t.isEmpty, let id = model.current else { return }
        model.draft = ""
        model.send?("mot", id, t)
        typing = true
    }

    private func act(_ action: String, _ texte: String? = nil) {
        guard let id = model.current else { return }
        model.send?(action, id, texte)
    }
}

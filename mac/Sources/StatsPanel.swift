// Le panneau de ses statistiques (clic droit > Ses stats > Ouvrir le panneau) : ta journée, tes 7 derniers jours
// et tout depuis le début, avec tes records. Il se met à jour toutes les 2 secondes tant qu'il est ouvert.
import AppKit
import SwiftUI
import Charts

struct StatsDay: Identifiable {
    let id: String          // 2026-11-17
    let short: String       // lun. 17
    let long: String        // lundi 17 novembre
    let v: [String: Double]
    let isToday: Bool
}

struct StatsRecord: Identifiable {
    let id: String
    let label: String
    let value: String
    let day: String
}

struct StatsData {
    var dateLabel = ""
    var name = ""
    var together = 1
    var firstDay = ""
    var countingSince = ""   // le premier jour de ses stats
    var streak = 0
    var linked = false
    var vps: String?          // le VPS branché
    var today: [String: Double] = [:]
    var yesterday: [String: Double] = [:]
    var week: [StatsDay] = []
    var totals: [String: Double] = [:]
    var records: [StatsRecord] = []
    var projects: [String] = []
}

@MainActor
final class StatsModel: ObservableObject {
    @Published var data = StatsData()
    @Published var icon = NSImage()
}

// La fenêtre (une seule, réutilisée)
@MainActor
final class StatsWindow: NSObject, NSWindowDelegate {
    let window: NSWindow
    let model = StatsModel()
    private var timer: Timer?
    private let refresh: () -> StatsData

    init(refresh: @escaping () -> StatsData) {
        self.refresh = refresh
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 560, height: 700),
                          styleMask: [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
        super.init()
        window.title = "Statistiques du petit Claude"
        window.isReleasedWhenClosed = false
        window.collectionBehavior = [.moveToActiveSpace, .fullScreenAuxiliary]   // il s'ouvre là où tu es
        window.delegate = self
        model.data = refresh()
        window.contentView = NSHostingView(rootView: StatsView(model: model))
        window.center()
    }

    func show(icon: NSImage) {
        model.icon = icon
        model.data = refresh()
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
        timer?.invalidate()
        let t = Timer(timeInterval: 2, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                // Seulement s'il est visible (pas caché derrière une autre fenêtre ni réduit)
                if let s = self, s.window.occlusionState.contains(.visible) { s.model.data = s.refresh() }
            }
        }
        RunLoop.main.add(t, forMode: .common)
        timer = t
    }

    func windowWillClose(_ notification: Notification) {
        timer?.invalidate()
        timer = nil
    }
}

// ---------- Les couleurs ----------
extension Color {
    static func dyn(_ light: NSColor, _ dark: NSColor) -> Color {
        Color(nsColor: NSColor(name: nil) { $0.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua ? dark : light })
    }
    static func rgb(_ r: Double, _ g: Double, _ b: Double) -> NSColor {
        NSColor(srgbRed: r / 255, green: g / 255, blue: b / 255, alpha: 1)
    }
    // L'orange du petit Claude
    static let claude = dyn(rgb(217, 119, 87), rgb(226, 138, 108))
    // Les couleurs de ses petits écrans : lecture, modification, terminal, web
    static let toolRead = dyn(rgb(62, 132, 204), rgb(110, 170, 225))
    static let toolEdit = claude
    static let toolTerm = dyn(rgb(40, 160, 80), rgb(90, 220, 120))
    static let toolWeb = dyn(rgb(130, 80, 200), rgb(160, 110, 220))
    static let card = Color.primary.opacity(0.05)
}

// ---------- Les petites briques ----------
struct Tile: View {
    let label: String
    let value: String
    var sub: String? = nil
    var body: some View {
        VStack(alignment: .leading, spacing: 3) {
            Text(label).font(.caption).foregroundStyle(.secondary).lineLimit(1).minimumScaleFactor(0.8)
            Text(value).font(.system(size: 21, weight: .semibold, design: .rounded)).monospacedDigit()
                .lineLimit(1).minimumScaleFactor(0.6)
            Text(sub ?? " ").font(.caption2).foregroundStyle(.secondary).lineLimit(1).minimumScaleFactor(0.8)
        }
        .padding(10)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(RoundedRectangle(cornerRadius: 10, style: .continuous).fill(Color.card))
    }
}

struct Row: View {
    let label: String
    let value: String
    var body: some View {
        HStack(alignment: .firstTextBaseline) {
            Text(label)
            Spacer(minLength: 12)
            Text(value).monospacedDigit().foregroundStyle(.secondary).multilineTextAlignment(.trailing)
        }
        .font(.callout)
    }
}

struct Card<Content: View>: View {
    let title: String
    @ViewBuilder let content: Content
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(title).font(.headline)
            VStack(alignment: .leading, spacing: 7) { content }
                .padding(12)
                .frame(maxWidth: .infinity, alignment: .leading)
                .background(RoundedRectangle(cornerRadius: 10, style: .continuous).fill(Color.card))
        }
    }
}

struct ToolCount: View {
    let color: Color
    let label: String
    let n: Double
    var body: some View {
        HStack(spacing: 5) {
            Circle().fill(color).frame(width: 8, height: 8)
            Text(label).foregroundStyle(.secondary)
            Text(Stats.num(n)).monospacedDigit()
        }
        .font(.callout)
    }
}

// ---------- Le panneau ----------
struct StatsView: View {
    @ObservedObject var model: StatsModel
    @State private var tab: Int
    @State private var picked: String?
    private let preview: Bool   // « --apercu-stats » : tout le contenu, sans défilement

    init(model: StatsModel, tab: Int = 0, preview: Bool = false) {
        self.model = model
        _tab = State(initialValue: tab)
        self.preview = preview
    }

    private var d: StatsData { model.data }
    private func v(_ k: String) -> Double { d.today[k] ?? 0 }

    static let activityNames: [String: String] = [
        "code": "Code", "claude": "Claude", "discussion": "Discussions", "musique": "Musique", "film": "Vidéos",
        "bureau": "Documents", "jeu": "Jeux", "mail": "Mails", "autre": "Autres applis"]

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            header.padding(.horizontal, 20).padding(.top, 18).padding(.bottom, 14)
            Picker("", selection: $tab) {
                Text("Aujourd'hui").tag(0)
                Text("7 derniers jours").tag(1)
                Text("Depuis le début").tag(2)
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .padding(.horizontal, 20)
            .padding(.bottom, 14)
            Divider()
            if preview { content } else { ScrollView { content } }
        }
        .frame(width: 560, height: preview ? nil : 700)
    }

    private var content: some View {
        VStack(alignment: .leading, spacing: 20) {
            switch tab {
            case 0: todayTab
            case 1: weekTab
            default: allTab
            }
        }
        .padding(20)
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private var header: some View {
        HStack(spacing: 14) {
            Image(nsImage: model.icon).interpolation(.none).resizable().scaledToFit().frame(width: 46, height: 46)
            VStack(alignment: .leading, spacing: 3) {
                Text(d.name.isEmpty ? "Tes stats" : "Les stats de \(d.name)").font(.title2.weight(.semibold))
                Text("\(d.dateLabel) · ensemble depuis \(d.together) jour\(d.together > 1 ? "s" : "")")
                    .foregroundStyle(.secondary)
            }
            Spacer()
            if d.streak >= 2 {
                HStack(spacing: 6) {
                    Image(systemName: "flame.fill").foregroundStyle(Color.claude)
                    VStack(alignment: .leading, spacing: 0) {
                        Text("\(d.streak) jours").font(.headline).monospacedDigit()
                        Text("d'affilée").font(.caption).foregroundStyle(.secondary)
                    }
                }
            }
        }
    }

    // Messages, réponses et réflexion : en local, ou sur le VPS
    private func split(_ x: [String: Double], vps: Bool) -> String {
        func part(_ k: String) -> Double { vps ? x[k + "_vps"] ?? 0 : max(0, (x[k] ?? 0) - (x[k + "_vps"] ?? 0)) }
        let r = part("reflexion")
        return "\(Stats.plural(part("messages"), "message", "messages")) · \(Stats.plural(part("reponses"), "réponse", "réponses"))"
            + (r >= 60 ? " · \(Stats.dur(r))" : "")
    }

    // ---------- Aujourd'hui ----------
    private func vsYesterday(_ k: String, dur: Bool = false) -> String? {
        guard let y = d.yesterday[k], y > 0 else { return nil }
        return "hier : " + (dur ? Stats.dur(y) : Stats.num(y))
    }

    @ViewBuilder private var todayTab: some View {
        HStack(spacing: 10) {
            Tile(label: "Devant l'écran", value: Stats.dur(v("ecran")),
                 sub: d.today["arrivee"].flatMap { $0 >= 0 ? "depuis \(Stats.clock($0))" : nil } ?? vsYesterday("ecran", dur: true))
            Tile(label: "Messages à Claude", value: Stats.num(v("messages")),
                 sub: v("messages_vps") > 0 ? "dont \(Stats.num(v("messages_vps"))) sur le VPS" : vsYesterday("messages"))
            Tile(label: "Réponses de Claude", value: Stats.num(v("reponses")),
                 sub: v("reflexion") >= 1 ? "\(Stats.dur(v("reflexion"))) de réflexion" : vsYesterday("reponses"))
            Tile(label: "Verres d'eau", value: Stats.num(v("eau")), sub: vsYesterday("eau"))
        }

        activityChart

        Card(title: "Claude Code") {
            if !d.linked && v("reponses") == 0 {
                Text("Branche-le sur Claude Code (clic droit) pour qu'il compte les réponses et les outils de Claude.")
                    .font(.callout).foregroundStyle(.secondary)
            }
            Row(label: "Réponses", value: Stats.num(v("reponses")))
            if d.vps != nil || v("messages_vps") + v("reponses_vps") > 0 {
                Row(label: "En local", value: split(d.today, vps: false))
                Row(label: "Sur le VPS" + (d.vps.map { " (\($0))" } ?? ""), value: split(d.today, vps: true))
            }
            Row(label: "Temps de réflexion", value: Stats.dur(v("reflexion"))
                + (v("reponses") > 0 && v("reflexion") > 0 ? " (en moyenne \(Stats.dur(v("reflexion") / v("reponses"))))" : ""))
            Row(label: "Plus longue réflexion", value: Stats.dur(v("reflexionMax")))
            HStack(spacing: 14) {
                ToolCount(color: .toolRead, label: "Lecture", n: v("lecture"))
                ToolCount(color: .toolEdit, label: "Modifs", n: v("modif"))
                ToolCount(color: .toolTerm, label: "Terminal", n: v("terminal"))
                ToolCount(color: .toolWeb, label: "Web", n: v("web"))
            }
            .padding(.vertical, 2)
            Row(label: "Commandes échouées", value: Stats.num(v("echecs")))
            Row(label: "Demandes d'accord", value: Stats.num(v("accords")))
            if v("coucous") > 0 { Row(label: "Coucous depuis sa cachette", value: Stats.num(v("coucous"))) }
            if !d.projects.isEmpty { Row(label: "Projets", value: d.projects.prefix(4).joined(separator: ", ")) }
        }

        Card(title: "Toi et lui") {
            Grid(alignment: .leading, horizontalSpacing: 24, verticalSpacing: 7) {
                GridRow { Row(label: "Pauses", value: Stats.num(v("pauses"))); Row(label: "Rappels suivis", value: Stats.num(v("rappels"))) }
                GridRow { Row(label: "Lancers", value: Stats.num(v("lancers"))); Row(label: "Bouderies", value: Stats.num(v("bouderies"))) }
                GridRow { Row(label: "Clics sur lui", value: Stats.num(v("clics"))); Row(label: "Siestes", value: Stats.num(v("siestes"))) }
                GridRow { Row(label: "Fenêtres visitées", value: Stats.num(v("fenetres"))); Row(label: "Escalades", value: Stats.num(v("escalades"))) }
                GridRow { Row(label: "Distance marchée", value: Stats.distance(v("trajetMM"))); Row(label: "Rebonds", value: Stats.num(v("rebonds"))) }
                GridRow { Row(label: "Titres écoutés", value: Stats.num(v("titres"))); Row(label: "Temps de danse", value: Stats.dur(v("danse"))) }
            }
        }
    }

    // Ton temps par activité : barres classées, une seule couleur
    private struct Slice: Identifiable { let id: String; let name: String; let seconds: Double }

    private var slices: [Slice] {
        var out = Stats.activities.compactMap { c -> Slice? in
            let s = v("a_" + c)
            return s >= 60 ? Slice(id: c, name: StatsView.activityNames[c] ?? c, seconds: s) : nil
        }
        let other = v("ecran") - Stats.activities.reduce(0) { $0 + v("a_" + $1) }
        if other >= 60 { out.append(Slice(id: "autre", name: StatsView.activityNames["autre"]!, seconds: other)) }
        return out.sorted { $0.seconds > $1.seconds }
    }

    @ViewBuilder private var activityChart: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("Ton temps aujourd'hui").font(.headline)
            let s = slices
            if s.isEmpty {
                Text("Rien pour l'instant : il compte dès que tu utilises une appli.")
                    .font(.callout).foregroundStyle(.secondary)
            } else {
                let top = max(1, s.first?.seconds ?? 1)
                VStack(alignment: .leading, spacing: 8) {
                    ForEach(s) { sl in
                        HStack(spacing: 10) {
                            Text(sl.name).font(.callout).frame(width: 104, alignment: .leading)
                            GeometryReader { g in
                                RoundedRectangle(cornerRadius: 4, style: .continuous)
                                    .fill(Color.claude)
                                    .frame(width: max(4, g.size.width * sl.seconds / top), height: 12)
                                    .frame(maxHeight: .infinity, alignment: .center)
                            }
                            .frame(height: 16)
                            Text(Stats.dur(sl.seconds)).font(.callout).monospacedDigit().foregroundStyle(.secondary)
                                .frame(width: 60, alignment: .trailing)
                        }
                    }
                }
                .padding(12)
                .background(RoundedRectangle(cornerRadius: 10, style: .continuous).fill(Color.card))
            }
        }
    }

    // ---------- 7 derniers jours ----------
    private var selectedDay: StatsDay? {
        d.week.first { $0.short == picked } ?? d.week.last
    }

    private func dayChart(_ title: String, key: String, hours: Bool) -> some View {
        let sel = selectedDay?.short
        return VStack(alignment: .leading, spacing: 8) {
            Text(title).font(.headline)
            Chart(d.week) { day in
                let raw = day.v[key] ?? 0
                BarMark(x: .value("Jour", day.short), y: .value(title, hours ? raw / 3600 : raw), width: .ratio(0.55))
                    .foregroundStyle(Color.claude.opacity(day.short == sel ? 1 : 0.45))
                    .cornerRadius(4)
                    .annotation(position: .top, spacing: 3) {
                        if day.short == sel && raw > 0 {
                            Text(hours ? Stats.dur(raw) : Stats.num(raw)).font(.caption).monospacedDigit()
                        }
                    }
            }
            .chartXSelection(value: $picked)
            .chartYAxis {
                AxisMarks(position: .leading) { value in
                    AxisGridLine().foregroundStyle(Color.primary.opacity(0.08))
                    AxisValueLabel {
                        if let n = value.as(Double.self) { Text(hours ? "\(Int(n)) h" : Stats.num(n)).font(.caption) }
                    }
                }
            }
            .chartXAxis {
                AxisMarks { _ in AxisValueLabel().font(.caption) }
            }
            .frame(height: 150)
        }
    }

    @ViewBuilder private var weekTab: some View {
        Text("Passe la souris sur un jour pour voir son détail.").font(.callout).foregroundStyle(.secondary)
        dayChart("Temps devant l'écran", key: "ecran", hours: true)

        if let day = selectedDay {
            Card(title: day.isToday ? "Aujourd'hui, \(day.long)" : day.long.prefix(1).uppercased() + day.long.dropFirst()) {
                let x = day.v
                Row(label: "Devant l'écran", value: Stats.dur(x["ecran"] ?? 0))
                let acts = Stats.activities.compactMap { c in (x["a_" + c] ?? 0) >= 60 ? (c, x["a_" + c]!) : nil }
                    .sorted { $0.1 > $1.1 }.prefix(3)
                if !acts.isEmpty {
                    Row(label: "Surtout", value: acts.map { "\(StatsView.activityNames[$0.0] ?? $0.0) \(Stats.dur($0.1))" }.joined(separator: " · "))
                }
                Row(label: "Messages à Claude", value: Stats.num(x["messages"] ?? 0)
                    + ((x["messages_vps"] ?? 0) > 0 ? " (dont \(Stats.num(x["messages_vps"]!)) sur le VPS)" : ""))
                Row(label: "Réponses de Claude", value: Stats.num(x["reponses"] ?? 0)
                    + ((x["reflexion"] ?? 0) >= 60 ? " (\(Stats.dur(x["reflexion"]!)) de réflexion)" : ""))
                Row(label: "Verres d'eau", value: Stats.num(x["eau"] ?? 0))
                if let a = x["arrivee"], a >= 0 { Row(label: "Arrivé à", value: Stats.clock(a)) }
            }
        }

        dayChart("Messages à Claude", key: "messages", hours: false)

        let present = d.week.filter { ($0.v["ecran"] ?? 0) >= 300 }
        if !present.isEmpty {
            let n = Double(present.count)
            let avg = { (k: String) in present.reduce(0) { $0 + ($1.v[k] ?? 0) } / n }
            Card(title: "En moyenne, les jours où tu étais là (\(present.count))") {
                Row(label: "Devant l'écran", value: Stats.dur(avg("ecran")))
                Row(label: "Code", value: Stats.dur(avg("a_code")))
                Row(label: "Messages à Claude", value: Stats.num(avg("messages")))
                Row(label: "Verres d'eau", value: String(format: "%.1f", avg("eau")).replacingOccurrences(of: ".", with: ","))
            }
        }
    }

    // ---------- Depuis le début ----------
    private func t(_ k: String) -> Double { d.totals[k] ?? 0 }

    @ViewBuilder private var allTab: some View {
        Grid(horizontalSpacing: 10, verticalSpacing: 10) {
            GridRow {
                Tile(label: "Jours ensemble", value: Stats.num(Double(d.together)), sub: "depuis le \(Stats.shortDate(d.firstDay))")
                Tile(label: "Messages à Claude", value: Stats.num(t("messages")))
                Tile(label: "Réponses de Claude", value: Stats.num(t("reponses")))
                Tile(label: "Claude a réfléchi", value: Stats.dur(t("reflexion")))
            }
            GridRow {
                Tile(label: "Devant l'écran", value: Stats.dur(t("ecran")))
                Tile(label: "Dont code", value: Stats.dur(t("a_code")))
                Tile(label: "Verres d'eau", value: Stats.num(t("eau")))
                Tile(label: "Il a marché", value: Stats.distance(t("trajetMM")))
            }
        }

        Card(title: "Tes records") {
            if d.records.isEmpty {
                Text("Pas encore de record : reviens demain !").font(.callout).foregroundStyle(.secondary)
            }
            ForEach(d.records) { r in
                HStack(alignment: .firstTextBaseline) {
                    Text(r.label)
                    Spacer(minLength: 12)
                    Text(r.value).monospacedDigit().fontWeight(.semibold)
                    Text(r.day).foregroundStyle(.secondary).frame(width: 64, alignment: .trailing)
                }
                .font(.callout)
            }
        }

        Card(title: "Claude Code, depuis le début") {
            HStack(spacing: 14) {
                ToolCount(color: .toolRead, label: "Lecture", n: t("lecture"))
                ToolCount(color: .toolEdit, label: "Modifs", n: t("modif"))
                ToolCount(color: .toolTerm, label: "Terminal", n: t("terminal"))
                ToolCount(color: .toolWeb, label: "Web", n: t("web"))
            }
            if d.vps != nil || t("messages_vps") + t("reponses_vps") > 0 {
                Row(label: "En local", value: split(d.totals, vps: false))
                Row(label: "Sur le VPS" + (d.vps.map { " (\($0))" } ?? ""), value: split(d.totals, vps: true))
            }
            Row(label: "Commandes échouées", value: Stats.num(t("echecs")))
            Row(label: "Demandes d'accord", value: Stats.num(t("accords")))
        }

        Card(title: "Lui, depuis le début") {
            Grid(alignment: .leading, horizontalSpacing: 24, verticalSpacing: 7) {
                GridRow { Row(label: "Lancers", value: Stats.num(t("lancers"))); Row(label: "Bouderies", value: Stats.num(t("bouderies"))) }
                GridRow { Row(label: "Clics sur lui", value: Stats.num(t("clics"))); Row(label: "Siestes", value: Stats.num(t("siestes"))) }
                GridRow { Row(label: "Fenêtres visitées", value: Stats.num(t("fenetres"))); Row(label: "Escalades", value: Stats.num(t("escalades"))) }
                GridRow { Row(label: "Rappels suivis", value: Stats.num(t("rappels"))); Row(label: "Rebonds", value: Stats.num(t("rebonds"))) }
                GridRow { Row(label: "Titres écoutés", value: Stats.num(t("titres"))); Row(label: "Temps de danse", value: Stats.dur(t("danse"))) }
            }
        }

        Text("Il compte tout ça depuis le \(Stats.shortDate(d.countingSince)). Ses stats restent sur ton Mac.")
            .font(.caption).foregroundStyle(.secondary)
    }
}

// ---------- Ce que le panneau affiche ----------
extension Pet {
    static let recordLabels: [(key: String, label: String)] = [
        ("messages", "Le plus de messages à Claude"), ("reponses", "Le plus de réponses de Claude"),
        ("reflexionMax", "La plus longue réflexion de Claude"), ("ecran", "Le plus de temps devant l'écran"),
        ("a_code", "Le plus de code"), ("eau", "Le plus de verres d'eau"), ("lancers", "Le plus de lancers"),
        ("trajetMM", "La plus longue balade")]

    func statsData() -> StatsData { Pet.statsData(stats, name: buddy.name, projects: buddy.projects) }

    static func statsData(_ s: Stats, name: String, projects: [String]) -> StatsData {
        var out = StatsData()
        let fr = Locale(identifier: "fr_FR")
        let long = DateFormatter(); long.locale = fr; long.dateFormat = "EEEE d MMMM"
        let short = DateFormatter(); short.locale = fr; short.dateFormat = "EEE d"
        out.dateLabel = Stats.date(s.day).map { long.string(from: $0) } ?? s.day
        out.name = name
        out.together = s.daysTogether
        out.firstDay = s.firstDay
        out.countingSince = s.history.keys.min() ?? s.day
        out.streak = s.streak
        out.linked = ClaudeLink.isInstalled
        out.vps = Settings.shared["vps"]
        out.today = s.today
        out.yesterday = s.yesterday
        out.week = s.lastDays(7).map { day, values in
            let date = Stats.date(day) ?? Date()
            return StatsDay(id: day, short: short.string(from: date), long: long.string(from: date), v: values, isToday: day == s.day)
        }
        out.totals = s.totals
        out.records = Pet.recordLabels.compactMap { k, label in
            guard let r = s.records[k], r.value > 0 else { return nil }
            let value: String
            switch k {
            case "ecran", "a_code", "reflexionMax": value = Stats.dur(r.value)
            case "trajetMM": value = Stats.distance(r.value)
            default: value = Stats.num(r.value)
            }
            return StatsRecord(id: k, label: label, value: value, day: r.day == s.day ? "aujourd'hui" : Stats.shortDate(r.day))
        }
        out.projects = projects
        return out
    }

    func showStatsPanel() {
        stats.save()
        if statsWindow == nil { statsWindow = StatsWindow { [weak self] in self?.statsData() ?? StatsData() } }
        statsWindow?.show(icon: Pet.skinIcon(skin, size: 46))
    }

    // « PetitClaude --apercu-stats dossier » : les trois onglets du panneau en images, en clair et en sombre (lecture seule)
    static func renderStatsSheets(to dir: URL) throws {
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        let buddy = Companion()
        let model = StatsModel()
        model.data = statsData(Stats(readOnly: true), name: buddy.name, projects: buddy.projects)
        model.icon = skinIcon(Skin.named(Settings.shared["skin"]), size: 46)
        for (dark, mode) in [(false, "clair"), (true, "sombre")] {
            NSApp.appearance = NSAppearance(named: dark ? .darkAqua : .aqua)
            for (tab, name) in [(0, "aujourdhui"), (1, "semaine"), (2, "debut")] {
                let view = StatsView(model: model, tab: tab, preview: true)
                    .background(Color(nsColor: .windowBackgroundColor))
                    .environment(\.colorScheme, dark ? .dark : .light)
                let r = ImageRenderer(content: view)
                r.scale = 2
                guard let cg = r.cgImage, let png = NSBitmapImageRep(cgImage: cg).representation(using: .png, properties: [:]) else { continue }
                try png.write(to: dir.appendingPathComponent("stats-\(name)-\(mode).png"))
            }
        }
    }
}

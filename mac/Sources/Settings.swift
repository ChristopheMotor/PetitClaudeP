// Réglages, journal d'erreurs et petits bips 8-bit.
import AppKit

enum Paths {
    // Toutes ses données : ~/Library/Application Support/PetitClaude
    static let dir: URL = {
        let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        let d = base.appendingPathComponent("PetitClaude", isDirectory: true)
        try? FileManager.default.createDirectory(at: d, withIntermediateDirectories: true)
        return d
    }()
    static let settings = dir.appendingPathComponent("reglages.json")
    static let errors = dir.appendingPathComponent("erreurs.log")
}

enum Log {
    static func error(_ msg: String) {
        let line = "\(Date()) \(msg)\n"
        if let h = try? FileHandle(forWritingTo: Paths.errors) {
            h.seekToEndOfFile()
            h.write(line.data(using: .utf8)!)
            try? h.close()
        } else {
            try? line.write(to: Paths.errors, atomically: true, encoding: .utf8)
        }
    }
}

// Réglages simples : un dictionnaire texte → texte, comme la version Windows
@MainActor
final class Settings {
    static let shared = Settings()
    private(set) var values: [String: String] = [:]

    private init() {
        if let data = try? Data(contentsOf: Paths.settings),
           let obj = try? JSONSerialization.jsonObject(with: data) as? [String: String] {
            values = obj
        }
    }

    subscript(key: String) -> String? {
        get { values[key] }
        set { values[key] = newValue; save() }
    }

    func bool(_ key: String, _ def: Bool) -> Bool {
        guard let v = values[key] else { return def }
        return v == "1"
    }
    func setBool(_ key: String, _ v: Bool) { self[key] = v ? "1" : "0" }

    func int(_ key: String, _ def: Int = 0) -> Int { Int(values[key] ?? "") ?? def }

    // Écrit plusieurs valeurs d'un coup
    func set(_ pairs: [String: String]) {
        for (k, v) in pairs { values[k] = v }
        save()
    }

    func save() {
        do {
            let data = try JSONSerialization.data(withJSONObject: values, options: [.prettyPrinted, .sortedKeys])
            try data.write(to: Paths.settings, options: .atomic)
        } catch {
            Log.error("Réglages non enregistrés : \(error)")
        }
    }
}

// Petits bips 8-bit générés quand il parle
@MainActor
enum Beeps {
    static var on: Bool {
        get { Settings.shared.bool("bips", false) }
        set { Settings.shared.setBool("bips", newValue) }
    }
    private static var current: NSSound?

    static func chatter(_ text: String) {
        guard on else { return }
        let rate = 22050
        let notes = max(3, min(7, text.count / 12))
        var samples = [UInt8]()
        for _ in 0..<notes {
            let freq = Double([523, 587, 659, 698, 784, 880, 988].randomElement()!)
            let len = Int(Double(rate) * 0.045)
            let period = Double(rate) / freq
            for i in 0..<len {
                let high = (Double(i).truncatingRemainder(dividingBy: period)) < period / 2
                let fade = 1.0 - Double(i) / Double(len)
                let amp = 18.0 * fade
                samples.append(UInt8(128 + (high ? amp : -amp)))
            }
            samples.append(contentsOf: [UInt8](repeating: 128, count: Int(Double(rate) * 0.03)))
        }
        current = NSSound(data: wav(samples, rate: rate))
        current?.play()
    }

    // Petit fichier WAV en mémoire (8 bits, mono)
    private static func wav(_ s: [UInt8], rate: Int) -> Data {
        var d = Data()
        func u32(_ v: Int) { var x = UInt32(v).littleEndian; d.append(Data(bytes: &x, count: 4)) }
        func u16(_ v: Int) { var x = UInt16(v).littleEndian; d.append(Data(bytes: &x, count: 2)) }
        d.append("RIFF".data(using: .ascii)!); u32(36 + s.count)
        d.append("WAVE".data(using: .ascii)!)
        d.append("fmt ".data(using: .ascii)!); u32(16); u16(1); u16(1); u32(rate); u32(rate); u16(1); u16(8)
        d.append("data".data(using: .ascii)!); u32(s.count)
        d.append(contentsOf: s)
        return d
    }
}

// Lancer à l'ouverture de session : un petit fichier dans ~/Library/LaunchAgents
@MainActor
enum Autostart {
    static let label = "fr.petitclaude.mac"
    static var plist: URL {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/LaunchAgents/\(label).plist")
    }
    static var isOn: Bool { FileManager.default.fileExists(atPath: plist.path) }

    static func set(_ on: Bool) {
        if !on { try? FileManager.default.removeItem(at: plist); return }
        guard let exe = Bundle.main.executablePath else { return }
        let dict: [String: Any] = ["Label": label, "ProgramArguments": [exe], "RunAtLoad": true]
        do {
            try FileManager.default.createDirectory(at: plist.deletingLastPathComponent(), withIntermediateDirectories: true)
            let data = try PropertyListSerialization.data(fromPropertyList: dict, format: .xml, options: 0)
            try data.write(to: plist, options: .atomic)
        } catch {
            Log.error("Démarrage automatique impossible : \(error)")
        }
    }
}

// Petits outils
extension Array {
    func pick() -> Element { self[Int.random(in: 0..<count)] }
}

func clamp<T: Comparable>(_ v: T, _ lo: T, _ hi: T) -> T { max(lo, min(hi, v)) }

// Secondes depuis le dernier mouvement de souris ou appui de touche (sans aucune permission)
func idleSeconds() -> Double {
    let any = CGEventType(rawValue: ~0)!
    return CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: any)
}

private let dayFormatter: DateFormatter = {
    let f = DateFormatter()
    f.dateFormat = "yyyy-MM-dd"
    return f
}()

func todayString(_ d: Date = Date()) -> String { dayFormatter.string(from: d) }

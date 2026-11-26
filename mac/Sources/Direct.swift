// Le direct entre petits Claude, comme la version Windows (VISITES.md, section « Le direct ») : les messages passent
// par un relais en temps réel (ntfy.sh) au lieu d'attendre la boîte aux lettres GitHub. Ils sont chiffrés
// (AES-256-CBC + HMAC-SHA256) avec la clé de salon.json (branche « visites » du dépôt privé) :
// le relais ne voit que du charabia.
import Foundation
import CommonCrypto
import CryptoKit

// Pour passer une valeur d'une file à l'autre
struct SendableBox<T>: @unchecked Sendable { let value: T }

final class LiveLink: NSObject, URLSessionDataDelegate, @unchecked Sendable {
    static let shared = LiveLink()
    static let server = "https://ntfy.sh/"

    // Tout se passe sur cette file (une chose à la fois)
    private let queue: OperationQueue = {
        let q = OperationQueue()
        q.maxConcurrentOperationCount = 1
        q.name = "fr.petitclaude.direct"
        return q
    }()
    private lazy var session: URLSession = {
        let c = URLSessionConfiguration.default
        c.timeoutIntervalForRequest = 120          // ntfy envoie un « keepalive » toutes les 45 s
        c.timeoutIntervalForResource = 7 * 86400
        c.requestCachePolicy = .reloadIgnoringLocalCacheData
        return URLSession(configuration: c, delegate: self, delegateQueue: queue)
    }()
    private var task: URLSessionDataTask?
    private var topic: String?
    private var encKey = Data(), macKey = Data()
    private var myId = ""
    private var enabled = false
    private var since = String(Int(Date().timeIntervalSince1970))   // seulement les messages après le lancement
    private var buffer = Data()
    private var seen = Set<String>()
    private var wait: Double = 2
    private var onMessage: (([String: Any]) -> Void)?
    private(set) var connected = false
    var ready: Bool { topic != nil && enabled }

    // ---------- Le salon ----------
    func configure(topic: String, keyB64: String, myId: String, onMessage: @escaping ([String: Any]) -> Void) {
        queue.addOperation {
            self.myId = myId
            self.onMessage = onMessage
            self.enabled = true
            if topic != self.topic, let k = LiveLink.keys(keyB64) {
                self.topic = topic
                (self.encKey, self.macKey) = k
                self.task?.cancel()
                self.task = nil
            }
            self.connect()
        }
    }

    func stop() {
        queue.addOperation {
            self.enabled = false
            self.task?.cancel()
            self.task = nil
            self.connected = false
        }
    }

    // cleChiffrement = SHA-256(clé + "enc"), cleSignature = SHA-256(clé + "mac")
    static func keys(_ keyB64: String) -> (enc: Data, mac: Data)? {
        guard let k = Data(base64Encoded: keyB64), !k.isEmpty else { return nil }
        return (Data(SHA256.hash(data: k + Data("enc".utf8))), Data(SHA256.hash(data: k + Data("mac".utf8))))
    }

    // ---------- Chiffrement : base64( IV 16 octets | texte chiffré AES-256-CBC | HMAC-SHA256 32 octets ) ----------
    static func encrypt(_ plain: Data, enc: Data, mac: Data) -> String? {
        var iv = Data(count: 16)
        guard iv.withUnsafeMutableBytes({ SecRandomCopyBytes(kSecRandomDefault, 16, $0.baseAddress!) }) == errSecSuccess,
              let ct = aes(CCOperation(kCCEncrypt), plain, key: enc, iv: iv) else { return nil }
        let body = iv + ct
        let sig = Data(HMAC<SHA256>.authenticationCode(for: body, using: SymmetricKey(data: mac)))
        return (body + sig).base64EncodedString()
    }

    static func decrypt(_ b64: String, enc: Data, mac: Data) -> Data? {
        guard let all = Data(base64Encoded: b64.trimmingCharacters(in: .whitespacesAndNewlines)), all.count >= 16 + 16 + 32 else { return nil }
        let body = Data(all.prefix(all.count - 32)), sig = Data(all.suffix(32))
        // Pas de notre salon, ou abîmé : on ignore
        guard HMAC<SHA256>.isValidAuthenticationCode(sig, authenticating: body, using: SymmetricKey(data: mac)) else { return nil }
        return aes(CCOperation(kCCDecrypt), Data(body.dropFirst(16)), key: enc, iv: Data(body.prefix(16)))
    }

    private static func aes(_ op: CCOperation, _ input: Data, key: Data, iv: Data) -> Data? {
        var out = Data(count: input.count + kCCBlockSizeAES128)
        let capacity = out.count
        var moved = 0
        let status = out.withUnsafeMutableBytes { o in
            input.withUnsafeBytes { i in
                key.withUnsafeBytes { k in
                    iv.withUnsafeBytes { v in
                        CCCrypt(op, CCAlgorithm(kCCAlgorithmAES), CCOptions(kCCOptionPKCS7Padding),
                                k.baseAddress, key.count, v.baseAddress, i.baseAddress, input.count, o.baseAddress, capacity, &moved)
                    }
                }
            }
        }
        return status == kCCSuccess ? out.prefix(moved) : nil
    }

    // ---------- Envoyer (done : vrai si le relais l'a pris ; sinon, on passera par la boîte aux lettres) ----------
    func send(to: String, letter: [String: Any], done: @escaping @Sendable (Bool) -> Void) {
        queue.addOperation {
            guard let topic = self.topic, self.enabled else { done(false); return }
            var d = letter
            d["v"] = 1
            d["id"] = UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased()
            d["a"] = to
            guard let json = try? JSONSerialization.data(withJSONObject: d, options: [.withoutEscapingSlashes]),
                  let b64 = LiveLink.encrypt(json, enc: self.encKey, mac: self.macKey),
                  let url = URL(string: LiveLink.server + topic) else { done(false); return }
            var req = URLRequest(url: url)
            req.httpMethod = "POST"
            req.timeoutInterval = 8
            req.setValue("text/plain", forHTTPHeaderField: "Content-Type")
            req.httpBody = Data(b64.utf8)
            URLSession.shared.dataTask(with: req) { _, resp, err in
                done(err == nil && ((resp as? HTTPURLResponse)?.statusCode ?? 500) < 300)
            }.resume()
        }
    }

    // ---------- Écouter en continu (une ligne JSON par événement), avec reconnexion ----------
    private func connect() {
        guard enabled, task == nil, let topic = topic, let url = URL(string: "\(LiveLink.server)\(topic)/json?since=\(since)") else { return }
        buffer.removeAll()
        let t = session.dataTask(with: URLRequest(url: url))
        task = t
        t.resume()
    }

    func urlSession(_ session: URLSession, dataTask: URLSessionDataTask, didReceive response: URLResponse,
                    completionHandler: @escaping (URLSession.ResponseDisposition) -> Void) {
        let ok = (response as? HTTPURLResponse)?.statusCode == 200
        if ok && dataTask === task { connected = true; wait = 2 }
        completionHandler(ok ? .allow : .cancel)
    }

    func urlSession(_ session: URLSession, dataTask: URLSessionDataTask, didReceive data: Data) {
        guard dataTask === task else { return }
        buffer.append(data)
        while let nl = buffer.firstIndex(of: 0x0A) {
            let line = Data(buffer[buffer.startIndex..<nl])
            buffer.removeSubrange(buffer.startIndex...nl)
            handle(line)
        }
        if buffer.count > 1_000_000 { buffer.removeAll() }
    }

    func urlSession(_ session: URLSession, task t: URLSessionTask, didCompleteWithError error: Error?) {
        guard t === task else { return }
        task = nil
        connected = false
        guard enabled else { return }
        let delay = wait
        wait = min(60, wait * 2)
        DispatchQueue.global().asyncAfter(deadline: .now() + delay) { [weak self] in
            self?.queue.addOperation { self?.connect() }
        }
    }

    private func handle(_ line: Data) {
        guard let ev = try? JSONSerialization.jsonObject(with: line) as? [String: Any], ev["event"] as? String == "message" else { return }
        if let id = ev["id"] as? String { since = id }   // pour reprendre au bon endroit après une coupure
        guard let msg = ev["message"] as? String, let plain = LiveLink.decrypt(msg, enc: encKey, mac: macKey),
              let d = try? JSONSerialization.jsonObject(with: plain) as? [String: Any],
              d["a"] as? String == myId, d["de"] as? String != myId else { return }   // pas pour moi
        guard seen.insert(d["id"] as? String ?? "").inserted else { return }      // une seule fois chaque message
        onMessage?(d)
    }
}

// Les fenêtres des autres applis (pour se poser dessus) et l'ordre des bureaux (pour arriver du bon côté).
// macOS donne la position des fenêtres sans permission spéciale : on ne lit ni leur titre ni leur contenu.
import AppKit

struct OtherWindow {
    let id: CGWindowID
    let frame: NSRect   // coordonnées Cocoa (origine en bas à gauche)
}

enum WindowScan {
    private static var primaryTop: CGFloat { NSScreen.screens.first?.frame.maxY ?? 0 }

    // Les coordonnées de macOS (origine en haut à gauche) → celles de Cocoa
    private static func cocoa(_ q: CGRect) -> NSRect {
        NSRect(x: q.minX, y: primaryTop - q.maxY, width: q.width, height: q.height)
    }

    private static func parse(_ w: [String: Any], me: Int32) -> OtherWindow? {
        guard (w[kCGWindowLayer as String] as? Int) == 0,
              (w[kCGWindowOwnerPID as String] as? Int32) != me,
              (w[kCGWindowAlpha as String] as? Double ?? 1) > 0.1,
              let num = w[kCGWindowNumber as String] as? Int,
              let dict = w[kCGWindowBounds as String] as? NSDictionary,
              let q = CGRect(dictionaryRepresentation: dict) else { return nil }
        let r = cocoa(q)
        guard r.width >= 160, r.height >= 80 else { return nil }
        return OtherWindow(id: CGWindowID(num), frame: r)
    }

    // Fenêtres visibles, de la plus en avant à la plus en arrière
    static func visible() -> [OtherWindow] {
        guard let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] else { return [] }
        let me = ProcessInfo.processInfo.processIdentifier
        return list.compactMap { parse($0, me: me) }
    }

    // Où est cette fenêtre maintenant ? (nil si fermée, réduite ou sur un autre bureau)
    static func frame(of id: CGWindowID) -> NSRect? {
        guard let list = CGWindowListCopyWindowInfo([.optionIncludingWindow], id) as? [[String: Any]],
              let w = list.first, (w[kCGWindowIsOnscreen as String] as? Bool) == true,
              let dict = w[kCGWindowBounds as String] as? NSDictionary,
              let q = CGRect(dictionaryRepresentation: dict) else { return nil }
        return cocoa(q)
    }

    // Le bord du haut est-il vraiment visible à cette abscisse (pas caché par une fenêtre devant) ?
    static func edgeVisible(_ w: OtherWindow, atX x: CGFloat, in list: [OtherWindow]) -> Bool {
        let edge = NSPoint(x: x, y: w.frame.maxY - 3), above = NSPoint(x: x, y: w.frame.maxY + 6)
        guard w.frame.contains(edge) else { return false }
        for o in list {
            if o.id == w.id { return true }
            if o.frame.contains(edge) || o.frame.contains(above) { return false }
        }
        return false
    }
}

// Le numéro du bureau actuel (de gauche à droite), avec les fonctions internes de macOS.
// Si elles ne sont pas disponibles, on renvoie nil et le petit Claude arrive d'un côté au hasard.
enum Spaces {
    private typealias ConnFn = @convention(c) () -> Int32
    private typealias ActiveFn = @convention(c) (Int32) -> UInt64
    private typealias CopyFn = @convention(c) (Int32) -> Unmanaged<CFArray>?

    nonisolated(unsafe) private static let lib = dlopen("/System/Library/PrivateFrameworks/SkyLight.framework/SkyLight", RTLD_LAZY)

    private static func sym<T>(_ names: [String], _ type: T.Type) -> T? {
        let handle = lib ?? UnsafeMutableRawPointer(bitPattern: -2) // RTLD_DEFAULT
        for n in names {
            if let p = dlsym(handle, n) { return unsafeBitCast(p, to: type) }
        }
        return nil
    }

    static func index() -> Int? {
        guard let conn = sym(["SLSMainConnectionID", "CGSMainConnectionID"], ConnFn.self),
              let active = sym(["SLSGetActiveSpace", "CGSGetActiveSpace"], ActiveFn.self),
              let copy = sym(["SLSCopyManagedDisplaySpaces", "CGSCopyManagedDisplaySpaces"], CopyFn.self) else { return nil }
        let cid = conn()
        let current = active(cid)
        guard let displays = copy(cid)?.takeRetainedValue() as? [[String: Any]] else { return nil }
        for d in displays {
            let spaces = d["Spaces"] as? [[String: Any]] ?? []
            if let i = spaces.firstIndex(where: {
                (($0["id64"] as? NSNumber) ?? ($0["ManagedSpaceID"] as? NSNumber))?.uint64Value == current
            }) { return i }
        }
        return nil
    }
}

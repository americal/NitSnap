// Real key presses and mouse moves for test-mac.sh.
import CoreGraphics
import Foundation

let a = CommandLine.arguments
func wait(_ s: Double) { Thread.sleep(forTimeInterval: s) }
func mouse(_ t: CGEventType, _ x: Double, _ y: Double) {
    CGEvent(mouseEventSource: nil, mouseType: t, mouseCursorPosition: CGPoint(x: x, y: y), mouseButton: .left)?.post(tap: .cghidEventTap); wait(0.05)
}
switch a[1] {
case "key":
    var f: CGEventFlags = []
    if a.contains("cmd") { f.insert(.maskCommand) }
    if a.contains("shift") { f.insert(.maskShift) }
    if a.contains("opt") { f.insert(.maskAlternate) }
    if a.contains("ctrl") { f.insert(.maskControl) }
    for down in [true, false] { let e = CGEvent(keyboardEventSource: nil, virtualKey: CGKeyCode(a[2])!, keyDown: down); e?.flags = f; e?.post(tap: .cghidEventTap); wait(0.08) }
case "text":
    for c in a[2] {
        let u = Array(String(c).utf16)
        for down in [true, false] { let e = CGEvent(keyboardEventSource: nil, virtualKey: 0, keyDown: down); e?.flags = []; e?.keyboardSetUnicodeString(stringLength: u.count, unicodeString: u); e?.post(tap: .cghidEventTap); wait(0.04) }
    }
case "click":
    let x = Double(a[2])!, y = Double(a[3])!; mouse(.mouseMoved, x, y); mouse(.leftMouseDown, x, y); mouse(.leftMouseUp, x, y)
case "double":
    let x = Double(a[2])!, y = Double(a[3])!; mouse(.mouseMoved, x, y); for _ in 1...2 { mouse(.leftMouseDown, x, y); mouse(.leftMouseUp, x, y) }
case "windows": // sizes of the windows of NitSnap
    for w in CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? [] where w[kCGWindowOwnerName as String] as? String == "NitSnap" {
        if let d = w[kCGWindowBounds as String] as? [String: Double] { print("\(Int(d["Width"] ?? 0))x\(Int(d["Height"] ?? 0))") }
    }
case "drag":
    let p = a[2...5].map { Double($0)! }
    mouse(.mouseMoved, p[0], p[1]); mouse(.leftMouseDown, p[0], p[1])
    for i in 1...10 { let t = Double(i) / 10; mouse(.leftMouseDragged, p[0] + (p[2] - p[0]) * t, p[1] + (p[3] - p[1]) * t) }
    mouse(.leftMouseUp, p[2], p[3])
default: exit(2)
}

// Press the close button of a program's window, as a hand on the mouse does: swift button.swift PROCESS. For early.py, on a Mac.
// (By the place on the screen: Godot's window does not show its parts to System Events on every Mac.) Whoever runs it needs the right to control the Mac.
import CoreGraphics
import Foundation

guard CommandLine.arguments.count == 2, let process = Int(CommandLine.arguments[1]) else { print("Say which process"); exit(2) }
let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
let found = all.first { ($0[kCGWindowOwnerPID as String] as? Int) == process && ($0[kCGWindowLayer as String] as? Int) == 0 }
guard let found, let place = found[kCGWindowBounds as String] as? NSDictionary, let window = CGRect(dictionaryRepresentation: place) else { print("It has no window on the screen"); exit(1) }
let at = CGPoint(x: window.minX + 18, y: window.minY + 15)
for kind in [CGEventType.mouseMoved, .leftMouseDown, .leftMouseUp] {
    guard let event = CGEvent(mouseEventSource: nil, mouseType: kind, mouseCursorPosition: at, mouseButton: .left) else { print("No event"); exit(1) }
    event.post(tap: .cghidEventTap)
    usleep(150_000)
}
print("Pressed at \(at) in \(window), allowed: \(CGPreflightPostEventAccess())")

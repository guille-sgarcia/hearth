// logoff.swift PROCESS on|off : send a game the Quit a Mac sends at a log-out (on), or the player's own (off). Ends nobody's session.
import AppKit

func code(_ four: String) -> UInt32 { four.utf8.reduce(0) { $0 << 8 | UInt32($1) } }
let word = NSAppleEventDescriptor(eventClass: code("aevt"), eventID: code("quit"),
    targetDescriptor: NSAppleEventDescriptor(processIdentifier: pid_t(CommandLine.arguments[1])!), returnID: -1, transactionID: 0)
let on = CommandLine.arguments[2] == "on"
if on { word.setAttribute(NSAppleEventDescriptor(enumCode: code("logo")), forKeyword: code("why?")) }
let began = Date()
do {
    _ = try word.sendEvent(options: [.waitForReply], timeout: 60)
    print("Quit (\(on ? "log-out" : "the player's")): answered after \(Date().timeIntervalSince(began)) s")
} catch {
    let error = error as NSError
    print("Quit (\(on ? "log-out" : "the player's")): \(error.code) after \(Date().timeIntervalSince(began)) s")
    // (A game that has gone gives no answer, -609 or -600; one that sees to the player's own Quit by itself may answer -128.)
    if on ? ![-600, -609].contains(error.code) : error.code != -128 { exit(1) }
}

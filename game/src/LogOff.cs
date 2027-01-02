using System;
using System.Runtime.InteropServices;
using Godot;

namespace Hearth;

/// <summary>
/// The player logs off, restarts or shuts the computer down with the game open: the day goes into the autosave, nobody is asked anything, and the
/// system gets its answer in time. The engine knows no such end: on Windows it lets the process be ended with nothing saved, on a Mac it takes it for
/// the player's own Quit and answers no, which calls the log-out off, and with autosaving switched off the game's question stays open. (Linux says it with a signal: <see cref="WayOut.Heed"/>.)
/// Both words are heard on the thread the window belongs to, which is the main one, so nothing here waits for that thread: the save is written by others.
/// </summary>
public static class LogOff
{
    /// <summary>Longer than this no save is waited for. (Windows shows its page, with our line on it, after five seconds; a Mac waits longer.)</summary>
    static readonly TimeSpan LIMIT = TimeSpan.FromSeconds(30);

    /// <summary>Writes the day and has the game close: by the menus, once there are any. Waits so long at the most; what went wrong, or null.</summary>
    public static Func<TimeSpan, string?>? Save { get; set; }

    /// <summary>Begin to listen. On the main thread, once the window is there.</summary>
    public static void Heed()
    {
        try
        {
            if (DisplayServer.GetName() == "Windows") Windows.Heed((nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle));
            else if (DisplayServer.GetName() == "macOS") Mac.Heed();
        }
        catch (Exception error) { GD.PushError($"A log-off will not be heard: {error}"); }
    }

    /// <summary>Everything as it was before, on the main thread; when the last save is written, and before anything is taken down.</summary>
    public static void Unheed()
    {
        Save = null;
        try
        {
            Windows.Unheed();
            Mac.Unheed();
        }
        catch (Exception error) { GD.PushError($"A log-off is still listened for: {error}"); }
    }

    /// <summary>The system ends the game now. What this returns from may be the last that runs.</summary>
    /// <returns>Whether the day is saved.</returns>
    static bool Now()
    {
        try
        {
            WayOut.Tell();
            var wrong = Save?.Invoke(LIMIT);
            if (wrong != null) GD.PushError($"The system ends the game, and the day was not saved: {wrong}");
            else GD.Print("The system ends the game: the day is saved");
            // (It may never come to its own end, and the next start must not say that it broke off.)
            Faults.End();
            return wrong == null;
        }
        catch (Exception error)
        {
            GD.PushError($"The system ends the game, and the day was not saved: {error}");
            WayOut.LastSave ??= System.Threading.Tasks.Task.FromResult<string?>(error.Message);
            return false;
        }
    }

    static class Windows
    {
        const uint WM_QUERYENDSESSION = 0x11, WM_ENDSESSION = 0x16;
        const int GWLP_WNDPROC = -4;

        [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate nint Procedure(nint window, uint message, nuint w, nint l);
        [DllImport("user32", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] static extern nint SetWindowLongPtr(nint window, int index, nint value);
        [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLongPtr(nint window, int index);
        [DllImport("user32", EntryPoint = "CallWindowProcW")] static extern nint CallWindowProc(nint procedure, nint window, uint message, nuint w, nint l);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint window, nint process);
        [DllImport("kernel32")] static extern uint GetCurrentThreadId();
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool ShutdownBlockReasonCreate(nint window, string reason);
        [DllImport("user32")] static extern bool ShutdownBlockReasonDestroy(nint window);

        /// <summary>Held as long as the window may call it.</summary>
        static Procedure? _ours;
        static nint _window, _before;

        public static void Heed(nint window)
        {
            if (_ours != null || window == 0) return;
            if (GetWindowThreadProcessId(window, 0) != GetCurrentThreadId()) { GD.PushWarning("The window is another thread's: a log-off will not be heard"); return; }
            _ours = Hear;
            _window = window;
            // (Known before ours is in place: the first message may come at once.)
            _before = GetWindowLongPtr(window, GWLP_WNDPROC);
            if (_before != 0 && SetWindowLongPtr(window, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(_ours)) != 0) return;
            GD.PushWarning($"A log-off will not be heard (Windows says {Marshal.GetLastWin32Error()})");
            (_ours, _window, _before) = (null, 0, 0);
        }

        public static void Unheed()
        {
            if (_ours == null) return;
            // (Somebody else has put theirs over ours, a recorder say, and still calls it: then it stays, and only passes on.)
            if (GetWindowLongPtr(_window, GWLP_WNDPROC) != Marshal.GetFunctionPointerForDelegate(_ours)) return;
            SetWindowLongPtr(_window, GWLP_WNDPROC, _before);
            (_ours, _window) = (null, 0);
        }

        static nint Hear(nint window, uint message, nuint w, nint l)
        {
            switch (message)
            {
                // May it end? It may. Nothing is done yet: another program can still say no, and then play simply goes on.
                case WM_QUERYENDSESSION: return 1;
                case WM_ENDSESSION:
                    if (w == 0) return 0;
                    // (What the player reads if it takes so long that Windows shows who is being waited for.)
                    ShutdownBlockReasonCreate(window, "Hearth is saving your day.");
                    Now();
                    ShutdownBlockReasonDestroy(window);
                    return 0;
                default: return CallWindowProc(_before, window, message, w, l);
            }
        }
    }

    /// <summary>
    /// The engine's delegate is asked <c>applicationShouldTerminate:</c> for the player's own Quit and for a log-out alike, and always says no. Only the Apple
    /// event behind it tells them apart: the system's has a reason. So that one method is ours, and passes the player's own Quit on.
    /// </summary>
    static class Mac
    {
        const string OBJC = "/usr/lib/libobjc.A.dylib";
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate nint Method(nint self, nint name, nint sender);
        [DllImport(OBJC)] static extern nint objc_getClass(string name);
        [DllImport(OBJC)] static extern nint object_getClass(nint one);
        [DllImport(OBJC)] static extern nint sel_registerName(string name);
        [DllImport(OBJC)] static extern nint class_getInstanceMethod(nint of, nint name);
        [DllImport(OBJC)] static extern nint method_setImplementation(nint method, nint body);
        [DllImport(OBJC, EntryPoint = "objc_msgSend")] static extern nint Send(nint to, nint name);
        [DllImport(OBJC, EntryPoint = "objc_msgSend")] static extern nint Send(nint to, nint name, uint word);
        [DllImport(OBJC, EntryPoint = "objc_msgSend")] static extern uint SendForCode(nint to, nint name);

        static Method? _ours, _theirs;
        static nint _method, _before;

        public static void Heed()
        {
            if (_ours != null) return;
            var app = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
            var engine = Send(app, sel_registerName("delegate"));
            _method = engine == 0 ? 0 : class_getInstanceMethod(object_getClass(engine), sel_registerName("applicationShouldTerminate:"));
            if (_method == 0) { GD.PushWarning("The engine's way to quit was not found: a log-out will be asked about"); return; }
            _ours = Asked;
            _before = method_setImplementation(_method, Marshal.GetFunctionPointerForDelegate(_ours));
            _theirs = Marshal.GetDelegateForFunctionPointer<Method>(_before);
        }

        public static void Unheed()
        {
            if (_ours == null) return;
            method_setImplementation(_method, _before);
            _ours = null;
        }

        static nint Asked(nint self, nint name, nint sender)
        {
            if (!BySystem()) return _theirs!(self, name, sender);
            var saved = Now();
            // (Yes or no, the engine would not come to a good end from in here: no is a log-out held up, yes ends it under the running game. All is written, so it goes.)
            WayOut.End(saved ? 0 : WayOut.NOT_SAVED);
            return 0;
        }

        static uint Code(string four) => (uint)(four[0] << 24 | four[1] << 16 | four[2] << 8 | four[3]);

        /// <summary>The Apple event being answered is the system's: it says why (log-out, restart, shut-down). "Quit all" is the player's.</summary>
        static bool BySystem()
        {
            var word = Send(Send(objc_getClass("NSAppleEventManager"), sel_registerName("sharedAppleEventManager")), sel_registerName("currentAppleEvent"));
            var why = word == 0 ? 0 : Send(word, sel_registerName("attributeDescriptorForKeyword:"), Code("why?"));
            if (why == 0) return false;
            var code = SendForCode(why, sel_registerName("enumCodeValue"));
            if (code == 0) code = SendForCode(why, sel_registerName("typeCodeValue"));
            return code != 0 && code != Code("quia");
        }
    }
}

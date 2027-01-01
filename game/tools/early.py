#!/usr/bin/env python3
"""Does a game that is closed early end well? On a Mac: game/tools/early.py TIMES PROGRAM [its first arguments...]
Each round is a player's first start, with a window: an empty folder of its own and no shader kept, neither by the game nor by macOS. At a moment by chance between
5 and 120 s after the start it is asked to go (two rounds from a new day, then two from the title), in turn by Quit (Cmd+Q, the menu, the Dock) and by the window's button. It must end by itself with 0, leave
no mark of a broken-off game, and have the day on the disk if there was one: from the title there is none, and a new day counts from the moment its house is drawn. (quits.sh draws nothing: it cannot see an end that has to do with the card.)
macOS keeps the shaders by the app's identifier, and those are thrown away here: so the app needs an identifier of a test's own, with "early" in it.
EARLY_LOGS: keep everything there. EARLY_SEED: the moments of an earlier run. EARLY_FROM, EARLY_TO: other bounds. EARLY_LIMIT: seconds the end may take (a slow machine stands
still for minutes in a first start, and only then hears anything). EARLY_BY: quit, button or logoff (the word a log-out sends), only that one; or script, for a Mac whose
screen is locked, where no button can be pressed: the game is sent what the button sends, by itself. EARLY_START: new or title, only that one. EARLY_FLAGS: more flags for the game."""
import glob, os, plistlib, pty, random, re, shutil, signal, subprocess, sys, tempfile, threading, time

here = os.path.dirname(os.path.abspath(__file__))
times, program = int(sys.argv[1]), sys.argv[2:]
app = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(program[0]))))
ident = plistlib.load(open(app + "/Contents/Info.plist", "rb"))["CFBundleIdentifier"]
if "early" not in ident:
    sys.exit(f"{ident}: not a test's own identifier. Shaders of an app somebody plays are not thrown away here")
kept = os.path.join(subprocess.check_output(["getconf", "DARWIN_USER_CACHE_DIR"], text=True).strip(), ident)
logs = os.path.abspath(os.environ.get("EARLY_LOGS") or tempfile.mkdtemp())
os.makedirs(logs, exist_ok=True)
seed = os.environ.get("EARLY_SEED") or str(int(time.time()))
chance = random.Random(seed)
first, last = float(os.environ.get("EARLY_FROM", 5)), float(os.environ.get("EARLY_TO", 120))
limit = float(os.environ.get("EARLY_LIMIT", 120))
reports = os.path.expanduser("~/Library/Logs/DiagnosticReports")
crashes = lambda: set(glob.glob(f"{reports}/{glob.escape(os.path.basename(program[0]))}-*.ips"))
print(f"{ident}, seed {seed}, logs in {logs}", flush=True)

def ask(pid, by):
<<<<<<< HEAD
    if by == "quit":
        return subprocess.run(["swift", here + "/logoff.swift", str(pid), "off"], capture_output=True, text=True)
=======
    if by in ("quit", "logoff"):
        return subprocess.run(["swift", here + "/logoff.swift", str(pid), "on" if by == "logoff" else "off"], capture_output=True, text=True)
>>>>>>> ship-4c
    return subprocess.run(["swift", here + "/button.swift", str(pid)], capture_output=True, text=True)

bad = 0
for n in range(1, times + 1):
    wait, by = chance.uniform(first, last), os.environ.get("EARLY_BY") or ("quit" if n % 2 else "button")
    start = os.environ.get("EARLY_START") or ("new" if (n - 1) % 4 < 2 else "title")
    home = f"{logs}/{n}"
    if os.path.exists(home): sys.exit(home + " is there already")
    os.makedirs(home)
    if os.path.isdir(kept): shutil.rmtree(kept)
    before = crashes()
    # (Through a terminal of its own: what is printed is then written at once, and is there although the game crashes.)
    pid, terminal = pty.fork()
    if pid == 0:
        os.environ["HOME"] = home
        os.execv(program[0], program + ["--resolution", "1280x720", "--", "--watch", "--" + start, "--picture=low", *os.environ.get("EARLY_FLAGS", "").split(), "--script=wait 100000" if by != "script" else f"--script=wait {wait:.2f} seconds after the start;close;wait 100000"])
    began, said = time.monotonic(), bytearray()
    def read():
        with open(home + "/log", "wb", 0) as out:
            while True:
                try: some = os.read(terminal, 65536)
                except OSError: return
                if not some: return
                said.extend(some)
                out.write(b"".join(b"%7.2f " % (time.monotonic() - began) + line for line in some.splitlines(True)))
    reader = threading.Thread(target=read, daemon=True); reader.start()
    status, asked, wrong = None, None, []
    # (The game's own clock starts a moment later than this one.)
    while status is None and time.monotonic() - began < (wait if by != "script" else wait - 1):
        time.sleep(0.05)
        done, code = os.waitpid(pid, os.WNOHANG)
        if done: status = code; wrong.append("it ended before it was asked to")
    if status is None:
        asked = time.monotonic()
        there = b"the house is drawn" in said
        answer = ask(pid, by) if by != "script" else None
        # (-1712: a game in the middle of its first start answers later than the system's patience. It has heard, as its end shows.)
        if answer and by == "button": print(f"  {answer.stdout.strip()}", flush=True)
        if answer and answer.returncode and "-1712" not in answer.stdout + answer.stderr: wrong.append(f"{by} was not taken: {(answer.stdout + answer.stderr).strip()[:200]}")
        while time.monotonic() - asked < limit:
            done, code = os.waitpid(pid, os.WNOHANG)
            if done: status = code; break
            time.sleep(0.05)
        else:
            subprocess.run(["sample", str(pid), "3", "-file", home + "/sample.txt"], capture_output=True)
            os.kill(pid, signal.SIGKILL); os.waitpid(pid, 0); wrong.append(f"still there after {limit:.0f} s")
    took = time.monotonic() - (asked or began)
    reader.join(5)
    text = said.decode(errors="replace")
    how = "none" if status is None else f"signal {os.WTERMSIG(status)}" if os.WIFSIGNALED(status) else str(os.WEXITSTATUS(status))
    if how not in ("0", "none"): wrong.append("it ended with " + how)
    data = home + "/Library/Application Support/Godot/app_userdata"
    saved = [f for f in glob.glob(data + "/**/saves/auto-*.json", recursive=True) if ".card." not in f and ".previous." not in f and os.path.getsize(f) > 10240]
    day = "Closed: nothing is left to save" in text
    # (Until the house stands there may be no day yet; then nothing is lost. The table says which it was.)
<<<<<<< HEAD
    if asked and there and not saved and "still being opened" not in text: wrong.append("the day was not saved")
=======
    if asked and start == "new" and there and not saved: wrong.append("the day was not saved")
    if asked and start == "title" and saved: wrong.append("a day nobody played was saved")
>>>>>>> ship-4c
    if glob.glob(data + "/**/running*.txt", recursive=True): wrong.append("the next start would say that it never closed")
    if re.search(r"^Unhandled exception|(System|Godot|Hearth)[A-Za-z.]*Exception( \(0x[0-9A-Fa-f]+\))?:", text, re.M): wrong.append("an exception nobody caught")
    invalid = text.count("Invalid Task ID")
    # (The report comes some seconds after the end.)
    late = time.monotonic() + (30 if how.startswith("signal") else 0)
    while time.monotonic() < late and not crashes() - before: time.sleep(0.5)
    for report in crashes() - before: shutil.copy(report, home); wrong.append("crash report " + os.path.basename(report))
    bad += bool(wrong)
    print(f"{n}: {start}, {by} after {wait:.1f} s, {'house' if asked and there else 'no house yet'}, {'day saved' if saved else 'nothing saved'}{'' if day else ', never said that it closed'}, "
          f"gone after {took:.1f} s, exit {how}, load {os.getloadavg()[0]:.1f}, invalid task ids {invalid}, pipeline errors {len(re.findall('error creating pipeline|Failed to create render pipeline', text))}{'; WRONG: ' + '; '.join(wrong) if wrong else ''}", flush=True)
print(f"Ended badly: {bad} of {times}")
sys.exit(bad != 0)

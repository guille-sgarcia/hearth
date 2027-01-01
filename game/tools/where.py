#!/usr/bin/env python3
"""Where does a running game stand? game/tools/where.py PID FOLDER [SECONDS]

Nothing is installed and nothing in the game is asked for: the .NET runtime in it answers on a socket of its own (a named pipe on Windows), and its
sample profiler says for some seconds what every thread with C# on it is doing. All of it is kept in FOLDER (where.txt); what the threads with the
game's own code do most is printed.
"""
import bisect, collections, glob, os, struct, sys, tempfile, threading, time

MAGIC = b'DOTNET_IPC_V1\0'


class Line:
    """One connection to the runtime in the process."""
    def __init__(self, pid):
        if os.name == 'nt':
            self.pipe = open(r'\\.\pipe\dotnet-diagnostic-%d' % pid, 'r+b', buffering=0)
            self.read, self.write = self.pipe.read, self.pipe.write
            return
        import socket
        found = sorted(p for base in {os.environ.get('TMPDIR') or '/tmp', tempfile.gettempdir(), '/tmp'} for p in glob.glob(os.path.join(base, 'dotnet-diagnostic-%d-*-socket' % pid)))
        if not found: raise OSError('no socket of the .NET runtime for process %d' % pid)
        self.pipe = socket.socket(socket.AF_UNIX)
        self.pipe.settimeout(60)
        self.pipe.connect(found[-1])
        self.read, self.write = self.pipe.recv, self.pipe.sendall

    def exactly(self, count):
        data = b''
        while len(data) < count:
            more = self.read(count - len(data))
            if not more: raise OSError('the runtime hung up')
            data += more
        return data

    def ask(self, kind, command, payload):
        self.write(MAGIC + struct.pack('<HBBH', 20 + len(payload), kind, command, 0) + payload)
        head = self.exactly(20)
        size, kind, command, _ = struct.unpack('<HBBH', head[14:])
        body = self.exactly(size - 20)
        if (kind, command) != (0xFF, 0): raise OSError('the runtime said no: %s' % body[:4].hex())
        return body


def text(s): return struct.pack('<I', len(s) + 1) + (s + '\0').encode('utf-16-le') if s else struct.pack('<I', 0)


def trace(pid, seconds):
    """What the runtime tells in so many seconds: its sample profiler, and at the end which method lies where."""
    line = Line(pid)
    providers = [(0, 5, 'Microsoft-DotNETCore-SampleProfiler', '')]
    session = line.ask(2, 3, struct.pack('<IIBI', 64, 1, 1, len(providers)) + b''.join(struct.pack('<QI', k, l) + text(n) + text(f) for k, l, n, f in providers))[:8]
    data, failed = bytearray(), []

    def listen():
        try:
            while True:
                more = line.read(1 << 16)
                if not more: return
                data.extend(more)
        except OSError as error: failed.append(error)
    ear = threading.Thread(target=listen, daemon=True); ear.start()
    time.sleep(seconds)
    # (A runtime that cannot stop its threads does not answer this either: what came so far is read all the same.)
    def stop():
        try: Line(pid).ask(2, 1, session)
        except OSError as error: failed.append(error)
    threading.Thread(target=stop, daemon=True).start()
    ear.join(45)
    if ear.is_alive(): failed.append('it did not come to an end')
    return bytes(data), failed


def events(data):
    """The stream taken apart: (provider, event, thread, stack number, payload) for each event, and the stacks."""
    at, found, stacks, names = 8, [], {}, {}
    at += 4 + struct.unpack_from('<I', data, at)[0]

    def number(at):
        value = shift = 0
        while True:
            byte = data[at]; at += 1
            value |= (byte & 127) << shift; shift += 7
            if byte < 128: return value, at

    def word(at):
        end = at
        while data[end:end + 2] != b'\0\0': end += 2
        return data[at:end].decode('utf-16-le', 'replace'), end + 2
    try:
        while data[at] == 5:
            at += 1 + 2 + 8
            size = struct.unpack_from('<I', data, at)[0]; kind = data[at + 4:at + 4 + size].decode(); at += 4 + size + 1
            if kind == 'Trace': at += 48 + 1; continue
            size = struct.unpack_from('<I', data, at)[0]; at += 4; at += -at % 4; end = at + size
            if kind == 'StackBlock':
                first, count = struct.unpack_from('<II', data, at); at += 8
                for i in range(count):
                    size = struct.unpack_from('<I', data, at)[0]; at += 4
                    stacks[first + i] = struct.unpack_from('<%dQ' % (size // 8), data, at); at += size
            elif kind in ('EventBlock', 'MetadataBlock'):
                head, flags = struct.unpack_from('<HH', data, at); at += head
                if not flags & 1: raise ValueError('events in a form this does not read')
                meta = thread = stack = size = 0
                while at < end:
                    has = data[at]; at += 1
                    if has & 1: meta, at = number(at)
                    if has & 2:
                        for _ in range(3): _, at = number(at)
                    if has & 4: thread, at = number(at)
                    if has & 8: stack, at = number(at)
                    _, at = number(at)
                    at += 16 * bool(has & 16) + 16 * bool(has & 32)
                    if has & 128: size, at = number(at)
                    if kind == 'MetadataBlock':
                        key = struct.unpack_from('<I', data, at)[0]; provider, after = word(at + 4); names[key] = (provider, struct.unpack_from('<I', data, after)[0])
                    else: found.append((*names.get(meta & 0x7FFFFFFF, ('?', 0)), thread, stack, data[at:at + size]))
                    at += size
            at = end + 1
    except (IndexError, struct.error): pass  # (Cut off: what is whole counts.)
    return found, stacks


def methods(found):
    """(start, length, name) of every method the runtime has made or taken ready-made, by address."""
    known = []
    for provider, event, _, _, body in found:
        if provider != 'Microsoft-Windows-DotNETRuntimeRundown' or event != 144: continue
        start, size = struct.unpack_from('<QI', body, 16)
        known.append((start, size, '.'.join(body[36:].decode('utf-16-le', 'replace').split('\0')[:2])))
    return sorted(known)


def namer(known):
    starts = [m[0] for m in known]

    def name(address):
        i = bisect.bisect_right(starts, address) - 1
        return known[i][2] if i >= 0 and address < known[i][0] + max(known[i][1], 1) else None
    return name


def main():
    pid, folder = int(sys.argv[1]), sys.argv[2]
    seconds = float(sys.argv[3]) if len(sys.argv) > 3 else 10
    os.makedirs(folder, exist_ok=True)
    try:
        data, failed = trace(pid, seconds)
        found, stacks = events(data)
        known = methods(found)
        name = namer(known)
        threads = collections.defaultdict(collections.Counter)
        for provider, _, thread, stack, _ in found:
            if provider == 'Microsoft-DotNETCore-SampleProfiler': threads[thread][stack] += 1
        called = {stack: [name(a) or hex(a) for a in stacks.get(stack, ())] for counts in threads.values() for stack in counts}
        print('C#: %d threads looked at for %.0f s, %d methods known%s' % (len(threads), seconds, len(known), ''.join('; ' + str(f) for f in failed)))
        with open(os.path.join(folder, 'where.txt'), 'w', encoding='utf-8') as out:
            for thread, counts in sorted(threads.items(), key=lambda one: -len(one[1])):
                every = sum(counts.values())
                ours = any('Hearth.' in frame for stack in counts for frame in called[stack])
                for rank, (stack, times) in enumerate(counts.most_common(40)):
                    lines = ['Thread %d, %d of %d looks:' % (thread, times, every)] + ['    ' + frame for frame in called[stack] or ['(no C#)']]
                    out.write('\n'.join(lines) + '\n')
                    if ours and rank < 2: print('\n'.join(lines[:22]))
    except (OSError, ValueError) as error: print('Not to be had (%s)' % error)


main()

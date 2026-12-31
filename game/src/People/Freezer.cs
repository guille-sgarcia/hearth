using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Godot;

namespace Hearth.People;

/// <summary>
/// Writes a graph of plain objects field by field, and reads it back: what a figure's cut is made of, without a line of
/// code per type, so a new kind of swing or bone comes along by itself. It is only good while the code that wrote it
/// stands (the figure cache keys its files on that), which is what lets it name types, fields and
/// even methods (a piece's recolouring) as they stand; a type from elsewhere whose fields have changed since is noticed
/// (<see cref="Print"/>), and the file refused. Whatever it does not know how to hold (a node, a thread, a
/// file) it refuses, and the caller goes without a cache.
/// </summary>
public static class Freezer
{
    const byte None = 0, Seen = 1, New = 2;
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <param name="apart">Meshes whose arrays are kept elsewhere: they come back empty.</param>
    public static Frozen Freeze(object root, HashSet<ArrayMesh>? apart = null)
    {
        using var stream = new MemoryStream(1 << 20);
        using var writer = new Out(stream) { Apart = apart };
        writer.Any(root);
        writer.Flush();
        return new Frozen(stream.GetBuffer(), (int)stream.Length, writer.Later);
    }

    /// <summary>
    /// A graph written down, but for the meshes' long arrays: they are most of it, nothing changes them once a mesh is
    /// laid out, and so they are only copied in when the file is made, by whoever makes it.
    /// </summary>
    public sealed class Frozen
    {
        readonly byte[] _small; readonly int _length;
        readonly List<(int At, int Size, Action<Memory<byte>> Copy)> _later;
        public readonly int Length;

        internal Frozen(byte[] small, int length, List<(int At, int Size, Action<Memory<byte>> Copy)> later)
        {
            (_small, _length, _later) = (small, length, later);
            Length = length;
            foreach (var (_, size, _) in later) Length = checked(Length + size);
        }

        /// <summary>The whole of it, as <see cref="Thaw"/> reads it.</summary>
        public void CopyTo(Memory<byte> to)
        {
            int from = 0, at = 0;
            foreach (var (stop, size, copy) in _later)
            {
                _small.AsMemory(from, stop - from).CopyTo(to[at..]);
                at += stop - from; from = stop;
                copy(to.Slice(at, size));
                at += size;
            }
            _small.AsMemory(from, _length - from).CopyTo(to[at..]);
        }

        public byte[] ToArray() { var all = new byte[Length]; CopyTo(all); return all; }
    }

    public static object? Thaw(byte[] bytes, int length)
    {
        using var reader = new In(new MemoryStream(bytes, 0, length, writable: false));
        var root = reader.Any();
        // The meshes last, across the cores: they are most of the work.
        System.Threading.Tasks.Parallel.ForEach(reader.Meshes, (m) => m.Data.Fill(m.Mesh));
        return root;
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, FieldInfo[]> _fields = new();
    static FieldInfo[] FieldsOf(Type type) => _fields.GetOrAdd(type, t =>
    {
        var all = new List<FieldInfo>();
        for (var at = t; at != null && at != typeof(object) && at != typeof(ValueType); at = at.BaseType) all.AddRange(at.GetFields(Fields));
        return all.ToArray();
    });

    static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, int> _prints = new();
    /// <summary>A type's fields, their order and their types, as a number that is the same on every machine: 0 for what is not ours.</summary>
    static int Print(Type type) => _prints.GetOrAdd(type, t =>
    {
        if (t.IsArray) return Print(t.GetElementType()!);
        if (t.Assembly != typeof(Freezer).Assembly && t.Assembly != typeof(Hearth.Core.Sim.Appearance).Assembly) return 0;
        uint hash = 2166136261;
        void Add(string text) { foreach (var c in text) hash = (hash ^ c) * 16777619; }
        if (t.IsEnum) foreach (var name in Enum.GetNames(t)) Add($"{name}={Convert.ToInt64(Enum.Parse(t, name))};");
        else foreach (var field in FieldsOf(t))
        {
            Add($"{field.Name}:{field.FieldType};");
            // (A plain value is written as its bytes: what is in it counts too.)
            if (field.FieldType.IsValueType && field.FieldType != t) Add($"{Print(field.FieldType)}");
        }
        return (int)hash;
    });

    /// <summary>The method of that name and shape: names hold from build to build, the numbers methods have do not.</summary>
    static MethodInfo Method(Type on, string shape)
    {
        foreach (var method in on.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            if (method.ToString() == shape) return method;
        throw new InvalidDataException($"{on} has no {shape}");
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, bool> _plain = new();
    /// <summary>A value with no reference in it: written as its bytes.</summary>
    static bool Bytes(Type type) => type.IsValueType && _plain.GetOrAdd(type, t =>
        !(bool)typeof(RuntimeHelpers).GetMethod(nameof(RuntimeHelpers.IsReferenceOrContainsReferences))!.MakeGenericMethod(t).Invoke(null, null)!);

    static bool Open(Type type) =>
        type.Assembly == typeof(Freezer).Assembly || type.Assembly == typeof(Hearth.Core.Sim.Appearance).Assembly
        || (type.IsGenericType && type.FullName!.StartsWith("System.ValueTuple`", StringComparison.Ordinal))
        || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>));

    static void Blit<T>(Out to, T[] a) where T : unmanaged
    {
        var bytes = MemoryMarshal.AsBytes(a.AsSpan());
        if (to.InMesh && bytes.Length > 4096) to.Leave(bytes.Length, m => MemoryMarshal.AsBytes(a.AsSpan()).CopyTo(m.Span));
        else to.Write(bytes);
    }
    static T[] Unblit<T>(In from, int n) where T : unmanaged
    {
        var a = new T[n];
        from.BaseStream.ReadExactly(MemoryMarshal.AsBytes(a.AsSpan()));
        return a;
    }
    static readonly MethodInfo BlitM = typeof(Freezer).GetMethod(nameof(Blit), BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly MethodInfo UnblitM = typeof(Freezer).GetMethod(nameof(Unblit), BindingFlags.Static | BindingFlags.NonPublic)!;

    /// <summary>The shaders the figures' materials already share, by their code: a thawed material takes the same one, so it needs no pipeline of its own.</summary>
    static readonly Dictionary<string, Shader> _shaders = new();
    static Shader ShaderOf(string code)
    {
        lock (_shaders)
        {
            if (_shaders.Count == 0)
                foreach (var p in typeof(Materials).GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    if (p.PropertyType == typeof(Shader) && p.GetValue(null) is Shader s) _shaders[Surfaces.CutOut.CodeOf(s)] = s;
            if (!_shaders.TryGetValue(code, out var shader)) _shaders[code] = shader = Surfaces.CutOut.Made(code);
            return shader;
        }
    }

    sealed class Out : BinaryWriter
    {
        readonly Dictionary<object, int> _seen = new(ReferenceEqualityComparer.Instance);
        readonly Dictionary<Type, int> _types = new();
        readonly List<string> _path = new();
        public HashSet<ArrayMesh>? Apart;
        /// <summary>In a mesh's arrays: the long ones are left for later.</summary>
        public bool InMesh;
        public readonly List<(int At, int Size, Action<Memory<byte>> Copy)> Later = new();
        public void Leave(int size, Action<Memory<byte>> copy) { Flush(); Later.Add(((int)BaseStream.Position, size, copy)); }
        public Out(Stream s) : base(s, Encoding.UTF8, leaveOpen: true) { }

        void Kind(Type type)
        {
            if (_types.TryGetValue(type, out var id)) { Write7BitEncodedInt(id); return; }
            Write7BitEncodedInt(0);
            _types[type] = _types.Count + 1;
            Write(type.AssemblyQualifiedName!);
            Write(Print(type));
        }

        NotSupportedException No(Type type) => new($"{type} at {string.Join('.', _path)}");

        public void Any(object? o)
        {
            if (o is null) { Write(None); return; }
            var type = o.GetType();
            if (!type.IsValueType)
            {
                if (_seen.TryGetValue(o, out var id)) { Write(Seen); Write7BitEncodedInt(id); return; }
                _seen[o] = _seen.Count;
            }
            Write(New);
            switch (o)
            {
                case HumanAsset: Kind(typeof(HumanAsset)); return;
                case string s: Kind(typeof(string)); Write(s); return;
                case Delegate d: Kind(typeof(Delegate)); Call(d); return;
                case ArrayMesh mesh: Kind(typeof(ArrayMesh)); Mesh(mesh); return;
                case Image image: Kind(typeof(Image)); Picture(image); return;
                case Shader shader: Kind(typeof(Shader)); Write(Surfaces.CutOut.CodeOf(shader)); return;
                case ImageTexture texture: Kind(typeof(ImageTexture)); using (var image = texture.GetImage()) Picture(image); return;
                case Material or Texture: Kind(type); Resource((Resource)o); return;
                case GodotObject or System.Reflection.MemberInfo or IntPtr or UIntPtr or Stream or System.Threading.Tasks.Task or System.Threading.Thread: throw No(type);
            }
            Kind(type);
            if (o is System.Text.Json.JsonElement json) { Write(json.GetRawText()); return; }
            if (type.IsPointer) throw No(type);
            if (Bytes(type)) { var one = Array.CreateInstance(type, 1); one.SetValue(o, 0); BlitM.MakeGenericMethod(type).Invoke(null, [this, one]); return; }
            if (o is Array array)
            {
                if (array.Rank != 1) throw No(type);
                Write7BitEncodedInt(array.Length);
                var of = type.GetElementType()!;
                if (Bytes(of)) { BlitM.MakeGenericMethod(of).Invoke(null, [this, array]); return; }
                for (int i = 0; i < array.Length; i++) Any(array.GetValue(i));
                return;
            }
            if (type == typeof(object)) return;
            if (type.IsGenericType && type.GetGenericTypeDefinition() is var def)
            {
                if (def == typeof(List<>) || def == typeof(HashSet<>))
                {
                    var items = new List<object?>();
                    foreach (var item in (IEnumerable)o) items.Add(item);
                    Write7BitEncodedInt(items.Count);
                    foreach (var item in items) Any(item);
                    return;
                }
                if (def == typeof(Dictionary<,>))
                {
                    var map = (IDictionary)o;
                    Write7BitEncodedInt(map.Count);
                    foreach (DictionaryEntry pair in map) { Any(pair.Key); Any(pair.Value); }
                    return;
                }
            }
            if (!Open(type)) throw No(type);
            bool was = InMesh;
            InMesh |= o is FigureMesh or PackedMesh;
            foreach (var field in FieldsOf(type)) { _path.Add(field.Name); Any(field.GetValue(o)); _path.RemoveAt(_path.Count - 1); }
            InMesh = was;
        }

        void Call(Delegate d)
        {
            var type = d.GetType();
            if (d.GetInvocationList().Length != 1 || d.Method.DeclaringType is not { } on || on.Assembly != typeof(Freezer).Assembly || d.Method.IsGenericMethod || on.IsGenericType) throw No(type);
            Kind(type);
            Kind(on);
            Write(d.Method.ToString()!);
            _path.Add(d.Method.Name);
            Any(d.Target);
            _path.RemoveAt(_path.Count - 1);
        }

        void Picture(Image image)
        {
            Write(image.GetWidth()); Write(image.GetHeight()); Write(image.HasMipmaps()); Write((int)image.GetFormat());
            var data = image.GetData();
            Write(data.Length); Write(data);
        }

        void Mesh(ArrayMesh mesh)
        {
            // (Read back from the renderer it would wait on it: only a mesh whose arrays were kept.)
            Any(Apart?.Contains(mesh) == true ? null : FigureMesh.Of(mesh) ?? throw No(typeof(ArrayMesh)));
            Any(MeshSource.PackedOf(mesh));
        }

        void Resource(Resource r)
        {
            var kept = new List<(string, Variant)>();
            foreach (var p in r.GetPropertyList())
            {
                if (((PropertyUsageFlags)(int)p["usage"] & PropertyUsageFlags.Storage) == 0) continue;
                var name = (string)p["name"];
                if (name is "script" or "resource_local_to_scene" or "resource_path" or "resource_name" or "resource_scene_unique_id") continue;
                var value = r.Get(name);
                if (value.VariantType == Variant.Type.Nil) continue;
                kept.Add((name, value));
            }
            Write(kept.Count);
            foreach (var (name, value) in kept)
            {
                Write(name);
                _path.Add(name);
                if (value.VariantType == Variant.Type.Object) { Write(true); Any(value.AsGodotObject()); }
                else { Write(false); var bytes = GD.VarToBytes(value); Write(bytes.Length); Write(bytes); }
                _path.RemoveAt(_path.Count - 1);
            }
        }
    }

    sealed class In : BinaryReader
    {
        readonly List<object?> _seen = new();
        readonly List<Type> _types = new();
        public readonly List<(ArrayMesh Mesh, FigureMesh Data)> Meshes = new();
        public In(Stream s) : base(s, Encoding.UTF8) { }

        Type Kind()
        {
            int id = Read7BitEncodedInt();
            if (id > 0) return _types[id - 1];
            var name = ReadString();
            var type = Type.GetType(name) ?? throw new InvalidDataException(name);
            if (ReadInt32() != Print(type)) throw new InvalidDataException($"{type} has changed");
            _types.Add(type);
            return type;
        }

        public object? Any()
        {
            switch (ReadByte())
            {
                case None: return null;
                case Seen: return _seen[Read7BitEncodedInt()];
            }
            // (An object takes its number before its fields are read, as it did when it was written.)
            int slot = -1;
            Type type;
            // The number belongs to references only: the type says which, and comes first.
            type = Kind();
            if (!type.IsValueType) { slot = _seen.Count; _seen.Add(null); }
            object? Set(object? o) { if (slot >= 0) _seen[slot] = o; return o; }
            if (type == typeof(HumanAsset)) return Set(HumanAsset.Shared);
            if (type == typeof(string)) return Set(ReadString());
            if (type == typeof(Delegate))
            {
                var kind = Kind(); var on = Kind();
                var method = Method(on, ReadString());
                var target = Any();
                return Set(target is null ? Delegate.CreateDelegate(kind, method) : Delegate.CreateDelegate(kind, target, method));
            }
            if (type == typeof(ArrayMesh))
            {
                var data = (FigureMesh?)Any();
                var packed = (PackedMesh?)Any();
                var mesh = new ArrayMesh { BlendShapeMode = Mesh.BlendShapeMode.Relative };
                if (data is not null) Meshes.Add((mesh, data));
                if (packed is not null) MeshSource.Lay(mesh, packed);
                return Set(mesh);
            }
            if (type == typeof(Image)) return Set(Picture());
            if (type == typeof(ImageTexture)) { var image = Picture(); var texture = ImageTexture.CreateFromImage(image); Surfaces.Pictures.LetGo(image); return Set(texture); }
            if (type == typeof(Shader)) return Set(ShaderOf(ReadString()));
            if (typeof(Resource).IsAssignableFrom(type))
            {
                var r = (Resource)Activator.CreateInstance(type)!;
                Set(r);
                int n = ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    var name = ReadString();
                    if (ReadBoolean()) r.Set(name, (GodotObject)Any()!);
                    else r.Set(name, GD.BytesToVar(ReadBytes(ReadInt32())));
                }
                return r;
            }
            if (type == typeof(System.Text.Json.JsonElement)) { using var json = System.Text.Json.JsonDocument.Parse(ReadString()); return json.RootElement.Clone(); }
            if (Bytes(type)) return ((Array)UnblitM.MakeGenericMethod(type).Invoke(null, [this, 1])!).GetValue(0);
            if (type.IsArray)
            {
                int n = Read7BitEncodedInt();
                var of = type.GetElementType()!;
                if (Bytes(of)) return Set(UnblitM.MakeGenericMethod(of).Invoke(null, [this, n]));
                var array = Array.CreateInstance(of, n);
                Set(array);
                for (int i = 0; i < n; i++) array.SetValue(Any(), i);
                return array;
            }
            if (type == typeof(object)) return Set(new object());
            if (type.IsGenericType && type.GetGenericTypeDefinition() is var def)
            {
                if (def == typeof(List<>))
                {
                    var list = (IList)Activator.CreateInstance(type)!;
                    Set(list);
                    for (int i = Read7BitEncodedInt(); i > 0; i--) list.Add(Any());
                    return list;
                }
                if (def == typeof(HashSet<>))
                {
                    var set = Activator.CreateInstance(type)!;
                    Set(set);
                    var add = type.GetMethod("Add")!;
                    for (int i = Read7BitEncodedInt(); i > 0; i--) add.Invoke(set, [Any()]);
                    return set;
                }
                if (def == typeof(Dictionary<,>))
                {
                    var map = (IDictionary)Activator.CreateInstance(type)!;
                    Set(map);
                    for (int i = Read7BitEncodedInt(); i > 0; i--) { var key = Any()!; map[key] = Any(); }
                    return map;
                }
            }
            var made = RuntimeHelpers.GetUninitializedObject(type);
            Set(made);
            foreach (var field in FieldsOf(type)) field.SetValue(made, Any());
            return made;
        }

        Image Picture()
        {
            int w = ReadInt32(), h = ReadInt32();
            bool mips = ReadBoolean();
            var format = (Image.Format)ReadInt32();
            return Image.CreateFromData(w, h, mips, format, ReadBytes(ReadInt32()));
        }
    }
}

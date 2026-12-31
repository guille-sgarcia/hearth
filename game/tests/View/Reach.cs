using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Hearth.Core.Tests.View;

/// <summary>
/// The code some methods can come to, read out of the compiled assemblies: every method called, every static field's
/// initialiser, and all that a made object could be asked for (its virtual methods, a lambda's or an iterator's body). It takes
/// in too much rather than too little; only a constant from another file leaves no trace, as the compiler writes it in place.
/// </summary>
sealed class Reach
{
    sealed class Built(PEReader file, MetadataReader read, MetadataReader lines)
    {
        public readonly PEReader File = file;
        public readonly MetadataReader Read = read, Lines = lines;
        public readonly Dictionary<(string Type, string Method), List<MethodDefinitionHandle>> Methods = new();
    }

    readonly List<Built> built = new();
    readonly HashSet<(Built, MethodDefinitionHandle)> reached = new();
    readonly HashSet<(Built, TypeDefinitionHandle)> made = new();
    readonly Queue<(Built In, MethodDefinitionHandle Method)> next = new();

    /// <summary>The source files come to.</summary>
    public readonly HashSet<string> Files = new(StringComparer.Ordinal);
    /// <summary>What is called outside these assemblies ("Godot.OS.GetCmdlineUserArgs"), and the types that call it.</summary>
    public readonly Dictionary<string, HashSet<string>> Outside = new(StringComparer.Ordinal);

    public Reach(params Assembly[] assemblies)
    {
        foreach (var one in assemblies)
        {
            var file = new PEReader(File.OpenRead(one.Location), PEStreamOptions.PrefetchEntireImage);
            var lines = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.ChangeExtension(one.Location, ".pdb")), MetadataStreamOptions.PrefetchMetadata).GetMetadataReader();
            var of = new Built(file, file.GetMetadataReader(), lines);
            foreach (var handle in of.Read.MethodDefinitions)
            {
                var method = of.Read.GetMethodDefinition(handle);
                var key = (NameOf(of.Read, method.GetDeclaringType()), of.Read.GetString(method.Name));
                if (!of.Methods.TryGetValue(key, out var same)) of.Methods[key] = same = new();
                same.Add(handle);
            }
            built.Add(of);
        }
    }

    public Reach From(string type, string method)
    {
        if (!Call(type, method)) throw new InvalidOperationException($"There is no {type}.{method} any more: name what cuts a figure now");
        while (next.TryDequeue(out var one)) Walk(one.In, one.Method);
        return this;
    }

    bool Call(string type, string method)
    {
        var found = false;
        foreach (var of in built)
        {
            if (!of.Methods.TryGetValue((type, method), out var same)) continue;
            foreach (var handle in same) Add(of, handle);
            found = true;
        }
        return found;
    }

    void Add(Built of, MethodDefinitionHandle handle)
    {
        if (!reached.Add((of, handle))) return;
        next.Enqueue((of, handle));
        Touch(of, of.Read.GetMethodDefinition(handle).GetDeclaringType());
    }

    /// <summary>A type is used: its static fields are set up.</summary>
    void Touch(Built of, TypeDefinitionHandle type)
    {
        if (of.Methods.TryGetValue((NameOf(of.Read, type), ".cctor"), out var set)) foreach (var one in set) Add(of, one);
    }

    /// <summary>One of a type is made: whatever may be asked of it by a name that is not here (an interface, a base) is taken in.</summary>
    void Make(Built of, TypeDefinitionHandle type)
    {
        if (!made.Add((of, type))) return;
        foreach (var one in of.Read.GetTypeDefinition(type).GetMethods())
            if ((of.Read.GetMethodDefinition(one).Attributes & MethodAttributes.Virtual) != 0) Add(of, one);
    }

    void Walk(Built of, MethodDefinitionHandle handle)
    {
        var debug = of.Lines.GetMethodDebugInformation(handle);
        foreach (var point in debug.GetSequencePoints()) if (!point.Document.IsNil) Files.Add(of.Lines.GetString(of.Lines.GetDocument(point.Document).Name).Replace('\\', '/'));
        var method = of.Read.GetMethodDefinition(handle);
        if (method.RelativeVirtualAddress == 0) return;
        var body = of.File.GetMethodBody(method.RelativeVirtualAddress);
        // (A struct is made without a call: its locals say so.)
        if (!body.LocalSignature.IsNil) foreach (var local in of.Read.GetStandaloneSignature(body.LocalSignature).DecodeLocalSignature(new Types(), 0)) foreach (var name in local) if (Find(name) is { } at) { Touch(at.In, at.Type); if (IsStruct(at.In, at.Type)) Make(at.In, at.Type); }
        var il = body.GetILReader();
        while (il.RemainingBytes > 0)
        {
            int op = il.ReadByte();
            if (op == 0xFE) op = 0xFE00 | il.ReadByte();
            var code = Codes[(ushort)op];
            switch (code.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar: il.ReadByte(); break;
                case OperandType.InlineVar: il.ReadInt16(); break;
                case OperandType.InlineI8 or OperandType.InlineR: il.ReadInt64(); break;
                case OperandType.InlineSwitch: for (var n = il.ReadInt32(); n > 0; n--) il.ReadInt32(); break;
                case OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineTok or OperandType.InlineType:
                    Follow(of, method, MetadataTokens.EntityHandle(il.ReadInt32()), code == OpCodes.Newobj);
                    break;
                default: il.ReadInt32(); break;
            }
        }
    }

    void Follow(Built of, MethodDefinition by, EntityHandle to, bool making)
    {
        switch (to.Kind)
        {
            case HandleKind.MethodSpecification: Follow(of, by, of.Read.GetMethodSpecification((MethodSpecificationHandle)to).Method, making); break;
            case HandleKind.MethodDefinition:
                Add(of, (MethodDefinitionHandle)to);
                if (making) Make(of, of.Read.GetMethodDefinition((MethodDefinitionHandle)to).GetDeclaringType());
                break;
            case HandleKind.FieldDefinition: Touch(of, of.Read.GetFieldDefinition((FieldDefinitionHandle)to).GetDeclaringType()); break;
            case HandleKind.TypeDefinition: Touch(of, (TypeDefinitionHandle)to); break;
            case HandleKind.MemberReference:
                var member = of.Read.GetMemberReference((MemberReferenceHandle)to);
                var name = of.Read.GetString(member.Name);
                if (TypeOf(of.Read, member.Parent) is not { } type) break;
                if (Find(type) is not { } at)
                {
                    if (!Outside.TryGetValue($"{type}.{name}", out var callers)) Outside[$"{type}.{name}"] = callers = new(StringComparer.Ordinal);
                    callers.Add(NameOf(of.Read, by.GetDeclaringType()).Split('+')[0]);
                    break;
                }
                Touch(at.In, at.Type);
                if (member.GetKind() == MemberReferenceKind.Method) Call(type, name);
                if (making) Make(at.In, at.Type);
                break;
        }
    }

    readonly Dictionary<string, (Built In, TypeDefinitionHandle Type)?> found = new(StringComparer.Ordinal);

    (Built In, TypeDefinitionHandle Type)? Find(string name)
    {
        if (found.TryGetValue(name, out var had)) return had;
        foreach (var of in built)
            foreach (var type in of.Read.TypeDefinitions)
                if (NameOf(of.Read, type) == name) return found[name] = (of, type);
        return found[name] = null;
    }

    static bool IsStruct(Built of, TypeDefinitionHandle type) => TypeOf(of.Read, of.Read.GetTypeDefinition(type).BaseType) == "System.ValueType";

    static string? TypeOf(MetadataReader read, EntityHandle handle) => handle.IsNil ? null : handle.Kind switch
    {
        HandleKind.TypeDefinition => NameOf(read, (TypeDefinitionHandle)handle),
        HandleKind.TypeReference => NameOf(read, (TypeReferenceHandle)handle),
        HandleKind.TypeSpecification => read.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(new Types(), 0).FirstOrDefault(),
        _ => null,
    };

    static string NameOf(MetadataReader read, TypeDefinitionHandle handle)
    {
        var type = read.GetTypeDefinition(handle);
        var outer = type.GetDeclaringType();
        return outer.IsNil ? $"{read.GetString(type.Namespace)}.{read.GetString(type.Name)}" : $"{NameOf(read, outer)}+{read.GetString(type.Name)}";
    }

    static string NameOf(MetadataReader read, TypeReferenceHandle handle)
    {
        var type = read.GetTypeReference(handle);
        return type.ResolutionScope.Kind == HandleKind.TypeReference ? $"{NameOf(read, (TypeReferenceHandle)type.ResolutionScope)}+{read.GetString(type.Name)}" : $"{read.GetString(type.Namespace)}.{read.GetString(type.Name)}";
    }

    static readonly Dictionary<ushort, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select((one) => (OpCode)one.GetValue(null)!).ToDictionary((one) => (ushort)one.Value);

    /// <summary>The types a signature names, the outermost first.</summary>
    sealed class Types : ISignatureTypeProvider<ImmutableArray<string>, int>
    {
        static readonly ImmutableArray<string> None = ImmutableArray<string>.Empty;
        public ImmutableArray<string> GetTypeFromDefinition(MetadataReader read, TypeDefinitionHandle handle, byte raw) => [NameOf(read, handle)];
        public ImmutableArray<string> GetTypeFromReference(MetadataReader read, TypeReferenceHandle handle, byte raw) => [NameOf(read, handle)];
        public ImmutableArray<string> GetTypeFromSpecification(MetadataReader read, int context, TypeSpecificationHandle handle, byte raw) => read.GetTypeSpecification(handle).DecodeSignature(this, context);
        public ImmutableArray<string> GetGenericInstantiation(ImmutableArray<string> of, ImmutableArray<ImmutableArray<string>> with) => of.AddRange(with.SelectMany((one) => one));
        public ImmutableArray<string> GetPrimitiveType(PrimitiveTypeCode code) => None;
        public ImmutableArray<string> GetSZArrayType(ImmutableArray<string> of) => of;
        public ImmutableArray<string> GetArrayType(ImmutableArray<string> of, ArrayShape shape) => of;
        public ImmutableArray<string> GetByReferenceType(ImmutableArray<string> of) => of;
        public ImmutableArray<string> GetPointerType(ImmutableArray<string> of) => of;
        public ImmutableArray<string> GetPinnedType(ImmutableArray<string> of) => of;
        public ImmutableArray<string> GetModifiedType(ImmutableArray<string> modifier, ImmutableArray<string> of, bool required) => of;
        public ImmutableArray<string> GetFunctionPointerType(MethodSignature<ImmutableArray<string>> signature) => None;
        public ImmutableArray<string> GetGenericMethodParameter(int context, int index) => None;
        public ImmutableArray<string> GetGenericTypeParameter(int context, int index) => None;
    }
}

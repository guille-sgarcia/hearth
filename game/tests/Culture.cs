using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Hearth.Core.Tests;

/// <summary>
/// Reads out of compiled code where text is made from a number or a date, or a number or a date from text, the way the machine's language does
/// it; and where text is compared or sorted that way. (Reading the source misses most of them: <c>$"{x}"</c> does not say what x is.)
/// </summary>
sealed class Culture : ISignatureTypeProvider<string, object?>
{
    /// <summary>One place: the class and method, and what it calls.</summary>
    public readonly record struct Place(string Type, string Method, string Calls);

    static readonly HashSet<string> Numbers = ["double", "float", "int", "uint", "long", "ulong", "short", "ushort", "byte", "sbyte", "System.Decimal", "System.DateTime", "System.DateTimeOffset", "System.TimeSpan", "System.DateOnly", "System.TimeOnly", "System.Half"];
    static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields().Select((one) => (OpCode)one.GetValue(null)!).ToDictionary((one) => one.Value);

    readonly MetadataReader _all;
    readonly PEReader _file;
    Culture(PEReader file) => (_file, _all) = (file, file.GetMetadataReader());

    public static List<Place> Places(string dll)
    {
        using var file = new PEReader(File.OpenRead(dll));
        return new Culture(file).Read();
    }

    static bool Number(string type) => Numbers.Contains(type) || (type.StartsWith("System.Nullable`1<", StringComparison.Ordinal) && Numbers.Contains(type["System.Nullable`1<".Length..^1]));

    List<Place> Read()
    {
        var found = new List<Place>();
        foreach (var handle in _all.MethodDefinitions)
        {
            var method = _all.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0) continue;
            var calls = Calls(_file.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!).ToList();
            var type = NameOf(_all.GetTypeDefinition(method.GetDeclaringType()));
            // (An interpolated string told whose way to write in: told once, it holds for all in the method that are built so; those not told are counted.)
            var untold = calls.Any((one) => one is { On: "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler", Name: ".ctor", Takes.Length: 2 });
            foreach (var call in calls)
                if (Asks(call, untold)) found.Add(new(type, _all.GetString(method.Name), $"{call.On}.{call.Name}{(call.Of.Length > 0 ? $"<{string.Join(",", call.Of)}>" : "")}({string.Join(",", call.Takes)})"));
        }
        return found;
    }

    static bool Asks(Call call, bool untold)
    {
        var told = call.Takes.Any((one) => one is "System.IFormatProvider" or "System.Globalization.CultureInfo" or "System.StringComparison" or "System.StringComparer") || call.Takes.Any((one) => one.StartsWith("System.Collections.Generic.IComparer`1", StringComparison.Ordinal));
        if (told) return false;
        var text = call.Takes.Length > 0 && call.Takes[0] is "string";
        return call.On switch
        {
            "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler" => untold && call.Name == "AppendFormatted" && call.Of.Any(Number),
            "System.Text.StringBuilder" => call.Name is "Append" or "Insert" && call.Takes.Any(Number) && !(call.Name == "Append" && call.Takes is ["int"]) || call.Name == "AppendFormat",
            "System.String" => call.Name is "Format" or "ToUpper" or "ToLower" or "Compare" or "CompareTo" || (text && call.Name is "StartsWith" or "EndsWith" or "IndexOf" or "LastIndexOf" && text),
            "System.Convert" => call.Name is "ToDouble" or "ToSingle" or "ToDecimal" or "ToDateTime" && text || call.Name == "ToString",
            "System.Linq.Enumerable" => call.Name is "OrderBy" or "OrderByDescending" or "ThenBy" or "ThenByDescending" && call.Of[^1] == "string" || call.Name is "Order" or "Min" or "Max" && call.Of is ["string"],
            "System.Array" => call.Name == "Sort" && call.Of.Length > 0 && call.Of[0] == "string" && call.Takes.Length == 1,
            _ when Number(Bare(call.On)) => call.Name is "ToString" or "Parse" or "TryParse" or "ParseExact" or "ToShortDateString" or "ToLongDateString" or "ToShortTimeString" or "ToLongTimeString",
            _ when call.On is "System.Collections.Generic.List`1<string>" => call.Name == "Sort" && call.Takes.Length == 0,
            _ => call.Name == ".ctor" && (call.On.StartsWith("System.Collections.Generic.SortedDictionary`2<string", StringComparison.Ordinal) || call.On is "System.Collections.Generic.SortedSet`1<string>" || call.On.StartsWith("System.Collections.Generic.SortedList`2<string", StringComparison.Ordinal)),
        };
    }
    static string Bare(string type) => type switch { "System.Double" => "double", "System.Single" => "float", "System.Int32" => "int", "System.UInt32" => "uint", "System.Int64" => "long", "System.UInt64" => "ulong", "System.Int16" => "short", "System.UInt16" => "ushort", "System.Byte" => "byte", "System.SByte" => "sbyte", _ => type };

    readonly record struct Call(string On, string Name, string[] Takes, string[] Of);

    IEnumerable<Call> Calls(byte[] il)
    {
        for (var at = 0; at < il.Length;)
        {
            short code = il[at++];
            if (code == 0xFE) code = (short)(0xFE00 | il[at++]);
            var op = Codes[code];
            switch (op.OperandType)
            {
                case OperandType.InlineMethod:
                    if (Read(System.Reflection.Metadata.Ecma335.MetadataTokens.EntityHandle(BitConverter.ToInt32(il, at)), []) is { } call) yield return call;
                    at += 4;
                    break;
                case OperandType.InlineSwitch: at += 4 + 4 * BitConverter.ToInt32(il, at); break;
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar: at++; break;
                case OperandType.InlineVar: at += 2; break;
                case OperandType.InlineI8 or OperandType.InlineR: at += 8; break;
                default: at += 4; break;
            }
        }
    }

    Call? Read(EntityHandle handle, string[] of)
    {
        if (handle.Kind == HandleKind.MethodSpecification)
        {
            var one = _all.GetMethodSpecification((MethodSpecificationHandle)handle);
            return Read(one.Method, one.DecodeSignature(this, null).ToArray());
        }
        if (handle.Kind != HandleKind.MemberReference) return null;
        var member = _all.GetMemberReference((MemberReferenceHandle)handle);
        if (member.GetKind() != MemberReferenceKind.Method) return null;
        var on = member.Parent.Kind switch
        {
            HandleKind.TypeReference => GetTypeFromReference(_all, (TypeReferenceHandle)member.Parent, 0),
            HandleKind.TypeSpecification => _all.GetTypeSpecification((TypeSpecificationHandle)member.Parent).DecodeSignature(this, null),
            _ => "",
        };
        return new(on, _all.GetString(member.Name), member.DecodeMethodSignature(this, null).ParameterTypes.ToArray(), of);
    }

    string NameOf(TypeDefinition type)
    {
        // (What the compiler makes for a lambda or an iterator belongs to the class it stands in.)
        while (type.GetDeclaringType() is { IsNil: false } outer) type = _all.GetTypeDefinition(outer);
        return $"{_all.GetString(type.Namespace)}.{_all.GetString(type.Name)}";
    }

    public string GetPrimitiveType(PrimitiveTypeCode code) => code switch
    {
        PrimitiveTypeCode.Double => "double", PrimitiveTypeCode.Single => "float", PrimitiveTypeCode.Int32 => "int", PrimitiveTypeCode.UInt32 => "uint", PrimitiveTypeCode.Int64 => "long", PrimitiveTypeCode.UInt64 => "ulong",
        PrimitiveTypeCode.Int16 => "short", PrimitiveTypeCode.UInt16 => "ushort", PrimitiveTypeCode.Byte => "byte", PrimitiveTypeCode.SByte => "sbyte", PrimitiveTypeCode.String => "string", _ => code.ToString(),
    };
    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte kind)
    {
        var type = reader.GetTypeReference(handle);
        return $"{reader.GetString(type.Namespace)}.{reader.GetString(type.Name)}";
    }
    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte kind) => reader.GetString(reader.GetTypeDefinition(handle).Name);
    public string GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte kind) => reader.GetTypeSpecification(handle).DecodeSignature(this, context);
    public string GetGenericInstantiation(string type, ImmutableArray<string> of) => $"{type}<{string.Join(",", of)}>";
    public string GetArrayType(string of, ArrayShape shape) => of + "[]";
    public string GetSZArrayType(string of) => of + "[]";
    public string GetByReferenceType(string of) => of;
    public string GetPointerType(string of) => of + "*";
    public string GetPinnedType(string of) => of;
    public string GetModifiedType(string modifier, string of, bool required) => of;
    public string GetFunctionPointerType(MethodSignature<string> signature) => "function";
    public string GetGenericMethodParameter(object? context, int index) => $"!!{index}";
    public string GetGenericTypeParameter(object? context, int index) => $"!{index}";
}

using Mono.Cecil;
using Mono.Cecil.Cil;

// Rewrites the GodotSharp.dll of an exported game so that what a call hands to the engine stays alive until the call is over.
//
// Godot 4.7's C# binding takes the bare native value out of an Array, Dictionary, StringName, NodePath, Variant or object and passes only that. In
// optimised code nothing then keeps the C# object alive, so the garbage collector may free it, and with it the native value, while the engine is still
// reading it: "Condition !success is true" at best, else a crash there or later, on the finalizer thread or as the game closes. Empty arrays that the
// binding makes for arguments left out have the same fault, so the game's own code cannot make up for it.
// https://github.com/godotengine/godot/issues/125198 ; the engine's own cure, not yet merged, does the same as this:
// https://github.com/godotengine/godot/pull/124820 . Drop this tool once the game is on a Godot that has it.
//
// A second fault of the same family: the native value lies inside the C# object, and to free it (or to ask an Array for its length) the binding gives the
// engine its address there (movable.DangerousSelfRef) without holding the object still. A collection on another thread may move the object just then, and the engine
// frees whatever lies in the old place: a crash in Array::~Array with a piece of somebody's mesh for a pointer. So the value is copied out first, and
// its place in the object emptied before the engine frees it.

// The binding the editor uses is compiled unoptimised, where everything lives until its method returns: there the fault cannot happen.

// It changes one file and no other, the one that comes with Godot 4.7.2: another Godot's binding has to be looked at first (is the fault still
// there? do the rules below still find every call?), then its SHA-256 goes here.
const string Known = "2afe2686aacfefac36da6601b59aeb05e560f06e4970cd5036100acd2ca4249d";
// And what comes out of it, byte for byte the same on every machine: a change to the rules below changes it, and is to be looked at and tested in a
// game before the new one goes here. (export.sh reads it here and compares what went into the game.)
const string Made = "abdf6e2c4bd238c3215ed951245d4dcf0fea04e1a358890062ada1d926d08a46";

var path = args[0];
const string Mark = "HearthKeptAlive";
static string Sum(string file) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();
var found = Sum(path);
if (found == Made) { Console.WriteLine($"{path}: already done"); return 0; }
int methods = 0, held = 0, copies = 0, freed = 0;
var temp = path + ".new";
using (var module = ModuleDefinition.ReadModule(path, new ReaderParameters { InMemory = true }))
{
    if (module.GetType("Godot", Mark) != null) throw new Exception($"{path} was changed before, and is not what this tool makes (SHA-256 {found}, not {Made})");
    if (found != Known) throw new Exception($"{path} is not the GodotSharp.dll this tool was written for (SHA-256 {found}, not {Known})");

    var objectType = module.TypeSystem.Object;
    var gc = new TypeReference("System", "GC", module, module.TypeSystem.CoreLibrary);
    var keep = new MethodReference("KeepAlive", module.TypeSystem.Void, gc) { Parameters = { new ParameterDefinition(objectType) } };
    var variant = module.GetType("Godot.Variant") ?? throw new Exception("no Godot.Variant");
    var disposer = variant.Fields.Single(f => f.Name == "_disposer");
    disposer.IsAssembly = true; // (Private as it comes, and read from everywhere in the binding here.)
    variant.Module.GetType("Godot.Variant/Disposer").IsNestedAssembly = true;
    string[] values = ["Godot.StringName", "Godot.NodePath", "Godot.Collections.Array", "Godot.Collections.Array`1", "Godot.Collections.Dictionary", "Godot.Collections.Dictionary`2"];
    foreach (var name in values) if (module.GetType(name) == null) throw new Exception("no " + name);

    bool Value(TypeReference type) => values.Contains(type.GetElementType().FullName);
    bool Wrapper(TypeReference type)
    {
        if (type is ByReferenceType or PointerType or GenericParameter) return false;
        if (type is ArrayType array) return array.ElementType.FullName == "Godot.Variant" || Wrapper(array.ElementType);
        if (Value(type)) return true;
        for (var t = type.GetElementType(); t is TypeDefinition d; t = d.BaseType?.GetElementType()) if (d.FullName == "Godot.GodotObject") return true;
        return false;
    }

    // The address of a value inside an object becomes the address of a copy.
    foreach (var type in module.GetTypes().ToList())
    foreach (var method in type.Methods.Where(m => m.HasBody))
    {
        if (type.FullName == "Godot.Callable") continue; // (A row of values, which it holds still itself.)
        var body = method.Body;
        var il = body.GetILProcessor();
        foreach (var call in body.Instructions.Where(i => i.Operand is MethodReference { Name: "get_DangerousSelfRef" }).ToList())
        {
            var inside = ((MethodReference)call.Operand).DeclaringType.Resolve();
            var value = inside.DeclaringType;
            var copied = new VariableDefinition(value);
            body.Variables.Add(copied);
            var take = inside.Methods.Single(m => m.Name == "op_Explicit" && m.ReturnType.FullName == value.FullName);
            var frees = call.Next?.Operand is MethodReference { Name: "Dispose" } free && free.DeclaringType.FullName == value.FullName;
            var all = new List<Instruction>();
            if (frees) all.Add(il.Create(OpCodes.Dup));
            all.AddRange([il.Create(OpCodes.Ldobj, inside), il.Create(OpCodes.Call, take), il.Create(OpCodes.Stloc, copied)]);
            if (frees) all.Add(il.Create(OpCodes.Initobj, inside));
            all.Add(il.Create(OpCodes.Ldloca, copied));
            var at = call;
            call.OpCode = all[0].OpCode; call.Operand = all[0].Operand;
            foreach (var next in all.Skip(1)) { il.InsertAfter(at, next); at = next; }
            copies++; if (frees) freed++;
        }
        foreach (var i in body.Instructions) if (i.OpCode.OperandType == OperandType.ShortInlineBrTarget) i.OpCode = Long(i.OpCode);
    }
    if (freed != 5) throw new Exception($"{freed} places that free a value inside an object, not the 5 there are (Array, Dictionary, StringName, NodePath, Variant)");

    foreach (var type in module.GetTypes().ToList())
    foreach (var method in type.Methods.Where(m => m.HasBody))
    {
        var body = method.Body;
        if (type.FullName == "Godot.GodotObject" && method.Name == "GetPtr") continue; // (Its callers do it, and it is on the way of every call.)
        if (!body.Instructions.Any(i => i.OpCode.FlowControl == FlowControl.Call)) continue;
        var last = new List<Func<Instruction[]>>();
        var il = body.GetILProcessor();

        // The object itself, and everything it was given.
        if (method.HasThis && !method.IsConstructor)
        {
            if (Wrapper(type)) last.Add(() => [il.Create(OpCodes.Ldarg_0)]);
            else if (type == variant) last.Add(() => [il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldfld, disposer)]);
        }
        foreach (var p in method.Parameters)
        {
            if (Wrapper(p.ParameterType)) last.Add(() => [il.Create(OpCodes.Ldarg, p)]);
            else if (p.ParameterType.FullName == "Godot.Variant") last.Add(() => [il.Create(OpCodes.Ldarg, p), il.Create(OpCodes.Ldfld, disposer)]);
        }
        // What it makes itself, for an argument left out.
        foreach (var made in body.Instructions.Where(i => i.OpCode == OpCodes.Newobj && Value(((MethodReference)i.Operand).DeclaringType)).ToList())
        {
            if (made.Next?.OpCode == OpCodes.Ret) continue;
            var local = new VariableDefinition(((MethodReference)made.Operand).DeclaringType);
            body.Variables.Add(local);
            var store = il.Create(OpCodes.Stloc, local);
            il.InsertAfter(made, store);
            il.InsertAfter(made, il.Create(OpCodes.Dup));
            last.Add(() => [il.Create(OpCodes.Ldloc, local)]);
        }
        if (last.Count == 0) continue;

        // Each way out becomes: keep them, then return. The old instruction is changed in place, so that jumps to it still lead here.
        foreach (var ret in body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
        {
            var at = ret;
            var all = last.SelectMany(l => l().Append(il.Create(OpCodes.Call, keep))).Append(il.Create(OpCodes.Ret)).ToList();
            ret.OpCode = all[0].OpCode; ret.Operand = all[0].Operand;
            foreach (var next in all.Skip(1)) { il.InsertAfter(at, next); at = next; }
        }
        methods++; held += last.Count;
        // Longer now: a short jump may no longer reach.
        foreach (var i in body.Instructions) if (i.OpCode.OperandType == OperandType.ShortInlineBrTarget) i.OpCode = Long(i.OpCode);
    }
    if (methods < 5000) throw new Exception($"only {methods} methods to change: this is not the binding the tool was written for");
    var mark = new TypeDefinition("Godot", Mark, TypeAttributes.NotPublic | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed, objectType);
    mark.Fields.Add(new FieldDefinition("From", FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.Literal | FieldAttributes.HasDefault, module.TypeSystem.String) { Constant = Known });
    module.Types.Add(mark);
    module.Write(temp);
}
if (Sum(temp) is var result && result != Made)
{
    File.Delete(temp);
    throw new Exception($"what came out is not what it should be (SHA-256 {result}, not {Made})");
}
File.Move(temp, path, overwrite: true);
Console.WriteLine($"{path} ({found}): {held} objects kept alive to the end of {methods} methods; {copies} values copied before the engine sees them, {freed} of them to be freed");
return 0;

static OpCode Long(OpCode code) => (OpCode)typeof(OpCodes).GetField(code.Code.ToString()[..^2])!.GetValue(null)!;

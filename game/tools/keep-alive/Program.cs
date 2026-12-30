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
// The binding the editor uses is compiled unoptimised, where everything lives until its method returns: there the fault cannot happen.

var path = args[0];
const string Mark = "HearthKeptAlive";
int methods = 0, held = 0;
var temp = path + ".new";
using (var module = ModuleDefinition.ReadModule(path, new ReaderParameters { InMemory = true }))
{
    if (module.GetType("Godot", Mark) != null) { Console.WriteLine($"{path}: already done"); return 0; }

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
    if (args.Contains("--name-the-end"))
    {
        // (To find what goes wrong as the engine closes: every object is named, with how often it is held, before it is given back.)
        var console = new TypeReference("System", "Console", module, new AssemblyNameReference("System.Console", new Version(8, 0, 0, 0)) { PublicKeyToken = [0xb0, 0x3f, 0x5f, 0x7f, 0x11, 0xd5, 0x0a, 0x3a] });
        module.AssemblyReferences.Add((AssemblyNameReference)console.Scope);
        MethodReference Say(TypeReference what) => new("WriteLine", module.TypeSystem.Void, console) { Parameters = { new ParameterDefinition(what) } };
        var close = module.GetType("Godot.DisposablesTracker").Methods.Single(m => m.Name == "OnGodotShuttingDownImpl");
        var counted = module.GetType("Godot.RefCounted");
        var il = close.Body.GetILProcessor();
        var free = close.Body.Instructions.First(i => i.OpCode == OpCodes.Callvirt && i.Operand is MethodReference { Name: "Dispose", DeclaringType.FullName: "Godot.GodotObject" });
        void Put(OpCode code, object? with = null) => il.InsertBefore(free, with switch { null => il.Create(code), MethodReference m => il.Create(code, m), TypeReference t => il.Create(code, t), Instruction i => il.Create(code, i), _ => throw new Exception() });
        Put(OpCodes.Dup); Put(OpCodes.Call, new MethodReference("GetType", new TypeReference("System", "Type", module, module.TypeSystem.CoreLibrary), objectType) { HasThis = true }); Put(OpCodes.Callvirt, new MethodReference("ToString", module.TypeSystem.String, objectType) { HasThis = true }); Put(OpCodes.Call, Say(module.TypeSystem.String));
        Put(OpCodes.Dup); Put(OpCodes.Isinst, counted); Put(OpCodes.Brfalse, free);
        Put(OpCodes.Dup); Put(OpCodes.Castclass, counted); Put(OpCodes.Callvirt, counted.Methods.Single(m => m.Name == "GetReferenceCount")); Put(OpCodes.Call, Say(module.TypeSystem.Int32));
        foreach (var i in close.Body.Instructions) if (i.OpCode.OperandType == OperandType.ShortInlineBrTarget) i.OpCode = Long(i.OpCode);
    }
    module.Types.Add(new TypeDefinition("Godot", Mark, TypeAttributes.NotPublic | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed, objectType));
    module.Write(temp);
}
File.Move(temp, path, overwrite: true);
Console.WriteLine($"{path}: {held} objects kept alive to the end of {methods} methods");
return 0;

static OpCode Long(OpCode code) => (OpCode)typeof(OpCodes).GetField(code.Code.ToString()[..^2])!.GetValue(null)!;

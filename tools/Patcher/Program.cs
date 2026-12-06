using Mono.Cecil;
using Mono.Cecil.Cil;

// usage: Patcher <pristine game dll> <output dll> <path to MelvorMods.Core.dll>
// Injects a module initializer that loads Core and calls MelvorMods.Core.Bootstrap.Initialize().
var (input, output, hookPath) = (args[0], args[1], args[2]);

var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(input))!);
var asm = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { AssemblyResolver = resolver });
var module = asm.MainModule;

var moduleType = module.Types.First(t => t.Name == "<Module>");
var cctor = moduleType.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic);
if (cctor == null)
{
    cctor = new MethodDefinition(".cctor",
        MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig |
        MethodAttributes.SpecialName | MethodAttributes.RTSpecialName,
        module.TypeSystem.Void);
    cctor.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
    moduleType.Methods.Add(cctor);
}
if (module.Types.Any(t => t.Name == "MelvorModsBootstrap")) { Console.WriteLine("already patched"); return; }

// static void MelvorModsBootstrap.Run(): load hook DLL and call StartupHook.Initialize(), swallowing errors
var boot = new TypeDefinition("", "MelvorModsBootstrap",
    TypeAttributes.Class | TypeAttributes.Sealed | TypeAttributes.Abstract | TypeAttributes.NotPublic,
    module.TypeSystem.Object);
module.Types.Add(boot);
var run = new MethodDefinition("Run", MethodAttributes.Static | MethodAttributes.Public, module.TypeSystem.Void);
boot.Methods.Add(run);

var asmType = module.ImportReference(typeof(System.Reflection.Assembly));
var loadFrom = module.ImportReference(typeof(System.Reflection.Assembly).GetMethod("LoadFrom", new[] { typeof(string) }));
var getType = module.ImportReference(typeof(System.Reflection.Assembly).GetMethod("GetType", new[] { typeof(string) }));
var getMethod = module.ImportReference(typeof(Type).GetMethod("GetMethod", new[] { typeof(string), typeof(System.Reflection.BindingFlags) }));
var invoke = module.ImportReference(typeof(System.Reflection.MethodBase).GetMethod("Invoke", new[] { typeof(object), typeof(object[]) }));
var exType = module.ImportReference(typeof(Exception));

var il = run.Body.GetILProcessor();
var tryStart = il.Create(OpCodes.Ldstr, hookPath);
il.Append(tryStart);
il.Append(il.Create(OpCodes.Call, loadFrom));
il.Append(il.Create(OpCodes.Ldstr, "MelvorMods.Core.Bootstrap"));
il.Append(il.Create(OpCodes.Callvirt, getType));
il.Append(il.Create(OpCodes.Ldstr, "Initialize"));
il.Append(il.Create(OpCodes.Ldc_I4, 60)); // Public|NonPublic|Static|Instance
il.Append(il.Create(OpCodes.Callvirt, getMethod));
il.Append(il.Create(OpCodes.Ldnull));
il.Append(il.Create(OpCodes.Ldnull));
il.Append(il.Create(OpCodes.Callvirt, invoke));
il.Append(il.Create(OpCodes.Pop));
var leave = il.Create(OpCodes.Leave, tryStart);
il.Append(leave);
var handler = il.Create(OpCodes.Pop);
il.Append(handler);
var leave2 = il.Create(OpCodes.Leave, tryStart);
il.Append(leave2);
var end = il.Create(OpCodes.Ret);
il.Append(end);
leave.Operand = end; leave2.Operand = end;
run.Body.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Catch)
{
    TryStart = tryStart, TryEnd = handler, HandlerStart = handler, HandlerEnd = end, CatchType = exType
});

// prepend call to Run() in the module initializer
var first = cctor.Body.Instructions[0];
var cil = cctor.Body.GetILProcessor();
cil.InsertBefore(first, cil.Create(OpCodes.Call, run));

asm.Write(output);
Console.WriteLine($"patched -> {output}");

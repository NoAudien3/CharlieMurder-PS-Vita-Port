// Print "assembly<TAB>module<TAB>entry" for every P/Invoke in the given assemblies.
using Mono.Cecil;
foreach (var path in args) {
  var mod = ModuleDefinition.ReadModule(path);
  foreach (var t in mod.GetTypes()) foreach (var m in t.Methods)
    if (m.IsPInvokeImpl && m.PInvokeInfo != null)
      Console.WriteLine($"{System.IO.Path.GetFileName(path)}\t{m.PInvokeInfo.Module.Name}\t{m.PInvokeInfo.EntryPoint ?? m.Name}");
}

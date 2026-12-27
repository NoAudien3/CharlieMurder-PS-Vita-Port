// For every `new RenderTarget2D(...)` in the module, print the method and the instructions computing the size args.
using Mono.Cecil; using Mono.Cecil.Cil;
var mod = ModuleDefinition.ReadModule(args[0]);
foreach (var t in mod.GetTypes()) foreach (var m in t.Methods) { if (!m.HasBody) continue;
  foreach (var i in m.Body.Instructions) if (i.OpCode == OpCodes.Newobj && i.Operand is MethodReference r && r.DeclaringType.Name.StartsWith("RenderTarget")) {
    var back = new List<string>(); var p = i.Previous;
    for (int k = 0; k < 14 && p != null; k++, p = p.Previous) back.Insert(0, p.OpCode + (p.Operand is FieldReference f ? " " + f.Name : p.Operand is MethodReference mr ? " " + mr.Name : p.Operand is int || p.Operand is float || p.Operand is sbyte ? " " + p.Operand : ""));
    Console.WriteLine($"{t.Name}::{m.Name} [{r.Parameters.Count} args] <- {string.Join(" | ", back)}"); } }

// List methods that read a given field (by "Type::field" substring)
using Mono.Cecil; using Mono.Cecil.Cil;
var mod = ModuleDefinition.ReadModule(args[0]);
foreach (var t in mod.GetTypes()) foreach (var m in t.Methods) { if (!m.HasBody) continue;
  int n = 0; foreach (var i in m.Body.Instructions) if (i.Operand is FieldReference f && (f.DeclaringType.Name + "::" + f.Name).Contains(args[1]) && (i.OpCode == OpCodes.Ldsfld || i.OpCode == OpCodes.Ldsflda || i.OpCode == OpCodes.Ldfld)) n++;
  if (n > 0) Console.WriteLine($"{t.FullName}::{m.Name} x{n}"); }

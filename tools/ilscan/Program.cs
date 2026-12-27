// List call sites of members whose full name matches a substring, with the ldstr constants just before them.
using Mono.Cecil; using Mono.Cecil.Cil;
var mod = ModuleDefinition.ReadModule(args[0]); var pat = args.Skip(1).ToArray();
foreach (var t in mod.GetTypes()) foreach (var m in t.Methods) {
  if (!m.HasBody) continue; var ins = m.Body.Instructions;
  for (int i = 0; i < ins.Count; i++) {
    if (ins[i].Operand is MethodReference mr && pat.Any(p => mr.FullName.Contains(p))) {
      var strs = new List<string>();
      for (int j = Math.Max(0, i - 12); j < i; j++) if (ins[j].OpCode == OpCodes.Ldstr) strs.Add((string)ins[j].Operand);
      Console.WriteLine($"{t.FullName}::{m.Name} -> {mr.DeclaringType.Name}::{mr.Name}({string.Join(",", mr.Parameters.Select(p => p.ParameterType.Name))}) strs=[{string.Join("|", strs)}]");
    }
  }
}

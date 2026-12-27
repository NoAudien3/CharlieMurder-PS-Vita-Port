// Dump IL of methods whose "Type::Name" contains a substring.
// "@str:X" -> list methods with ldstr containing X. "@eh" with arg2 filter -> methods with handlers.
using Mono.Cecil;
var mod = ModuleDefinition.ReadModule(args[0]);
foreach (var t in mod.GetTypes()) foreach (var m in t.Methods) {
  if (!m.HasBody) continue;
  var full = t.FullName + "::" + m.Name;
  if (args[1].StartsWith("@str:")) {
    var s = args[1].Substring(5);
    foreach (var i in m.Body.Instructions) if (i.Operand is string o && o.Contains(s)) Console.WriteLine($"{full}: {i}");
    continue;
  }
  if (full.Contains(args[1])) {
    Console.WriteLine($"== {full}");
    foreach (var h in m.Body.ExceptionHandlers) Console.WriteLine($"  EH {h.HandlerType} try {h.TryStart.Offset:x}-{h.TryEnd?.Offset:x} handler {h.HandlerStart.Offset:x} {h.CatchType}");
    foreach (var i in m.Body.Instructions) Console.WriteLine("  " + i);
  }
}

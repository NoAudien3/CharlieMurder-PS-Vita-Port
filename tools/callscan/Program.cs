// List call sites whose target's declaring type full name contains args[1]: "caller -> target"
using Mono.Cecil; using Mono.Cecil.Cil;
var mod = ModuleDefinition.ReadModule(args[0]);
var seen = new SortedDictionary<string,SortedSet<string>>();
foreach (var t in mod.GetTypes()) foreach (var m in t.Methods) { if (!m.HasBody) continue;
  foreach (var i in m.Body.Instructions) if (i.Operand is MemberReference r && r.DeclaringType != null && r.DeclaringType.FullName.Contains(args[1])) {
    var k = r.DeclaringType.Name + "::" + r.Name; if (!seen.ContainsKey(k)) seen[k] = new(); seen[k].Add(t.Name + "::" + m.Name); } }
foreach (var kv in seen) Console.WriteLine($"{kv.Key}  <- {string.Join(", ", kv.Value.Take(4))}{(kv.Value.Count>4?$" (+{kv.Value.Count-4})":"")}");

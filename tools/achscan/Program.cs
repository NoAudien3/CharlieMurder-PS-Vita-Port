// For each load of PlayerAchievements::achievement followed by ldc.i4 K ... (ldelem) ... call Unlock, print method -> K
using Mono.Cecil; using Mono.Cecil.Cil;
var mod = ModuleDefinition.ReadModule(args[0]);
var res = new SortedDictionary<int, SortedSet<string>>();
foreach (var t in mod.GetTypes()) foreach (var m in t.Methods) { if (!m.HasBody) continue;
  var ins = m.Body.Instructions;
  for (int i = 0; i < ins.Count; i++) if (ins[i].Operand is FieldReference f && f.Name == "achievement" && f.DeclaringType.Name == "PlayerAchievements") {
    var n = ins[i].Next; int k = -1;
    if (n.OpCode == OpCodes.Ldc_I4_S) k = (sbyte)n.Operand; else if (n.OpCode == OpCodes.Ldc_I4) k = (int)n.Operand;
    else if (n.OpCode.Code >= Code.Ldc_I4_0 && n.OpCode.Code <= Code.Ldc_I4_8) k = n.OpCode.Code - Code.Ldc_I4_0;
    // look ahead for the call
    string what = "?"; var p = n; for (int j = 0; j < 6 && p != null; j++, p = p.Next) if (p.OpCode == OpCodes.Callvirt || p.OpCode == OpCodes.Call) { what = ((MethodReference)p.Operand).Name; break; } else if (p.OpCode == OpCodes.Ldfld || p.OpCode == OpCodes.Stfld) { what = (p.OpCode == OpCodes.Ldfld ? "read " : "write ") + ((FieldReference)p.Operand).Name; break; }
    if (!res.ContainsKey(k)) res[k] = new(); res[k].Add($"{t.Name}::{m.Name}:{what}"); } }
foreach (var kv in res) Console.WriteLine($"{kv.Key}: {string.Join(", ", kv.Value.Where(s => !s.StartsWith("PlayerAchievements")))}");

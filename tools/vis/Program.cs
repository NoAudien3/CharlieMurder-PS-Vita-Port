using Mono.Cecil;
var mod = ModuleDefinition.ReadModule(args[0]);
foreach (var spec in args.Skip(1)) { var p = spec.Split("::"); var t = mod.GetType(p[0]);
  if (t == null) { Console.WriteLine($"{spec}: type missing"); continue; }
  string tv = t.IsPublic || t.IsNestedPublic ? "public" : "NONPUBLIC";
  if (p.Length == 1) { Console.WriteLine($"{spec}: type {tv}"); continue; }
  var f = t.Fields.FirstOrDefault(x => x.Name == p[1]); var ms = t.Methods.Where(x => x.Name == p[1]).ToList();
  if (f != null) Console.WriteLine($"{spec}: type {tv}, field {(f.IsPublic ? "public" : "NONPUBLIC")} static={f.IsStatic} {f.FieldType.Name}");
  foreach (var m in ms) Console.WriteLine($"{spec}: type {tv}, method {(m.IsPublic ? "public" : "NONPUBLIC")} static={m.IsStatic} ({string.Join(",", m.Parameters.Select(q => q.ParameterType.Name))})");
  if (f == null && ms.Count == 0) Console.WriteLine($"{spec}: member missing"); }

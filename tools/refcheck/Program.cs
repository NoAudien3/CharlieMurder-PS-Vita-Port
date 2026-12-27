// Resolve every TypeRef/MemberRef of an assembly against a set of directories; print the ones that fail.
using Mono.Cecil;
var target = args[0]; var dirs = args.Skip(1).ToArray();
var res = new DefaultAssemblyResolver(); foreach (var d in dirs) res.AddSearchDirectory(d);
var mod = ModuleDefinition.ReadModule(target, new ReaderParameters { AssemblyResolver = res });
int bad = 0, ok = 0;
foreach (var t in mod.GetTypeReferences()) { try { if (t.Resolve() == null) { Console.WriteLine("TYPE  " + t.FullName + "  [" + t.Scope + "]"); bad++; } else ok++; } catch (Exception e) { Console.WriteLine("TYPE! " + t.FullName + " " + e.GetType().Name); bad++; } }
foreach (var m in mod.GetMemberReferences()) {
  if (m.DeclaringType is ArrayType) continue;
  try { var r = m is MethodReference mr ? (IMemberDefinition)mr.Resolve() : ((FieldReference)m).Resolve(); if (r == null) { Console.WriteLine("MEMBER " + m.FullName + "  [" + m.DeclaringType.Scope + "]"); bad++; } else ok++; }
  catch (Exception e) { Console.WriteLine("MEMBER! " + m.FullName + " " + e.GetType().Name + ": " + e.Message); bad++; }
}
Console.WriteLine($"resolved {ok}, unresolved {bad}");

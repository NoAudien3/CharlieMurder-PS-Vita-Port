// CM-VITA: type-level assembly closure. Starting from the roots, resolve every TypeRef (following type
// forwards through facades) and collect the assemblies that actually DEFINE a used type, plus the facades
// a referencing assembly must load to reach them. Prints file names, CoreLib first.
using Mono.Cecil;
var dir = args[0]; var roots = args.Skip(1).ToArray();
var res = new DefaultAssemblyResolver(); res.AddSearchDirectory(dir);
var rp = new ReaderParameters { AssemblyResolver = res };
var files = Directory.GetFiles(dir).Where(f => f.EndsWith(".dll") || f.EndsWith(".exe"))
  .ToDictionary(f => Path.GetFileNameWithoutExtension(f), f => f);
var need = new HashSet<string>(); var done = new HashSet<string>(); var todo = new Queue<string>();
foreach (var r in roots) todo.Enqueue(Path.GetFileNameWithoutExtension(r));
while (todo.Count > 0) {
  var a = todo.Dequeue(); if (!done.Add(a)) continue;
  if (!files.TryGetValue(a, out var path)) { Console.Error.WriteLine("missing " + a); continue; }
  need.Add(a);
  var mod = ModuleDefinition.ReadModule(path, rp);
  foreach (var t in mod.GetTypeReferences()) {
    // the scope the reference names must load (often a facade), and the assembly that defines the type
    if (t.Scope is AssemblyNameReference anr && files.ContainsKey(anr.Name)) need.Add(anr.Name);
    TypeDefinition td = null; try { td = t.Resolve(); } catch { }
    if (td != null) todo.Enqueue(td.Module.Assembly.Name.Name);
  }
  // custom attribute ctor args can name types by string; members' declaring types already covered above
}
// facades named only as scopes still need their own forwards' targets loadable: those were enqueued via Resolve
foreach (var a in need.OrderBy(a => a == "System.Private.CoreLib" ? "" : a.ToLowerInvariant())) Console.WriteLine(Path.GetFileName(files[a]));

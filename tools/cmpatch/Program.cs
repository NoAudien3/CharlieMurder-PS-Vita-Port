// CM-VITA: port patches applied to the build's copy of CharlieMurder.exe (the original file is untouched).
//  bloom-quarter: BloomComponent::CreateTargs makes its two blur targets at screen/4 instead of screen/2.
//                 The blur offsets are derived from the target size, so only the resolution changes.
//  ps-icons: PlayStation button icons for the Vita pad (see below).
//  rear-touch option: settings menu item choosing front screen or rear pad for LT/RT (see below).
//  no-keyboard: no slot is treated as a keyboard player; empty slots show PlayStation prompts (see below).
//  achievements: pop-ups and an achievements list drawn by CMAddons.dll (see below).
//  ui-scale: HUD, startup logos and results screen laid out at 1280x720 and shrunk to fit (see below).
//  --profile FNA.dll: wraps Game1.Update/Draw/DrawGame and every game method they call directly
//                 with Microsoft.Xna.Framework.CMProf.Enter/Exit (inclusive timings in the log).
using Mono.Cecil; using Mono.Cecil.Cil; using Mono.Cecil.Rocks;
var path = args[0];
var resolver = new DefaultAssemblyResolver(); resolver.AddSearchDirectory(Path.GetDirectoryName(path)!);
var mod = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(path)), new ReaderParameters { AssemblyResolver = resolver });
int n = 0;
foreach (var t in mod.GetTypes()) foreach (var m in t.Methods) {
  if (t.FullName == "Yuki_Win.gameRender.bloom.BloomComponent" && m.Name == "CreateTargs" && m.HasBody)
    foreach (var i in m.Body.Instructions)
      if (i.OpCode == OpCodes.Ldc_I4_2 && i.Next != null && i.Next.OpCode == OpCodes.Div) { i.OpCode = OpCodes.Ldc_I4_4; n++; }
}
if (n != 4) { Console.Error.WriteLine($"cmpatch: expected 4 bloom divisors, found {n}"); return 1; }
Console.WriteLine($"cmpatch: bloom-quarter applied ({n} divisors)");



// ps-icons: flibitPort::UpdateInput sets a newly connected pad's icon type to PlayStation (1) only for DualShock 4/5
// ids and to Xbox (0) otherwise; on the Vita the pad is always PlayStation-style, so the Xbox branch stores 1 too.
int ps = 0;
foreach (var t in mod.GetTypes()) foreach (var m in t.Methods) {
  if (t.FullName != "flibitPort" || m.Name != "UpdateInput" || !m.HasBody) continue;
  foreach (var i in m.Body.Instructions)
    if (i.OpCode == OpCodes.Ldsfld && (i.Operand as FieldReference)?.Name == "gamepadTypes" &&
        i.Next?.Next?.OpCode == OpCodes.Ldc_I4_0 && i.Next.Next.Next?.OpCode == OpCodes.Stelem_I4) { i.Next.Next.OpCode = OpCodes.Ldc_I4_1; ps++; }
}
if (ps != 1) { Console.Error.WriteLine($"cmpatch: expected 1 gamepad-type store, found {ps}"); return 1; }
Console.WriteLine("cmpatch: ps-icons applied");

// no-keyboard: flibitPort::UpdateInput marks the first slot without a pad as the keyboard player, so menus drawn
// for that slot (e.g. the main menu before any button is pressed) show "(Space) Accept"-style keyboard prompts.
// The Vita has no keyboard: that store ("isKeyboard[i] = true") becomes "gamepadTypes[i] = PlayStation" instead,
// so empty slots show PlayStation buttons and no slot is ever a keyboard.
{
  int kb = 0;
  var m = mod.GetType("flibitPort").Methods.First(x => x.Name == "UpdateInput");
  var gpTypes = mod.GetType("flibitPort").Fields.First(f => f.Name == "gamepadTypes");
  foreach (var i in m.Body.Instructions)
    if (i.OpCode == OpCodes.Ldsfld && (i.Operand as FieldReference)?.Name == "isKeyboard" &&
        i.Next?.OpCode == OpCodes.Ldloc_0 && i.Next.Next?.OpCode == OpCodes.Ldc_I4_1 && i.Next.Next.Next?.OpCode == OpCodes.Stelem_I1) {
      i.Operand = gpTypes; i.Next.Next.Next.OpCode = OpCodes.Stelem_I4; kb++;
    }
  if (kb != 1) { Console.Error.WriteLine($"cmpatch: no-keyboard: expected 1 keyboard store, found {kb}"); return 1; }
  Console.WriteLine("cmpatch: no-keyboard applied");
}

// rear-touch option: the Settings menu's VIBRATION item (the Vita has no rumble) becomes "L2 R2 L3 R3: FRONT TOUCH /
// BACK TOUCH" (which touch surface acts as LT/RT and L3/R3: top two-thirds of each side LT/RT, bottom third L3/R3). The value is the game's own CurrentVibration (0 = first entry),
// saved in config.ini as before; every store to it is followed by GamePad.SetTriggerTouchRearEXT(value != 0).
{
  var fnaMod = ModuleDefinition.ReadModule(Path.Combine(Path.GetDirectoryName(path)!, "FNA.dll"));
  var setRear = fnaMod.GetType("Microsoft.Xna.Framework.Input.GamePad").Methods.First(x => x.Name == "SetTriggerTouchRearEXT");
  var setRearRef = mod.ImportReference(setRear);
  int labels = 0, stores = 0;
  foreach (var t in mod.GetTypes()) foreach (var m in t.Methods.ToList()) {
    if (!m.HasBody) continue;
    var il = m.Body.GetILProcessor();
    if (t.FullName == "CharlieWin.menu.levels.Settings" && m.IsConstructor) {
      foreach (var i in m.Body.Instructions.ToList()) {
        if (i.OpCode == OpCodes.Call && (i.Operand as MethodReference)?.Name == "get_pc_vibration") {
          i.OpCode = OpCodes.Ldstr; i.Operand = "L2 R2 L3 R3"; labels++;
          var v = i.Next;
          if (v?.OpCode == OpCodes.Ldstr && (string)v.Operand == ": ON") v.Operand = ": FRONT TOUCH";
          else if (v?.OpCode == OpCodes.Ldstr && (string)v.Operand == ": OFF") v.Operand = ": BACK TOUCH";
        }
      }
    }
    var fieldStores = m.Body.Instructions.Where(i => i.OpCode == OpCodes.Stsfld && (i.Operand as FieldReference)?.Name == "CurrentVibration"
      && (i.Operand as FieldReference)?.DeclaringType.Name == "flibitPort").ToList();
    foreach (var st in fieldStores) {
      var fld = (FieldReference) st.Operand;
      var a = il.Create(OpCodes.Ldsfld, fld); var b = il.Create(OpCodes.Ldc_I4_0); var c = il.Create(OpCodes.Cgt_Un); var d = il.Create(OpCodes.Call, setRearRef);
      il.InsertAfter(st, d); il.InsertAfter(st, c); il.InsertAfter(st, b); il.InsertAfter(st, a);
      stores++;
    }
    if (fieldStores.Count > 0) { m.Body.SimplifyMacros(); m.Body.OptimizeMacros(); }
  }
  if (labels != 2 || stores < 2) { Console.Error.WriteLine($"cmpatch: rear-touch option: labels {labels}, stores {stores}"); return 1; }
  Console.WriteLine($"cmpatch: rear-touch option applied (labels {labels}, stores {stores})");
}

// ui-scale: screens whose art is laid out for 1280x720 at a fixed size (player HUD panels, the startup logos,
// the stage results screen) are drawn in a virtual 1280x720 space and shrunk to the real screen. On entry the
// method sets ScrollManager.screenSize to 1280x720 and SpriteBatch.SetUIScaleEXT(real/1280, real/720); on every
// return it restores both (nesting-safe). World rendering is untouched.
{
  var fnaMod = ModuleDefinition.ReadModule(Path.Combine(Path.GetDirectoryName(path)!, "FNA.dll"));
  var sb = fnaMod.GetType("Microsoft.Xna.Framework.Graphics.SpriteBatch");
  var setUi = mod.ImportReference(sb.Methods.First(x => x.Name == "SetUIScaleEXT"));
  var clearUi = mod.ImportReference(sb.Methods.First(x => x.Name == "ClearUIScaleEXT"));
  var fp = mod.GetType("flibitPort");
  var scroll = mod.GetType("MapEdit.ScrollManager");
  var screenSize = scroll.Fields.First(f => f.Name == "screenSize");
  var vec2 = screenSize.FieldType;
  var vx = mod.ImportReference(vec2.Resolve().Fields.First(f => f.Name == "X"));
  var vy = mod.ImportReference(vec2.Resolve().Fields.First(f => f.Name == "Y"));
  var depth = new FieldDefinition("CM_uiDepth", FieldAttributes.Static | FieldAttributes.Public, mod.TypeSystem.Int32);
  var saved = new FieldDefinition("CM_uiSaved", FieldAttributes.Static | FieldAttributes.Public, vec2);
  fp.Fields.Add(depth); fp.Fields.Add(saved);

  var begin = new MethodDefinition("CM_UIBegin", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, mod.TypeSystem.Void);
  { var il = begin.Body.GetILProcessor(); var end = il.Create(OpCodes.Ret);
    il.Emit(OpCodes.Ldsfld, depth); il.Emit(OpCodes.Ldc_I4_1); il.Emit(OpCodes.Add); il.Emit(OpCodes.Dup); il.Emit(OpCodes.Stsfld, depth);
    il.Emit(OpCodes.Ldc_I4_1); il.Emit(OpCodes.Bne_Un, end);
    il.Emit(OpCodes.Ldsfld, screenSize); il.Emit(OpCodes.Stsfld, saved);
    il.Emit(OpCodes.Ldsflda, screenSize); il.Emit(OpCodes.Ldc_R4, 1280f); il.Emit(OpCodes.Stfld, vx);
    il.Emit(OpCodes.Ldsflda, screenSize); il.Emit(OpCodes.Ldc_R4, 720f); il.Emit(OpCodes.Stfld, vy);
    il.Emit(OpCodes.Ldsflda, saved); il.Emit(OpCodes.Ldfld, vx); il.Emit(OpCodes.Ldc_R4, 1280f); il.Emit(OpCodes.Div);
    il.Emit(OpCodes.Ldsflda, saved); il.Emit(OpCodes.Ldfld, vy); il.Emit(OpCodes.Ldc_R4, 720f); il.Emit(OpCodes.Div);
    il.Emit(OpCodes.Call, setUi);
    il.Append(end); }
  var endM = new MethodDefinition("CM_UIEnd", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, mod.TypeSystem.Void);
  { var il = endM.Body.GetILProcessor(); var end = il.Create(OpCodes.Ret);
    il.Emit(OpCodes.Ldsfld, depth); il.Emit(OpCodes.Ldc_I4_1); il.Emit(OpCodes.Sub); il.Emit(OpCodes.Dup); il.Emit(OpCodes.Stsfld, depth);
    il.Emit(OpCodes.Brtrue, end);
    il.Emit(OpCodes.Ldsfld, saved); il.Emit(OpCodes.Stsfld, screenSize);
    il.Emit(OpCodes.Call, clearUi);
    il.Append(end); }
  fp.Methods.Add(begin); fp.Methods.Add(endM);

  var targets = new (string type, string method)[] {
    ("CharlieWin.Player", "Draw"), ("CharlieWin.map.PostScreen", "Draw"), ("CharlieWin.map.PostScreen", "Init"),
    ("CharlieWin.loading.Loader", "Draw") };
  int wrapped = 0;
  foreach (var (tn, mn) in targets) {
    var t = mod.GetType(tn);
    foreach (var m in t.Methods.Where(x => x.Name == mn && x.HasBody).ToList()) {
      var body = m.Body; body.SimplifyMacros();
      var il = body.GetILProcessor();
      foreach (var r in body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList()) {
        var call = il.Create(OpCodes.Call, endM);
        il.InsertBefore(r, call);
        foreach (var i in body.Instructions) {
          if (i.Operand == r && i != call) i.Operand = call;
          else if (i.Operand is Instruction[] arr) for (int k = 0; k < arr.Length; k++) if (arr[k] == r) arr[k] = call;
        }
        foreach (var h in body.ExceptionHandlers) { if (h.TryEnd == r) h.TryEnd = call; if (h.HandlerEnd == r) h.HandlerEnd = call; }
      }
      il.InsertBefore(body.Instructions[0], il.Create(OpCodes.Call, begin));
      body.OptimizeMacros();
      wrapped++;
      Console.WriteLine($"cmpatch: ui-scale wraps {tn}::{mn}");
    }
  }
  if (wrapped < 4) { Console.Error.WriteLine($"cmpatch: ui-scale: only {wrapped} methods wrapped"); return 1; }
}

// achievements: (1) Game1.Draw ends with CMAddons.Hooks.Draw() (achievement pop-ups and the achievements list, see
// CMAddons.dll); (2) AchievementDef.Read, which re-awards what a loaded character already has, runs inside
// CMAchievements.BeginSilent/EndSilent so those are recorded without pop-ups.
{
  var dir = Path.GetDirectoryName(path)!;
  var addons = ModuleDefinition.ReadModule(Path.Combine(dir, "CMAddons.dll"));
  var hook = mod.ImportReference(addons.GetType("CMAddons.Hooks").Methods.First(x => x.Name == "Draw"));
  var steam = ModuleDefinition.ReadModule(Path.Combine(dir, "FNA.Steamworks.dll"));
  var ach = steam.GetType("Steamworks.CMAchievements");
  var bs = mod.ImportReference(ach.Methods.First(x => x.Name == "BeginSilent"));
  var es = mod.ImportReference(ach.Methods.First(x => x.Name == "EndSilent"));
  var g1 = mod.GetType("CharlieWin.Game1");
  var draw = g1.Methods.First(x => x.Name == "Draw" && x.Parameters.Count == 1 && x.Parameters[0].ParameterType.Name == "GameTime");
  int hooks = 0;
  { var il = draw.Body.GetILProcessor();
    foreach (var r in draw.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList()) {
      var c = il.Create(OpCodes.Call, hook); il.InsertBefore(r, c);
      foreach (var i in draw.Body.Instructions) if (i.Operand == r && i != c) i.Operand = c;
      hooks++; } }
  var read = mod.GetType("CharlieWin.achievements.AchievementDef").Methods.First(x => x.Name == "Read" && x.HasBody);
  { var body = read.Body; body.SimplifyMacros(); var il = body.GetILProcessor();
    foreach (var r in body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList()) {
      var c = il.Create(OpCodes.Call, es); il.InsertBefore(r, c);
      foreach (var i in body.Instructions) if (i.Operand == r && i != c) i.Operand = c; }
    il.InsertBefore(body.Instructions[0], il.Create(OpCodes.Call, bs)); body.OptimizeMacros(); }
  if (hooks < 1) { Console.Error.WriteLine("cmpatch: achievements: no return in Game1.Draw"); return 1; }
  Console.WriteLine("cmpatch: achievements hooked (pop-ups and list in Game1.Draw, silent re-awards on load)");
}

if (args.Length >= 3 && args[1] == "--profile") {
  var fna = ModuleDefinition.ReadModule(args[2]);
  var prof = fna.GetType("Microsoft.Xna.Framework.CMProf");
  var enter = mod.ImportReference(prof.Methods.First(x => x.Name == "Enter"));
  var exit = mod.ImportReference(prof.Methods.First(x => x.Name == "Exit"));
  var init = mod.ImportReference(prof.Methods.First(x => x.Name == "Init"));
  var game1 = mod.GetType("CharlieWin.Game1");
  var roots = game1.Methods.Where(x => x.HasBody && (x.Name == "Update" || x.Name == "Draw" || x.Name == "DrawGame")).ToList();
  var set = new List<MethodDefinition>(roots);
  foreach (var r in roots) foreach (var i in r.Body.Instructions)
    if ((i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) && i.Operand is MethodReference mr && mr.Module == mod) {
      var md = mr.Resolve(); if (md != null && md.HasBody && md.Module == mod && !md.IsConstructor && !set.Contains(md) && md.Body.Instructions.Count > 8) set.Add(md);
    }
  // second and third levels below the expensive draw routines
  var deep = set.Where(x => (x.DeclaringType.Name == "GameMap" || x.DeclaringType.Name == "DrawMgr") && x.Name == "Draw").ToList();
  for (int level = 0; level < 2; level++) {
    var next = new List<MethodDefinition>();
    foreach (var r in deep) foreach (var i in r.Body.Instructions)
      if ((i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) && i.Operand is MethodReference mr2 && mr2.Module == mod) {
        var md = mr2.Resolve(); if (md != null && md.HasBody && md.Module == mod && !md.IsConstructor && !set.Contains(md) && md.Body.Instructions.Count > 8) { set.Add(md); next.Add(md); }
      }
    deep = next;
  }
  var names = new List<string>();
  foreach (var m in set) {
    int id = names.Count; names.Add(m.DeclaringType.Name + "." + m.Name);
    var body = m.Body; body.SimplifyMacros(); var il = body.GetILProcessor();
    var first = body.Instructions[0];
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4, id)); il.InsertBefore(first, il.Create(OpCodes.Call, enter));
    foreach (var ret in body.Instructions.Where(x => x.OpCode == OpCodes.Ret).ToList()) {
      // keep branch targets pointing at the epilogue: turn the ret into the first epilogue instruction
      ret.OpCode = OpCodes.Ldc_I4; ret.Operand = id;
      var c = il.Create(OpCodes.Call, exit); il.InsertAfter(ret, c); il.InsertAfter(c, il.Create(OpCodes.Ret));
    }
    body.OptimizeMacros();
  }
  // call-site timing inside the heaviest routines: every call they make gets "Caller>Callee" inclusive time
  foreach (var m in set.Where(x => (x.DeclaringType.FullName == "MapEdit.map.Map" && x.Name == "Draw") || (x.DeclaringType.Name == "DrawMgr" && x.Name == "Draw")).ToList()) {
    var body = m.Body; body.SimplifyMacros(); var il = body.GetILProcessor();
    foreach (var ins in body.Instructions.ToList()) {
      if ((ins.OpCode != OpCodes.Call && ins.OpCode != OpCodes.Callvirt) || !(ins.Operand is MethodReference cr)) continue;
      if (cr.DeclaringType.Name == "CMProf") continue;
      if (ins.Previous != null && ins.Previous.OpCode == OpCodes.Constrained) continue;
      string key = m.DeclaringType.Name + "." + m.Name + ">" + cr.DeclaringType.Name + "." + cr.Name;
      int id = names.IndexOf(key); if (id < 0) { id = names.Count; names.Add(key); }
      // Enter goes right before the call (arguments are already on the stack: Enter takes and returns nothing net)
      il.InsertBefore(ins, il.Create(OpCodes.Ldc_I4, id)); il.InsertBefore(ins, il.Create(OpCodes.Call, enter));
      il.InsertAfter(ins, il.Create(OpCodes.Call, exit)); il.InsertAfter(ins, il.Create(OpCodes.Ldc_I4, id));
    }
    body.OptimizeMacros();
  }
  // CMProf.Init(names) at the start of Game1's constructor
  var ctor = game1.Methods.First(x => x.IsConstructor && !x.IsStatic);
  var cil = ctor.Body.GetILProcessor(); var f0 = ctor.Body.Instructions[0];
  cil.InsertBefore(f0, cil.Create(OpCodes.Ldc_I4, names.Count));
  cil.InsertBefore(f0, cil.Create(OpCodes.Newarr, mod.TypeSystem.String));
  for (int k = 0; k < names.Count; k++) {
    cil.InsertBefore(f0, cil.Create(OpCodes.Dup)); cil.InsertBefore(f0, cil.Create(OpCodes.Ldc_I4, k));
    cil.InsertBefore(f0, cil.Create(OpCodes.Ldstr, names[k])); cil.InsertBefore(f0, cil.Create(OpCodes.Stelem_Ref));
  }
  cil.InsertBefore(f0, cil.Create(OpCodes.Call, init));
  ctor.Body.OptimizeMacros();
  Console.WriteLine($"cmpatch: profiling {names.Count} methods");
}
if (args.Contains("--probe")) {
  // CM: stack-shift probes in Text.DrawText(StringBuilder,...): cm_probe(0) at entry, cm_probe(k) after the k-th call
  var probeType = new TypeDefinition("", "CMProbe", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, mod.TypeSystem.Object);
  var mref = new ModuleReference("FNA3D"); mod.ModuleReferences.Add(mref);
  var pm = new MethodDefinition("cm_probe", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.PInvokeImpl | MethodAttributes.HideBySig, mod.TypeSystem.Void);
  pm.Parameters.Add(new ParameterDefinition("id", ParameterAttributes.None, mod.TypeSystem.Int32));
  pm.PInvokeInfo = new PInvokeInfo(PInvokeAttributes.CallConvCdecl | PInvokeAttributes.NoMangle, "cm_probe", mref);
  pm.IsPreserveSig = true;
  probeType.Methods.Add(pm); mod.Types.Add(probeType);
  // methods to probe: id = 1000*methodNo + k (k=0 entry, k>0 after the k-th call, 999 before each ret)
  var targets = new (string type, string name)[] {
    ("CharlieWin.Game1","Draw"), ("CharlieWin.menu.Menu","DrawBottomRightButtons"), ("CharlieWin.menu.levels.WorldMapLev","DrawBottomRightButtons"),
    ("CharlieWin.xdktools.BottomRightMessage","DrawButton"), ("CharlieWin.text.Text","DrawText") };
  int mno = 0;
  foreach (var (tn, mn) in targets) {
    mno++;
    var ty = mod.GetType(tn); if (ty == null) { Console.WriteLine($"cmpatch: probe type {tn} missing"); continue; }
    foreach (var m in ty.Methods.Where(x => x.Name == mn && x.HasBody)) {
      if (tn.EndsWith("Text") && !(m.Parameters.Count == 5 && m.Parameters[0].ParameterType.Name == "StringBuilder")) continue;
      var body = m.Body; body.SimplifyMacros(); var il = body.GetILProcessor();
      var first = body.Instructions[0];
      il.InsertBefore(first, il.Create(OpCodes.Ldc_I4, mno * 1000)); il.InsertBefore(first, il.Create(OpCodes.Call, pm));
      int k = 0;
      foreach (var ins in body.Instructions.ToList()) {
        if (ins.OpCode == OpCodes.Ret) {
          // turn ret into probe + ret, keeping branch targets valid
          ins.OpCode = OpCodes.Ldc_I4; ins.Operand = mno * 1000 + 999;
          var c2 = il.Create(OpCodes.Call, pm); il.InsertAfter(ins, c2); il.InsertAfter(c2, il.Create(OpCodes.Ret));
          continue;
        }
        if ((ins.OpCode != OpCodes.Call && ins.OpCode != OpCodes.Callvirt && ins.OpCode != OpCodes.Newobj) || ins.Operand == pm) continue;
        k++;
        var c = il.Create(OpCodes.Call, pm); il.InsertAfter(ins, c); il.InsertAfter(ins, il.Create(OpCodes.Ldc_I4, mno * 1000 + k));
        Console.WriteLine($"cmpatch: probe {mno * 1000 + k} {mn} after {(ins.Operand as MethodReference)?.DeclaringType.Name}.{(ins.Operand as MethodReference)?.Name}");
      }
      body.OptimizeMacros();
    }
  }
}
mod.Write(path);
return 0;

// CM-VITA: print the type readers and (for Texture2D) format/size/levels of XNB files.
using Microsoft.Xna.Framework.Content;
static int Read7(BinaryReader r) { int v = 0, s = 0; byte b; do { b = r.ReadByte(); v |= (b & 0x7F) << s; s += 7; } while ((b & 0x80) != 0); return v; }
static byte[] Load(string path) {
  var all = File.ReadAllBytes(path); var hdr = new BinaryReader(new MemoryStream(all));
  hdr.ReadBytes(3); hdr.ReadByte(); hdr.ReadByte(); byte flags = hdr.ReadByte(); int xnbLen = hdr.ReadInt32();
  if ((flags & 0x80) == 0) return all.Skip(10).ToArray();
  int dsz = hdr.ReadInt32(); int csz = xnbLen - 14;
  var cs = new MemoryStream(all, 14, csz); var ds = new MemoryStream(new byte[dsz], 0, dsz, true, true);
  var dec = new LzxDecoder(16); long pos = 0;
  while (pos < csz) {
    int hi = cs.ReadByte(), lo = cs.ReadByte(); int block = (hi << 8) | lo, frame = 0x8000;
    if (hi == 0xFF) { hi = lo; lo = cs.ReadByte(); frame = (hi << 8) | lo; hi = cs.ReadByte(); lo = cs.ReadByte(); block = (hi << 8) | lo; pos += 5; } else pos += 2;
    if (block == 0 || frame == 0) break;
    dec.Decompress(cs, block, ds, frame); pos += block; cs.Seek(pos, SeekOrigin.Begin);
  }
  return ds.ToArray();
}
foreach (var p in args) {
  try {
    var r = new BinaryReader(new MemoryStream(Load(p)));
    int n = Read7(r); var readers = new List<string>();
    for (int i = 0; i < n; i++) { readers.Add(r.ReadString()); r.ReadInt32(); }
    Read7(r); int tid = Read7(r);
    string main = tid > 0 ? readers[tid - 1].Split(',')[0] : "null";
    string info = "";
    if (main.Contains("EffectReader") && Environment.GetEnvironmentVariable("XNB_DUMP") is string dd) { int len = r.ReadInt32(); File.WriteAllBytes(Path.Combine(dd, Path.GetFileNameWithoutExtension(p) + ".fxb"), r.ReadBytes(len)); info = $"effect {len} bytes dumped"; }
    if (main.Contains("Texture2DReader")) { int fmt = r.ReadInt32(); uint w = r.ReadUInt32(), h = r.ReadUInt32(), lv = r.ReadUInt32(); info = $"format={fmt} {w}x{h} levels={lv}"; }
    Console.WriteLine($"{Path.GetFileName(p)}: {main} {info} readers=[{string.Join(" | ", readers.Select(x => x.Split(',')[0].Split('.').Last()))}]");
  } catch (Exception e) { Console.WriteLine($"{Path.GetFileName(p)}: ERROR {e.Message}"); }
}

// xnbtex in.xnb out.raw : decompress an XNB Texture2D and write "W H FMT\n" + level-0 bytes
using Microsoft.Xna.Framework.Content;
var d = File.ReadAllBytes(args[0]);
bool comp = (d[5] & 0x80) != 0; int xnbLen = BitConverter.ToInt32(d, 6);
byte[] body;
if (comp) {
  int dsize = BitConverter.ToInt32(d, 10); var cs = new MemoryStream(d, 14, xnbLen - 14); var ds = new MemoryStream(new byte[dsize], 0, dsize, true, true);
  var dec = new LzxDecoder(16); long pos = 0; int csize = xnbLen - 14;
  while (pos < csize) { int hi = cs.ReadByte(), lo = cs.ReadByte(); int block = (hi << 8) | lo, frame = 0x8000;
    if (hi == 0xFF) { hi = lo; lo = cs.ReadByte(); frame = (hi << 8) | lo; hi = cs.ReadByte(); lo = cs.ReadByte(); block = (hi << 8) | lo; pos += 5; } else pos += 2;
    if (block == 0 || frame == 0) break; dec.Decompress(cs, block, ds, frame); pos += block; cs.Seek(pos, SeekOrigin.Begin); }
  body = ds.ToArray();
} else body = d[10..];
if (args.Length > 2 && args[2] == "body") { File.WriteAllBytes(args[1], body); Console.WriteLine($"body {body.Length}"); return; }
var r = new BinaryReader(new MemoryStream(body));
int Read7() { int v = 0, s = 0; while (true) { byte b = r.ReadByte(); v |= (b & 0x7f) << s; s += 7; if (b < 128) return v; } }
int n = Read7(); for (int i = 0; i < n; i++) { Console.WriteLine(r.ReadString()); r.ReadInt32(); }
Read7(); Read7();
int fmt = r.ReadInt32(), w = r.ReadInt32(), h = r.ReadInt32(), mips = r.ReadInt32(), sz = r.ReadInt32();
Console.WriteLine($"format {fmt} {w}x{h} mips {mips} level0 {sz}");
using var o = File.Create(args[1]); var hdr = System.Text.Encoding.ASCII.GetBytes($"{w} {h} {fmt}\n"); o.Write(hdr); o.Write(r.ReadBytes(sz));

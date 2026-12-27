// Two-process test of NetworkSession over the LAN stand-in: "host" or "join".
using Microsoft.Xna.Framework.GamerServices;
using Microsoft.Xna.Framework.Net;
string role = args[0];
GamerServicesDispatcher.Initialize(null);
void Pump() { GamerServicesDispatcher.Update(); Thread.Sleep(16); }
var props = new NetworkSessionProperties(); props[0] = 17; props[1] = 0;
NetworkSession s;
var log = (string m) => Console.WriteLine($"[{role} {DateTime.Now:ss.fff}] {m}");
if (role == "host") {
  var me = new List<SignedInGamer> { Gamer.SignedInGamers[0] };
  var ar = NetworkSession.BeginCreate(NetworkSessionType.PlayerMatch, me, 4, 0, props, null, null);
  while (!ar.IsCompleted) Pump();
  s = NetworkSession.EndCreate(ar);
} else {
  AvailableNetworkSessionCollection found = null;
  for (int tries = 0; tries < 10 && (found == null || found.Count == 0); tries++) {
    var fr = NetworkSession.BeginFind(NetworkSessionType.PlayerMatch, 1, props, null, null);
    while (!fr.IsCompleted) Pump();
    found = NetworkSession.EndFind(fr);
    log("found " + found.Count);
  }
  if (found.Count == 0) { log("FAIL no session"); return 1; }
  log("host gamertag " + found[0].HostGamertag + " gamers " + found[0].CurrentGamerCount);
  var jr = NetworkSession.BeginJoin(found[0], null, null);
  while (!jr.IsCompleted) Pump();
  s = NetworkSession.EndJoin(jr);
}
bool ended = false; int got = 0, gotRel = 0;
s.GamerJoined += (o, e) => log("joined: " + e.Gamer.Gamertag + " id " + e.Gamer.Id + (e.Gamer.IsHost ? " (host)" : "") + (e.Gamer.IsLocal ? " (local)" : ""));
s.GamerLeft += (o, e) => log("left: " + e.Gamer.Gamertag);
s.GameStarted += (o, e) => log("game started");
s.SessionEnded += (o, e) => { log("session ended: " + e.EndReason); ended = true; };
var per = new Dictionary<string,int>(); var w = new PacketWriter(); var r = new PacketReader();
var sw = System.Diagnostics.Stopwatch.StartNew();
bool started = false; int frame = 0; int big = 0;
int life = args.Length > 1 ? int.Parse(args[1]) : (role == "host" ? 9000 : 14000);
while (sw.ElapsedMilliseconds < life && !ended) {
  s.Update(); Pump(); frame++;
  var lg = s.LocalGamers[0];
  if (s.RemoteGamers.Count > 0) {
    if (role == "host" && !started && sw.ElapsedMilliseconds > 3000 && s.SessionState == NetworkSessionState.Lobby) { s.StartGame(); started = true; }
    w.Write(frame); w.Write(role); lg.SendData(w, SendDataOptions.InOrder);
    if (frame % 30 == 0) { w.Write(-1); w.Write(new string('x', 5000)); lg.SendData(w, SendDataOptions.Reliable); }
  }
  while (lg.IsDataAvailable) {
    NetworkGamer from; lg.ReceiveData(r, out from); var fk = from?.Gamertag ?? "?"; per[fk] = per.GetValueOrDefault(fk) + 1;
    int f = r.ReadInt32();
    if (f == -1) { gotRel++; big = r.ReadString().Length; } else { r.ReadString(); got++; }
  }
  if (frame % 60 == 0) log($"state {s.SessionState} all {s.AllGamers.Count} remote {s.RemoteGamers.Count} recv {got} reliable {gotRel} (last big {big}) host {s.Host?.Gamertag}");
}
log("per sender: " + string.Join(", ", per.Select(kv => kv.Key + "=" + kv.Value))); log($"done: recv {got} reliable {gotRel} ended {ended}");
s.Dispose();
for (int i = 0; i < 120; i++) Pump(); // let the goodbye go out
return 0;

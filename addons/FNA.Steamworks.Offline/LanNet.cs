/* CM-VITA: local-network (same Wi-Fi) lobbies and peer-to-peer packets for the offline
 * Steamworks stand-in, so FNA.Steamworks' NetworkSession (and the game's Host / Quick Match /
 * Join menus) work between PS Vitas on one network. Transport: UDP via native "cmlan".
 *
 * Model (mirrors what Steam lobbies give FNA.Steamworks):
 *  - the lobby owner (host) is authoritative for membership and lobby data;
 *  - FIND is broadcast; hosts with an advertised, joinable lobby answer with INFO;
 *  - JOIN goes to the host, which answers with the member list and lobby data and tells the others;
 *  - control messages and reliable game packets use a per-peer reliable, ordered channel
 *    (sequence numbers, acks, resend); unreliable game packets are sent once and stale ones dropped;
 *  - heartbeats every second; a peer silent for 10 s counts as disconnected.
 * Extra addresses to search (if the router blocks broadcast) can be listed one per line,
 * "a.b.c.d" or "a.b.c.d:port", in the file named by CM_LAN_PEERS_FILE or the env var CM_LAN_PEERS. */
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Steamworks
{
	internal static class LanNative
	{
		[DllImport("cmlan", CallingConvention = CallingConvention.Cdecl)] internal static extern int cm_lan_open(int port);
		[DllImport("cmlan", CallingConvention = CallingConvention.Cdecl)] internal static extern void cm_lan_close();
		[DllImport("cmlan", CallingConvention = CallingConvention.Cdecl)] internal static extern int cm_lan_send(uint ip, int port, byte[] buf, int len);
		[DllImport("cmlan", CallingConvention = CallingConvention.Cdecl)] internal static extern int cm_lan_recv(byte[] buf, int cap, out uint ip, out int port);
		[DllImport("cmlan", CallingConvention = CallingConvention.Cdecl)] internal static extern uint cm_lan_broadcast();
		[DllImport("cmlan", CallingConvention = CallingConvention.Cdecl)] internal static extern uint cm_lan_local_ip();
		[DllImport("cmlan", CallingConvention = CallingConvention.Cdecl)] internal static extern int cm_lan_username(byte[] buf, int cap);
		[DllImport("cmlan", CallingConvention = CallingConvention.Cdecl)] internal static extern int cm_upnp_map(int port, byte[] extip, int cap);
		[DllImport("cmlan", CallingConvention = CallingConvention.Cdecl)] internal static extern void cm_upnp_unmap(int port);
		[DllImport("cmlan", CallingConvention = CallingConvention.Cdecl)] internal static extern int cm_upnp_diag(byte[] buf, int cap);
		[DllImport("cmlan", CallingConvention = CallingConvention.Cdecl)] internal static extern int cm_lan_notify(byte[] utf8z);
	}

	internal static class Lan
	{
		internal const int DefaultPort = 27886;
		const uint Magic = 0x314C4D43; // "CML1"
		const int MaxChunk = 1100;
		const long HeartbeatMs = 1000, TimeoutMs = 10000, ResendMs = 150, FindWindowMs = 1500, JoinTimeoutMs = 5000;

		// Datagram types
		const byte T_FIND = 1, T_INFO = 2, T_REL = 10, T_ACK = 11, T_UNREL = 12, T_PING = 13, T_RESET = 14, T_RELAY = 15, T_RELAYED = 16;
		// Reliable inner types
		const byte R_JOIN = 1, R_JOIN_OK = 2, R_JOIN_FAIL = 3, R_ENTER = 4, R_LEFT = 5, R_DATA = 6, R_LEAVE = 7, R_CLOSED = 8, R_P2P = 9, R_P2PFRAG = 10;

		internal static readonly object Sync = new object();
		internal static bool Up, Tried;
		internal static int Port = DefaultPort;
		static readonly Stopwatch clock = Stopwatch.StartNew();
		static long Now { get { return clock.ElapsedMilliseconds; } }
		static readonly byte[] rx = new byte[2048];

		#region Peers and reliable channel

		internal sealed class Peer
		{
			public ulong Id; public uint Ip; public int Port; public string Name = string.Empty;
			public long LastHeard, LastPing;
			public uint SendSeq = 1, RecvNext = 1, UnrelSendSeq = 1, UnrelRecvLast;
			public uint SendStream = NewStream(), RecvStream;
			public long LastReset;
			public bool ViaHost; public ulong RelayHost; // internet lobbies: joiner-to-joiner traffic goes through the host
			public readonly SortedDictionary<uint, byte[]> Unacked = new SortedDictionary<uint, byte[]>(); // seq -> inner body
			public readonly Dictionary<uint, long> SentAt = new Dictionary<uint, long>();
			public readonly Dictionary<uint, byte[]> Early = new Dictionary<uint, byte[]>();
			public MemoryStream Frag;
		}
		static readonly Dictionary<ulong, Peer> peers = new Dictionary<ulong, Peer>();
		static readonly Random rng = new Random();
		static uint NewStream() { lock (rng) { uint v; do v = (uint) rng.Next() ^ ((uint) rng.Next() << 16); while (v == 0); return v; } }

		static Peer PeerFor(ulong id, uint ip, int port)
		{
			Peer p;
			if (!peers.TryGetValue(id, out p)) { p = new Peer { Id = id, Ip = ip, Port = port, LastHeard = Now, LastPing = Now }; peers[id] = p; }
			else if (ip != 0 && !p.ViaHost) { p.Ip = ip; p.Port = port; }
			return p;
		}

		static void DropPeer(ulong id) { peers.Remove(id); }

		#endregion

		#region Lobby state

		internal sealed class Member { public ulong Id; public string Name; public uint Ip; public int Port; }
		internal sealed class Lobby
		{
			public ulong Id; public ulong Owner; public int Limit; public bool Joinable = true, Advertised, Closed;
			public readonly List<Member> Members = new List<Member>();
			public readonly Dictionary<string, string> Data = new Dictionary<string, string>();
			public bool DataDirty;
		}
		internal static readonly Dictionary<ulong, Lobby> Lobbies = new Dictionary<ulong, Lobby>();

		// Search results (lobbies found on the network; joined lobbies live in Lobbies)
		internal sealed class Found { public ulong Id, Owner; public uint Ip; public int Port; public int Limit, Count; public bool Joinable; public Dictionary<string, string> Data; }
		internal static readonly List<Found> FoundList = new List<Found>();
		static readonly Dictionary<ulong, Found> findCollect = new Dictionary<ulong, Found>();
		static ulong findCall; static long findEnd; static int findRepeats;
		static readonly List<KeyValuePair<uint, int>> findTargets = new List<KeyValuePair<uint, int>>();
		internal static readonly List<KeyValuePair<string, int>> NumFilters = new List<KeyValuePair<string, int>>();
		internal static int SlotsFilter;

		static ulong joinCall, joinLobby; static long joinEnd;

		// P2P receive queue
		internal static readonly Queue<KeyValuePair<ulong, byte[]>> Inbox = new Queue<KeyValuePair<ulong, byte[]>>();

		#endregion

		#region Init

		internal static bool Ensure()
		{
			if (Up) return true;
			if (Tried) return false;
			Tried = true;
			try
			{
				string ps = Environment.GetEnvironmentVariable("CM_LAN_PORT");
				int pv; if (!string.IsNullOrEmpty(ps) && int.TryParse(ps, out pv)) Port = pv;
				int r = LanNative.cm_lan_open(Port);
				Up = r == 0;
				Log("open port " + Port + " -> " + r + " ip " + IpStr(SafeLocalIp()));
				if (Up) StartWorker();
			}
			catch (Exception e) { Log("unavailable: " + e.GetType().Name); Up = false; }
			return Up;
		}

		static uint SafeLocalIp() { try { return LanNative.cm_lan_local_ip(); } catch (Exception) { return 0; } }

		internal static string UserName()
		{
			try
			{
				byte[] b = new byte[64];
				int n = LanNative.cm_lan_username(b, b.Length);
				if (n > 0) return Encoding.UTF8.GetString(b, 0, n);
			}
			catch (Exception) { }
			return null;
		}

		static string IpStr(uint ip) { return (ip >> 24) + "." + ((ip >> 16) & 255) + "." + ((ip >> 8) & 255) + "." + (ip & 255); }

		internal static void Log(string s)
		{
			try { Console.WriteLine("[cmlan] " + s); } catch (Exception) { }
		}

		#endregion

		#region Wire helpers

		static void PutU32(List<byte> b, uint v) { b.Add((byte) v); b.Add((byte) (v >> 8)); b.Add((byte) (v >> 16)); b.Add((byte) (v >> 24)); }
		static void PutU64(List<byte> b, ulong v) { PutU32(b, (uint) v); PutU32(b, (uint) (v >> 32)); }
		static void PutStr(List<byte> b, string s) { byte[] x = Encoding.UTF8.GetBytes(s ?? string.Empty); if (x.Length > 65535) Array.Resize(ref x, 65535); b.Add((byte) x.Length); b.Add((byte) (x.Length >> 8)); b.AddRange(x); }
		static void PutDict(List<byte> b, Dictionary<string, string> d) { b.Add((byte) d.Count); b.Add((byte) (d.Count >> 8)); foreach (var kv in d) { PutStr(b, kv.Key); PutStr(b, kv.Value); } }

		sealed class Rd
		{
			readonly byte[] a; int i; readonly int end;
			public Rd(byte[] a, int off, int len) { this.a = a; i = off; end = off + len; }
			public bool Ok { get { return i <= end; } }
			public int Left { get { return end - i; } }
			public byte U8() { if (i >= end) { i = end + 1; return 0; } return a[i++]; }
			public uint U32() { uint v = U8(); v |= (uint) U8() << 8; v |= (uint) U8() << 16; v |= (uint) U8() << 24; return v; }
			public ulong U64() { ulong lo = U32(); ulong hi = U32(); return lo | (hi << 32); }
			public int U16() { int v = U8(); return v | (U8() << 8); }
			public string Str() { int n = U16(); if (n > end - i) { i = end + 1; return string.Empty; } string s = Encoding.UTF8.GetString(a, i, n); i += n; return s; }
			public Dictionary<string, string> Dict() { int n = U16(); var d = new Dictionary<string, string>(); for (int k = 0; k < n && Ok; k++) { string key = Str(); d[key] = Str(); } return d; }
			public byte[] Rest() { int n = Math.Max(0, end - i); byte[] r = new byte[n]; Buffer.BlockCopy(a, i, r, 0, n); i = end; return r; }
		}

		static List<byte> Header(byte type)
		{
			var b = new List<byte>(64);
			PutU32(b, Magic); b.Add(type); PutU64(b, Offline.Me.m_SteamID);
			return b;
		}

		// Send a datagram to a peer, directly or (for internet lobbies) wrapped and relayed by the lobby host
		static void SendTo(Peer p, List<byte> b)
		{
			Peer h;
			if (p.ViaHost && p.RelayHost != 0 && peers.TryGetValue(p.RelayHost, out h))
			{
				var w = Header(T_RELAY); PutU64(w, p.Id); w.AddRange(b);
				Raw(h.Ip, h.Port, w);
				return;
			}
			if (p.Ip != 0) Raw(p.Ip, p.Port, b);
		}

		static readonly bool testPublic = Environment.GetEnvironmentVariable("CM_LAN_TEST_PUBLIC") == "1"; // tests only
		internal static bool IsPrivate(uint ip)
		{
			if (testPublic) return false;
			uint a = ip >> 24, b = (ip >> 16) & 255;
			return a == 10 || a == 127 || (a == 172 && b >= 16 && b < 32) || (a == 192 && b == 168) || (a == 169 && b == 254) || (a == 100 && b >= 64 && b < 128);
		}

		static void Raw(uint ip, int port, List<byte> b)
		{
			byte[] x = b.ToArray();
			LanNative.cm_lan_send(ip, port, x, x.Length);
		}

		static void SendRel(Peer p, byte inner, List<byte> payload)
		{
			uint seq = p.SendSeq++;
			var body = new List<byte>((payload != null ? payload.Count : 0) + 1); body.Add(inner);
			if (payload != null) body.AddRange(payload);
			p.Unacked[seq] = body.ToArray(); p.SentAt[seq] = Now;
			TransmitRel(p, seq);
		}

		static void TransmitRel(Peer p, uint seq)
		{
			var b = Header(T_REL); PutU32(b, p.SendStream); PutU32(b, seq); b.AddRange(p.Unacked[seq]);
			SendTo(p, b);
		}

		// The other side lost our stream state (it restarted its record of us): renumber what is unacked.
		static void ResetSend(Peer p)
		{
			var pending = new List<byte[]>(p.Unacked.Values);
			p.Unacked.Clear(); p.SentAt.Clear();
			p.SendStream = NewStream(); p.SendSeq = 1;
			foreach (byte[] body in pending) { uint seq = p.SendSeq++; p.Unacked[seq] = body; p.SentAt[seq] = Now; TransmitRel(p, seq); }
		}

		static void SendRelBytes(Peer p, byte inner, byte[] data)
		{
			var pl = new List<byte>(data.Length); pl.AddRange(data); SendRel(p, inner, pl);
		}

		#endregion

		#region Pump

		/* CM-VITA: the network pump (socket reads, packet handling, resends, heartbeats) runs on its own thread
		 * every 2 ms, off the game's core. Calls from the game (IsP2PPacketAvailable, RunCallbacks, ...) only read
		 * what it queued. CM_LAN_THREAD=0 pumps on the caller's thread as before. */
		static System.Threading.Thread worker;
		static volatile bool workerOn;
		static void StartWorker()
		{
			if (worker != null || Environment.GetEnvironmentVariable("CM_LAN_THREAD") == "0") return;
			worker = new System.Threading.Thread(() =>
			{
				workerOn = true;
				while (Up)
				{
					try { PumpCore(); } catch (Exception e) { Log("pump: " + e.GetType().Name); }
					System.Threading.Thread.Sleep(2);
				}
				workerOn = false;
			});
			worker.IsBackground = true;
			worker.Name = "cm-lan";
			worker.Start();
			Log("network pump on its own thread");
		}

		internal static void Pump()
		{
			if (workerOn) return;
			PumpCore();
		}

		static readonly List<uint> resendScratch = new List<uint>();
		static void PumpCore()
		{
			lock (Sync)
			{
				if (!Up) return;
				uint ip; int port; int n;
				int guard = 0;
				while (guard++ < 512 && (n = LanNative.cm_lan_recv(rx, rx.Length, out ip, out port)) > 0)
				{
					try { Handle(rx, n, ip, port); } catch (Exception e) { Log("bad packet: " + e.GetType().Name); }
				}
				long now = Now;

				// Resend, heartbeat, timeouts
				List<ulong> dead = null;
				var resend = resendScratch;
				foreach (Peer p in peers.Values)
				{
					resend.Clear();
					foreach (var kv in p.Unacked)
					{
						long t; p.SentAt.TryGetValue(kv.Key, out t);
						if (now - t >= ResendMs) { resend.Add(kv.Key); }
					}
					foreach (uint s in resend) { p.SentAt[s] = now; TransmitRel(p, s); }
					if (now - p.LastPing >= HeartbeatMs) { p.LastPing = now; SendTo(p, Header(T_PING)); }
					if (now - p.LastHeard >= TimeoutMs) { (dead = dead ?? new List<ulong>()).Add(p.Id); }
				}
				if (dead != null) foreach (ulong id in dead) { Log("peer timed out " + id.ToString("x")); PeerGone(id, true); }

				// Flush lobby data from lobbies we own
				foreach (Lobby l in Lobbies.Values)
				{
					if (l.Owner == Offline.Me.m_SteamID && l.DataDirty)
					{
						l.DataDirty = false;
						var pl = new List<byte>(); PutU64(pl, l.Id); PutDict(pl, l.Data);
						foreach (Member m in l.Members) if (m.Id != Offline.Me.m_SteamID) { Peer p; if (peers.TryGetValue(m.Id, out p)) SendRel(p, R_DATA, pl); }
					}
				}

				// Re-send the search to listed addresses twice during the window
				if (findCall != 0 && findRepeats < 2 && now >= findEnd - FindWindowMs + 400 * (findRepeats + 1))
				{
					findRepeats++;
					var fb = Header(T_FIND);
					foreach (var t in findTargets) Raw(t.Key, t.Value, fb);
				}

				// Finish a search
				if (findCall != 0 && now >= findEnd)
				{
					FoundList.Clear();
					foreach (Found f in findCollect.Values)
					{
						if (!f.Joinable || f.Count >= f.Limit) continue;
						if (SlotsFilter > 0 && f.Limit - f.Count < SlotsFilter) continue;
						bool ok = true;
						foreach (var flt in NumFilters) { string v; int iv; if (!f.Data.TryGetValue(flt.Key, out v) || !int.TryParse(v, out iv) || iv != flt.Value) { ok = false; break; } }
						if (ok) FoundList.Add(f);
					}
					NumFilters.Clear(); SlotsFilter = 0;
					Log("search done: " + findCollect.Count + " seen, " + FoundList.Count + " match");
					Dispatch.Complete(findCall, new LobbyMatchList_t { m_nLobbiesMatching = (uint) FoundList.Count });
					findCall = 0;
				}

				// Join timeout
				if (joinCall != 0 && now >= joinEnd)
				{
					Log("join timed out");
					Dispatch.Complete(joinCall, new LobbyEnter_t { m_ulSteamIDLobby = 0, m_EChatRoomEnterResponse = 2 });
					joinCall = 0;
				}
			}
		}

		static void Handle(byte[] a, int n, uint ip, int port) { Handle(a, 0, n, ip, port, 0); }

		// relayHost != 0: the datagram came wrapped from that lobby host; ip/port are the host's, not the sender's
		static void Handle(byte[] a, int off, int n, uint ip, int port, ulong relayHost)
		{
			var r = new Rd(a, off, n);
			if (r.U32() != Magic) return;
			byte type = r.U8();
			ulong from = r.U64();
			if (!r.Ok || from == Offline.Me.m_SteamID) return; // our own broadcast

			Peer known;
			if (peers.TryGetValue(from, out known))
			{
				known.LastHeard = Now;
				if (relayHost == 0 && !known.ViaHost) { known.Ip = ip; known.Port = port; }
			}

			switch (type)
			{
			case T_FIND:
				foreach (Lobby l in Lobbies.Values)
				{
					if (l.Owner != Offline.Me.m_SteamID || !l.Advertised || l.Closed) continue;
					var b = Header(T_INFO);
					PutU64(b, l.Id); b.Add((byte) l.Limit); b.Add((byte) l.Members.Count); b.Add((byte) (l.Joinable ? 1 : 0)); PutDict(b, l.Data);
					Raw(ip, port, b);
				}
				break;
			case T_INFO:
				if (findCall != 0)
				{
					var f = new Found { Owner = from, Ip = ip, Port = port };
					f.Id = r.U64(); f.Limit = r.U8(); f.Count = r.U8(); f.Joinable = r.U8() != 0; f.Data = r.Dict();
					if (r.Ok) findCollect[f.Id] = f;
				}
				break;
			case T_PING:
				break;
			case T_RELAY:
			{
				// We host: pass a member's datagram on to another member of our lobby
				ulong to = r.U64();
				Lobby own = OwnedLobby();
				Peer dst;
				if (relayHost != 0 || own == null || !own.Members.Exists(x => x.Id == from) || !peers.TryGetValue(to, out dst) || !own.Members.Exists(x => x.Id == to)) break;
				int start = n - r.Left + off; // position of the wrapped datagram
				var w = Header(T_RELAYED); for (int i = start; i < off + n; i++) w.Add(a[i]);
				Raw(dst.Ip, dst.Port, w);
				break;
			}
			case T_RELAYED:
			{
				// From our lobby host: a datagram another member sent us through it
				Lobby l = null; foreach (Lobby x in Lobbies.Values) if (x.Owner == from && !x.Closed) l = x;
				if (l == null || relayHost != 0) break;
				int start = n - r.Left + off;
				Handle(a, start, off + n - start, ip, port, from);
				break;
			}
			case T_ACK:
				if (known != null)
				{
					uint stream = r.U32(); uint upTo = r.U32(); // cumulative: everything below upTo received
					if (stream != known.SendStream) break;
					var rm = new List<uint>();
					foreach (uint s in known.Unacked.Keys) if (s < upTo) rm.Add(s); else break;
					foreach (uint s in rm) { known.Unacked.Remove(s); known.SentAt.Remove(s); }
				}
				break;
			case T_UNREL:
				if (known != null && IsMember(from))
				{
					uint seq = r.U32();
					if (seq > known.UnrelRecvLast || known.UnrelRecvLast - seq > 0x40000000u) // drop stale (InOrder semantics)
					{
						known.UnrelRecvLast = seq;
						Inbox.Enqueue(new KeyValuePair<ulong, byte[]>(from, r.Rest()));
					}
				}
				break;
			case T_RESET:
				if (known != null && r.U32() == known.SendStream && known.SendSeq > 1) { Log("peer asked to resync " + from.ToString("x")); ResetSend(known); }
				break;
			case T_REL:
			{
				uint stream = r.U32(); uint seq = r.U32();
				Peer p = relayHost != 0 ? PeerFor(from, 0, 0) : PeerFor(from, ip, port);
				if (relayHost != 0) { p.ViaHost = true; p.RelayHost = relayHost; }
				p.LastHeard = Now;
				if (stream != p.RecvStream)
				{
					if (p.RecvStream != 0 || seq == 1)
					{
						// New stream from the sender: start over (if it was a restart, our own record is stale too)
						bool restart = p.RecvStream != 0;
						p.RecvStream = stream; p.RecvNext = 1; p.Early.Clear(); p.Frag = null;
						if (restart && seq == 1 && p.SendSeq > 1) ResetSend(p);
					}
					else
					{
						// We are new to this peer but it is mid-stream: ask it to renumber from 1
						if (Now - p.LastReset > 200) { p.LastReset = Now; var rs = Header(T_RESET); PutU32(rs, stream); SendTo(p, rs); }
						break;
					}
				}
				if (seq == p.RecvNext)
				{
					p.RecvNext++;
					Deliver(p, r.Rest());
					byte[] next;
					while (p.Early.TryGetValue(p.RecvNext, out next)) { p.Early.Remove(p.RecvNext); p.RecvNext++; Deliver(p, next); if (!peers.ContainsKey(p.Id)) return; }
				}
				else if (seq > p.RecvNext && seq - p.RecvNext < 4096 && !p.Early.ContainsKey(seq)) p.Early[seq] = r.Rest();
				if (peers.ContainsKey(p.Id)) { var ack = Header(T_ACK); PutU32(ack, p.RecvStream); PutU32(ack, p.RecvNext); SendTo(p, ack); }
				break;
			}
			}
		}

		static bool IsMember(ulong id)
		{
			foreach (Lobby l in Lobbies.Values) if (!l.Closed) foreach (Member m in l.Members) if (m.Id == id) return true;
			return false;
		}

		static Lobby OwnedLobby()
		{
			foreach (Lobby l in Lobbies.Values) if (l.Owner == Offline.Me.m_SteamID && !l.Closed) return l;
			return null;
		}

		static void Deliver(Peer p, byte[] body)
		{
			var r = new Rd(body, 0, body.Length);
			byte inner = r.U8();
			switch (inner)
			{
			case R_JOIN:
			{
				ulong lid = r.U64(); string name = r.Str();
				p.Name = name;
				Lobby l; Lobbies.TryGetValue(lid, out l);
				if (l == null || l.Owner != Offline.Me.m_SteamID || l.Closed || !l.Joinable || l.Members.Count >= l.Limit)
				{
					var pl = new List<byte>(); PutU64(pl, lid); SendRel(p, R_JOIN_FAIL, pl);
					Log("refused join from " + name);
					break;
				}
				foreach (Member m in l.Members) if (m.Id == p.Id) { l.Members.Remove(m); break; }
				var nm = new Member { Id = p.Id, Name = name, Ip = p.Ip, Port = p.Port };
				// Tell the existing members
				var enter = new List<byte>(); PutU64(enter, l.Id); PutMember(enter, nm);
				foreach (Member m in l.Members) if (m.Id != Offline.Me.m_SteamID) { Peer q; if (peers.TryGetValue(m.Id, out q)) SendRel(q, R_ENTER, enter); }
				l.Members.Add(nm);
				var ok = new List<byte>(); PutU64(ok, l.Id); ok.Add((byte) l.Limit);
				ok.Add((byte) l.Members.Count); foreach (Member m in l.Members) PutMember(ok, m);
				PutDict(ok, l.Data);
				SendRel(p, R_JOIN_OK, ok);
				Log("member joined: " + name);
				Dispatch.Broadcast(new LobbyChatUpdate_t { m_ulSteamIDLobby = l.Id, m_ulSteamIDUserChanged = p.Id, m_ulSteamIDMakingChange = p.Id, m_rgfChatMemberStateChange = (uint) EChatMemberStateChange.k_EChatMemberStateChangeEntered });
				break;
			}
			case R_JOIN_OK:
			{
				ulong lid = r.U64();
				if (joinCall == 0 || lid != joinLobby) break;
				var l = new Lobby { Id = lid, Owner = p.Id, Limit = r.U8() };
				int cnt = r.U8();
				for (int i = 0; i < cnt && r.Ok; i++) l.Members.Add(GetMember(r, p));
				foreach (var kv in r.Dict()) l.Data[kv.Key] = kv.Value;
				bool viaHost = !IsPrivate(p.Ip); // host reached over the internet: other joiners are behind their own routers
				foreach (Member m in l.Members)
				{
					if (m.Id == Offline.Me.m_SteamID) continue;
					Peer q = PeerFor(m.Id, m.Ip, m.Port); q.Name = m.Name;
					if (viaHost && m.Id != p.Id) { q.ViaHost = true; q.RelayHost = p.Id; }
				}
				Lobbies[lid] = l;
				Log("joined lobby of " + p.Name + " (" + l.Members.Count + " members)");
				Dispatch.Complete(joinCall, new LobbyEnter_t { m_ulSteamIDLobby = lid, m_EChatRoomEnterResponse = 1 });
				joinCall = 0;
				break;
			}
			case R_JOIN_FAIL:
			{
				ulong lid = r.U64();
				if (joinCall != 0 && lid == joinLobby)
				{
					Log("join refused");
					Dispatch.Complete(joinCall, new LobbyEnter_t { m_ulSteamIDLobby = 0, m_EChatRoomEnterResponse = 2 });
					joinCall = 0;
				}
				break;
			}
			case R_ENTER:
			{
				ulong lid = r.U64(); Lobby l; if (!Lobbies.TryGetValue(lid, out l) || l.Owner != p.Id) break;
				Member m = GetMember(r, p);
				l.Members.RemoveAll(x => x.Id == m.Id); l.Members.Add(m);
				Peer q = PeerFor(m.Id, m.Ip, m.Port); q.Name = m.Name;
				if (!IsPrivate(p.Ip)) { q.ViaHost = true; q.RelayHost = p.Id; }
				Dispatch.Broadcast(new LobbyChatUpdate_t { m_ulSteamIDLobby = lid, m_ulSteamIDUserChanged = m.Id, m_ulSteamIDMakingChange = m.Id, m_rgfChatMemberStateChange = (uint) EChatMemberStateChange.k_EChatMemberStateChangeEntered });
				break;
			}
			case R_LEFT:
			{
				ulong lid = r.U64(); ulong who = r.U64(); bool disc = r.U8() != 0;
				Lobby l; if (!Lobbies.TryGetValue(lid, out l) || l.Owner != p.Id) break;
				if (who == Offline.Me.m_SteamID) break;
				RemoveMember(l, who, disc);
				break;
			}
			case R_DATA:
			{
				ulong lid = r.U64(); Lobby l; if (!Lobbies.TryGetValue(lid, out l) || l.Owner != p.Id) break;
				var d = r.Dict();
				bool changed = d.Count != l.Data.Count;
				foreach (var kv in d) { string old; if (!l.Data.TryGetValue(kv.Key, out old) || old != kv.Value) changed = true; }
				l.Data.Clear(); foreach (var kv in d) l.Data[kv.Key] = kv.Value;
				if (changed) Dispatch.Broadcast(new LobbyDataUpdate_t { m_ulSteamIDLobby = lid, m_ulSteamIDMember = lid, m_bSuccess = 1 });
				break;
			}
			case R_LEAVE:
			{
				ulong lid = r.U64(); Log("R_LEAVE from " + p.Name + " lobby " + lid.ToString("x")); Lobby l; if (!Lobbies.TryGetValue(lid, out l) || l.Owner != Offline.Me.m_SteamID) break;
				MemberLeftHost(l, p.Id, false);
				break;
			}
			case R_CLOSED:
			{
				ulong lid = r.U64(); Lobby l; if (!Lobbies.TryGetValue(lid, out l) || l.Owner != p.Id) break;
				HostGone(l, false);
				break;
			}
			case R_P2P:
				if (IsMember(p.Id)) Inbox.Enqueue(new KeyValuePair<ulong, byte[]>(p.Id, r.Rest()));
				break;
			case R_P2PFRAG:
			{
				uint total = r.U32(); uint off = r.U32(); byte[] chunk = r.Rest();
				if (off == 0) p.Frag = new MemoryStream((int) Math.Min(total, 1u << 20));
				if (p.Frag == null || p.Frag.Length != off) { p.Frag = null; break; }
				p.Frag.Write(chunk, 0, chunk.Length);
				if (p.Frag.Length >= total) { if (IsMember(p.Id)) Inbox.Enqueue(new KeyValuePair<ulong, byte[]>(p.Id, p.Frag.ToArray())); p.Frag = null; }
				break;
			}
			}
		}

		static void PutMember(List<byte> b, Member m) { PutU64(b, m.Id); PutStr(b, m.Name); PutU32(b, m.Ip); PutU32(b, (uint) m.Port); }
		static Member GetMember(Rd r, Peer from)
		{
			var m = new Member { Id = r.U64(), Name = r.Str(), Ip = r.U32(), Port = (int) r.U32() };
			if (m.Id == from.Id) { m.Ip = from.Ip; m.Port = from.Port; } // the host's own address as we see it
			return m;
		}

		static void RemoveMember(Lobby l, ulong who, bool disconnected)
		{
			if (l.Members.RemoveAll(x => x.Id == who) == 0) return;
			Dispatch.Broadcast(new LobbyChatUpdate_t
			{
				m_ulSteamIDLobby = l.Id, m_ulSteamIDUserChanged = who, m_ulSteamIDMakingChange = who,
				m_rgfChatMemberStateChange = (uint) (disconnected ? EChatMemberStateChange.k_EChatMemberStateChangeDisconnected : EChatMemberStateChange.k_EChatMemberStateChangeLeft)
			});
		}

		// Host side: a member left or timed out
		static void MemberLeftHost(Lobby l, ulong who, bool disconnected)
		{
			bool was = l.Members.Exists(x => x.Id == who);
			RemoveMember(l, who, disconnected);
			if (!was) return;
			Log("member left: " + who.ToString("x"));
			var pl = new List<byte>(); PutU64(pl, l.Id); PutU64(pl, who); pl.Add((byte) (disconnected ? 1 : 0));
			foreach (Member m in l.Members) if (m.Id != Offline.Me.m_SteamID) { Peer q; if (peers.TryGetValue(m.Id, out q)) SendRel(q, R_LEFT, pl); }
		}

		// Member side: the host closed the lobby or vanished
		static void HostGone(Lobby l, bool disconnected)
		{
			if (l.Closed) return;
			l.Closed = true;
			Log("host left the lobby");
			// Keep the record (NetworkSession polls lobby data until it is disposed); end the session state.
			l.Data["SessionState"] = "Ended";
			RemoveMember(l, l.Owner, disconnected);
		}

		static void PeerGone(ulong id, bool disconnected)
		{
			foreach (Lobby l in new List<Lobby>(Lobbies.Values))
			{
				if (l.Closed) continue;
				if (l.Owner == Offline.Me.m_SteamID) { if (l.Members.Exists(x => x.Id == id)) MemberLeftHost(l, id, disconnected); }
				else if (l.Owner == id) HostGone(l, disconnected);
			}
			DropPeer(id);
		}

		#endregion

		#region API used by the Steamworks stand-in

		internal static void HostLobby(ulong id, int limit, bool advertised)
		{
			lock (Sync)
			{
				var l = new Lobby { Id = id, Owner = Offline.Me.m_SteamID, Limit = Math.Max(1, Math.Min(limit, 31)), Advertised = advertised };
				l.Members.Add(new Member { Id = Offline.Me.m_SteamID, Name = Offline.LanName });
				Lobbies[id] = l;
				if (advertised && Ensure()) StartInternetHosting();
			}
		}

		// Internet hosting: ask the router to forward our port (UPnP) and tell the player the address to share.
		static bool upnpBusy, upnpMapped;
		static void StartInternetHosting()
		{
			if (upnpBusy) return;
			upnpBusy = true;
			int port = Port;
			var t = new System.Threading.Thread(() =>
			{
				string ext = string.Empty; int r = -99;
				try
				{
					byte[] b = new byte[64];
					r = LanNative.cm_upnp_map(port, b, b.Length);
					int n = Array.IndexOf(b, (byte) 0); if (n < 0) n = b.Length;
					ext = Encoding.ASCII.GetString(b, 0, n).Trim();
				}
				catch (Exception e) { Log("upnp: " + e.GetType().Name); }
				string diag = string.Empty;
				try { byte[] d = new byte[1536]; int dn = LanNative.cm_upnp_diag(d, d.Length); diag = Encoding.UTF8.GetString(d, 0, Math.Max(0, dn)); } catch (Exception) { }
				uint eip; bool haveExt = ParseIp(ext, out eip) && eip != 0;
				bool shared = haveExt && IsPrivate(eip); // the provider's own NAT (CGNAT): nobody can reach us
				lock (Sync) upnpMapped = r == 0;
				string local = IpStr(SafeLocalIp());
				Log("upnp result " + r + " external " + (haveExt ? ext : "?") + " local " + local);
				foreach (string part in diag.Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries)) Log("  router: " + part);
				var txt = new StringBuilder();
				txt.AppendLine("Charlie Murder - internet play");
				if (haveExt && !shared)
				{
					txt.AppendLine("Give this address to the players joining over the internet:");
					txt.AppendLine("  " + ext + ":" + port);
					txt.AppendLine("(they put it in ux0:data/cmport/lan_peers.txt on their Vita)");
				}
				if (r == 0) txt.AppendLine("Your router's port " + port + " (UDP) was opened automatically.");
				else
				{
					txt.AppendLine(r == 1 ? "Your router refused to open the port automatically."
						: r == -3 ? "Your router didn't offer automatic port opening (UPnP looks switched off; only other devices answered)."
						: "No router answered the automatic port-opening request (UPnP and NAT-PMP look switched off).");
					txt.AppendLine("To host over the internet, either switch on UPnP in the router's settings, or set up port forwarding:");
					txt.AppendLine("  protocol UDP, port " + port + " (external and internal), to this Vita: " + local);
					txt.AppendLine("  (giving the Vita a reserved / static address in the router keeps the rule working)");
				}
				if (shared) txt.AppendLine("Your internet provider shares one public address between customers (" + ext + "), so this Vita can't host over the internet. Let the other player host.");
				if (!haveExt) txt.AppendLine("Couldn't find the internet address: open the Vita's web browser and search \"what is my ip\".");
				if (diag.Length > 0) { txt.AppendLine(); txt.AppendLine("Details:"); foreach (string part in diag.Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries)) txt.AppendLine("  " + part); }
				txt.AppendLine("Players on the same Wi-Fi can join without any of this.");
				try
				{
					string f = Environment.GetEnvironmentVariable("CM_LAN_ADDR_FILE");
					if (!string.IsNullOrEmpty(f)) File.WriteAllText(f, txt.ToString().Replace("\r\n", "\n"));
				}
				catch (Exception) { }
				string note = haveExt && !shared && r == 0 ? "Internet address to share: " + ext + ":" + port
					: haveExt && !shared ? "Forward UDP " + port + " to " + local + ", then share " + ext + ":" + port
					: shared ? "Internet hosting not possible here (shared IP)"
					: "Internet play: see my_address.txt";
				Notify(note);
				lock (Sync) upnpBusy = false;
			});
			t.IsBackground = true;
			t.Start();
		}

		static void Notify(string text)
		{
			try { byte[] z = Encoding.ASCII.GetBytes(text + "\0"); LanNative.cm_lan_notify(z); } catch (Exception) { }
		}

		internal static Lobby Get(ulong id) { lock (Sync) { Lobby l; Lobbies.TryGetValue(id, out l); return l; } }

		internal static Found GetFound(ulong id) { lock (Sync) { foreach (Found f in FoundList) if (f.Id == id) return f; return null; } }

		internal static void Leave(ulong id)
		{
			lock (Sync)
			{
				Lobby l; if (!Lobbies.TryGetValue(id, out l)) { Log("leave: unknown lobby " + id.ToString("x")); return; }
				Lobbies.Remove(id);
				Log("leave lobby " + id.ToString("x") + (l.Owner == Offline.Me.m_SteamID ? " (host)" : ""));
				if (!Up || l.Closed) return;
				var pl = new List<byte>(); PutU64(pl, id);
				if (l.Owner == Offline.Me.m_SteamID)
				{
					foreach (Member m in l.Members) if (m.Id != Offline.Me.m_SteamID) { Peer q; if (peers.TryGetValue(m.Id, out q)) SendRel(q, R_CLOSED, pl); }
					if (upnpMapped && !upnpBusy)
					{
						upnpMapped = false; int port = Port;
						var t = new System.Threading.Thread(() => { try { LanNative.cm_upnp_unmap(port); } catch (Exception) { } });
						t.IsBackground = true; t.Start();
					}
				}
				else
				{
					Peer h; if (peers.TryGetValue(l.Owner, out h)) SendRel(h, R_LEAVE, pl);
				}
			}
		}

		internal static ulong StartFind(ulong call)
		{
			lock (Sync)
			{
				if (!Ensure()) return 0;
				findCollect.Clear();
				findCall = call; findEnd = Now + FindWindowMs;
				var b = Header(T_FIND);
				var targets = new HashSet<string>();
				uint bc = 0xFFFFFFFFu; try { bc = LanNative.cm_lan_broadcast(); } catch (Exception) { }
				Raw(0xFFFFFFFFu, DefaultPort, b);
				if (bc != 0xFFFFFFFFu) Raw(bc, DefaultPort, b);
				findTargets.Clear();
				foreach (string t in ExtraPeers())
				{
					string[] s = t.Split(':');
					uint ip; int port = DefaultPort;
					if (!ParseIp(s[0], out ip)) continue;
					if (s.Length > 1) int.TryParse(s[1], out port);
					findTargets.Add(new KeyValuePair<uint, int>(ip, port));
					Raw(ip, port, b);
				}
				findRepeats = 0;
				return call;
			}
		}

		static IEnumerable<string> ExtraPeers()
		{
			var list = new List<string>();
			string env = Environment.GetEnvironmentVariable("CM_LAN_PEERS");
			if (!string.IsNullOrEmpty(env)) list.AddRange(env.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries));
			string file = Environment.GetEnvironmentVariable("CM_LAN_PEERS_FILE");
			try
			{
				if (!string.IsNullOrEmpty(file) && File.Exists(file))
					foreach (string line in File.ReadAllLines(file)) { string t = line.Trim(); if (t.Length > 0 && !t.StartsWith("#")) list.Add(t); }
			}
			catch (Exception) { }
			return list;
		}

		static bool ParseIp(string s, out uint ip)
		{
			ip = 0; string[] p = s.Trim().Split('.'); if (p.Length != 4) return false;
			for (int i = 0; i < 4; i++) { byte v; if (!byte.TryParse(p[i], out v)) return false; ip = (ip << 8) | v; }
			return true;
		}

		internal static bool StartJoin(ulong call, ulong lobby)
		{
			lock (Sync)
			{
				Found f = null; foreach (Found x in FoundList) if (x.Id == lobby) { f = x; break; }
				if (f == null || !Ensure()) return false;
				Peer h = PeerFor(f.Owner, f.Ip, f.Port);
				h.LastHeard = Now;
				joinCall = call; joinLobby = lobby; joinEnd = Now + JoinTimeoutMs;
				var pl = new List<byte>(); PutU64(pl, lobby); PutStr(pl, Offline.LanName);
				SendRel(h, R_JOIN, pl);
				return true;
			}
		}

		internal static void MarkDirty(Lobby l) { lock (Sync) l.DataDirty = true; }

		internal static bool SendP2P(ulong to, byte[] data, int len, bool reliable)
		{
			lock (Sync)
			{
				if (to == Offline.Me.m_SteamID) { byte[] c = new byte[len]; Buffer.BlockCopy(data, 0, c, 0, len); Inbox.Enqueue(new KeyValuePair<ulong, byte[]>(to, c)); return true; }
				Peer p; if (!Up || !peers.TryGetValue(to, out p)) return false;
				if (!reliable && len <= MaxChunk)
				{
					var b = Header(T_UNREL); PutU32(b, p.UnrelSendSeq++);
					for (int i = 0; i < len; i++) b.Add(data[i]);
					SendTo(p, b);
					return true;
				}
				if (len <= MaxChunk) { var pl = new List<byte>(len); for (int i = 0; i < len; i++) pl.Add(data[i]); SendRel(p, R_P2P, pl); return true; }
				for (int off = 0; off < len; off += MaxChunk)
				{
					int c = Math.Min(MaxChunk, len - off);
					var pl = new List<byte>(c + 8); PutU32(pl, (uint) len); PutU32(pl, (uint) off);
					for (int i = 0; i < c; i++) pl.Add(data[off + i]);
					SendRel(p, R_P2PFRAG, pl);
				}
				return true;
			}
		}

		internal static string NameOf(ulong id)
		{
			lock (Sync)
			{
				foreach (Lobby l in Lobbies.Values) foreach (Member m in l.Members) if (m.Id == id) return m.Name;
				Peer p; if (peers.TryGetValue(id, out p)) return p.Name;
				return string.Empty;
			}
		}

		#endregion
	}
}

/* CM-VITA: achievements without Steam.
 * The game awards achievements through SignedInGamer.AwardAchievement -> SteamUserStats.SetAchievement.
 * Here they are kept in a file on the memory card (CM_ACH_FILE, one "ID<TAB>unix-time" per line), queued
 * for an in-game pop-up (drawn by CMAddons.dll), and listed by the Achievements menu, which on PC opened the
 * Steam overlay. Awards made while loading a save (the game re-awards what the character already has) are
 * recorded silently, so old achievements are imported without a burst of pop-ups. */
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Steamworks
{
	public static class CMAchievements
	{
		static readonly object sync = new object();
		static Dictionary<string, long> unlocked;
		static readonly Queue<string> toasts = new Queue<string>();
		static int silent;
		static volatile bool listOpen;

		static void Load()
		{
			if (unlocked != null) return;
			unlocked = new Dictionary<string, long>();
			string p = Environment.GetEnvironmentVariable("CM_ACH_FILE");
			try
			{
				if (!string.IsNullOrEmpty(p) && File.Exists(p))
					foreach (string line in File.ReadAllLines(p))
					{
						string[] f = line.Split('\t');
						if (f.Length == 0 || f[0].Length == 0) continue;
						long t = 0; if (f.Length > 1) long.TryParse(f[1], out t);
						if (!unlocked.ContainsKey(f[0])) unlocked[f[0]] = t;
					}
			}
			catch (Exception) { }
		}

		/* Records an award; returns true if it is new. New awards pop up unless made while loading a save. */
		public static bool Unlock(string id)
		{
			if (string.IsNullOrEmpty(id)) return false;
			lock (sync)
			{
				Load();
				if (unlocked.ContainsKey(id)) return false;
				long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
				unlocked[id] = now;
				string p = Environment.GetEnvironmentVariable("CM_ACH_FILE");
				try { if (!string.IsNullOrEmpty(p)) File.AppendAllText(p, id + "\t" + now + "\n"); } catch (Exception) { }
				if (silent == 0) toasts.Enqueue(id);
				Console.WriteLine("[achievements] unlocked " + id + (silent == 0 ? "" : " (from save, no pop-up)"));
				return true;
			}
		}

		public static bool IsUnlocked(string id) { lock (sync) { Load(); return unlocked.ContainsKey(id); } }
		public static long UnlockTime(string id) { lock (sync) { Load(); long t; return unlocked.TryGetValue(id, out t) ? t : 0; } }
		public static int UnlockedCount { get { lock (sync) { Load(); return unlocked.Count; } } }

		public static bool TryDequeueToast(out string id)
		{
			lock (sync) { if (toasts.Count > 0) { id = toasts.Dequeue(); return true; } }
			id = null; return false;
		}

		public static void BeginSilent() { Interlocked.Increment(ref silent); }
		public static void EndSilent() { Interlocked.Decrement(ref silent); }

		public static bool ListOpen { get { return listOpen; } }
		public static void OpenList()
		{
			if (listOpen) return;
			listOpen = true;
			Dispatch.Broadcast(new GameOverlayActivated_t { m_bActive = 1 }); // the game pauses input as for the Steam overlay
		}
		public static void CloseList()
		{
			if (!listOpen) return;
			listOpen = false;
			Dispatch.Broadcast(new GameOverlayActivated_t { m_bActive = 0 });
		}
	}
}

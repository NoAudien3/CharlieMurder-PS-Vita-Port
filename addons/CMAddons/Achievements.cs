/* CM-VITA add-ons drawn on top of the game (called once per frame at the end of Game1.Draw, patched in by cmpatch).
 *  - Achievement pop-up: when an achievement is unlocked for the first time, a banner slides in at the top.
 *  - Achievement list: the main menu's Achievements item (the Steam overlay on PC) opens a scrollable list.
 * Achievement titles and descriptions are written for this port; the game files only contain the IDs. */
using System;
using System.Diagnostics;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Steamworks;
using CharlieWin;

namespace CMAddons
{
	public static class Hooks
	{
		struct Ach { public string Id, Title, Desc; public Ach(string i, string t, string d) { Id = i; Title = t; Desc = d; } }

		static readonly Ach[] List = {
			new Ach("A_GOOD_ENDING", "Happy Ending", "Reach the good ending."),
			new Ach("A_BAD_ENDING", "Bad Ending", "Reach the bad ending."),
			new Ach("A_REVIVER", "Paramedic", "Bring a fallen bandmate back with the defibrillator."),
			new Ach("A_MUSIC_PRO", "Music Pro", "Play a song in the music minigame like a pro."),
			new Ach("A_DUAL_WIELDER", "Dual Wielder", "Go to town with a weapon in each hand."),
			new Ach("A_TOTEM_CLUSTER", "Totem Builder", "Build a totem out of body parts."),
			new Ach("A_BRAINSMASH_ARCADE", "Brainsmasher", "Smash the Brainsmash arcade machine."),
			new Ach("A_CAPTURE_SOULS", "Soul Collector", "Capture souls."),
			new Ach("A_TATTOO", "Fresh Ink", "Get a tattoo."),
			new Ach("A_ALL_TATTOOS", "Fully Inked", "Collect every tattoo."),
			new Ach("A_TEAMU", "Team Player", "Pull off a team-up attack."),
			new Ach("A_BURN_ELECTROCUTE_MELT_POISON", "Four Ways to Die", "Burn, electrocute, melt and poison your enemies."),
			new Ach("A_KILL_TEPES", "Tepes Down", "Defeat Tepes."),
			new Ach("A_KILL_PHANTOM", "Phantom Down", "Defeat the Phantom."),
			new Ach("A_KILL_BRUTE", "Brute Down", "Defeat the Brute."),
			new Ach("A_CRAFT_BEER", "Brewmaster", "Brew your own beer."),
			new Ach("A_GET_RELICS", "Relic Hunter", "Collect the relics."),
			new Ach("A_TOTAL_ANARCHY_PLAYTHROUGH_GOOD_ENDING", "Total Anarchy", "Reach the good ending on Total Anarchy."),
			new Ach("A_CHAOS_PLAYTHROUGH_GOOD_ENDING", "Pure Chaos", "Reach the good ending on Chaos."),
			new Ach("A_UNLOCK_BANDS", "Battle of the Bands", "Unlock the bands."),
			new Ach("A_KILL_CIRCE", "Circe Down", "Defeat Circe."),
			new Ach("A_KILL_MOTHER", "Mother Down", "Defeat Mother."),
			new Ach("A_KILL_TRUCKER", "Trucker Down", "Defeat the Trucker."),
			new Ach("A_KILL_BAAL", "Baal Down", "Defeat Baal."),
			new Ach("A_KILL_WRETCH", "Wretch Down", "Defeat the Wretch."),
			new Ach("A_KILL_VLAD", "Vlad Down", "Defeat Vlad."),
			new Ach("A_KILL_GORE", "Gore Down", "Defeat Gore."),
			new Ach("A_COLLECT_SMOCKULA", "Smockula", "Collect Smockula."),
			new Ach("A_DYE_CLOTHES", "Fashionista", "Dye a piece of clothing."),
			new Ach("A_EAT_HEART_WHILE_FEMALE", "Heartbreaker", "Eat a heart while playing as Kelly."),
		};

		static readonly Stopwatch clock = Stopwatch.StartNew();
		static readonly StringBuilder sb = new StringBuilder(128);
		static bool failed;

		public static void Draw()
		{
			if (failed) return;
			try
			{
				SyncFromSaves();
				TutDemo();
				MapJump();
				SettingsAutoSave();
				InputLog();
				if (CMAchievements.ListOpen) DrawList();
				else if (releaseWait) ReleaseWhenIdle();
				DrawToast();
			}
			catch (Exception e)
			{
				failed = true; // never take the game down over an overlay
				Console.WriteLine("[achievements] overlay disabled: " + e);
			}
		}

		static Ach Find(string id)
		{
			foreach (Ach a in List) if (a.Id == id) return a;
			return new Ach(id, id, string.Empty);
		}

		static void Text(string s, float x, float y, Color c, float scale, int align)
		{
			sb.Clear(); sb.Append(s);
			CharlieWin.text.Text.DrawText(sb, new Vector2(x, y), c, scale, align);
		}

		static void Box(float x, float y, float w, float h, Color c)
		{
			SpriteTools.sprite.Draw(Game1.nullTex, new Rectangle((int) x, (int) y, (int) w, (int) h), c);
		}

		// Characters loaded from a save carry their own unlocked flags; record those (local players only) without a
		// pop-up, so achievements earned before this feature, or on another character, show in the list.
		static double nextSync;
		static void SyncFromSaves()
		{
			double now = clock.Elapsed.TotalSeconds;
			if (now < nextSync) return;
			nextSync = now + 2.0;
			var chars = Game1.character; var map = Game1.gamerPlayerMap;
			if (chars == null || map == null) return;
			string[] ids = CharlieWin.achievements.AchievementDef.achievementStr;
			foreach (var c in chars)
			{
				if (c == null || !c.exists) continue;
				Player p = map.GetPlayer(c);
				if (p == null || p.achievements == null || p.achievements.achievement == null) continue;
				foreach (var kv in p.achievements.achievement)
				{
					var d = kv.Value;
					if (d == null || !d.unlocked || d.playerIdx < 0 || ids == null || d.ID < 0 || d.ID >= ids.Length) continue;
					if (CMAchievements.IsUnlocked(ids[d.ID])) continue;
					CMAchievements.BeginSilent();
					try { CMAchievements.Unlock(ids[d.ID]); } finally { CMAchievements.EndSilent(); }
				}
			}
		}

		/* CM_TUT_DEMO=1 (test switch): keeps re-showing the inventory / email / level-up tutorial bubbles for every
		 * local player, so their button prompts can be checked on screen. */
		static readonly bool tutDemo = Environment.GetEnvironmentVariable("CM_TUT_DEMO") == "1";
		static double tutNext;
		static int tutStep;
		static System.Reflection.FieldInfo[] tutF;
		static void TutDemo()
		{
			if (!tutDemo) return;
			double now = clock.Elapsed.TotalSeconds;
			if (now >= tutNext) { tutNext = now + 4.0; tutStep++; }
			var chars = Game1.character; var map = Game1.gamerPlayerMap;
			if (chars == null || map == null) return;
			foreach (var c in chars)
			{
				if (c == null || !c.exists) continue;
				Player p = map.GetPlayer(c);
				if (p == null || p.tut == null) continue;
				object t = p.tut;
				if (tutF == null)
				{
					tutF = new System.Reflection.FieldInfo[6];
					string[] n = { "invVis", "invVisFrame", "levUpVis", "levUpVisFrame", "emailVis", "emailVisFrame" };
					for (int i = 0; i < 6; i++)
						tutF[i] = t.GetType().GetField(n[i], System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
				}
				int k = (tutStep % 3) * 2;
				for (int i = 0; i < 6; i++)
					if (tutF[i] != null) tutF[i].SetValue(t, (i == k) ? 10.5f : (i == k + 1) ? 1f : 0f);
			}
		}

		/* CM_MAP_JUMP=<map> (test switch): once a level has been running for 8 s, load map/data/<map>.zax the way the
		 * game's own debug map jump does (without marking anything completed). */
		static readonly string jumpTo = Environment.GetEnvironmentVariable("CM_MAP_JUMP");
		static double jumpSeen = -1;
		static bool jumped;
		static void MapJump()
		{
			if (jumped || string.IsNullOrEmpty(jumpTo)) return;
			var chars = Game1.character;
			bool inLevel = Game1.map != null && chars != null && chars.Length > 0 && chars[0] != null && chars[0].exists;
			double now = clock.Elapsed.TotalSeconds;
			if (!inLevel) { jumpSeen = -1; return; }
			if (jumpSeen < 0) { jumpSeen = now; return; }
			if (now - jumpSeen < 8) return;
			jumped = true;
			Console.WriteLine("[cm] map jump -> " + jumpTo);
			Game1.Clear();
			Game1.map.Read("map/data/" + jumpTo + ".zax");
			const System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
			typeof(MapEdit.ScrollManager).GetMethod("Reset", bf, null, Type.EmptyTypes, null)?.Invoke(null, null);
			Game1.player.GetType().GetMethod("LeftMapInit", bf, null, Type.EmptyTypes, null)?.Invoke(Game1.player, null);
		}

		/* The game writes config.ini only from ApplyVideo (picking a video option or the menu's own exit item), so
		 * leaving Settings with Circle lost the triggers choice (stored in CurrentVibration) and the volumes. Once a
		 * second: if any of those values changed, save config.ini through the game's own SaveVideoConfig. */
		static System.Reflection.FieldInfo[] cfgF;
		static System.Reflection.MethodInfo cfgSave, cfgBlood;
		static int[] cfgLast;
		static double cfgNext;
		static void SettingsAutoSave()
		{
			double now = clock.Elapsed.TotalSeconds;
			if (now < cfgNext) return;
			cfgNext = now + 1.0;
			const System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
			if (cfgF == null)
			{
				string[] n = { "CurrentVibration", "CurrentMusicVolume", "CurrentSoundVolume", "PauseOnLostFocus" };
				cfgF = new System.Reflection.FieldInfo[n.Length];
				for (int i = 0; i < n.Length; i++) cfgF[i] = typeof(flibitPort).GetField(n[i], bf);
				cfgSave = typeof(flibitPort).GetMethod("SaveVideoConfig", bf);
				cfgBlood = typeof(flibitPort).GetMethod("get_CurrentBlood", bf);
			}
			int[] v = new int[cfgF.Length + 1];
			for (int i = 0; i < cfgF.Length; i++) v[i] = cfgF[i] != null ? (int) cfgF[i].GetValue(null) : 0;
			v[cfgF.Length] = cfgBlood != null ? (int) cfgBlood.Invoke(null, null) : 0;
			if (cfgLast == null) { cfgLast = v; return; }
			bool changed = false;
			for (int i = 0; i < v.Length; i++) if (v[i] != cfgLast[i]) changed = true;
			if (!changed || cfgSave == null) return;
			cfgLast = v;
			var pp = SpriteTools.sprite != null ? SpriteTools.sprite.GraphicsDevice.PresentationParameters : null;
			int w = pp != null ? pp.BackBufferWidth : 960, h = pp != null ? pp.BackBufferHeight : 544;
			cfgSave.Invoke(null, new object[] { w, h });
			Console.WriteLine("[cm] settings saved (triggers " + (v[0] != 0 ? "rear" : "front") + ")");
		}

		/* CM_INPUT_LOG=1 (test switch): logs presses of L3/R3 and the triggers on the first pad */
		static readonly bool inputLog = Environment.GetEnvironmentVariable("CM_INPUT_LOG") == "1";
		static int inputLast;
		static void InputLog()
		{
			if (!inputLog) return;
			var st = Microsoft.Xna.Framework.Input.GamePad.GetRawStateEXT(Microsoft.Xna.Framework.PlayerIndex.One);
			int v = (st.Buttons.LeftStick == Microsoft.Xna.Framework.Input.ButtonState.Pressed ? 1 : 0)
				| (st.Buttons.RightStick == Microsoft.Xna.Framework.Input.ButtonState.Pressed ? 2 : 0)
				| (st.Triggers.Left > 0.5f ? 4 : 0) | (st.Triggers.Right > 0.5f ? 8 : 0);
			if (v == inputLast) return;
			inputLast = v;
			Console.WriteLine("[cm] input: L3 " + (v & 1) + " R3 " + ((v >> 1) & 1) + " LT " + ((v >> 2) & 1) + " RT " + ((v >> 3) & 1));
		}

		#region Pop-up

		const double ToastIn = 0.35, ToastHold = 4.0, ToastOut = 0.5;
		static string toastId;
		static double toastStart;
		static bool demoDone;

		static void DrawToast()
		{
			double now = clock.Elapsed.TotalSeconds;
			if (toastId == null)
			{
				string id;
				if (CMAchievements.TryDequeueToast(out id)) { toastId = id; toastStart = now; }
				else if (!demoDone && Environment.GetEnvironmentVariable("CM_ACH_DEMO") == "1" && now > 5)
				{
					demoDone = true; toastId = "A_TATTOO"; toastStart = now; // preview only; nothing is unlocked
				}
				else return;
			}
			double t = now - toastStart;
			if (t > ToastIn + ToastHold + ToastOut) { toastId = null; return; }
			float slide = t < ToastIn ? (float) (t / ToastIn) : 1f;
			slide = 1f - (1f - slide) * (1f - slide);
			float alpha = t > ToastIn + ToastHold ? (float) (1 - (t - ToastIn - ToastHold) / ToastOut) : 1f;

			Vector2 scr = MapEdit.ScrollManager.screenSize;
			float w = 460, h = 62;
			float x = (scr.X - w) / 2, y = -h - 4 + (h + 20) * slide;
			Ach a = Find(toastId);

			SpriteTools.BeginAlpha();
			Box(x, y, w, h, new Color(0f, 0f, 0f, 0.82f * alpha));
			Box(x, y + h - 4, w, 4, new Color(0.85f, 0.1f, 0.12f, alpha));
			Text("ACHIEVEMENT UNLOCKED", scr.X / 2, y + 15, new Color(0.95f, 0.8f, 0.3f, alpha), 0.5f, 1);
			Text(a.Title, scr.X / 2, y + 38, new Color(1f, 1f, 1f, alpha), 0.7f, 1);
			SpriteTools.End();
		}

		#endregion

		#region List

		static int sel, top;
		static GamePadState prev;
		static double repeatAt;
		static bool wasOpen;
		const int Rows = 6;

		static void DrawList()
		{
			GamePadState pad = GamePad.GetRawStateEXT(PlayerIndex.One);
			double now = clock.Elapsed.TotalSeconds;
			if (!wasOpen) { wasOpen = true; prev = pad; sel = 0; top = 0; GamePad.SetInputCaptureEXT(true); }

			bool back = (pad.IsButtonDown(Buttons.B) && !prev.IsButtonDown(Buttons.B)) ||
				(pad.IsButtonDown(Buttons.Start) && !prev.IsButtonDown(Buttons.Start));
			int dir = 0;
			bool down = pad.IsButtonDown(Buttons.DPadDown) || pad.ThumbSticks.Left.Y < -0.5f;
			bool up = pad.IsButtonDown(Buttons.DPadUp) || pad.ThumbSticks.Left.Y > 0.5f;
			bool prevDown = prev.IsButtonDown(Buttons.DPadDown) || prev.ThumbSticks.Left.Y < -0.5f;
			bool prevUp = prev.IsButtonDown(Buttons.DPadUp) || prev.ThumbSticks.Left.Y > 0.5f;
			if (down && (!prevDown || now >= repeatAt)) { dir = 1; repeatAt = now + (prevDown ? 0.08 : 0.4); }
			if (up && (!prevUp || now >= repeatAt)) { dir = -1; repeatAt = now + (prevUp ? 0.08 : 0.4); }
			prev = pad;
			sel = Math.Max(0, Math.Min(List.Length - 1, sel + dir));
			if (sel < top) top = sel;
			if (sel >= top + Rows) top = sel - Rows + 1;

			Vector2 scr = MapEdit.ScrollManager.screenSize;
			int have = 0;
			foreach (Ach a in List) if (CMAchievements.IsUnlocked(a.Id)) have++;

			SpriteTools.BeginAlpha();
			Box(0, 0, scr.X, scr.Y, new Color(0f, 0f, 0f, 0.9f));
			Text("ACHIEVEMENTS", scr.X / 2, 18, Color.White, 0.9f, 1);
			Text(have + " / " + List.Length + " unlocked", scr.X / 2, 62, new Color(0.95f, 0.8f, 0.3f, 1f), 0.5f, 1);

			float rowH = 62, x0 = 110, w = scr.X - 2 * x0, y0 = 98;
			for (int r = 0; r < Rows && top + r < List.Length; r++)
			{
				int i = top + r;
				Ach a = List[i];
				bool got = CMAchievements.IsUnlocked(a.Id);
				float y = y0 + r * rowH;
				if (i == sel) Box(x0 - 10, y - 4, w + 20, rowH - 6, new Color(0.85f, 0.1f, 0.12f, 0.35f));
				Box(x0, y + 8, 22, 22, got ? new Color(0.95f, 0.8f, 0.3f, 1f) : new Color(0.25f, 0.25f, 0.25f, 1f));
				Color tc = got ? Color.White : new Color(0.55f, 0.55f, 0.55f, 1f);
				Text(a.Title, x0 + 40, y, tc, 0.6f, 0);
				string d = a.Desc;
				if (got)
				{
					long ts = CMAchievements.UnlockTime(a.Id);
					if (ts > 0) d += "  (" + DateTimeOffset.FromUnixTimeSeconds(ts).ToLocalTime().ToString("yyyy-MM-dd") + ")";
				}
				Text(d, x0 + 40, y + 28, new Color(0.7f, 0.7f, 0.7f, 1f), 0.42f, 0);
			}
			if (top > 0) Text("^", x0 + w - 10, y0 + 12, Color.White, 0.6f, 1);
			if (top + Rows < List.Length) Text("v", x0 + w - 10, y0 + (Rows - 1) * rowH + 24, Color.White, 0.6f, 1);
			Text("[b] Back", scr.X - 40, scr.Y - 44, Color.White, 0.55f, 2);
			SpriteTools.End();

			if (back) { CMAchievements.CloseList(); wasOpen = false; releaseWait = true; }
		}

		// Keep the game's input held until the button that closed the list is let go, so it doesn't act in the menu
		static bool releaseWait;
		static void ReleaseWhenIdle()
		{
			GamePadState p = GamePad.GetRawStateEXT(PlayerIndex.One);
			if (p.Buttons.Equals(new GamePadButtons()) && p.DPad.Equals(new GamePadDPad()) &&
				p.ThumbSticks.Left.LengthSquared() < 0.25f)
			{
				GamePad.SetInputCaptureEXT(false);
				releaseWait = false;
			}
		}

		#endregion
	}
}

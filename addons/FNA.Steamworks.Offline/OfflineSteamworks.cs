/* CM-VITA: offline stand-in for the Steamworks.NET surface that FNA.Steamworks
 * (Ms-PL, flibitijibibo) compiles against. There is no Steam on the PS Vita, so:
 *  - one local, always-signed-in user;
 *  - "lobbies" exist only in memory, so NetworkSessionType.Local sessions
 *    (which FNA.Steamworks builds on lobbies) work for local play;
 *  - lobbies of online session types are shared on the local network (LanNet.cs), so the
 *    game's online Host / Quick Match / Join work between Vitas on the same Wi-Fi;
 *  - leaderboards and friends return nothing;
 *  - achievements are accepted and appended to a local log (no unlock UI).
 * No copy protection is involved: the game itself never checks ownership; this only
 * replaces online platform services that cannot exist on this hardware.
 * Results of async calls are delivered from SteamAPI.RunCallbacks(), like Steam does. */
using System;
using System.Collections.Generic;

namespace Steamworks
{
	public static class OfflineLog
	{
		public static string AchievementLogPath = null; // set by the host; null = in-memory only
		public static readonly List<string> Achievements = new List<string>();
	}

	#region Handles

	public struct CSteamID : IEquatable<CSteamID>
	{
		public ulong m_SteamID;
		public static readonly CSteamID Nil = new CSteamID();
		public CSteamID(ulong id) { m_SteamID = id; }
		public static bool operator ==(CSteamID a, CSteamID b) { return a.m_SteamID == b.m_SteamID; }
		public static bool operator !=(CSteamID a, CSteamID b) { return a.m_SteamID != b.m_SteamID; }
		public static explicit operator ulong(CSteamID id) { return id.m_SteamID; }
		public static explicit operator CSteamID(ulong v) { return new CSteamID(v); }
		public bool Equals(CSteamID o) { return m_SteamID == o.m_SteamID; }
		public override bool Equals(object o) { return o is CSteamID && Equals((CSteamID) o); }
		public override int GetHashCode() { return m_SteamID.GetHashCode(); }
		public override string ToString() { return m_SteamID.ToString(); }
		public AccountID_t GetAccountID() { return new AccountID_t { m_AccountID = (uint) m_SteamID }; }
	}
	public struct AccountID_t { public uint m_AccountID; }
	public struct SteamAPICall_t { public ulong m_SteamAPICall; public SteamAPICall_t(ulong v) { m_SteamAPICall = v; } }
	public struct SteamLeaderboard_t { public ulong m_SteamLeaderboard; }
	public struct SteamLeaderboardEntries_t { public ulong m_SteamLeaderboardEntries; }
	public struct AppId_t { public uint m_AppId; public AppId_t(uint v) { m_AppId = v; } public override string ToString() { return m_AppId.ToString(); } }
	public struct UGCHandle_t { public ulong m_UGCHandle; }
	public struct FriendGameInfo_t { public ulong m_gameID; }

	#endregion

	#region Enums

	public enum EResult { k_EResultOK = 1, k_EResultFail = 2, k_EResultNoConnection = 3 }
	public enum ELobbyType { k_ELobbyTypePrivate = 0, k_ELobbyTypeFriendsOnly = 1, k_ELobbyTypePublic = 2, k_ELobbyTypeInvisible = 3 }
	public enum ELobbyComparison { k_ELobbyComparisonEqualToOrLessThan = -2, k_ELobbyComparisonLessThan = -1, k_ELobbyComparisonEqual = 0, k_ELobbyComparisonGreaterThan = 1, k_ELobbyComparisonEqualToOrGreaterThan = 2, k_ELobbyComparisonNotEqual = 3 }
	public enum EP2PSessionError { k_EP2PSessionErrorNone = 0, k_EP2PSessionErrorNotRunningApp = 1, k_EP2PSessionErrorNoRightsToApp = 2, k_EP2PSessionErrorDestinationNotLoggedIn = 3, k_EP2PSessionErrorTimeout = 4 }
	public enum EP2PSend { k_EP2PSendUnreliable = 0, k_EP2PSendUnreliableNoDelay = 1, k_EP2PSendReliable = 2, k_EP2PSendReliableWithBuffering = 3 }
	public enum ENotificationPosition { k_EPositionTopLeft = 0, k_EPositionTopRight = 1, k_EPositionBottomLeft = 2, k_EPositionBottomRight = 3 }
	public enum EOverlayToStoreFlag { k_EOverlayToStoreFlag_None = 0, k_EOverlayToStoreFlag_AddToCart = 1, k_EOverlayToStoreFlag_AddToCartAndShow = 2 }
	public enum EPersonaState { k_EPersonaStateOffline = 0, k_EPersonaStateOnline = 1, k_EPersonaStateBusy = 2, k_EPersonaStateAway = 3, k_EPersonaStateSnooze = 4 }
	public enum EFriendRelationship { k_EFriendRelationshipNone = 0, k_EFriendRelationshipBlocked = 1, k_EFriendRelationshipRequestRecipient = 2, k_EFriendRelationshipFriend = 3, k_EFriendRelationshipRequestInitiator = 4, k_EFriendRelationshipIgnored = 5, k_EFriendRelationshipIgnoredFriend = 6 }
	[Flags] public enum EFriendFlags { k_EFriendFlagNone = 0, k_EFriendFlagBlocked = 1, k_EFriendFlagFriendshipRequested = 2, k_EFriendFlagImmediate = 4, k_EFriendFlagClanMember = 8, k_EFriendFlagOnGameServer = 0x10, k_EFriendFlagRequestingFriendship = 0x80, k_EFriendFlagRequestingInfo = 0x100, k_EFriendFlagIgnored = 0x200, k_EFriendFlagIgnoredFriend = 0x400, k_EFriendFlagAll = 0xFFFF }
	[Flags] public enum EChatMemberStateChange { k_EChatMemberStateChangeEntered = 1, k_EChatMemberStateChangeLeft = 2, k_EChatMemberStateChangeDisconnected = 4, k_EChatMemberStateChangeKicked = 8, k_EChatMemberStateChangeBanned = 16 }
	public enum EGamepadTextInputMode { k_EGamepadTextInputModeNormal = 0, k_EGamepadTextInputModePassword = 1 }
	public enum EGamepadTextInputLineMode { k_EGamepadTextInputLineModeSingleLine = 0, k_EGamepadTextInputLineModeMultipleLines = 1 }
	public enum ELeaderboardDataRequest { k_ELeaderboardDataRequestGlobal = 0, k_ELeaderboardDataRequestGlobalAroundUser = 1, k_ELeaderboardDataRequestFriends = 2, k_ELeaderboardDataRequestUsers = 3 }
	public enum ELeaderboardUploadScoreMethod { k_ELeaderboardUploadScoreMethodNone = 0, k_ELeaderboardUploadScoreMethodKeepBest = 1, k_ELeaderboardUploadScoreMethodForceUpdate = 2 }

	#endregion

	#region Callback structs

	public struct LobbyCreated_t { public EResult m_eResult; public ulong m_ulSteamIDLobby; }
	public struct LobbyEnter_t { public ulong m_ulSteamIDLobby; public uint m_rgfChatPermissions; public bool m_bLocked; public uint m_EChatRoomEnterResponse; }
	public struct LobbyMatchList_t { public uint m_nLobbiesMatching; }
	public struct LobbyDataUpdate_t { public ulong m_ulSteamIDLobby; public ulong m_ulSteamIDMember; public byte m_bSuccess; }
	public struct LobbyChatUpdate_t { public ulong m_ulSteamIDLobby; public ulong m_ulSteamIDUserChanged; public ulong m_ulSteamIDMakingChange; public uint m_rgfChatMemberStateChange; }
	public struct GameLobbyJoinRequested_t { public CSteamID m_steamIDLobby; public CSteamID m_steamIDFriend; }
	public struct GameOverlayActivated_t { public byte m_bActive; }
	public struct GamepadTextInputDismissed_t { public bool m_bSubmitted; public uint m_unSubmittedText; }
	public struct P2PSessionRequest_t { public CSteamID m_steamIDRemote; }
	public struct P2PSessionConnectFail_t { public CSteamID m_steamIDRemote; public byte m_eP2PSessionError; }
	public struct UserStatsReceived_t { public ulong m_nGameID; public EResult m_eResult; public CSteamID m_steamIDUser; }
	public struct UserStatsStored_t { public ulong m_nGameID; public EResult m_eResult; }
	public struct LeaderboardFindResult_t { public SteamLeaderboard_t m_hSteamLeaderboard; public byte m_bLeaderboardFound; }
	public struct LeaderboardScoresDownloaded_t { public SteamLeaderboard_t m_hSteamLeaderboard; public SteamLeaderboardEntries_t m_hSteamLeaderboardEntries; public int m_cEntryCount; }
	public struct LeaderboardEntry_t { public CSteamID m_steamIDUser; public int m_nGlobalRank; public int m_nScore; public int m_cDetails; public UGCHandle_t m_hUGC; }

	#endregion

	#region Callback dispatch

	internal static class Dispatch
	{
		static ulong nextCall = 1;
		static readonly Dictionary<ulong, object> results = new Dictionary<ulong, object>();
		static readonly List<Action> pending = new List<Action>();
		static readonly Dictionary<Type, List<Delegate>> listeners = new Dictionary<Type, List<Delegate>>();

		internal static SteamAPICall_t Queue<T>(T result) where T : struct
		{
			lock (results) { ulong id = nextCall++; results[id] = result; return new SteamAPICall_t(id); }
		}
		static readonly HashSet<ulong> waiting = new HashSet<ulong>();
		internal static ulong Reserve() { lock (results) { ulong id = nextCall++; waiting.Add(id); return id; } }
		internal static void Complete<T>(ulong id, T result) where T : struct { lock (results) { waiting.Remove(id); results[id] = result; } }
		internal static bool IsWaiting(ulong id) { lock (results) return waiting.Contains(id); }
		internal static bool Take(ulong id, out object result)
		{
			lock (results) { if (results.TryGetValue(id, out result)) { results.Remove(id); return true; } return false; }
		}
		internal static void Post(Action a) { lock (pending) pending.Add(a); }
		internal static void Listen(Type t, Delegate d)
		{
			lock (listeners) { List<Delegate> l; if (!listeners.TryGetValue(t, out l)) listeners[t] = l = new List<Delegate>(); l.Add(d); }
		}
		internal static void Unlisten(Type t, Delegate d)
		{
			lock (listeners) { List<Delegate> l; if (listeners.TryGetValue(t, out l)) l.Remove(d); }
		}
		internal static void Broadcast<T>(T value) where T : struct
		{
			Post(() =>
			{
				Delegate[] ds;
				lock (listeners) { List<Delegate> l; if (!listeners.TryGetValue(typeof(T), out l)) return; ds = l.ToArray(); }
				foreach (Delegate d in ds) ((Callback<T>.DispatchDelegate) d)(value);
			});
		}
		internal static void Run()
		{
			Lan.Pump();
			Action[] run;
			lock (pending) { if (pending.Count == 0) return; run = pending.ToArray(); pending.Clear(); }
			foreach (Action a in run) a();
		}
	}

	public sealed class Callback<T> : IDisposable where T : struct
	{
		public delegate void DispatchDelegate(T param);
		DispatchDelegate func;
		public static Callback<T> Create(DispatchDelegate func) { return new Callback<T>(func); }
		public static Callback<T> CreateGameServer(DispatchDelegate func) { return new Callback<T>(func); }
		public Callback(DispatchDelegate func, bool bGameServer = false) { Register(func); }
		public void Register(DispatchDelegate f) { Unregister(); func = f; if (f != null) Dispatch.Listen(typeof(T), f); }
		public void Unregister() { if (func != null) Dispatch.Unlisten(typeof(T), func); func = null; }
		public void Dispose() { Unregister(); }
	}

	public sealed class CallResult<T> : IDisposable where T : struct
	{
		public delegate void APIDispatchDelegate(T param, bool bIOFailure);
		APIDispatchDelegate func;
		ulong call;
		public static CallResult<T> Create(APIDispatchDelegate func = null) { return new CallResult<T>(func); }
		public CallResult(APIDispatchDelegate func = null) { this.func = func; }
		public SteamAPICall_t Handle { get { return new SteamAPICall_t(call); } }
		public bool IsActive() { return call != 0; }
		public void Set(SteamAPICall_t hAPICall, APIDispatchDelegate func = null)
		{
			if (func != null) this.func = func;
			call = hAPICall.m_SteamAPICall;
			ulong mine = call;
			Action deliver = null;
			deliver = () =>
			{
				if (call != mine) return; // re-Set or cancelled
				if (Dispatch.IsWaiting(mine)) { Dispatch.Post(deliver); return; } // network result not in yet
				object r;
				bool ok = Dispatch.Take(mine, out r);
				call = 0;
				if (this.func != null) this.func(ok ? (T) r : default(T), !ok);
			};
			Dispatch.Post(deliver);
		}
		public void Cancel() { call = 0; }
		public void Dispose() { Cancel(); }
	}

	#endregion

	#region Offline state

	internal static class Offline
	{
		// Individual account, universe public; the account number is random per launch so two Vitas never collide.
		internal static readonly CSteamID Me = new CSteamID(0x0110000100000000UL | (uint) new Random().Next(1, int.MaxValue));
		internal const string Name = "Player"; // the local signed-in gamer (unchanged from offline play)
		static string lanName;
		// What other players see for us on the network: the Vita's user name when it can be read
		internal static string LanName { get { if (lanName == null) { string n = Lan.UserName(); lanName = string.IsNullOrEmpty(n) ? "Vita-" + ((uint) Me.m_SteamID % 10000).ToString("0000") : n; } return lanName; } }
		internal static ulong nextLobby = 0x0186000000000001UL;
		internal sealed class Lobby { public int Limit; public bool Joinable = true; public readonly Dictionary<string, string> Data = new Dictionary<string, string>(); }
		internal static readonly Dictionary<ulong, Lobby> Lobbies = new Dictionary<ulong, Lobby>();
	}

	#endregion

	#region Interfaces

	public static class SteamAPI
	{
		public static bool Init() { return true; }
		public static void Shutdown() { try { lock (Lan.Sync) { if (Lan.Up) LanNative.cm_lan_close(); Lan.Up = false; } } catch (Exception) { } }
		public static void RunCallbacks() { Dispatch.Run(); }
		public static bool IsSteamRunning() { return true; }
		public static bool RestartAppIfNecessary(AppId_t id) { return false; }
	}

	public static class SteamUser
	{
		public static CSteamID GetSteamID() { return Offline.Me; }
		public static bool BLoggedOn() { return true; }
	}

	public static class SteamUtils
	{
		public static AppId_t GetAppID() { return new AppId_t(405290); }
		public static bool GetImageSize(int iImage, out uint pnWidth, out uint pnHeight) { pnWidth = pnHeight = 0; return false; }
		public static bool GetImageRGBA(int iImage, byte[] pubDest, int nDestBufferSize) { return false; }
		public static void SetOverlayNotificationPosition(ENotificationPosition p) { }
		public static bool ShowGamepadTextInput(EGamepadTextInputMode mode, EGamepadTextInputLineMode line, string desc, uint maxChars, string existing)
		{
			// No Steam keyboard: report "dismissed, not submitted" so the caller's guide flow completes
			Dispatch.Broadcast(new GamepadTextInputDismissed_t { m_bSubmitted = false, m_unSubmittedText = 0 });
			return true;
		}
		public static bool GetEnteredGamepadTextInput(out string text, uint cchText) { text = string.Empty; return false; }
		public static bool IsOverlayEnabled() { return false; }
	}

	public static class SteamFriends
	{
		public static string GetPersonaName() { return Offline.Name; }
		public static string GetFriendPersonaName(CSteamID id) { return id == Offline.Me ? Offline.LanName : Lan.NameOf(id.m_SteamID); }
		public static string GetPlayerNickname(CSteamID id) { return null; }
		public static EPersonaState GetFriendPersonaState(CSteamID id) { return id == Offline.Me || Lan.NameOf(id.m_SteamID).Length > 0 ? EPersonaState.k_EPersonaStateOnline : EPersonaState.k_EPersonaStateOffline; }
		public static EFriendRelationship GetFriendRelationship(CSteamID id) { return EFriendRelationship.k_EFriendRelationshipNone; }
		public static int GetFriendCount(EFriendFlags flags) { return 0; }
		public static CSteamID GetFriendByIndex(int i, EFriendFlags flags) { return CSteamID.Nil; }
		public static bool GetFriendGamePlayed(CSteamID id, out FriendGameInfo_t info) { info = default(FriendGameInfo_t); return false; }
		public static void ActivateGameOverlay(string dialog) { if (dialog == "Achievements") CMAchievements.OpenList(); }
		public static void ActivateGameOverlayToUser(string dialog, CSteamID id) { }
		public static void ActivateGameOverlayToStore(AppId_t app, EOverlayToStoreFlag flag) { }
		public static void ActivateGameOverlayInviteDialog(CSteamID lobby) { }
		public static bool SetRichPresence(string key, string value) { return true; }
		public static void ClearRichPresence() { }
	}

	public static class SteamMatchmaking
	{
		public static SteamAPICall_t CreateLobby(ELobbyType type, int maxMembers)
		{
			ulong id;
			lock (Offline.Lobbies) id = 0x0186000000000000UL | ((ulong) (uint) Offline.Me.m_SteamID << 16) | (Offline.nextLobby++ & 0xFFFF);
			// Private lobbies back local (same-Vita) sessions; public / friends-only ones are shared on the network
			bool shared = type == ELobbyType.k_ELobbyTypePublic || type == ELobbyType.k_ELobbyTypeFriendsOnly;
			Lan.HostLobby(id, maxMembers, shared);
			return Dispatch.Queue(new LobbyCreated_t { m_eResult = EResult.k_EResultOK, m_ulSteamIDLobby = id });
		}
		public static SteamAPICall_t JoinLobby(CSteamID lobby)
		{
			ulong call = Dispatch.Reserve();
			if (!Lan.StartJoin(call, lobby.m_SteamID)) Dispatch.Complete(call, new LobbyEnter_t { m_ulSteamIDLobby = 0, m_EChatRoomEnterResponse = 2 });
			return new SteamAPICall_t(call);
		}
		public static void LeaveLobby(CSteamID lobby) { Lan.Leave(lobby.m_SteamID); }
		public static SteamAPICall_t RequestLobbyList()
		{
			ulong call = Dispatch.Reserve();
			if (Lan.StartFind(call) == 0)
			{
				lock (Lan.Sync) { Lan.FoundList.Clear(); Lan.NumFilters.Clear(); Lan.SlotsFilter = 0; }
				Dispatch.Complete(call, new LobbyMatchList_t { m_nLobbiesMatching = 0 });
			}
			return new SteamAPICall_t(call);
		}
		public static CSteamID GetLobbyByIndex(int i)
		{
			lock (Lan.Sync) return i >= 0 && i < Lan.FoundList.Count ? new CSteamID(Lan.FoundList[i].Id) : CSteamID.Nil;
		}
		public static void AddRequestLobbyListFilterSlotsAvailable(int slots) { lock (Lan.Sync) Lan.SlotsFilter = slots; }
		public static void AddRequestLobbyListNumericalFilter(string key, int value, ELobbyComparison cmp)
		{
			if (cmp == ELobbyComparison.k_ELobbyComparisonEqual) lock (Lan.Sync) Lan.NumFilters.Add(new KeyValuePair<string, int>(key, value));
		}
		public static void AddRequestLobbyListStringFilter(string key, string value, ELobbyComparison cmp) { }
		public static string GetLobbyData(CSteamID lobby, string key)
		{
			string v;
			lock (Lan.Sync)
			{
				Lan.Lobby l = Lan.Get(lobby.m_SteamID);
				if (l != null) return l.Data.TryGetValue(key, out v) ? v : string.Empty;
				Lan.Found f = Lan.GetFound(lobby.m_SteamID);
				if (f != null) return f.Data.TryGetValue(key, out v) ? v : string.Empty;
			}
			return string.Empty;
		}
		public static bool SetLobbyData(CSteamID lobby, string key, string value)
		{
			lock (Lan.Sync)
			{
				Lan.Lobby l = Lan.Get(lobby.m_SteamID);
				if (l == null || l.Owner != Offline.Me.m_SteamID) return false; // only the owner may set lobby data
				string old;
				if (l.Data.TryGetValue(key, out old) && old == (value ?? string.Empty)) return true; // unchanged: no update (as Steam)
				l.Data[key] = value ?? string.Empty;
				Lan.MarkDirty(l);
			}
			Dispatch.Broadcast(new LobbyDataUpdate_t { m_ulSteamIDLobby = lobby.m_SteamID, m_ulSteamIDMember = lobby.m_SteamID, m_bSuccess = 1 });
			return true;
		}
		public static bool SetLobbyJoinable(CSteamID lobby, bool joinable)
		{
			lock (Lan.Sync) { Lan.Lobby l = Lan.Get(lobby.m_SteamID); if (l == null || l.Owner != Offline.Me.m_SteamID) return false; l.Joinable = joinable; return true; }
		}
		public static CSteamID GetLobbyOwner(CSteamID lobby)
		{
			lock (Lan.Sync)
			{
				Lan.Lobby l = Lan.Get(lobby.m_SteamID); if (l != null) return new CSteamID(l.Owner);
				Lan.Found f = Lan.GetFound(lobby.m_SteamID); return f != null ? new CSteamID(f.Owner) : CSteamID.Nil;
			}
		}
		public static int GetNumLobbyMembers(CSteamID lobby) { lock (Lan.Sync) { Lan.Lobby l = Lan.Get(lobby.m_SteamID); return l != null ? l.Members.Count : 0; } }
		public static CSteamID GetLobbyMemberByIndex(CSteamID lobby, int i)
		{
			lock (Lan.Sync) { Lan.Lobby l = Lan.Get(lobby.m_SteamID); return l != null && i >= 0 && i < l.Members.Count ? new CSteamID(l.Members[i].Id) : CSteamID.Nil; }
		}
		public static int GetLobbyMemberLimit(CSteamID lobby)
		{
			lock (Lan.Sync) { Lan.Lobby l = Lan.Get(lobby.m_SteamID); if (l != null) return l.Limit; Lan.Found f = Lan.GetFound(lobby.m_SteamID); return f != null ? f.Limit : 0; }
		}
	}

	public static class SteamNetworking
	{
		static KeyValuePair<ulong, byte[]>? Peek()
		{
			Lan.Pump();
			lock (Lan.Sync) return Lan.Inbox.Count > 0 ? Lan.Inbox.Peek() : (KeyValuePair<ulong, byte[]>?) null;
		}
		public static bool SendP2PPacket(CSteamID remote, byte[] data, uint cubData, EP2PSend type, int nChannel = 0)
		{
			bool reliable = type == EP2PSend.k_EP2PSendReliable || type == EP2PSend.k_EP2PSendReliableWithBuffering;
			return Lan.SendP2P(remote.m_SteamID, data, (int) Math.Min(cubData, (uint) data.Length), reliable);
		}
		public static bool IsP2PPacketAvailable(out uint pcubMsgSize, int nChannel = 0)
		{
			var p = Peek(); pcubMsgSize = p.HasValue ? (uint) p.Value.Value.Length : 0; return p.HasValue;
		}
		public static bool ReadP2PPacket(byte[] pubDest, uint cubDest, out uint pcubMsgSize, out CSteamID remote, int nChannel = 0)
		{
			KeyValuePair<ulong, byte[]> p;
			lock (Lan.Sync) { if (Lan.Inbox.Count == 0) { pcubMsgSize = 0; remote = CSteamID.Nil; return false; } p = Lan.Inbox.Dequeue(); }
			int n = (int) Math.Min((uint) p.Value.Length, Math.Min(cubDest, (uint) pubDest.Length));
			Buffer.BlockCopy(p.Value, 0, pubDest, 0, n);
			pcubMsgSize = (uint) n; remote = new CSteamID(p.Key);
			return true;
		}
		public static bool AcceptP2PSessionWithUser(CSteamID remote) { return true; }
		public static bool CloseP2PSessionWithUser(CSteamID remote) { return true; }
	}

	public static class SteamUserStats
	{
		public static bool RequestCurrentStats()
		{
			Dispatch.Broadcast(new UserStatsReceived_t { m_nGameID = 405290, m_eResult = EResult.k_EResultOK, m_steamIDUser = Offline.Me });
			return true;
		}
		public static SteamAPICall_t RequestUserStats(CSteamID user)
		{
			Dispatch.Broadcast(new UserStatsReceived_t { m_nGameID = 405290, m_eResult = EResult.k_EResultOK, m_steamIDUser = user });
			return new SteamAPICall_t(0);
		}
		public static bool StoreStats()
		{
			Dispatch.Broadcast(new UserStatsStored_t { m_nGameID = 405290, m_eResult = EResult.k_EResultOK });
			return true;
		}
		public static bool SetAchievement(string name)
		{
			lock (OfflineLog.Achievements)
			{
				if (OfflineLog.Achievements.Contains(name)) return true;
				OfflineLog.Achievements.Add(name);
				try { if (OfflineLog.AchievementLogPath != null) System.IO.File.AppendAllText(OfflineLog.AchievementLogPath, DateTime.UtcNow.ToString("o") + "\t" + name + "\n"); }
				catch (Exception) { }
			}
			CMAchievements.Unlock(name);
			return true;
		}
		public static uint GetNumAchievements() { return 0; }
		public static string GetAchievementName(uint i) { return string.Empty; }
		public static string GetAchievementDisplayAttribute(string name, string key) { return string.Empty; }
		public static int GetAchievementIcon(string name) { return 0; }
		public static bool GetUserAchievementAndUnlockTime(CSteamID user, string name, out bool achieved, out uint unlockTime)
		{
			achieved = CMAchievements.IsUnlocked(name);
			unlockTime = (uint) CMAchievements.UnlockTime(name);
			return true;
		}
		public static SteamAPICall_t FindLeaderboard(string name) { return Dispatch.Queue(new LeaderboardFindResult_t { m_bLeaderboardFound = 0 }); }
		public static SteamAPICall_t DownloadLeaderboardEntries(SteamLeaderboard_t lb, ELeaderboardDataRequest req, int start, int end)
		{
			return Dispatch.Queue(new LeaderboardScoresDownloaded_t { m_hSteamLeaderboard = lb, m_cEntryCount = 0 });
		}
		public static bool GetDownloadedLeaderboardEntry(SteamLeaderboardEntries_t entries, int index, out LeaderboardEntry_t entry, int[] details, int cDetailsMax)
		{
			entry = default(LeaderboardEntry_t); return false;
		}
		public static SteamAPICall_t UploadLeaderboardScore(SteamLeaderboard_t lb, ELeaderboardUploadScoreMethod method, int score, int[] details, int cDetails) { return new SteamAPICall_t(0); }
		public static int GetLeaderboardEntryCount(SteamLeaderboard_t lb) { return 0; }
	}

	#endregion
}

using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using Rewards = GameLevel._UnlocksCoroutine_d__167;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace CouchOnline;

[BepInPlugin("chainedbeasts.couchonline", "Chained Beasts Couch Online", "0.2.4")]
public sealed partial class Plugin : BasePlugin
{
    internal static BepInEx.Logging.ManualLogSource LogSource;
    internal static GameServerLobby Lobby;
    internal static readonly List<InputDevice> GuestDevices = new();
    internal static int JoiningSeats;
    internal static readonly Dictionary<ulong, int> Reservations = new();
    internal static readonly HashSet<ulong> Pairs = new();
    static bool? targetShared;
    static bool pendingGuests;
    internal static NetworkManager Net => NetworkManagerEx.Instance.Unity;
    internal static ITransportController Transport => NetworkManagerEx.Instance.Transport;
    internal static bool Online
    {
        get
        {
            if (!GameManager.InstanceExists || !NetworkManagerEx.InstanceExists) return false;
            if (GameManager.Instance.CurrentGameMode == GameMode.Online) return true;
            if (!NetworkSession.InstanceExists || Net == null || !Net.IsListening) return false;
            var transport = Transport;
            if (transport == null) return false;
            var steam = transport.TryCast<SteamTransportController>();
            var relay = transport.TryCast<UnitySteamTransportController>();
            return (steam?.connectionType ?? relay?.connectionType) == ITransportController.eConnectionType.ONLINE;
        }
    }
    internal static bool Shared => Online && NetworkSession.InstanceExists &&
        NetworkSession.Instance.LocalClients.Cast<Il2CppSystem.Collections.Generic.ICollection<ClientIdentifier>>().Count > 1;

    public override void Load()
    {
        LogSource = Log;
        var patches = new Harmony("chainedbeasts.couchonline");
        try
        {
            sharedXp = Config.Bind("Progression", "ShareBeastXP", false,
                "Award end-of-run beast XP for local guests in online games. False awards only P1 on this PC.");
            Hook(patches, typeof(Rewards), "MoveNext", nameof(BeginRewards), nameof(EndRewards));
            Hook(patches, typeof(PersistentData.Data), "AddBeastExperience", nameof(AllowBeastXp));
            Hook(patches, typeof(UIReveal), "RevealExperience", nameof(AllowBeastXp));
            Hook(patches, typeof(GameManager), "Update", post: nameof(Update));
            Hook(patches, typeof(GameServerLobby), "OnNetworkSpawn", post: nameof(LobbyStarted));
            Hook(patches, typeof(GameServerLobby), "OnNetworkDespawn", post: nameof(LobbyEnded));
            Hook(patches, typeof(NetworkSession), "OnNetworkDespawn", post: nameof(SessionEnded));
            Hook(patches, typeof(NetworkSession), "BroadcastClientListRpc", post: nameof(BindGuest));
            Hook(patches, typeof(NetworkManager), "StartClient", nameof(PrepareJoin), nameof(FinishJoin));
            foreach (var type in new[] { typeof(SteamTransportController), typeof(UnitySteamTransportController) })
            {
                Hook(patches, type, "ConnectionApproval", nameof(Approve), nameof(Reserve));
                Hook(patches, type, "ClientConnected", post: nameof(Connected));
                Hook(patches, type, "ClientDisconnected", nameof(Disconnected));
            }
#if SMOKE
            Hook(patches, typeof(UnityTransportController), "ConnectionApproval", nameof(Approve), nameof(Reserve));
            Hook(patches, typeof(UnityTransportController), "ClientConnected", post: nameof(Connected));
            Hook(patches, typeof(UnityTransportController), "ClientDisconnected", nameof(Disconnected));
#endif
            Hook(patches, typeof(NetworkManager), "Shutdown", nameof(Shutdown));
            Hook(patches, typeof(GameServerLobby), "HandleQuitOrDisconnect", nameof(Leave));
            Hook(patches, typeof(GameInput), "OnDeviceChange", nameof(ObservePad));
            Hook(patches, typeof(GameInput), "TryReassignLostDevice", nameof(AllowReassignment), nameof(RestoreMode));
            Hook(patches, typeof(InjuryGenerator), "GetRandomInjury", nameof(TargetInjury), nameof(ResetTarget));
            Hook(patches, typeof(InjuryDef), "get_IsAvailableInMode", post: nameof(FilterInjury));
            Hook(patches, typeof(Player), "HasInjury", post: nameof(SuppressInjury));
            Hook(patches, typeof(NetworkSession), "RefreshClientDataRpc", post: nameof(RefreshGuest));
#if SMOKE
            if (Environment.GetEnvironmentVariable("CB_SMOKE") != null)
            {
                Hook(patches, typeof(GameServerLobby), "HandleSubmit", nameof(TraceSubmit));
                Hook(patches, typeof(GameServerLobby), "HandleNavigation", nameof(TraceMove));
                Hook(patches, typeof(PersistentData.Data), "AddBeastExperience", nameof(RecordExperience));
                AudioListener.volume = 0;
                AudioListener.pause = true;
                Hook(patches, typeof(Platforms.Steam), "WriteFile", nameof(NoSave));
                Hook(patches, typeof(Platforms.Steam), "UpdateAchievement", nameof(NoWrites));
                Log.LogInfo("Smoke test: Steam writes disabled");
            }
#endif
            AddComponent<Notice>();
            Log.LogInfo("Couch Online 0.2.4 active");
        }
        catch (Exception ex)
        {
            patches.UnpatchSelf();
            Log.LogError(ex);
            throw;
        }
    }

#if SMOKE
    static bool NoSave(ref Il2CppSystem.Threading.Tasks.Task __result)
    {
        __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
        return false;
    }
    static bool NoWrites() => false;
#endif
    static void Hook(Harmony h, Type type, string name, string pre = null, string post = null)
    {
        var method = AccessTools.Method(type, name) ?? throw new MissingMethodException(type.Name, name);
        h.Patch(method, pre == null ? null : new HarmonyMethod(typeof(Plugin), pre),
            post == null ? null : new HarmonyMethod(typeof(Plugin), post));
    }

    static ConfigEntry<bool> sharedXp;
    [ThreadStatic] static Rewards activeRewards;

    // The iterator advances one player at a time, sometimes several in one frame.
    static void BeginRewards(Rewards __instance, ref Rewards __state)
    {
        __state = activeRewards;
        activeRewards = !sharedXp.Value && Shared ? __instance : null;
    }

    static void EndRewards(Rewards __state) => activeRewards = __state;

    static bool AllowBeastXp(BeastType __0)
    {
        var data = activeRewards?._data_5__6;
        if (data == null || data.BeastType != __0 || !NetworkSession.InstanceExists) return true;
        var id = NetworkSession.Instance.GetClientByPlayerIndex((ulong)data.playerID);
        if (id == null || id.NetworkID != Net.LocalClientId || id.LocalID == 0) return true;
        LogSource.LogInfo($"Shared beast XP off: skipping P{id.LocalID + 1} {__0}");
        return false;
    }

    static void LobbyStarted(GameServerLobby __instance)
    {
        Lobby = __instance;
        pendingGuests = Online && Net.IsHost && GuestDevices.Count > 0;
        if (Online) Notice.Show(Net.IsHost ? "Join locally: Start on a controller or F2 on the keyboard" :
            JoiningSeats > 1 ? "Joining with local players" : "To join with local players, press Start on a second controller before joining.");
    }

    static void LobbyEnded() => Lobby = null;

    static void SessionEnded()
    {
        Lobby = null;
        Reservations.Clear();
        Pairs.Clear();
        JoiningSeats = 0;
        pendingGuests = false;
        targetShared = null;
        orderedClaims = false;
        lostPads.Clear();
        returningPad = null;
    }

    static Gamepad returningPad;
    static bool orderedClaims;
    static readonly SortedDictionary<ulong, Gamepad> lostPads = new();

    static void ObservePad(InputDevice __0, InputDeviceChange __1)
    {
        if (GuestDevices.Count == 0 || __0.TryCast<Gamepad>() is not Gamepad pad) return;
        if (__1 == InputDeviceChange.Added || __1 == InputDeviceChange.Reconnected || __1 == InputDeviceChange.Enabled)
        {
            if (lostPads.Count == 1 && !orderedClaims) returningPad = pad;
            return;
        }
        if (__1 != InputDeviceChange.Disconnected && __1 != InputDeviceChange.Removed &&
            __1 != InputDeviceChange.Disabled) return;
        if (!Shared || GameInput.assignedDevices == null) return;
        var locals = NetworkSession.Instance.LocalClients;
        int count = locals.Cast<Il2CppSystem.Collections.Generic.ICollection<ClientIdentifier>>().Count;
        for (int i = 0; i < count; i++)
        {
            var id = locals[i];
            if (GameInput.GetClientDevice(id)?.Pointer != pad.Pointer) continue;
            lostPads[id.LocalID] = pad;
            orderedClaims |= lostPads.Count > 1;
            returningPad = null;
            LogSource.LogInfo($"P{id.LocalID + 1} controller {__1}");
            break;
        }
    }

    internal static string RecoveryMessage => lostPads.Count == 0 ? null :
        $"P{NextLost() + 1}: Press Start on your controller to reconnect";

    static ulong NextLost()
    {
        foreach (var slot in lostPads.Keys) return slot;
        return ulong.MaxValue;
    }

    static bool RecoverPads()
    {
        if (GuestDevices.Count == 0 || !NetworkSession.InstanceExists || GameInput.assignedDevices == null || !Shared) return false;
        var pads = Gamepad.all;
        for (int i = 0; i < pads.Count; i++)
        {
            var pad = pads[i];
            if (!pad.enabled) continue;
            bool manual = pad.leftStickButton.isPressed && pad.rightStickButton.wasPressedThisFrame;
            if (lostPads.Count == 0 && !manual) continue;
            var locals = NetworkSession.Instance.LocalClients;
            int count = locals.Cast<Il2CppSystem.Collections.Generic.ICollection<ClientIdentifier>>().Count;
            ulong slot = NextLost();
            bool occupied = false;
            for (int j = 0; j < count; j++)
            {
                var owner = locals[j];
                if (GameInput.GetClientDevice(owner)?.Pointer != pad.Pointer || lostPads.ContainsKey(owner.LocalID)) continue;
                occupied = true;
                if (manual) slot = owner.LocalID;
            }
            if (occupied && !manual) continue;
            if (slot == ulong.MaxValue) continue;
            bool requested = manual || pad.startButton.wasPressedThisFrame;
            for (int j = 0; j < count; j++)
            {
                var id = locals[j];
                if (id.LocalID != slot) continue;
                var user = GameInput.GetClientInput(id)?.TryCast<GameInput.LocalUser>();
                if (user == null) break;
                // Unity can pair the replacement itself while the mod is waiting for Start.
                bool paired = false;
                if (user.user.valid)
                {
                    var devices = user.user.pairedDevices;
                    for (int k = 0; k < devices.Count; k++)
                        if (devices[k].Pointer == pad.Pointer) paired = true;
                }
                if (!requested)
                {
                    var previous = lostPads[slot];
                    bool auto = !orderedClaims && (previous.Pointer == pad.Pointer ||
                        (returningPad?.Pointer == pad.Pointer && previous.layout == pad.layout));
                    bool inUse = paired && (pad.leftStick.IsActuated(0.4f) || pad.dpad.IsActuated(0.5f) ||
                        pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame);
                    if (!auto && !inUse) break;
                }
                if (manual || !paired || user.Device?.Pointer != pad.Pointer) user.ReassignDevice(pad);
                GameInput.assignedDevices[id] = pad;
                GameInput.clientsAwaitingDeviceReplacement?.Remove(id);
                if (slot > 0 && slot <= (ulong)GuestDevices.Count) GuestDevices[(int)slot - 1] = pad;
                lostPads.Remove(slot);
                returningPad = null;
                if (lostPads.Count == 0) orderedClaims = false;
                Notice.Show($"P{slot + 1} controller reconnected");
                break;
            }
        }
        return lostPads.Count > 0;
    }

    static void Update(GameManager __instance)
    {
        bool reconnecting = RecoverPads();
#if SMOKE
        if (Environment.GetEnvironmentVariable("CB_SMOKE") == "1") { TestHost(__instance); return; }
        if (Environment.GetEnvironmentVariable("CB_SMOKE") == "loop")
        {
            TestScene();
            if (Lobby != null && NetworkSession.InstanceExists)
            {
                BindGuest(NetworkSession.Instance);
                if (!reconnecting && !Lobby.IsGameLaunching) HandleKeyboard(false);
            }
            return;
        }
#endif
        if (reconnecting || !NetworkManagerEx.InstanceExists || !GameManager.initialised || GameInput.assignedDevices == null) return;
        var menu = __instance.State == GameManager.eState.MENU && !NetworkSession.InstanceExists;
        if (!menu && (!Online || Lobby == null || Lobby.IsGameLaunching)) return;
        if (!menu && NetworkSession.InstanceExists) BindGuest(NetworkSession.Instance);
        if (pendingGuests && !menu && Lobby.uiState != null && Lobby.IsOpenToJoin && NetworkSession.InstanceExists)
        {
            pendingGuests = false;
            foreach (var guest in GuestDevices.ToArray())
                if (guest.added) AddHostGuest(guest);
        }
        if (HandleKeyboard(menu)) return;
        var pads = Gamepad.all;
        for (int i = 0; i < pads.Count; i++)
        {
            var pad = pads[i];
            if (!pad.startButton.wasPressedThisFrame || GameInput.assignedDevices.ContainsValue(pad)) continue;
            if (menu)
            {
                if (!GuestDevices.Remove(pad) && GuestDevices.Count < 3)
                {
                    if (HasGuestKeyboard() && FreeController(pad) == null)
                    {
                        Notice.Show("Keep one controller for P1. F2 removes the keyboard guest.");
                        return;
                    }
                    GuestDevices.Add(pad);
                }
                Notice.Show($"{GuestDevices.Count + 1} players ready. Press Start again to remove a guest.");
            }
            else if (Net.IsHost) AddHostGuest(pad);
            else Notice.Show("Join with local players from the main menu. Press Start on the second controller first.");
            break;
        }
        if (menu) GuestDevices.RemoveAll(p => !p.added);
    }

    static Gamepad primaryPreference;

    static bool HandleKeyboard(bool menu)
    {
        var pads = Gamepad.all;
        for (int i = 0; i < pads.Count; i++)
        {
            var pad = pads[i];
            if (GuestDevices.Contains(pad) || !pad.enabled) continue;
            if (pad.buttonSouth.wasPressedThisFrame || pad.dpad.IsActuated(0.6f) ||
                pad.buttonEast.wasPressedThisFrame || pad.leftStick.IsActuated(0.6f))
                primaryPreference = pad;
        }
        var keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.f2Key.wasPressedThisFrame) return false;
        if (menu) ToggleKeyboard(keyboard);
        else if (!Net.IsHost) Notice.Show("Press F2 at the main menu before joining an online lobby.");
        else if (HasGuestKeyboard() || GameInput.assignedDevices.ContainsValue(keyboard))
            Notice.Show("Keyboard already in use");
        else if (!Lobby.IsOpenToJoin || FreeSeats() < 1) Notice.Show("No open seats in this lobby");
        else if (!Shared && FreeController() == null) Notice.Show("Connect a controller for P1 first");
        else AddHostGuest(keyboard);
        return true;
    }

    static void AddHostGuest(InputDevice pad)
    {
        if (!Lobby.IsOpenToJoin || GameInput.assignedDevices.ContainsValue(pad)) return;
        if (FreeSeats() < 1) { Notice.Show("Lobby full"); return; }
        var t = Transport;
        var steam = t.TryCast<SteamTransportController>();
        var relay = t.TryCast<UnitySteamTransportController>();
#if SMOKE
        var direct = t.TryCast<UnityTransportController>();
        if (direct != null)
        {
            var previous = direct.connectionType;
            try
            {
                direct.connectionType = ITransportController.eConnectionType.LOCAL;
                direct.AddLocalClient(pad);
            }
            finally { direct.connectionType = previous; }
            RegisterGuest(pad);
            return;
        }
#endif
        if (steam == null && relay == null) return;
        var mode = ITransportController.eConnectionType.LOCAL;
        var old = steam != null ? steam.connectionType : relay.connectionType;
        try
        {
            if (steam != null) { steam.connectionType = mode; steam.AddLocalClient(pad); }
            else { relay.connectionType = mode; relay.AddLocalClient(pad); }
        }
        finally
        {
            if (steam != null) steam.connectionType = old;
            else relay.connectionType = old;
        }
        RegisterGuest(pad);
    }

    static void RegisterGuest(InputDevice pad)
    {
        var assigned = GameInput.GetDeviceClient(pad);

        if (assigned != null && assigned.LocalID > 0 && GameInput.assignedDevices.ContainsValue(pad))
        {
            if (!GuestDevices.Contains(pad)) GuestDevices.Add(pad);
            Pairs.Add(Net.LocalClientId);
            Notice.Show(pad.TryCast<Keyboard>() != null ? "Keyboard and mouse joined" : "Local player joined");
        }
    }

    static bool AllowReassignment(ref GameMode? __state)
    {
        if (!Shared) return true;
        if (lostPads.Count > 0) return false;
        __state = GameManager.Instance.CurrentGameMode;
        GameManager.Instance.currentGameMode = GameMode.Local;
        return true;
    }
    static void RestoreMode(GameMode? __state)
    {
        if (__state.HasValue) GameManager.Instance.currentGameMode = __state.Value;
    }

    static void FilterInjury(InjuryDef __instance, ref bool __result)
    {
        if (__result && Restricted(__instance) && Online && (targetShared ?? Shared)) __result = false;
    }

    static void TargetInjury(PlayerData __0, ref bool? __state)
    {
        __state = targetShared;
        targetShared = __0 == null ? null : SharesScreen(__0.playerID);
    }

    // The host also evaluates effects for remote players. Resolve their own screen.
    static bool? SharesScreen(int slot)
    {
        if (slot < 0 || slot >= 4 || !NetworkSession.InstanceExists || !Online) return null;
        var id = NetworkSession.Instance.GetClientByPlayerIndex((ulong)slot);
        if (id == null) return null;
        var clients = NetworkSession.Instance.Clients;
        int count = clients.Cast<Il2CppSystem.Collections.Generic.ICollection<ClientIdentifier>>().Count;
        int seats = 0;
        for (int i = 0; i < count; i++)
            if (clients[i].NetworkID == id.NetworkID) seats++;
        return seats > 1;
    }
    static void ResetTarget(bool? __state) => targetShared = __state;

    static bool Restricted(InjuryDef injury) => injury != null &&
        (injury.OfferModifiers & OfferModifiers.NotInLocalMultiplayer) != 0;

    static void SuppressInjury(Player __instance, InjuryType __0, ref int __result)
    {
        if (__result > 0 && GameLibrary.InstanceExists &&
            Restricted(GameLibrary.Instance.GetInjuryDefinition(__0)) &&
            (SharesScreen((int)__instance.PlayerIndex) ?? (__instance.IsOwner && Shared))) __result = 0;
    }

    static void RefreshGuest(NetworkSession __instance)
    {
        if (!Shared) return;
        var locals = __instance.LocalClients;
        for (int i = 0; i < locals.Cast<Il2CppSystem.Collections.Generic.ICollection<ClientIdentifier>>().Count; i++)
            if (locals[i].LocalID != 0)
                __instance.SetClientDataRpc(locals[i], new NetworkSession.ClientData(PersistentData.Current));
    }

    static bool HasGuestKeyboard() => GuestDevices.Exists(device => device.TryCast<Keyboard>() != null);

    static Gamepad FreeController(Gamepad exclude = null)
    {
        var pads = Gamepad.all;
        for (int i = 0; i < pads.Count; i++)
            if (pads[i] != exclude && pads[i].enabled && !GuestDevices.Contains(pads[i]) &&
                !GameInput.assignedDevices.ContainsValue(pads[i])) return pads[i];
        return null;
    }

    static void ToggleKeyboard(Keyboard keyboard)
    {
        if (GuestDevices.RemoveAll(device => device.TryCast<Keyboard>() != null) > 0)
        {
            Notice.Show("Keyboard guest removed");
            return;
        }
        if (FreeController() == null) { Notice.Show("Connect a controller for P1 first"); return; }
        if (GuestDevices.Count >= 3) { Notice.Show("Party full"); return; }
        GuestDevices.Add(keyboard);
        Notice.Show($"P{GuestDevices.Count + 1}: keyboard and mouse. F2 to remove.");
    }

    static InputDevice PrimaryDevice()
    {
        var current = GameInput.Global?.Device;
        if (current is not null && current.added && current.TryCast<Gamepad>() is Gamepad active &&
            !GuestDevices.Contains(active) && !GameInput.assignedDevices.ContainsValue(active)) return active;
        // Pressing F2 makes the keyboard active. Keep the last gamepad used by P1.
        var lastPad = primaryPreference != null && primaryPreference.added && !GuestDevices.Contains(primaryPreference)
            ? primaryPreference : Gamepad.current;
        if (HasGuestKeyboard() && lastPad != null && lastPad.added && lastPad.enabled &&
            !GuestDevices.Contains(lastPad) && !GameInput.assignedDevices.ContainsValue(lastPad)) return lastPad;
        var controller = FreeController();
        if (controller != null) return controller;
        return HasGuestKeyboard() ? null : Keyboard.current;
    }

    static void BindGuest(NetworkSession __instance)
    {
        if (lostPads.Count > 0 || GuestDevices.Count == 0 || GameInput.assignedDevices == null || !Shared) return;
        var locals = __instance.LocalClients;
        int count = locals.Cast<Il2CppSystem.Collections.Generic.ICollection<ClientIdentifier>>().Count;
        for (int i = 0; i < count; i++)
        {
            var guest = locals[i];
            if (guest.LocalID == 0)
            {
                if (!GameInput.assignedDevices.ContainsKey(guest))
                {
                    var device = PrimaryDevice();
                    if (device != null && GameInput.AssignClientDevice(guest, device))
                        LogSource.LogInfo($"Assigned {device.name} to primary slot {guest.PlayerIndex}");
                }
                continue;
            }
            if (Net.IsHost || JoiningSeats <= 1 || GameInput.assignedDevices.ContainsKey(guest)) continue;
            int index = (int)guest.LocalID - 1;
            if (index >= 0 && index < GuestDevices.Count && GuestDevices[index].added &&
                !GameInput.assignedDevices.ContainsValue(GuestDevices[index]) && GameInput.AssignClientDevice(guest, GuestDevices[index]))
                LogSource.LogInfo("Bound guest controller to slot " + guest.PlayerIndex);
        }
        if (Lobby == null || Lobby.clientNavigation == null) return;
        for (int i = 0; i < count; i++)
        {
            var id = locals[i];
            if (!Lobby.clientNavigation.ContainsKey(id)) continue;
            var old = Lobby.clientNavigation[id];
            var input = GameInput.GetClientInput(id);
            var device = GameInput.GetClientDevice(id);
            if (device != null && !GameInput.clientInputs.ContainsKey(id))
                input = GameInput.CreateInputUser(device, id);
            if (input == null || old == null || old.input?.Pointer == input.Pointer) continue;
            var layer = old.Layer;
            old.Cleanup();
            var nav = new UIClientNavigation(Lobby.Cast<IClientNavigation>(), id);
            nav.SetLayer(layer);
            Lobby.clientNavigation[id] = nav;
            LogSource.LogInfo("Updated lobby navigation for slot " + id.PlayerIndex);
        }
    }
}

public sealed class Notice : MonoBehaviour
{
    static string message;
    static float until;
    public Notice(IntPtr ptr) : base(ptr) { }
    internal static void Show(string text)
    {
        message = text;
        until = Time.realtimeSinceStartup + 6;
        Plugin.LogSource.LogInfo(text);
    }
    public void OnGUI()
    {
        var prompt = Plugin.RecoveryMessage;
        if (prompt == null && Time.realtimeSinceStartup >= until) return;
        GUI.Box(new Rect((Screen.width - 620) / 2, 24, 620, 42), prompt ?? message);
    }
}

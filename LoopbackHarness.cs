using System;
using System.IO;
using System.Net;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine.InputSystem;

namespace CouchOnline.Tests;

[BepInPlugin("local.chainedbeasts.directlab", "Chained Beasts Direct Lab", "0.1.0")]
public sealed class Plugin : BasePlugin
{
    internal static string CommandPath;
    internal static string LastCommand;
    internal static Action<string> Info;
    internal static DateTime NextPoll;
    internal static bool RebuildRequested;
    internal static bool PollSeen;
    internal static DateTime NextNetworkStatus;
    internal static string ReadyPath;
    internal static string BuildVersion;
    internal static string BuildFlavour;
    internal static bool RemoteConnected;
    internal static bool LobbyFlowStarted;
    internal static string Role;
    internal static DateTime LobbyAfter;
    internal static GameServerLobby Lobby;
    internal static DateTime NextLobbyAction;
    internal static string LastLobbyState;
    internal static int ActionAttempts;
    internal static bool CharacterConfirmed;
    internal static bool AutoTest;
    internal static int TestStage;
    internal static bool HandlerMode;
    internal static string InstanceRoot;
    internal static string InstanceSaveRoot;
    internal static string InputMode;
    internal static bool InputFilterFailed;

    internal static void Status(string message)
    {
        Info(message);
        try { File.AppendAllText(CommandPath + ".status", DateTime.UtcNow.ToString("O") + " " + message + Environment.NewLine); }
        catch { }
    }

    public override void Load()
    {
        // Mute before the game loads its first scene, including the splash screen.
        Application.runInBackground = true;
        AudioListener.volume = 0f;
        AudioListener.pause = true;
        Info = s => Log.LogInfo(s);
        CommandPath = Environment.GetEnvironmentVariable("CB_DIRECT_COMMAND");
        ReadyPath = Environment.GetEnvironmentVariable("CB_DIRECT_READY");
        AutoTest = Environment.GetEnvironmentVariable("CB_DIRECT_AUTOTEST") == "1";
        if (string.IsNullOrWhiteSpace(CommandPath))
        {
            InstanceRoot = BepInEx.Paths.GameRootPath;
            string sessionFile = Path.Combine(InstanceRoot, "directlab-session.txt");
            if (File.Exists(sessionFile))
            {
                HandlerMode = true;
                string savePathFile = Path.Combine(InstanceRoot, "directlab-savepath.txt");
                InstanceSaveRoot = File.Exists(savePathFile) ? File.ReadAllText(savePathFile).Trim() : Path.Combine(InstanceRoot, "DirectLabSaves");
                if (!Path.IsPathRooted(InstanceSaveRoot)) throw new InvalidDataException("Save path must be absolute.");
                string inputFile = Path.Combine(InstanceRoot, "directlab-input.txt");
                InputMode = File.Exists(inputFile) ? File.ReadAllText(inputFile).Trim() : null;
                CommandPath = sessionFile;
                ReadyPath = null;
                AutoTest = Environment.GetEnvironmentVariable("CB_DIRECT_HANDLER_AUTOTEST") == "1";
                Application.runInBackground = true;
            }
        }
        if (string.IsNullOrWhiteSpace(CommandPath))
        {
            Info("Direct lab inactive. Set CB_DIRECT_COMMAND to an absolute command-file path to enable.");
            return;
        }
        try
        {
            var harmony = new Harmony("local.chainedbeasts.directlab");
            harmony.Patch(AccessTools.Method(typeof(NetworkManagerEx), "CreateTransport"),
                prefix: new HarmonyMethod(typeof(Plugin), nameof(SelectTransport)));
            harmony.Patch(AccessTools.Method(typeof(NetworkManagerEx), "Update"),
                postfix: new HarmonyMethod(typeof(Plugin), nameof(Poll)));
            harmony.Patch(AccessTools.Method(typeof(UnityTransportController), "ConnectionApproval"),
                postfix: new HarmonyMethod(typeof(Plugin), nameof(ApprovalResult)));
            harmony.Patch(AccessTools.Method(typeof(UnityTransportController), "ClientConnected"),
                prefix: new HarmonyMethod(typeof(Plugin), nameof(SkipInitialHostConnection)),
                postfix: new HarmonyMethod(typeof(Plugin), nameof(ClientConnected)));
            harmony.Patch(AccessTools.Method(typeof(UnityTransportController), "ClientDisconnected"),
                postfix: new HarmonyMethod(typeof(Plugin), nameof(ClientDisconnected)));
            harmony.Patch(AccessTools.Method(typeof(UnityTransportController), "CreateOnlineLobby"),
                prefix: new HarmonyMethod(typeof(Plugin), nameof(ExistingLobby)));
            harmony.Patch(AccessTools.Method(typeof(UnityTransportController), "JoinLobby"),
                prefix: new HarmonyMethod(typeof(Plugin), nameof(ExistingLobby)));
            if (HandlerMode)
            {
                harmony.Patch(AccessTools.Method(typeof(Platforms.Steam), "WriteFile"),
                    prefix: new HarmonyMethod(typeof(Plugin), nameof(InstanceWrite)));
                harmony.Patch(AccessTools.Method(typeof(Platforms.Steam), "ReadFile"),
                    prefix: new HarmonyMethod(typeof(Plugin), nameof(InstanceRead)));
                harmony.Patch(AccessTools.Method(typeof(Platforms.Steam), "HasFile"),
                    prefix: new HarmonyMethod(typeof(Plugin), nameof(InstanceHas)));
                harmony.Patch(AccessTools.Method(typeof(Platforms.Steam), "GetFileDateModified"),
                    prefix: new HarmonyMethod(typeof(Plugin), nameof(InstanceDate)));
                harmony.Patch(AccessTools.Method(typeof(Platforms.Steam), "UpdateAchievement"),
                    prefix: new HarmonyMethod(typeof(Plugin), nameof(BlockAchievement)));
                harmony.Patch(AccessTools.Method(typeof(SettingsManager), "Apply"),
                    prefix: new HarmonyMethod(typeof(Plugin), nameof(PreventSettingsSave)));
                Status("Nucleus mode enabled. Saves are stored in this instance's DirectLabSaves folder.");
            }
            if (AutoTest && !HandlerMode)
            {
                harmony.Patch(AccessTools.Method(typeof(Platforms.Steam), "WriteFile"),
                    prefix: new HarmonyMethod(typeof(Plugin), nameof(BlockWrite)));
                harmony.Patch(AccessTools.Method(typeof(Platforms.Steam), "UpdateAchievement"),
                    prefix: new HarmonyMethod(typeof(Plugin), nameof(BlockAchievement)));
                if (Environment.GetEnvironmentVariable("CB_RESTORE") != null)
                    harmony.Patch(AccessTools.Method(typeof(Platforms.Steam), "ReadFile"),
                        prefix: new HarmonyMethod(typeof(Plugin), nameof(ReadCheckpointFixture)));
                Status("Automated test enabled; Steam save writes and achievements disabled.");
            }
            if (AutoTest)
            {
                harmony.Patch(AccessTools.Method(typeof(GameServerLobby), "OnNetworkSpawn"),
                    postfix: new HarmonyMethod(typeof(Plugin), nameof(LobbySpawned)));
                harmony.Patch(AccessTools.Method(typeof(GameServerLobby), "OnNetworkDespawn"),
                    postfix: new HarmonyMethod(typeof(Plugin), nameof(LobbyDespawned)));
            }
            Info("Direct lab enabled. Commands: host 127.0.0.1 7777 A or join 127.0.0.1 7777 B");
        }
        catch (Exception e)
        {
            Info("Patch setup failed: " + e);
            if (HandlerMode) Application.Quit();
        }
    }

    private static bool BlockWrite(ref Il2CppSystem.Threading.Tasks.Task __result)
    {
        __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
        Status("Blocked Steam save write during test.");
        return false;
    }
    private static bool BlockAchievement() { return false; }
    private static void PreventSettingsSave(ref bool __1) { __1 = false; }

    // Keep Steam cloud and the shared Unity save directory untouched. Seed each
    // instance from the existing local save when it first requests a file.
    private static string InstanceFile(string fileName, object sku)
    {
        if (string.IsNullOrEmpty(fileName) || fileName != Path.GetFileName(fileName) ||
            fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || fileName == "." || fileName == "..")
            throw new InvalidDataException("Invalid save file name.");
        string skuName = Convert.ToString(sku) ?? "default";
        if (skuName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || skuName == "." || skuName == "..")
            throw new InvalidDataException("Invalid save slot.");
        string dir = Path.Combine(InstanceSaveRoot, skuName);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, fileName);
    }
    private static string SeededFile(string fileName, object sku)
    {
        string target = InstanceFile(fileName, sku);
        if (!File.Exists(target) && (fileName == "SaveData" || fileName == "SaveDataPrivate"))
        {
            string source = Path.Combine(Application.persistentDataPath, fileName);
            if (File.Exists(source)) File.Copy(source, target, false);
        }
        return target;
    }
    private static bool InstanceWrite(string __0, Il2CppStructArray<byte> __1, object __2,
        ref Il2CppSystem.Threading.Tasks.Task __result)
    {
        byte[] data = new byte[__1.Length];
        for (int i = 0; i < data.Length; i++) data[i] = __1[i];
        File.WriteAllBytes(InstanceFile(__0, __2), data);
        Status("Stored isolated file " + __0 + ".");
        __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
        return false;
    }
    private static bool ReadCheckpointFixture(string __0,
        ref Il2CppSystem.Threading.Tasks.Task<Il2CppStructArray<byte>> __result)
    {
        if (__0 != "SaveData") return true;
        var bytes = File.ReadAllBytes(Environment.GetEnvironmentVariable("CB_RESTORE"));
        __result = Il2CppSystem.Threading.Tasks.Task.FromResult(new Il2CppStructArray<byte>(bytes));
        Status("Read checkpoint fixture");
        return false;
    }

    private static bool InstanceRead(string __0, object __1,
        ref Il2CppSystem.Threading.Tasks.Task<Il2CppStructArray<byte>> __result)
    {
        string path = SeededFile(__0, __1);
        Il2CppStructArray<byte> data = File.Exists(path) ? new Il2CppStructArray<byte>(File.ReadAllBytes(path)) : null;
        __result = Il2CppSystem.Threading.Tasks.Task.FromResult<Il2CppStructArray<byte>>(data);
        return false;
    }
    private static bool InstanceHas(string __0, object __1, ref Il2CppSystem.Threading.Tasks.Task<bool> __result)
    {
        __result = Il2CppSystem.Threading.Tasks.Task.FromResult<bool>(File.Exists(SeededFile(__0, __1)));
        return false;
    }
    private static bool InstanceDate(string __0, object __1, ref int __result)
    {
        string path = SeededFile(__0, __1);
        __result = File.Exists(path) ? checked((int)new DateTimeOffset(File.GetLastWriteTimeUtc(path)).ToUnixTimeSeconds()) : 0;
        return false;
    }
    private static void LobbySpawned(GameServerLobby __instance) { Lobby = __instance; Status("Game server lobby spawned."); }
    private static void LobbyDespawned() { Lobby = null; Status("Game server lobby despawned."); }

    private static void TestLobby(NetworkManagerEx manager)
    {
        if (!AutoTest || Lobby == null || manager.Unity == null || !manager.Unity.IsConnectedClient) return;
        if (CouchOnline.Plugin.RunLobbyTest(Lobby,manager)) return;
        if (!NetworkSession.InstanceExists || Lobby.uiState == null) return;
        var session = NetworkSession.Instance;
        ClientIdentifier local = null;
        var locals = session.LocalClients;
        int localCount = locals.Cast<Il2CppSystem.Collections.Generic.ICollection<ClientIdentifier>>().Count;
        for (int i = 0; i < localCount; i++)
        {
            var candidate = locals[i];
            if (candidate.NetworkID == manager.Unity.LocalClientId && candidate.LocalID == 0) { local = candidate; break; }
        }
        if (local == null) return;
        int index = checked((int)local.PlayerIndex);
        var state = Lobby.uiState;
        if (state.state == null || index < 0 || index >= state.state.Length) return;
        var current = (GameServerLobby.eState)state.state[index];
        string snapshot = "slot=" + index + " state=" + current + " allReady=" + state.allReady +
            " beast=" + (state.beastIndex == null ? -1 : state.beastIndex[index]);
        snapshot += " nav=" + state.navBeastIndex[index] + " variant=" + state.beastVariantIndex[index]
            + " focus=" + state.slotFocused[index];
        if (snapshot != LastLobbyState) { LastLobbyState = snapshot; ActionAttempts = 0; Status("Lobby " + snapshot); }
        if ((!manager.Unity.IsHost && !Lobby.uiStateReplicated) || DateTime.UtcNow < NextLobbyAction || ActionAttempts >= 3) return;
        NextLobbyAction = DateTime.UtcNow.AddSeconds(3);
        ActionAttempts++;
        if (TestStage == 0)
        {
            Status("Test requesting character selection for slot " + index);
            Lobby.HandleNavigationCharacterSelectRpc(local);
            TestStage = 1;
        }
        else if (TestStage == 1 && (current == GameServerLobby.eState.CHARACTER_SELECT || current == GameServerLobby.eState.CHARACTER_NAVIGATE || current == GameServerLobby.eState.CHARACTER_CONFIRM))
        {
            Status("Test selecting character " + index + " for slot " + index);
            Lobby.HandleNavigationCharacterSelectedRpc(local, index);
            TestStage = 2;
        }
        else if (TestStage == 2)
        {
            Status("Test confirming character for slot " + index);
            Lobby.HandleNavigationCharacterConfirmRpc(local);
            CharacterConfirmed = true;
            TestStage = 3;
        }
        else if (manager.Unity.IsHost && state.allReady && !state.gameStarting)
        {
            Status("Test requesting game start.");
            Lobby.HandleGameStart();
        }
    }

    private static void ApprovalResult(UnityTransportController __instance, Unity.Netcode.NetworkManager.ConnectionApprovalResponse __1)
    {
        Status("Approval approved=" + __1.Approved + " pending=" + __1.Pending + " reason=" + __1.Reason +
            " lobbyOpen=" + __instance.isLobbyOpen + " state=" + __instance.connectionState +
            " clients=" + (__instance.connectedClients == null ? -1 : __instance.connectedClients.Count));
    }
    private static bool ExistingLobby(UnityTransportController __instance, System.Reflection.MethodBase __originalMethod,
        ref Il2CppSystem.Threading.Tasks.Task __result)
    {
        if (!LobbyFlowStarted) return true;
        if (__originalMethod.Name == "CreateOnlineLobby") __instance.manager.LobbyCreated();
        else __instance.manager.LobbyJoined();
        __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
        Status("Reused the connected private transport for the game lobby.");
        return false;
    }
    private static void ClientConnected(ulong __0)
    {
        Status("Game client connected: " + __0);
        if (__0 != 0) { RemoteConnected = true; LobbyAfter = DateTime.UtcNow.AddSeconds(2); }
    }
    private static bool SkipInitialHostConnection(ulong __0)
    {
        // StartHost invokes this before the game's connection table is populated.
        // The host is registered explicitly immediately after StartHost returns.
        return !(Role == "host" && __0 == 0);
    }
    private static void ClientDisconnected(ulong __0) { Status("Game client disconnected: " + __0); }

    private static void FilterInputDevices()
    {
        if (!HandlerMode || InputFilterFailed || (InputMode != "keyboard" && InputMode != "controller")) return;
        try
        {
            var devices = InputSystem.devices;
            for (int i = 0; i < devices.Count; i++)
            {
                var device = devices[i];
                if (device == null || !device.enabled) continue;
                bool blocked = InputMode == "keyboard"
                    ? device.TryCast<Gamepad>() != null
                    : device.TryCast<Keyboard>() != null || device.TryCast<Mouse>() != null;
                if (!blocked) continue;
                string name = device.name;
                InputSystem.DisableDevice(device, false);
                Status("Input filter (" + InputMode + ") disabled " + name + ".");
            }
        }
        catch (Exception e)
        {
            InputFilterFailed = true;
            Status("Input filtering failed: " + e);
        }
    }

    // The UnityRelay selector normally creates the Steam lobby wrapper. Use the
    // standalone UGS controller in the private lab so its UTP can be configured.
    private static bool SelectTransport(NetworkManagerEx __instance, ref ITransportController __result)
    {
        __instance.transportType = TransportType.UnityRelay;
        __result = new UnityTransportController().Cast<ITransportController>();
        Status("Created standalone Unity transport controller.");
        return false;
    }

    // All game and Unity calls stay on the Unity main thread.
    private static void Poll(NetworkManagerEx __instance)
    {
        Application.runInBackground = true;
        AudioListener.volume = 0f;
        AudioListener.pause = true;
        if (DateTime.UtcNow < NextPoll) return;
        NextPoll = DateTime.UtcNow.AddSeconds(1);
        try
        {
            if (!PollSeen) { PollSeen = true; Status("NetworkManagerEx.Update hook active."); }
              FilterInputDevices();
            if (Lobby != null) {
                if (Role == "host" && File.ReadAllText(ReadyPath).Trim() != "ready" && Lobby.uiState != null && NetworkSession.InstanceExists) {
                    CouchOnline.Plugin.RegisterHostSeats();
                    File.WriteAllText(ReadyPath, "ready");
                }
                TestLobby(__instance);
            }
            if (RemoteConnected && !LobbyFlowStarted && DateTime.UtcNow >= LobbyAfter &&
                GameManager.InstanceExists && GameManager.Instance.State == GameManager.eState.MENU)
            {
                LobbyFlowStarted = true;
                GameManager.Instance.currentGameMode = GameMode.Online;
                Status("Starting game lobby flow for " + Role);
                if (Role == "host") GameManager.Instance.HostRemoteServer();
                else GameManager.Instance.JoinRemoteServer("direct-lab");
            }
            if (LastCommand != null && __instance.Unity != null && DateTime.UtcNow >= NextNetworkStatus)
            {
                NextNetworkStatus = DateTime.UtcNow.AddSeconds(5);
                var net = __instance.Unity;
                Status("Network listening=" + net.IsListening + " host=" + net.IsHost +
                    " connectedClient=" + net.IsConnectedClient + " localId=" + net.LocalClientId +
                    " gameState=" + (GameManager.InstanceExists ? GameManager.Instance.State.ToString() : "none") +
                    " scene=" + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
            }
            if (!RebuildRequested && __instance.transport != null)
            {
                RebuildRequested = true;
                var steam = __instance.transport.TryCast<SteamTransportController>();
                if (steam != null)
                {
                    string signature = steam.GetBuildSignature();
                    var parts = signature.Split('|');
                    if (parts.Length != 2) throw new InvalidOperationException("Unexpected game build signature: " + signature);
                    BuildVersion = parts[0];
                    BuildFlavour = parts[1];
                    Status("Using game build signature " + signature);
                }
                __instance.transportType = TransportType.UnityRelay;
                __instance.transport.OnApplicationShutdown();
                var direct = new UnityTransportController();
                __instance.transport = direct.Cast<ITransportController>();
                direct.OnApplicationStartup(__instance);
                Status("Replaced lobby wrapper with standalone Unity transport controller.");
                return;
            }
            if (!File.Exists(CommandPath)) return;
            string command = File.ReadAllText(CommandPath).Trim();
            if (command.Length == 0 || command == LastCommand) return;
            string[] p = command.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
              if ((p.Length != 4 && !(p.Length == 5 && p[0] == "host" && p[4] == "lan")) || (p[0] != "host" && p[0] != "join") ||
                !IPAddress.TryParse(p[1], out var address) || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
                !ushort.TryParse(p[2], out var port) || port == 0 || p[3].Length > 12)
            {
                LastCommand = command;
                Info("Invalid command. Use host|join IPv4 port label (up to 12 characters).");
                return;
            }
            if (__instance.Unity == null || __instance.Unity.IsListening || __instance.transport == null) return;
            if (p[0] == "join" && !string.IsNullOrEmpty(ReadyPath) &&
                (!File.Exists(ReadyPath) || File.ReadAllText(ReadyPath).Trim() != "ready")) return;
            var controller = __instance.transport.TryCast<UnityTransportController>();
            if (controller == null || controller.transport == null) return;
            LastCommand = command;
            Role = p[0];
            CouchOnline.Plugin.AddTestPads(Role);
            var transport = controller.transport;
              transport.SetConnectionData(p[1], port, p.Length == 5 ? "0.0.0.0" : p[1]);
            __instance.Unity.NetworkConfig.NetworkTransport = transport;
            Status("Configured UTP protocol=" + transport.Protocol + " port=" + transport.ConnectionData.Port +
                " address=" + transport.ConnectionData.Address + " transportMatches=" +
                (__instance.Unity.NetworkConfig.NetworkTransport.Pointer == transport.Pointer));
            // Private, per-instance test identifiers. These do not represent Steam accounts.
            var payload = new UGSConnectionPayload();
            if (string.IsNullOrEmpty(BuildVersion) || string.IsNullOrEmpty(BuildFlavour))
                throw new InvalidOperationException("Game build signature is unavailable.");
            payload.version = BuildVersion;
            payload.buildFlavour = BuildFlavour;
            payload.displayName = p[3];
            payload.playerID = Guid.NewGuid().ToString("N").Substring(0, 24);
            payload.platform = UnityEngine.RuntimePlatform.WindowsPlayer;
            payload.networkPlatform = NetworkPlatform.None;
            controller.localPayload = payload;
            __instance.Unity.NetworkConfig.ConnectionData = payload.ToBytes();
            controller.connectionType = ITransportController.eConnectionType.ONLINE;
            controller.connectionState = ITransportController.eConnectionState.PENDING;
            if (p[0] == "host") controller.isLobbyOpen = true;
            bool ok = p[0] == "host" ? __instance.Unity.StartHost() : __instance.Unity.StartClient();
            if (p[0] == "host" && ok)
            {
                Status("Host controller local client count=" + (controller.connectedClients == null ? -1 : controller.connectedClients.Count));
                if (controller.connectedClients != null && controller.connectedClients.Count == 0)
                {
                    // Starting NGO directly skips the game's host-player registration.
                    var local = ClientIdentifier.Assign(0, 0);
                    local.PlayerID = payload.playerID;
                    local.DisplayName = payload.displayName;
                    local.Platform = payload.platform;
                    local.NetworkPlatform = payload.networkPlatform;
                    controller.connectedClients.Add(local);
                    controller.sessionPlayers.Add(payload.playerID);
                    __instance.ClientConnected(local);
                    Status("Registered host player in the game controller.");
                }
                controller.OpenLobby(false);
                controller.connectionState = ITransportController.eConnectionState.CONNECTED;
                Status("Opened private lobby after host registration. open=" + controller.isLobbyOpen);
            }
            if (p[0] == "host" && ok) { RemoteConnected = true; LobbyAfter = DateTime.UtcNow.AddSeconds(1); }
            Status(p[0] + " transport start returned " + ok + "; inspect game connection callbacks next.");
            if (!ok) controller.connectionState = ITransportController.eConnectionState.ERROR;
        }
        catch (Exception e) { Status("Direct lab command failed: " + e); }
    }
}

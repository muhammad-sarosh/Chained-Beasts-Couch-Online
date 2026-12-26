using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CouchOnline;

public sealed partial class Plugin
{
    static int testSeats;
    static int expected;
    static int testStep;
    static float testAfter;
    static string last;
    static void Trace(string message) => Tests.Plugin.Status(message);

    static Keyboard testKeyboard;
    static void Key(UnityEngine.InputSystem.Controls.KeyControl key, bool down)
    {
        var buffer = UnityEngine.InputSystem.LowLevel.StateEvent.From(testKeyboard, out var evt, Unity.Collections.Allocator.Temp);
        try
        {
            InputControlExtensions.WriteValueIntoEvent<float>(key, down ? 1f : 0f, evt);
            InputSystem.QueueEvent(evt);
        }
        finally { buffer.Dispose(); }
    }

    static Gamepad primaryPad;
    static int probe;
    static bool hostNavigated;
    static Gamepad replacement;
    static void Press(Gamepad pad, bool down, bool move = false, bool start = false)
    {
        var buffer = UnityEngine.InputSystem.LowLevel.StateEvent.From(pad, out var evt, Unity.Collections.Allocator.Temp);
        try
        {
            InputControlExtensions.WriteValueIntoEvent<float>(start ? pad.startButton : move ? pad.dpad.up : pad.buttonSouth, down ? 1f : 0f, evt);
            InputSystem.QueueEvent(evt);
        }
        finally { buffer.Dispose(); }
    }

    static void TraceSubmit(ClientIdentifier __0) => Trace("Submit slot=" + __0.PlayerIndex);
    static void TraceMove(ClientIdentifier __0, eNavigation __1) => Trace($"Move slot={__0.PlayerIndex} dir={__1}");

    internal static void AddTestPads(string role)
    {
        testSeats = int.Parse(Environment.GetEnvironmentVariable("CB_LOCAL_SEATS"));
        expected = int.Parse(Environment.GetEnvironmentVariable("CB_HOST_SEATS")) + int.Parse(Environment.GetEnvironmentVariable("CB_GUEST_SEATS")) +
            int.Parse(Environment.GetEnvironmentVariable("CB_EXTRA_SEATS"));
        if (Environment.GetEnvironmentVariable("CB_PAD_TEST") != null)
        {
            primaryPad = InputSystem.AddDevice("Gamepad", "Primary", null).Cast<Gamepad>();
            Press(primaryPad, true);
            Press(primaryPad, false);
        }
        if (Environment.GetEnvironmentVariable("CB_PAD_TEST") == "keyboard" && testSeats == 2)
        {
            testKeyboard = InputSystem.AddDevice("Keyboard", "GuestKeys", null).Cast<Keyboard>();
            if (role != "host") ToggleKeyboard(testKeyboard);
            return;
        }
        for (int i = 1; i < testSeats; i++)
            GuestDevices.Add(InputSystem.AddDevice("Gamepad", "Test" + i, null).Cast<Gamepad>());
    }

    internal static void RegisterHostSeats()
    {
        var direct = Transport.Cast<UnityTransportController>();
        direct.connectionType = ITransportController.eConnectionType.LOCAL;
        try
        {
            foreach (var pad in GuestDevices) direct.AddLocalClient(pad);
        }
        finally { direct.connectionType = ITransportController.eConnectionType.ONLINE; }
        Trace("Host initial slots " + Transport.ConnectedClients.Count);
    }

    static int Size(Il2CppSystem.Collections.Generic.IList<ClientIdentifier> clients) =>
        clients.Cast<Il2CppSystem.Collections.Generic.ICollection<ClientIdentifier>>().Count;

    internal static bool RunLobbyTest(GameServerLobby lobby, NetworkManagerEx manager)
    {
        var session = NetworkSession.Instance;
        if (lobby.uiState == null || session == null) return true;
        var state = lobby.uiState;
        var locals = session.LocalClients;
        int count = Size(locals);
        string line = $"Lobby: {Size(session.Clients)} total {count} local";
        for (int i = 0; i < count; i++)
        {
            var id = locals[i];
            int slot = (int)id.PlayerIndex;
            if (slot < 0 || slot >= 4) return true;
            line += $" [{slot}/{id.LocalID}: {state.GetState(slot)} input={GameInput.GetClientInput(id) != null} ready={state.allReady}]";
        }
        if (last != line) { Trace(line); last = line; }
        if (manager.Unity.IsHost && testKeyboard != null && probe < 4 &&
            Size(session.Clients) >= expected - 1 && (probe > 0 || count == 1))
        {
            if (!hostNavigated)
            {
                Press(primaryPad, true, move: true);
                hostNavigated = true;
                return true;
            }
            if (probe == 0) Press(primaryPad, false, move: true);
            Trace("Lobby F2 " + probe);
            Key(testKeyboard.f2Key, probe++ % 2 == 0);
            return true;
        }
        if (expected > 4) return true;
        if (count != testSeats || Size(session.Clients) != expected || Time.realtimeSinceStartup < testAfter) return true;
        if (!manager.Unity.IsHost && !lobby.uiStateReplicated) return true;
        if (primaryPad != null && Environment.GetEnvironmentVariable("CB_PAD_TEST") == "1")
        {
            for (int i = 0; i < count; i++)
            {
                var id = locals[i];
                var input = GameInput.GetClientInput(id);
                var nav = lobby.clientNavigation[id];
                Trace($"Probe {probe} slot={id.PlayerIndex} own={GameInput.clientInputs.ContainsKey(id)} assigned={GameInput.GetClientDevice(id)?.name} input={input?.Device?.name} nav={nav.input?.Device?.name} matches={nav.input?.Pointer == input?.Pointer} focus={nav.HasFocus} active={nav.IsActive} valid={nav.IsValid} global={GameInput.Global.Device?.name}");
            }
            if ((probe == 3 || probe == 6) && count > 1)
            {
                InputSystem.RemoveDevice(GuestDevices[0]);
                replacement = InputSystem.AddDevice("Gamepad", "Replacement" + probe, null).Cast<Gamepad>();
                Press(replacement, true, start: true);
                Press(replacement, false, start: true);
            }
            if (probe == 8 && count == 2)
            {
                InputSystem.RemoveDevice(primaryPad);
                InputSystem.RemoveDevice(replacement);
                replacement = InputSystem.AddDevice("Gamepad", "SecondBackFirst", null).Cast<Gamepad>();
                primaryPad = InputSystem.AddDevice("Gamepad", "PrimaryBackLast", null).Cast<Gamepad>();
            }
            if (probe == 9 || probe == 10) Press(primaryPad, probe == 9, start: true);
            if (probe == 11 || probe == 12) Press(replacement, probe == 11, start: true);
            int step = probe - 13;
            if (step >= 0 && step < count * 2)
            {
                var pad = step < 2 ? primaryPad : replacement;
                Press(pad, true, step % 2 == 0);
                Press(pad, false, step % 2 == 0);
            }
            probe++;
            return true;
        }
        testAfter = Time.realtimeSinceStartup + 2;
        if (Environment.GetEnvironmentVariable("CB_RESTORE") != null)
        {
            Trace($"Restore step={testStep} checkpoint={lobby.Checkpoint != null} restoring={state.isRestoringCheckpoint}");
            if (testStep == 0 && manager.Unity.IsHost) lobby.HandleNavigationRestoreCheckpointRpc(locals[0]);
            if (testStep == 1 && manager.Unity.IsHost) lobby.HandleNavigationRestoreConfirmRpc(locals[0]);
            if (testStep == 2)
                for (int i = 0; i < count; i++)
                    lobby.HandleNavigationRestoreSelectRpc(locals[i], (int)locals[i].PlayerIndex);
            if (testStep >= 3 && manager.Unity.IsHost && state.allReady && !state.gameStarting)
                lobby.HandleGameStart();
            testStep++;
            return true;
        }
        for (int i = 0; i < count; i++)
        {
            var id = locals[i];
            if (testStep == 0) lobby.HandleNavigationCharacterSelectRpc(id);
            if (testStep == 1) lobby.HandleNavigationCharacterSelectedRpc(id, (int)id.PlayerIndex);
            if (testStep == 2) lobby.HandleNavigationCharacterConfirmRpc(id);
        }
        if (testStep == 2) CheckAccountData(session);
        if (testStep < 3) testStep++;
        else if (manager.Unity.IsHost && state.allReady && !state.gameStarting) lobby.HandleGameStart();
        return true;
    }

    static void TestGuestXp(GameLevel level)
    {
        var locals = NetworkSession.Instance.LocalClients;
        var account = new PersistentData.Data();
        var routine = level.UnlocksCoroutine().Cast<GameLevel._UnlocksCoroutine_d__167>();
        GameLevel._UnlocksCoroutine_d__167 saved = null;
        BeginRewards(routine, ref saved);
        try
        {
            for (int i = 0; i < Size(locals); i++)
            {
                var id = locals[i];
                var data = new PlayerData(id);
                data.playerID = (int)id.PlayerIndex;
                data.beastType = BeastType.Bear;
                routine._data_5__6 = data;
                float before = account.GetBeastExperience(BeastType.Bear);
                account.AddBeastExperience(BeastType.Bear, 1f, false);
                float delta = account.GetBeastExperience(BeastType.Bear) - before;
                Trace($"XP test sharing={sharedXp.Value} local={id.LocalID} delta={delta}");
            }
        }
        finally { EndRewards(saved); }
    }

    static void RecordExperience(BeastType __0, float __1)
    {
        Trace($"Account XP beast={__0} amount={__1}");
    }

    static bool SameItems<T>(Il2CppSystem.Collections.Generic.List<T> first, Il2CppSystem.Collections.Generic.List<T> second)
    {
        if (first == null || second == null) return first == second;
        if (first.Count != second.Count) return false;
        for (int i = 0; i < first.Count; i++)
            if (!second.Contains(first[i])) return false;
        return true;
    }

    static void CheckAccountData(NetworkSession session)
    {
        var account = new NetworkSession.ClientData(PersistentData.Current);
        var clients = session.LocalClients;
        for (int i = 0; i < Size(clients); i++)
        {
            var id = clients[i];
            var data = session.clientList.GetData(id);
            if (data == null) { Trace($"Missing data slot={id.PlayerIndex}"); continue; }
            bool matches = SameItems(PersistentData.Current.BeastsUnlocked, data.BeastsUnlocked)
                && SameItems(account.MetaUnlocked, data.MetaUnlocked)
                && SameItems(account.AchievementTattoosUnlocked, data.AchievementTattoosUnlocked)
                && SameItems(account.CursedTattoosUnlocked, data.CursedTattoosUnlocked);
            bool progress = account.beastLevel.Length == data.beastLevel.Length &&
                account.beastExperience.Length == data.beastExperience.Length;
            for (int j = 0; progress && j < account.beastLevel.Length; j++)
                progress = account.beastLevel[j] == data.beastLevel[j];
            for (int j = 0; progress && j < account.beastExperience.Length; j++)
                progress = Math.Abs(account.beastExperience[j] - data.beastExperience[j]) < 0.001f;
            Trace($"Account slot={id.PlayerIndex} unlocks={matches} progress={progress} beasts={PersistentData.Current.BeastsUnlocked.Count}/{data.BeastsUnlocked.Count} network={id.NetworkID} local={id.LocalID}");
        }
    }

    static void CheckInjuries(Player player)
    {
        var data = player.PlayerData;
        var glare = GameLibrary.Instance.GetInjuryDefinition(InjuryType.Glare);
        var cone = GameLibrary.Instance.GetInjuryDefinition(InjuryType.ConeOfVision);
        Trace($"Target slot={player.PlayerIndex} data={data.playerID} shared={CouchSession} glare={glare.IsAvailableInMode} cone={cone.IsAvailableInMode}");

        foreach (var type in new[] { InjuryType.Glare, InjuryType.ConeOfVision, InjuryType.WeakerAttack })
        {
            if (data.HasInjuryInData(type) != 0) continue;
            data.AddInjury(type, 1);
            try
            {
                player.RefreshInjuryCache();
                Trace($"Effect slot={player.PlayerIndex} type={type} active={player.HasInjury(type)}");
            }
            finally
            {
                data.RemoveInjury(type, 1);
                player.RefreshInjuryCache();
            }
        }
    }

    static int arenaStep;
    static float nextInput;
    static void MovePad(Gamepad pad, float value)
    {
        var buffer = UnityEngine.InputSystem.LowLevel.StateEvent.From(pad, out var evt, Unity.Collections.Allocator.Temp);
        try
        {
            InputControlExtensions.WriteValueIntoEvent<Vector2>(pad.leftStick, new Vector2(value, 0), evt);
            InputSystem.QueueEvent(evt);
        }
        finally { buffer.Dispose(); }
    }

    static void TestArenaPads(Player first, Player second)
    {
        if (Time.realtimeSinceStartup < nextInput || arenaStep > 9) return;
        nextInput = Time.realtimeSinceStartup + 0.45f;
        Trace($"Arena step={arenaStep} first={first.InputUser?.Device?.name}/{first.playerMoveInput.x} second={second.InputUser?.Device?.name}/{second.playerMoveInput.x}");
        if (Environment.GetEnvironmentVariable("CB_PAD_TEST") == "picker")
        {
            switch (arenaStep++)
            {
                case 0:
                    replacement = GuestDevices[0].Cast<Gamepad>();
                    testKeyboard = InputSystem.AddDevice("Keyboard", "SwitchKeys", null).Cast<Keyboard>();
                    AssignDevice(2, primaryPad);
                    break;
                case 1: MovePad(primaryPad, 1); break;
                case 2:
                    MovePad(primaryPad, 0);
                    Key(testKeyboard.f3Key, true);
                    break;
                case 3: Key(testKeyboard.digit2Key, true); break;
                case 4: Key(testKeyboard.f2Key, true); break;
                case 5:
                    var devices = second.InputUser.Cast<GameInput.LocalUser>().user.pairedDevices;
                    for (int i = 0; i < devices.Count; i++) Trace("P2 device " + devices[i].name);
                    Key(testKeyboard.aKey, true);
                    break;
                case 6:
                    Key(testKeyboard.aKey, false);
                    AssignDevice(2, primaryPad);
                    break;
                case 7: MovePad(primaryPad, 1); break;
                case 8: MovePad(primaryPad, 0); break;
            }
            return;
        }
        if (testKeyboard != null)
        {
            if (arenaStep == 0)
            {
                foreach (var player in new[] { first, second })
                {
                    var devices = player.InputUser.Cast<GameInput.LocalUser>().user.pairedDevices;
                    for (int i = 0; i < devices.Count; i++)
                        Trace($"Slot {player.PlayerIndex} paired {devices[i].name}");
                    var clicks = player.InputUser.UI.Click.controls;
                    for (int i = 0; i < clicks.Count; i++)
                        Trace($"Slot {player.PlayerIndex} click {clicks[i].path}");
                }
            }
            switch (arenaStep++)
            {
                case 1: MovePad(primaryPad, 1); break;
                case 2: MovePad(primaryPad, 0); break;
                case 4: Key(testKeyboard.aKey, true); break;
                case 6: Key(testKeyboard.aKey, false); break;
            }
            return;
        }
        switch (arenaStep++)
        {
            case 0:
                InputSystem.RemoveDevice(primaryPad);
                InputSystem.RemoveDevice(GuestDevices[0]);
                replacement = InputSystem.AddDevice("Gamepad", "ArenaSecond", null).Cast<Gamepad>();
                primaryPad = InputSystem.AddDevice("Gamepad", "ArenaFirst", null).Cast<Gamepad>();
                break;
            case 1: Press(primaryPad, true, start: true); break;
            case 2: Press(primaryPad, false, start: true); break;
            case 3:
                if (Environment.GetEnvironmentVariable("CB_PAD_TEST") == "recover")
                {
                    second.InputUser.Cast<GameInput.LocalUser>().ReassignDevice(replacement);
                    MovePad(replacement, -1);
                }
                else Press(replacement, true, start: true);
                break;
            case 4:
                Trace("Recovery prompt: " + (RecoveryMessage ?? "cleared"));
                if (Environment.GetEnvironmentVariable("CB_PAD_TEST") == "recover") MovePad(replacement, 0);
                else Press(replacement, false, start: true);
                break;
            case 5: MovePad(primaryPad, 1); break;
            case 6: MovePad(primaryPad, 0); break;
            case 7: MovePad(replacement, -1); break;
            case 8: MovePad(replacement, 0); break;
        }
    }

    static float enterAfter;
    static int round;
    static float battleUntil;
    static void TestScene()
    {
        AudioListener.pause = true;
        AudioListener.volume = 0;
        if (!NetworkSession.InstanceExists || !PlayerManager.InstanceExists || testStep < 3) return;
        var players = PlayerManager.Instance;
        if (players.PlayerCount != expected) return;
        var locals = players.LocalPlayers;
        int count = locals.Cast<Il2CppSystem.Collections.Generic.ICollection<Player>>().Count;
        if (count != testSeats) return;
        var session = NetworkSession.Instance;
        var lobby = session.Lobby;
        if (lobby != null)
        {
            string status = $"Staging: {lobby.ActiveSceneState} {lobby.PreBattleState.Value} {lobby.readyState} {lobby.playerReadyCount}";
            if (last != status) { Trace(status); last = status; }
            if (Environment.GetEnvironmentVariable("CB_RESTORE") != null && lobby.ActiveSceneState == GameLobby.eSceneState.RUNNING)
            {
                if (round == 0)
                {
                    for (int i = 0; i < expected; i++)
                        Trace($"Restore slot={i} beast={players.Players[i].PlayerData.BeastType} hp={players.Players[i].PlayerData.hp}");
                    Trace("Returned to staging after restore");
                    round = 2;
                }
                return;
            }
            if (round == 1 && lobby.ActiveSceneState == GameLobby.eSceneState.RUNNING)
            {
                Trace("Returned to staging after battle. Checkpoint: " + (session.LastCheckpoint != null));
                round = 2;
                enterAfter = 0;
            }
            if (lobby.IsServer && lobby.ActiveSceneState == GameLobby.eSceneState.RUNNING && enterAfter == 0)
                enterAfter = Time.realtimeSinceStartup + 3;
            if (enterAfter > 0 && Time.realtimeSinceStartup > enterAfter)
            {
                enterAfter = -1;
                var all = players.Players;
                for (int i = 0; i < expected; i++)
                    lobby.OnPlayerReady(all[i], GameLobbyReadyTrigger.eTriggerType.ENTER_BATTLE);
            }
            return;
        }
        var level = session.Level;
        if (level == null || level.activeSceneState != GameLevel.eSceneState.RUNNING) return;
        string line = "Arena: " + players.PlayerCount + " total " + count + " local";
        for (int i=0; i<count; i++) line += $" [{locals[i].PlayerIndex}: input={locals[i].InputUser != null} camera={level.targetGroup.FindMember(locals[i].transform)}]";
        if (line != last) {
            last = line;
            Trace(line);
            int restricted = 0;
            int available = 0;
            var defs = GameLibrary.Instance.allInjuries;
            for (int i=0; i<defs.Count; i++) if (Restricted(defs[i])) {
                restricted++;
                if (defs[i].IsAvailableInMode) available++;
            }
            Trace($"Injuries: {restricted} restricted, {available} available; shared={Shared} mode={GameManager.Instance.CurrentGameMode} local clients={Size(session.LocalClients)}");
            CheckAccountData(session);
            int offers = 0;
            int blocked = 0;
            for (int seed = 0; seed < 100; seed++)
            {
                InjuryType mission = InjuryType.None;
                var potions = InjuryGenerator.GeneratePotions(session.runDataManager, expected, seed, out mission);
                for (int p = 0; p < potions.Count; p++)
                {
                    var type = potions[p].injury;
                    if ((int)type <= (int)InjuryType.None) continue;
                    offers++;
                    if (Restricted(GameLibrary.Instance.GetInjuryDefinition(type))) blocked++;
                }
            }
            Trace($"Potion offers={offers} restricted={blocked}");
            for (int i = 0; i < expected; i++) CheckInjuries(players.Players[i]);
            battleUntil = Time.realtimeSinceStartup + 5;
            if (Environment.GetEnvironmentVariable("CB_PAD_TEST") == "recover") TestGuestXp(level);
        }
        if (primaryPad != null && count == 2) TestArenaPads(locals[0], locals[1]);
        if (round == 0 && Time.realtimeSinceStartup > battleUntil)
        {
            round = 1;
            if (level.IsServer) level.Debug_TransitionToDungeonRpc();
        }
    }
}

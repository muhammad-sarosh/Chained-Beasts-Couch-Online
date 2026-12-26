using UnityEngine;
using UnityEngine.InputSystem;

namespace CouchOnline;

public sealed partial class Plugin
{
    static int stage;
    static float next;
    static Gamepad simulated;
    static void TestHost(GameManager game)
    {
        if (Time.realtimeSinceStartup < next) return;
        if (stage == 0 && game.State == GameManager.eState.MENU)
        {
            LogSource.LogInfo("Smoke test reached main menu");
            stage = 1;
            next = Time.realtimeSinceStartup + 2;
        }
        else if (stage == 1)
        {
            LogSource.LogInfo("Testing online host");
            stage = 2;
            game.HostRemoteServer();
        }
        else if (stage == 2 && Lobby != null && Lobby.uiState != null && NetworkSession.InstanceExists)
        {
            LogSource.LogInfo("Lobby open: " + Lobby.IsOpenToJoin + " clients: " + Transport.ConnectedClients.Count);
            stage = 3;

            simulated = InputSystem.AddDevice("Gamepad", "TestPad", null).Cast<Gamepad>();
            var first = GameInput.GetDeviceClient(simulated);
            LogSource.LogInfo("Initial pad assignment: " + first?.LocalID);
            if (first != null && GameInput.GetClientDevice(first) == simulated)
            {
                simulated = InputSystem.AddDevice("Gamepad", "GuestPad", null).Cast<Gamepad>();
            }
            LogSource.LogInfo("Pad assignment count: " + GameInput.assignedDevices.Count + " actual: " + GameInput.assignedDevices.ContainsValue(simulated));
            AddHostGuest(simulated);
            Transport.CloseLobby();
            next = Time.realtimeSinceStartup + 2;
        }
        else if (stage == 3)
        {
            stage = 4;
            var id = GameInput.GetDeviceClient(simulated);
            LogSource.LogInfo($"Host test: {Transport.ConnectedClients.Count} seats, shared={Shared}, localID={id?.LocalID}, playerIndex={id?.PlayerIndex}, input={id != null && GameInput.GetClientInput(id) != null}");
            Application.Quit();
        }
    }
}



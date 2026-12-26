using System;
using Unity.Netcode;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace CouchOnline;

public sealed partial class Plugin
{
    // Preserve the game's original approval payload and all of its validation.
    const byte Marker = 0xCB;
    const byte Protocol = 2;
    static Il2CppStructArray<byte> previousPayload;
    static NetworkManager pendingNetwork;

    static void PrepareJoin(NetworkManager __instance, ref Il2CppStructArray<byte> __state)
    {
        RestorePayload();
        var config = __instance.NetworkConfig;
        var original = config.ConnectionData;
        if (original == null || original.Length != UGSConnectionPayload.SIZE) return;
        GuestDevices.RemoveAll(p => !p.added);
        JoiningSeats = 1 + GuestDevices.Count;
        __state = original;
        previousPayload = original;
        pendingNetwork = __instance;
        var tagged = new Il2CppStructArray<byte>(original.Length + 3);
        for (int i = 0; i < original.Length; i++) tagged[i] = original[i];
        tagged[original.Length] = Marker;
        tagged[original.Length + 1] = Protocol;
        tagged[original.Length + 2] = (byte)JoiningSeats;
        config.ConnectionData = tagged;
        LogSource.LogInfo("Requesting " + tagged[original.Length + 2] + " seat(s)");
    }

    static void FinishJoin(NetworkManager __instance, Il2CppStructArray<byte> __state)
    {
        if (__state != null && !__instance.IsListening) RestorePayload();
    }

    static void RestorePayload()
    {
        if (previousPayload != null && pendingNetwork != null)
        {
            var config = pendingNetwork.NetworkConfig;
            if (config != null && config.ConnectionData?.Length == previousPayload.Length + 3)
                config.ConnectionData = previousPayload;
        }
        previousPayload = null;
        pendingNetwork = null;
    }

    static void Shutdown(NetworkManager __instance)
    {
        if (pendingNetwork == __instance)
        {
            ShowJoinFailure(__instance.DisconnectReason);
            RestorePayload();
            JoiningSeats = 0;
        }
        Reservations.Clear();
    }

    static void ShowJoinFailure(string reason)
    {
        if (string.IsNullOrEmpty(reason)) return;
        if (reason.StartsWith("Your party needs ", StringComparison.Ordinal) ||
            reason.StartsWith("Everyone needs the same version", StringComparison.Ordinal))
            Notice.Show(reason);
    }

    static int FreeSeats()
    {
        return SeatCount.Available(Transport.ConnectedClients.Count, Reservations.Values);
    }

    static bool Approve(NetworkManager.ConnectionApprovalRequest __0,
        NetworkManager.ConnectionApprovalResponse __1, ref int __state)
    {
        if (__0.ClientNetworkId == Net.LocalClientId) return true;
        Reservations.Remove(__0.ClientNetworkId);
        var bytes = __0.Payload;
        int length = UGSConnectionPayload.SIZE;
        if (bytes == null || bytes.Length != length + 3 || bytes[length] != Marker ||
            bytes[length + 1] != Protocol || bytes[length + 2] is < 1 or > 4)
        {
            __1.Approved = false;
            __1.Reason = "Everyone needs the same version of Chained Beasts Couch Online.";
            return false;
        }
        int need = bytes[length + 2];
        int free = FreeSeats();
        if (!SeatCount.CanJoin(need, free))
        {
            __1.Approved = false;
            __1.Reason = $"Your party needs {need} open slots. Available: {free}.";
            return false;
        }
        var original = new Il2CppStructArray<byte>(length);
        for (int i = 0; i < length; i++) original[i] = bytes[i];
        __0.Payload = original;
        __state = need;
        return true;
    }

    static void Reserve(NetworkManager.ConnectionApprovalRequest __0,
        NetworkManager.ConnectionApprovalResponse __1, int __state)
    {
        if (__state > 0 && __1.Approved) Reservations[__0.ClientNetworkId] = __state;
    }

    static void Connected(ulong __0)
    {
        if (!Reservations.Remove(__0, out int seats) || seats < 2) return;
        var clients = Transport.ConnectedClients;
        for (int i = 0; i < clients.Count; i++)
        {
            var primary = clients[i];
            if (primary.NetworkID != __0) continue;
            for (int seat = 1; seat < seats; seat++)
            {
                var guest = ClientIdentifier.Assign(__0);
                guest.DisplayName = primary.DisplayName + $" ({seat + 1})";
                guest.Platform = primary.Platform;
                guest.NetworkPlatform = primary.NetworkPlatform;
                clients.Add(guest);
                Pairs.Add(__0);
                NetworkManagerEx.Instance.ClientConnected(guest);
                LogSource.LogInfo("Registered remote guest on connection " + __0);
            }
            return;
        }
        Net.DisconnectClient(__0, "Could not register the whole party.");
    }

    static void Disconnected(ulong __0)
    {
        if (pendingNetwork != null && !pendingNetwork.IsServer) ShowJoinFailure(pendingNetwork.DisconnectReason);
        Reservations.Remove(__0);
        if (!Pairs.Remove(__0)) return;
        var clients = Transport.ConnectedClients;
        for (int i = clients.Count - 1; i >= 0; i--)
        {
            var guest = clients[i];
            if (guest.NetworkID != __0 || guest.LocalID == 0) continue;
            clients.RemoveAt(i);
            ClientIdentifier.Return(guest);
            NetworkManagerEx.Instance.ClientDisconnected(guest);
        }
    }

    static bool Leave(ClientIdentifier __0)
    {
        if (!Online || __0 == null || __0.LocalID == 0 || !Net.IsHost || !Pairs.Contains(__0.NetworkID)) return true;
        var networkId = __0.NetworkID;
        var clients = Transport.ConnectedClients;
        if (!clients.Remove(__0)) return false;
        if (networkId == Net.LocalClientId)
        {
            var device = GameInput.GetClientDevice(__0);
            if (device != null) GuestDevices.RemoveAll(p => p == device);
            GameInput.UnassignClientDevice(__0);
        }
        ClientIdentifier.Return(__0);
        NetworkManagerEx.Instance.ClientDisconnected(__0);
        for (int i = 0; i < clients.Count; i++)
            if (clients[i].NetworkID == networkId && clients[i].LocalID != 0) return false;
        Pairs.Remove(networkId);
        return false;
    }
}

using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CouchOnline;

public sealed partial class Plugin
{
    static int picker = -1;
    static float pickerUntil;
    internal static string PickerMessage => picker < 0 ? null : picker == 0
        ? "Choose a local player with 1–4    |    F3 to cancel"
        : $"P{picker}: press both bumpers on a controller or F2 for keyboard + mouse    |    F3 cancels";

    static ClientIdentifier LocalSeat(int number)
    {
        var locals = NetworkSession.Instance.LocalClients;
        int count = locals.Cast<Il2CppSystem.Collections.Generic.ICollection<ClientIdentifier>>().Count;
        for (int i = 0; i < count; i++)
            if ((int)locals[i].LocalID + 1 == number) return locals[i];
        return null;
    }

    static bool UpdatePicker()
    {
        var keys = Keyboard.current;
        bool toggle = keys != null && keys.f3Key.wasPressedThisFrame;
        if (!toggle && picker < 0) return false;
        if (!Shared || Time.realtimeSinceStartup > pickerUntil && !toggle)
        {
            picker = -1;
            return false;
        }
        if (toggle)
        {
            picker = picker < 0 ? 0 : -1;
            pickerUntil = Time.realtimeSinceStartup + 20;
            return true;
        }
        if (keys != null)
        {
            for (int n = 1; n <= 4; n++)
                if (keys[(Key)((int)UnityEngine.InputSystem.Key.Digit1 + n - 1)].wasPressedThisFrame && LocalSeat(n) != null)
                    picker = n;
        }
        if (picker == 0) return true;
        if (keys != null && keys.f2Key.wasPressedThisFrame)
            AssignDevice(picker, keys);
        else
        {
            var pads = Gamepad.all;
            for (int i = 0; i < pads.Count; i++)
            {
                var pad = pads[i];
                if (!pad.leftShoulder.isPressed || !pad.rightShoulder.isPressed) continue;
                AssignDevice(picker, pad);
                break;
            }
        }
        return true;
    }

    static void BindDevice(ClientIdentifier id, InputDevice device)
    {
        var user = GameInput.GetClientInput(id).Cast<GameInput.LocalUser>();
        user.ReassignDevice(device);
        GameInput.assignedDevices[id] = device;
        GameInput.clientsAwaitingDeviceReplacement?.Remove(id);
        if (id.LocalID == 0) primaryPreference = device.TryCast<Gamepad>();
        else if (id.LocalID <= (ulong)GuestDevices.Count) GuestDevices[(int)id.LocalID - 1] = device;
        lostPads.Remove(id.LocalID);
    }

    static void AssignDevice(int number, InputDevice device)
    {
        picker = -1;
        var target = LocalSeat(number);
        if (target == null || !device.added || !device.enabled) return;
        var old = GameInput.GetClientDevice(target);
        ClientIdentifier other = null;
        for (int i = 1; i <= 4; i++)
        {
            var id = LocalSeat(i);
            if (id != null && id.LocalID != target.LocalID && GameInput.GetClientDevice(id)?.Pointer == device.Pointer)
                other = id;
        }
        if (other != null && (old == null || !old.added || !old.enabled))
        {
            Notice.Show("That device is in use. Choose an unused one or reconnect the old device.");
            return;
        }
        try
        {
            if (other != null) BindDevice(other, old);
            BindDevice(target, device);
            if (lostPads.Count == 0) orderedClaims = false;
            var label = device.TryCast<Keyboard>() != null ? "Keyboard + mouse" : device.displayName;
            Notice.Show(other == null ? $"P{number}: {label}" : $"Swapped P{number} and P{other.LocalID + 1}");
        }
        catch (Exception ex)
        {
            LogSource.LogError(ex);
            Notice.Show("Device change failed. Check the controller connection.");
            if (old != null && old.added) BindDevice(target, old);
            if (other != null) BindDevice(other, device);
        }
    }
}

using System;
using System.Collections.Generic;

namespace CouchOnline;

internal static class SeatCount
{
    internal static int Available(int connected, IEnumerable<int> reservations)
    {
        int remaining = 4 - connected;
        foreach (int count in reservations) remaining -= count;
        return Math.Max(0, remaining);
    }

    internal static bool CanJoin(int requested, int available) =>
        requested > 0 && requested <= available;
}

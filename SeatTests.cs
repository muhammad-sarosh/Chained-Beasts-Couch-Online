using System;
using CouchOnline;
var options = new[] {1, 2, 3, 4};
int checks = 0;
foreach (int host in options)
foreach (int party in options)
foreach (int next in options)
{
    var available = SeatCount.Available(host, Array.Empty<int>());
    if (SeatCount.CanJoin(party, available) != (host + party <= 4)) throw new Exception("Admission");
    if (host + party > 4) continue;
    var pending = SeatCount.Available(host, new[] {party});
    if (SeatCount.CanJoin(next, pending) != (host + party + next <= 4)) throw new Exception("Reservation");
    if (pending != SeatCount.Available(host + party, Array.Empty<int>())) throw new Exception("Commit");
    checks++;
}
Console.WriteLine($"64 scenarios checked, {checks} valid first arrivals");

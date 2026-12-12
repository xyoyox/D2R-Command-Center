using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace D2RLoader.App.Services;

/// <summary>
/// A best-effort reachability check for a realm's login host.
///
/// It exists for one reason: when a launch lands on "connecting" and then says
/// it cannot connect to the server, the log needs to distinguish "the loader
/// sent the client to the wrong place" from "this network cannot reach that
/// host". It is a plain DNS lookup followed by a TCP connect. Nothing is sent,
/// nothing is authenticated, no game process is touched.
///
/// Two lessons from 2.0.25 are baked in here, because 2.0.25's version was
/// actively misleading:
///
///   1. It dialled port 443 and gave the whole operation a 2.5 s budget. On a
///      PC with a slow resolver, DNS alone can eat that budget, so every realm
///      reported "did NOT answer" - including Americas, which demonstrably
///      worked. Resolution therefore gets its own, larger budget, and only the
///      connect afterwards is timed tightly.
///   2. It spoke as though a failed connect proved the realm was down. It does
///      not. A firewall can block this one socket while the game, which uses
///      its own stack and its own ports, connects fine. The wording now says
///      what was actually observed and explicitly refuses to draw that
///      conclusion.
///
/// The login service listens on 1119; 443 is tried as a fallback because the
/// same hosts also serve HTTPS. A host that answers on either is reachable.
/// </summary>
public static class RealmProbe
{
    /// <summary>
    /// The host each realm signs in to. Deliberately delegated to the same
    /// mapping the launcher uses, so a probe can never report on a different
    /// host from the one the client will actually dial.
    /// </summary>
    public static string HostFor(string? region, bool chinaClient = false) =>
        D2RLoader.Core.Compatibility.LaunchArguments.RegionToAddress(region, chinaClient);

    /// <summary>The Battle.net login port, with HTTPS as a fallback.</summary>
    private static readonly int[] Ports = { 1119, 443 };

    public sealed record Result(
        string Region,
        string Host,
        string? Address,
        bool Resolved,
        bool Reachable,
        int Port,
        int Milliseconds,
        string? Error);

    /// <summary>
    /// Resolve the realm's login host and try to open a TCP connection to it.
    /// Never throws: an unreachable host is a fact to report, not an exception
    /// to handle.
    /// </summary>
    public static Result Check(string? region, int resolveMs = 6000, int connectMs = 3000,
        bool chinaClient = false)
    {
        string normalised = string.IsNullOrWhiteSpace(region) ? "us" : region.Trim().ToLowerInvariant();
        string host = HostFor(normalised, chinaClient);
        var sw = Stopwatch.StartNew();

        // Resolution first, on its own budget. A slow resolver is the single
        // most common reason a reachable host looks unreachable, and folding
        // it into the connect timeout hides that.
        string? address = null;
        try
        {
            var resolve = Dns.GetHostAddressesAsync(host);
            if (!resolve.Wait(resolveMs))
                return new Result(normalised, host, null, false, false, 0,
                    (int)sw.ElapsedMilliseconds, $"name lookup did not finish within {resolveMs} ms");
            IPAddress? first = resolve.Result.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)
                               ?? resolve.Result.FirstOrDefault();
            address = first?.ToString();
        }
        catch (Exception ex)
        {
            Exception inner = ex is AggregateException agg && agg.InnerException is not null
                ? agg.InnerException
                : ex;
            return new Result(normalised, host, null, false, false, 0,
                (int)sw.ElapsedMilliseconds, "name lookup failed: " + inner.Message);
        }

        if (address is null)
            return new Result(normalised, host, null, false, false, 0,
                (int)sw.ElapsedMilliseconds, "name lookup returned no address");

        string? lastError = null;
        foreach (int port in Ports)
        {
            try
            {
                using var client = new TcpClient();
                var connect = client.ConnectAsync(host, port);
                if (!connect.Wait(connectMs))
                {
                    lastError = $"no answer on port {port} within {connectMs} ms";
                    continue;
                }
                if (client.Connected)
                    return new Result(normalised, host, address, true, true, port,
                        (int)sw.ElapsedMilliseconds, null);
                lastError = $"port {port} refused the connection";
            }
            catch (Exception ex)
            {
                Exception inner = ex is AggregateException agg && agg.InnerException is not null
                    ? agg.InnerException
                    : ex;
                lastError = $"port {port}: {inner.Message}";
            }
        }

        return new Result(normalised, host, address, true, false, 0,
            (int)sw.ElapsedMilliseconds, lastError);
    }

    /// <summary>
    /// One log line. It states the observation and, when the observation is
    /// negative, says plainly that this is not proof of anything, because the
    /// game does not use this socket and may well connect anyway.
    /// </summary>
    public static string Describe(Result r)
    {
        string label = r.Region.ToUpperInvariant();

        if (r.Reachable)
            return $"{label} login host {r.Host} ({r.Address}) answered on port {r.Port} " +
                   $"in {r.Milliseconds} ms.";

        if (!r.Resolved)
            return $"{label} login host {r.Host} could not be looked up ({r.Error}). " +
                   $"That usually means DNS is filtering the name, not that the realm is down; " +
                   $"the game may still connect, so treat this as a note, not a verdict.";

        return $"{label} login host {r.Host} ({r.Address}) did not answer this check ({r.Error}). " +
               $"This is a single TCP attempt from the loader and it is not proof that {label} is " +
               $"unreachable - a firewall can block this socket while the game, on its own ports, " +
               $"connects normally. If {label} will not load, the log lines above about the token " +
               $"and the registry are the ones that matter.";
    }
}

using System.Diagnostics;
using D2RLoader.App.Native;

namespace D2RLoader.App.Services;

/// <summary>
/// Presses the skip key at one client's own window while it is starting, so the
/// Blizzard logo videos and the first loading screens are passed without a human
/// sitting there.
///
/// How this differs from D2RML, which is the program people know for this:
///
///   * D2RML posts to <c>[CLASS:OsWindow]</c>, which is ambiguous once several
///     clients are open - it hits whichever window AutoIt resolves first. This
///     resolves the window from the pid that was just started, so a press can
///     only ever land in the client it belongs to.
///   * D2RML presses for a flat 15 seconds. This stops the moment the client
///     consumes its token, which is proof it is past the intro and into
///     Battle.net - usually after three to six presses. The time limit here is a
///     backstop for the case where the token never changes.
///   * Because it stops at sign-in, it never presses once the character screen is
///     up, so it cannot activate a focused control there.
///
/// It sends a keystroke and nothing else. No memory is read or written, no game
/// file is touched, no global input is synthesised, and no other window can
/// receive the message.
/// </summary>
public static class IntroSkipper
{
    /// <summary>How long to wait between presses. Fast enough to catch the first
    /// logo, slow enough that the client's own input handling is never flooded.</summary>
    private const int PressIntervalMs = 700;

    /// <summary>How often to look for the window before the client has created it.</summary>
    private const int FindIntervalMs = 250;

    /// <summary>
    /// Run the skip loop until the client signs in, exits, or the backstop time
    /// runs out. Never throws: a failure here must not fail a launch.
    /// </summary>
    /// <param name="pid">The client that was just started.</param>
    /// <param name="tokenFingerprintBefore">
    /// The token slot fingerprint captured before launch, or null for a password
    /// or Steam account. When it changes, the client has read the slot and is
    /// signing in, so pressing stops.
    /// </param>
    /// <param name="seconds">Backstop limit, in seconds.</param>
    /// <param name="key">"space" or "esc".</param>
    /// <param name="log">Where to report what happened.</param>
    /// <returns>The number of presses that were actually posted.</returns>
    public static async Task<int> RunAsync(int pid, string? tokenFingerprintBefore,
        int seconds, string key, Action<string>? log, CancellationToken ct = default)
    {
        int virtualKey = string.Equals(key, "esc", StringComparison.OrdinalIgnoreCase)
            ? NativeMethods.VK_ESCAPE
            : NativeMethods.VK_SPACE;
        string keyName = virtualKey == NativeMethods.VK_ESCAPE ? "ESC" : "Space";

        // Two separate budgets. Waiting for the client to create its window is
        // not the same as pressing at it: a cold start can take ten seconds
        // before the game window exists, and counting that against a 15 second
        // press budget left almost no time to actually press. So the window wait
        // is generous and the press budget only starts once the window is up.
        int pressLimitMs = Math.Clamp(seconds, 3, 60) * 1000;
        const int WindowWaitLimitMs = 90_000;

        var clock = Stopwatch.StartNew();
        int presses = 0;
        IntPtr target = IntPtr.Zero;
        long lastPress = -PressIntervalMs;
        long windowFoundAt = -1;

        try
        {
            while (true)
            {
                if (ct.IsCancellationRequested) break;

                // Gone before it ever showed a window: nothing to press at.
                if (!IsAlive(pid)) break;

                // Find the window. Once it is found the press budget starts.
                if (target == IntPtr.Zero || !NativeMethods.IsWindow(target))
                {
                    target = WindowFinder.FindGameWindow(pid);
                    if (target == IntPtr.Zero)
                    {
                        if (windowFoundAt < 0 && clock.ElapsedMilliseconds > WindowWaitLimitMs)
                            break;
                        await Task.Delay(FindIntervalMs, ct).ConfigureAwait(false);
                        continue;
                    }
                    if (windowFoundAt < 0)
                    {
                        windowFoundAt = clock.ElapsedMilliseconds;
                        log?.Invoke($"Intro skip: found the game window for pid {pid}; pressing {keyName}.");
                    }
                }

                long sinceWindow = clock.ElapsedMilliseconds - windowFoundAt;

                // Signed in. This is the stop condition that matters, but it is
                // only trusted once a couple of presses have landed and the
                // window has been up for a moment: Battle.net rewrites the token
                // slot during startup too, and stopping on that alone would quit
                // before the first logo had even been skipped.
                if (tokenFingerprintBefore is not null && presses >= 2 && sinceWindow >= 2500)
                {
                    string? now = TokenSlot.ReadFingerprint();
                    if (now is not null && !string.Equals(now, tokenFingerprintBefore, StringComparison.Ordinal))
                    {
                        log?.Invoke($"Intro skipped for pid {pid} after {presses} {keyName} press(es) - the client signed in.");
                        return presses;
                    }
                }

                if (sinceWindow >= pressLimitMs) break;

                if (clock.ElapsedMilliseconds - lastPress >= PressIntervalMs)
                {
                    // The key has to go through the real input queue, because the
                    // game reads DirectInput / Raw Input rather than window
                    // messages - PostMessage alone is simply ignored by D2R, which
                    // is why the first version of this did nothing. SendInput only
                    // reaches the intended program when that program owns the
                    // foreground, so the window is raised first and the press is
                    // skipped entirely if it did not take the foreground. That
                    // guard is what makes it impossible for a Space press to land
                    // in whatever else the user has open.
                    if (!NativeMethods.IsForegroundWindowOrChild(target))
                    {
                        WindowActivator.Activate(target);
                        await Task.Delay(60, ct).ConfigureAwait(false);
                        if (!NativeMethods.IsForegroundWindowOrChild(target)) continue;
                    }

                    // Both routes, because they cover different code in the game:
                    // SendInput is what DirectInput reads, and the posted message
                    // is what the intro video player's own message loop reads.
                    // Either one is enough to skip; together they cannot miss.
                    bool real = NativeMethods.SendKeyPress(virtualKey);
                    bool posted = NativeMethods.PostKeyPress(target, virtualKey);

                    if (real || posted)
                    {
                        presses++;
                        lastPress = clock.ElapsedMilliseconds;
                    }
                    else
                    {
                        // The handle went away mid-press; look for it again.
                        target = IntPtr.Zero;
                    }
                }

                await Task.Delay(80, ct).ConfigureAwait(false);
            }

            if (presses > 0)
                log?.Invoke($"Intro skip for pid {pid} stopped after {presses} {keyName} press(es) " +
                            $"(limit {pressLimitMs / 1000}s after the window appeared).");
            else
                log?.Invoke($"Intro skip for pid {pid} never found a window to press at.");
            return presses;
        }
        catch (OperationCanceledException)
        {
            return presses;
        }
        catch (Exception ex)
        {
            log?.Invoke("Intro skip: " + ex.Message);
            return presses;
        }
    }

    /// <summary>
    /// The window to press at. This is the same "largest visible window of that
    /// pid" rule the launcher uses to bring a new game forward, so the window it
    /// presses at and the window it raises are always the same one.
    /// </summary>
    private static IntPtr FindGameWindow(int pid) => WindowFinder.FindLargestVisibleWindow(pid);

    private static bool IsAlive(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch
        {
            return false;
        }
    }
}

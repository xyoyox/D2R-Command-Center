using System.Runtime.InteropServices;
using D2RLoader.App.Native;
using D2RLoader.Core.Models;
using D2RLoader.Core.Windows;

namespace D2RLoader.App.Services;

/// <summary>
/// Everything we do to a game window. All of it is the same set of actions a user
/// can perform with the mouse: move it, resize it, retitle it, minimise it.
/// We never move the mouse, never confine the cursor, never steal focus.
/// </summary>
public sealed class WindowService : IDisposable
{
    private readonly Dictionary<int, IntPtr> _windows = new();
    private readonly Dictionary<int, string> _titles = new();

    /// <summary>
    /// Geometry we have asked a window to take, and how many polls we have spent
    /// trying to make it stick. D2R builds its real window a few seconds after
    /// the process starts and then resets it to the resolution in its own
    /// settings, so a single SetWindowPos at launch is usually overwritten. That
    /// is why a remembered size used to come back clipped or the wrong size.
    /// </summary>
    private readonly Dictionary<int, PendingGeometry> _geometry = new();

    private sealed class PendingGeometry
    {
        public WindowGeometry Want = new();
        public int Attempts;
        public int Matched;
        public bool Reported;
    }

    /// <summary>
    /// The picture area each game is rendering into, learned from the window
    /// itself (and from D2R's own Settings.json when that is available). A
    /// window smaller than this is clipped, so this is the floor for every
    /// resize we do.
    /// </summary>
    private readonly Dictionary<int, PixelSize> _render = new();

    /// <summary>The resolution D2R says it renders at, read once at startup.</summary>
    public PixelSize RenderHint { get; set; } = PixelSize.None;

    /// <summary>How many first-run windows we have placed, used for the staircase.</summary>
    private int _defaultSlot;

    /// <summary>
    /// Raised once per window when a saved rectangle had to be enlarged because
    /// it was smaller than the game's picture. The UI logs it so the reason is
    /// visible instead of the window just mysteriously changing size.
    /// </summary>
    public event Action<int, string>? GeometryAdjusted;

    /// <summary>How many polls we spend re-applying a requested size.</summary>
    private const int GeometryAttempts = 20;

    /// <summary>How many consecutive matching polls before we stop re-applying.</summary>
    private const int GeometrySettle = 3;
    private NativeMethods.WinEventDelegate? _foregroundProc;
    private IntPtr _foregroundHook;

    public event Action<uint>? ForegroundPidChanged;

    /// <summary>Find the top-level, visible, titled window that belongs to a pid.</summary>
    public IntPtr FindMainWindow(int pid)
    {
        if (_windows.TryGetValue(pid, out var cached) && NativeMethods.IsWindow(cached))
            return cached;

        IntPtr best = IntPtr.Zero;
        long bestArea = 0;

        NativeMethods.EnumWindows((hWnd, _) =>
        {
            uint owner = NativeMethods.GetPid(hWnd);
            if (owner != (uint)pid) return true;
            if (!NativeMethods.IsWindowVisible(hWnd)) return true;
            if (NativeMethods.GetWindowTextLength(hWnd) == 0) return true;

            var r = NativeMethods.GetRect(hWnd);
            long area = (long)r.Width * r.Height;
            if (area > bestArea)
            {
                bestArea = area;
                best = hWnd;
            }
            return true;
        }, IntPtr.Zero);

        if (best != IntPtr.Zero) _windows[pid] = best;
        return best;
    }

    /// <summary>
    /// Find a game's main window even when it is not currently visible.
    ///
    /// <see cref="FindMainWindow"/> deliberately insists on a visible window,
    /// because a game that is still starting owns a small invisible stub and
    /// treating that as the game would place and retitle the wrong thing. That
    /// rule is right for launching and wrong for switching: a game the loader
    /// has just minimised, or one that D2R has hidden while it rebuilds its
    /// device, is still a window we can restore, and refusing to see it makes
    /// the switcher skip that account and wrap back to the one already in front.
    /// The symptom is a hotkey that looks like it works - it logs a switch every
    /// press - while never actually moving.
    ///
    /// So this asks the strict question first and only falls back to an
    /// unrestricted search when that finds nothing. Anything it finds is cached,
    /// which also repairs the handle for every later call.
    /// </summary>
    public IntPtr FindMainWindowIncludingHidden(int pid)
    {
        IntPtr strict = FindMainWindow(pid);
        if (strict != IntPtr.Zero) return strict;

        IntPtr best = IntPtr.Zero;
        long bestArea = 0;

        NativeMethods.EnumWindows((hWnd, _) =>
        {
            uint owner = NativeMethods.GetPid(hWnd);
            if (owner != (uint)pid) return true;
            if (NativeMethods.GetWindowTextLength(hWnd) == 0) return true;

            var r = NativeMethods.GetRect(hWnd);
            long area = (long)r.Width * r.Height;
            if (area > bestArea)
            {
                bestArea = area;
                best = hWnd;
            }
            return true;
        }, IntPtr.Zero);

        if (best != IntPtr.Zero) _windows[pid] = best;
        return best;
    }

    public void Forget(int pid)
    {
        _windows.Remove(pid);
        _titles.Remove(pid);
        _geometry.Remove(pid);
        _render.Remove(pid);
    }

    public bool ApplyGeometry(int pid, WindowGeometry geometry)
    {
        if (geometry.IsEmpty) return false;

        // Clamp against the monitor the rectangle was saved on, so a layout
        // spread over two screens is not pulled back onto the primary one.
        var (left, top, right, bottom) = NativeMethods.GetWorkAreaForPoint(geometry.X, geometry.Y);
        var screen = new ScreenRect(left, top, right - left, bottom - top);
        var safe = WindowLayout.Clamp(geometry, screen);

        // Remember what we asked for even if the window does not exist yet, so
        // the poll can apply it the moment D2R creates it.
        _geometry[pid] = new PendingGeometry { Want = safe.Clone() };

        IntPtr hwnd = FindMainWindow(pid);
        if (hwnd == IntPtr.Zero) return false;

        return ApplyNow(pid, hwnd);
    }

    /// <summary>
    /// Give a window that has no saved rectangle somewhere sane to live: exactly
    /// big enough to show the game's whole picture, stepped down and across so a
    /// fresh batch does not land in one identical pile. This is what a first-run
    /// account gets instead of D2R's own idea of a window size, which is the
    /// size that arrives clipped.
    /// </summary>
    public bool PlaceDefault(int pid)
    {
        IntPtr hwnd = FindMainWindow(pid);
        if (hwnd == IntPtr.Zero) return false;

        var (left, top, right, bottom) = NativeMethods.GetWorkArea(hwnd);
        var screen = new ScreenRect(left, top, right - left, bottom - top);
        var frame = FrameOf(hwnd);
        var render = RenderSizeFor(pid, hwnd);

        var want = WindowFit.DefaultFor(render, frame, screen, _defaultSlot++);
        _geometry[pid] = new PendingGeometry { Want = want.Clone() };
        return ApplyNow(pid, hwnd);
    }

    /// <summary>
    /// The title bar and borders of a window, measured rather than assumed: the
    /// theme, the DPI and the window style all change it.
    /// </summary>
    private static FrameInsets FrameOf(IntPtr hwnd)
    {
        var outer = NativeMethods.GetRect(hwnd);
        var (clientWidth, clientHeight) = NativeMethods.GetClientSize(hwnd);
        if (outer.Width <= 0 || outer.Height <= 0 || clientWidth <= 0 || clientHeight <= 0)
            return FrameInsets.None;

        int horizontal = Math.Max(0, outer.Width - clientWidth);
        int vertical = Math.Max(0, outer.Height - clientHeight);
        int side = horizontal / 2;
        return new FrameInsets(side, vertical, horizontal - side, 0);
    }

    /// <summary>
    /// How big the game's picture is. D2R creates its window at the resolution in
    /// its own settings, so the largest client area we have ever seen for this
    /// pid is the render surface. D2R's Settings.json is used as a second opinion
    /// because it is readable before the window exists, and because a window that
    /// is already clipped would otherwise report the clipped size as the truth.
    /// </summary>
    private PixelSize RenderSizeFor(int pid, IntPtr hwnd)
    {
        // The game's own Settings.json is the authority. When we know the
        // resolution it renders at, nothing about the window can change it -
        // not the size we set, not a stale measurement. Taking a maximum here
        // would let the size we just applied be read back as a bigger picture
        // on the next pass, so the window would grow a little on every launch
        // and never settle. That is exactly the "1920x1080, then 1970x1080"
        // double-adjust that showed up in the log.
        if (!RenderHint.IsEmpty)
        {
            _render[pid] = RenderHint;
            return RenderHint;
        }

        // No Settings.json to read, so fall back to the window. Only the first
        // size ever seen for this process counts, because that is D2R's own
        // window before we touched it. Later observations would be our own
        // resizes talking back to us.
        if (!_render.TryGetValue(pid, out var known))
        {
            var (clientWidth, clientHeight) = NativeMethods.GetClientSize(hwnd);
            known = new PixelSize(Math.Max(0, clientWidth), Math.Max(0, clientHeight));
            _render[pid] = known;
        }

        return known;
    }

    /// <summary>
    /// Work out the rectangle a window should really have, then set it. The saved
    /// rectangle is honoured down to the size of the game's picture and no
    /// further, because anything smaller cuts the picture off.
    /// </summary>
    private bool ApplyNow(int pid, IntPtr hwnd)
    {
        if (!_geometry.TryGetValue(pid, out var pending)) return false;

        var (left, top, right, bottom) = NativeMethods.GetWorkArea(hwnd);
        var screen = new ScreenRect(left, top, right - left, bottom - top);

        var frame = FrameOf(hwnd);
        var render = RenderSizeFor(pid, hwnd);

        var fit = WindowFit.FitToRenderSurface(pending.Want, render, frame);
        var target = WindowLayout.Clamp(fit.Geometry, screen);
        pending.Want = target.Clone();

        if (!pending.Reported)
        {
            // Two very different outcomes are worth one log line each: we had to
            // grow the window, or we could not, because the screen itself is
            // smaller than the picture the game is drawing.
            var fitted = WindowFit.ClientSize(target, frame);
            string? note = null;
            if (!render.IsEmpty && (fitted.Width < render.Width || fitted.Height < render.Height))
                note = $"the screen is smaller than the game's {render} render surface, so this " +
                       "window cannot show the whole picture. Lower the resolution in the game's " +
                       "own Options -> Video and launch again.";
            else if (fit.Enlarged)
                note = fit.Reason;

            if (note is not null)
            {
                pending.Reported = true;
                try { GeometryAdjusted?.Invoke(pid, note); } catch { }
            }
        }

        return NativeMethods.SetWindowPos(hwnd, IntPtr.Zero,
            target.X, target.Y, target.Width, target.Height,
            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE |
            NativeMethods.SWP_ASYNCWINDOWPOS);
    }

    /// <summary>
    /// Put a requested size back if D2R has since changed it. Runs from the
    /// monitor poll and gives up after <see cref="GeometryAttempts"/> tries, or
    /// once the window has matched for <see cref="GeometrySettle"/> polls in a
    /// row, so it never fights a user who drags the window afterwards.
    /// </summary>
    public void ReassertGeometry(int pid)
    {
        if (!_geometry.TryGetValue(pid, out var pending)) return;

        IntPtr hwnd = FindMainWindow(pid);
        if (hwnd == IntPtr.Zero) return;
        if (NativeMethods.IsIconic(hwnd)) return;

        var r = NativeMethods.GetRect(hwnd);
        var want = pending.Want;
        bool matches = Math.Abs(r.Left - want.X) <= 2 && Math.Abs(r.Top - want.Y) <= 2 &&
                       Math.Abs(r.Width - want.Width) <= 2 && Math.Abs(r.Height - want.Height) <= 2;

        if (matches)
        {
            if (++pending.Matched >= GeometrySettle) _geometry.Remove(pid);
            return;
        }

        pending.Matched = 0;
        if (++pending.Attempts > GeometryAttempts) { _geometry.Remove(pid); return; }

        // Recompute rather than replaying the stored rectangle: the render size
        // is often only learned once the window exists, and D2R may still be
        // settling into its own resolution on the first few polls.
        ApplyNow(pid, hwnd);
    }

    public void ReassertAllGeometry()
    {
        if (_geometry.Count == 0) return;
        foreach (int pid in _geometry.Keys.ToList())
            ReassertGeometry(pid);
    }

    /// <summary>Stop re-applying a size, e.g. after the user captured a new one.</summary>
    public void ForgetGeometry(int pid) => _geometry.Remove(pid);

    public bool ApplyTitle(int pid, string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return false;

        // Remember the title before touching the window. D2R creates its main
        // window a few seconds after the process starts, so the first attempt
        // almost always finds no window yet. Storing it here lets ReassertAll
        // apply it as soon as the window exists, instead of losing it forever.
        _titles[pid] = title;

        IntPtr hwnd = FindMainWindow(pid);
        if (hwnd == IntPtr.Zero) return false;
        return NativeMethods.SetWindowText(hwnd, title);
    }

    /// <summary>
    /// Whether a custom title is already remembered for this process. The
    /// monitor uses it to notice a game that was already running when the
    /// loader started - the title cache is in memory only, so after a restart
    /// nothing was remembered and those windows kept the game's own title.
    /// </summary>
    public bool HasTitle(int pid)
    {
        return _titles.ContainsKey(pid);
    }

    /// <summary>Re-assert the custom title. D2R rewrites its own title on scene
    /// changes, so the monitor calls this on a slow tick.</summary>
    public void ReassertTitle(int pid)
    {
        if (!_titles.TryGetValue(pid, out string? title)) return;
        IntPtr hwnd = FindMainWindow(pid);
        if (hwnd == IntPtr.Zero) return;
        string current = NativeMethods.GetTitle(hwnd);
        if (!string.Equals(current, title, StringComparison.Ordinal))
            NativeMethods.SetWindowText(hwnd, title);
    }

    /// <summary>
    /// Re-apply every remembered title. Called from the monitor's poll so a
    /// title that D2R overwrote (it resets to "Diablo II: Resurrected" on scene
    /// changes and after loading) comes back within a couple of seconds.
    /// </summary>
    public void ReassertAll()
    {
        if (_titles.Count == 0) return;
        foreach (int pid in _titles.Keys.ToList())
            ReassertTitle(pid);
    }

    public bool Minimize(int pid)
    {
        IntPtr hwnd = FindMainWindow(pid);
        if (hwnd == IntPtr.Zero) return false;
        return NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOWMINIMIZED);
    }

    public bool Restore(int pid)
    {
        IntPtr hwnd = FindMainWindow(pid);
        if (hwnd == IntPtr.Zero) return false;
        NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
        return true;
    }

    public bool IsMinimized(int pid)
    {
        IntPtr hwnd = FindMainWindow(pid);
        return hwnd != IntPtr.Zero && NativeMethods.IsIconic(hwnd);
    }

    public bool IsVisible(int pid)
    {
        IntPtr hwnd = FindMainWindow(pid);
        return hwnd != IntPtr.Zero && NativeMethods.IsWindowVisible(hwnd);
    }

    /// <summary>Bring a window to the front. Deliberately does NOT move the mouse
    /// and does NOT confine the cursor.</summary>
    public bool BringToFront(int pid)
    {
        IntPtr hwnd = FindMainWindow(pid);
        if (hwnd == IntPtr.Zero) return false;
        if (NativeMethods.IsIconic(hwnd)) NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
        return NativeMethods.SetForegroundWindow(hwnd);
    }

    public WindowGeometry Capture(int pid)
    {
        // The user is telling us "this is the layout I want", so stop trying to
        // put back whatever we asked for at launch.
        _geometry.Remove(pid);

        IntPtr hwnd = FindMainWindow(pid);
        if (hwnd == IntPtr.Zero) return new WindowGeometry();
        var r = NativeMethods.GetRect(hwnd);
        return new WindowGeometry { X = r.Left, Y = r.Top, Width = r.Width, Height = r.Height };
    }

    /// <summary>Arrange a set of windows in a staircase. Sizes are preserved.</summary>
    public void Cascade(IEnumerable<int> pids, int offsetX, int offsetY, int wrapAfter)
    {
        var sizes = new List<WindowGeometry>();
        var handles = new List<IntPtr>();
        foreach (int pid in pids)
        {
            IntPtr hwnd = FindMainWindow(pid);
            if (hwnd == IntPtr.Zero) continue;
            var r = NativeMethods.GetRect(hwnd);
            sizes.Add(new WindowGeometry(0, 0, r.Width, r.Height));
            handles.Add(hwnd);
        }
        if (handles.Count == 0) return;

        var (left, top, right, bottom) = NativeMethods.GetPrimaryWorkArea();
        var screen = new ScreenRect(left, top, right, bottom);
        var positions = WindowLayout.Cascade(sizes, screen, offsetX, offsetY, wrapAfter);

        for (int i = 0; i < handles.Count; i++)
        {
            var p = positions[i];
            // The staircase wins over any remembered size still being re-applied.
            NativeMethods.SetWindowPos(handles[i], IntPtr.Zero, p.X, p.Y, p.Width, p.Height,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE |
                NativeMethods.SWP_ASYNCWINDOWPOS);
        }
        _geometry.Clear();
    }

    public void StartForegroundWatch()
    {
        if (_foregroundHook != IntPtr.Zero) return;
        _foregroundProc = (_, eventType, hwnd, _, _, _, _) =>
        {
            if (eventType != NativeMethods.EVENT_SYSTEM_FOREGROUND) return;
            if (hwnd == IntPtr.Zero) return;
            uint pid = NativeMethods.GetPid(hwnd);
            if (pid != 0) ForegroundPidChanged?.Invoke(pid);
        };
        _foregroundHook = NativeMethods.SetWinEventHook(
            NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero, _foregroundProc, 0, 0,
            NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);
    }

    public void Dispose()
    {
        if (_foregroundHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_foregroundHook);
            _foregroundHook = IntPtr.Zero;
        }
        _foregroundProc = null;
    }
}

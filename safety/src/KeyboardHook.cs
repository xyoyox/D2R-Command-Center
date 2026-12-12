using System.Runtime.InteropServices;

namespace D2RLoader.App.Native;

/// <summary>
/// Watches every key press on the machine so a single key can act as a hotkey.
///
/// This exists because <c>RegisterHotKey</c> cannot do the job. A hotkey with no
/// modifier is global in the strongest sense: Windows routes that key to the
/// registering program and to nobody else, so a bare <c>Numpad 1</c> would make
/// the number 1 unusable everywhere, including inside the game. That is not
/// acceptable for a loader that is supposed to stay out of the way.
///
/// A WH_KEYBOARD_LL hook sees each press before the focused program does, so the
/// owner can look at what is in front and decide press by press. The handler is
/// asked "do you want this key?" and answers yes only when it is really going to
/// act; every other press, which is nearly all of them, is passed straight
/// through untouched and arrives at the game exactly as it would have anyway.
///
/// Two details matter for correctness:
///  * Keys injected by software (SendInput and friends) are ignored, so the hook
///    can never react to something it or another program synthesised.
///  * Auto-repeat is filtered here. Holding a swap key must step one window, not
///    thirty a second, and the hook sees every repeat.
///
/// Nothing here reads or writes game memory and nothing is injected into the
/// game. At most one key press is swallowed, which is the same thing any
/// ordinary Windows hotkey does.
///
/// <para>
/// 2.0.81: the hook now lives on its own thread.
///
/// Windows delivers a low-level hook on the thread that installed it, and it
/// silently removes the hook if that thread does not pump messages within
/// <c>LowLevelHooksTimeout</c> (300 ms by default). There is no error and no
/// notification - the hook simply stops firing. Installing on the UI thread made
/// that a matter of routine: starting a game, writing Settings.json and the
/// native RivaTuner calls all block that thread for longer than 300 ms, so the
/// single-key switcher would die partway through a session and "work when it
/// works". A dedicated thread that does nothing but pump messages cannot be
/// starved by anything the rest of the program does.
/// </para>
///
/// <para>
/// It also means <see cref="Install"/> can honestly reinstall. The old version
/// returned early whenever it held a non-zero handle, so once Windows had
/// dropped the hook the stale handle stayed and re-saving Configuration never
/// brought it back - which is why the workaround was to poke at the window until
/// it started responding again.
/// </para>
/// </summary>
internal sealed class KeyboardHook : IDisposable
{
    private readonly NativeMethods.LowLevelKeyboardProc _proc;
    private readonly NativeMethods.LowLevelMouseProc _mouseProc;
    private readonly HashSet<uint> _held = new();

    /// <summary>Guards the fields below, which two threads read and write.</summary>
    private readonly object _gate = new();

    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hook;
    private IntPtr _mouseHook;
    private bool _installed;
    private bool _disposed;

    /// <summary>Set by the hook thread once it has tried to install, so the
    /// caller does not have to guess whether it worked.</summary>
    private readonly ManualResetEventSlim _ready = new(false);

    /// <summary>
    /// Called for the first press of a key that is not auto-repeat and was not
    /// injected. Return true to swallow the key, false to let it through.
    ///
    /// This runs on the hook thread, inside a Windows callback that has a
    /// deadline, so it must be quick. Anything slow, such as raising a window,
    /// belongs on the message queue instead.
    /// </summary>
    public Func<uint, bool>? OnKeyDown { get; set; }

    /// <summary>
    /// Called on the hook thread whenever a mouse button goes down, anywhere.
    ///
    /// It exists so the loader can notice that the user clicked, because clicking
    /// in D2R's game world closes the chat line and the loader otherwise had no
    /// way of knowing that. Nothing is swallowed - the click reaches whatever is
    /// under the pointer exactly as it always would.
    /// </summary>
    public Action? OnMouseButton { get; set; }

    public KeyboardHook()
    {
        // The delegate has to be kept alive in a field. If it is only a local,
        // the garbage collector may collect the thunk while Windows still holds
        // the pointer, and the next key press crashes the process.
        _proc = Callback;
        _mouseProc = MouseCallback;
    }

    /// <summary>
    /// True only while a hook is installed on a thread that is still alive.
    /// A handle Windows has thrown away, or a thread that has exited, both mean
    /// "not installed" - reporting the stale handle as success is what made the
    /// old version unable to recover.
    /// </summary>
    public bool IsInstalled
    {
        get
        {
            lock (_gate)
                return _installed && _hook != IntPtr.Zero && _thread is { IsAlive: true };
        }
    }

    /// <summary>
    /// Install the hook on its own thread. Safe to call more than once: an
    /// existing, healthy hook is left alone, and a stale one is torn down and
    /// replaced rather than mistaken for a working one. Returns false when
    /// Windows refuses, which is rare and is reported by the caller rather than
    /// thrown.
    /// </summary>
    public bool Install()
    {
        if (_disposed) return false;
        if (IsInstalled) return true;

        // Whatever is left over from a previous attempt - a dead thread, or a
        // handle Windows dropped - has to go before a new one can be trusted.
        Uninstall();

        _ready.Reset();

        var thread = new Thread(HookThread)
        {
            IsBackground = true,
            Name = "D2RLoader.KeyboardHook",
        };

        lock (_gate) _thread = thread;

        try
        {
            thread.Start();
        }
        catch
        {
            lock (_gate) _thread = null;
            return false;
        }

        // The hook thread sets _ready as soon as SetWindowsHookEx has returned,
        // so this wait is bounded by a single API call, not by the message loop.
        if (!_ready.Wait(TimeSpan.FromSeconds(3)))
            return false;

        return IsInstalled;
    }

    /// <summary>
    /// The hook thread. Installs the hook, reports the result, then pumps
    /// messages until it is told to stop. Nothing else ever runs here, which is
    /// the entire point: no amount of work on the UI thread can delay this loop
    /// and cause Windows to drop the hook.
    /// </summary>
    private void HookThread()
    {
        try
        {
            lock (_gate) _threadId = NativeMethods.GetCurrentThreadId();

            IntPtr hook;
            try
            {
                // A thread id of 0 with WH_KEYBOARD_LL means "every thread on
                // the desktop". The module handle is this executable, which is
                // what Windows wants for a hook whose procedure lives in
                // managed code.
                hook = NativeMethods.SetWindowsHookEx(
                    NativeMethods.WH_KEYBOARD_LL,
                    _proc,
                    NativeMethods.GetModuleHandle(null),
                    0);
            }
            catch
            {
                hook = IntPtr.Zero;
            }

            // The mouse hook rides along on the same thread. It is only an
            // observer, so a failure here is not worth reporting: the single-key
            // bindings still work, they just cannot learn that a click closed
            // the game's chat line.
            IntPtr mouseHook;
            try
            {
                mouseHook = NativeMethods.SetWindowsHookEx(
                    NativeMethods.WH_MOUSE_LL,
                    _mouseProc,
                    NativeMethods.GetModuleHandle(null),
                    0);
            }
            catch
            {
                mouseHook = IntPtr.Zero;
            }

            lock (_gate)
            {
                _hook = hook;
                _mouseHook = mouseHook;
                _installed = hook != IntPtr.Zero;
            }

            _ready.Set();

            if (hook == IntPtr.Zero) return;

            // The message loop. GetMessage blocks until a message arrives and
            // returns 0 for WM_QUIT, which is how Uninstall stops this thread.
            while (NativeMethods.GetMessage(out NativeMethods.MSG msg, IntPtr.Zero, 0, 0) > 0)
            {
                NativeMethods.TranslateMessage(ref msg);
                NativeMethods.DispatchMessage(ref msg);
            }
        }
        catch
        {
            // Never let the hook thread take the process down. If anything here
            // fails the hook is simply not installed, and the caller is told so
            // through IsInstalled.
            _ready.Set();
        }
        finally
        {
            lock (_gate)
            {
                if (_hook != IntPtr.Zero)
                {
                    try { NativeMethods.UnhookWindowsHookEx(_hook); } catch { }
                    _hook = IntPtr.Zero;
                }
                if (_mouseHook != IntPtr.Zero)
                {
                    try { NativeMethods.UnhookWindowsHookEx(_mouseHook); } catch { }
                    _mouseHook = IntPtr.Zero;
                }
                _installed = false;
                _threadId = 0;
            }

            _held.Clear();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        Uninstall();
        OnKeyDown = null;
        OnMouseButton = null;
        _ready.Dispose();
    }

    /// <summary>
    /// Remove the hook but keep the object usable, so switching every single-key
    /// binding back to Off and then on again does not leave a dead hook behind.
    /// </summary>
    public void Uninstall()
    {
        uint tid;
        Thread? thread;
        lock (_gate)
        {
            tid = _threadId;
            thread = _thread;
        }

        // WM_QUIT is the documented way to end another thread's message loop.
        // PostThreadMessage is used rather than a window message because the
        // hook thread has no window.
        if (tid != 0)
        {
            try { NativeMethods.PostThreadMessage(tid, NativeMethods.WM_QUIT, IntPtr.Zero, IntPtr.Zero); }
            catch { }
        }

        if (thread is not null && thread.IsAlive && thread != Thread.CurrentThread)
        {
            try { thread.Join(1500); } catch { }
        }

        lock (_gate)
        {
            if (_hook != IntPtr.Zero)
            {
                try { NativeMethods.UnhookWindowsHookEx(_hook); } catch { }
                _hook = IntPtr.Zero;
            }
            _installed = false;
            _threadId = 0;
            _thread = null;
        }

        _held.Clear();
    }

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        // A negative code means Windows is telling us to skip this one.
        if (nCode >= 0)
        {
            try
            {
                int message = wParam.ToInt32();
                var info = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);

                // WM_KEYDOWN and WM_KEYUP are declared as uint because the
                // key-posting helper uses them that way, so compare as uint.
                uint code = (uint)message;

                if (code is NativeMethods.WM_KEYDOWN or NativeMethods.WM_SYSKEYDOWN)
                {
                    // Add returns false when the key is already down, which is
                    // exactly the auto-repeat case. Holding a key therefore
                    // produces one action, not a stream of them.
                    bool firstPress = _held.Add(info.vkCode);

                    bool injected = (info.flags & NativeMethods.LLKHF_INJECTED) != 0;
                    var handler = OnKeyDown;

                    if (firstPress && !injected && handler is not null && handler(info.vkCode))
                        return 1;
                }
                else if (code is NativeMethods.WM_KEYUP or NativeMethods.WM_SYSKEYUP)
                {
                    _held.Remove(info.vkCode);
                }
            }
            catch
            {
                // A hook that throws would be removed by Windows and the whole
                // desktop would start behaving oddly. Swallow and carry on: the
                // key simply passes through.
            }
        }

        IntPtr hook;
        lock (_gate) hook = _hook;
        return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);
    }

    /// <summary>
    /// The mouse hook procedure. Observes button-downs and never swallows one.
    ///
    /// It runs on the hook thread inside a Windows callback, so it does nothing
    /// but hand the event to the owner and pass the message on.
    /// </summary>
    private IntPtr MouseCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            try
            {
                int message = wParam.ToInt32();
                if (message is NativeMethods.WM_LBUTTONDOWN
                             or NativeMethods.WM_RBUTTONDOWN
                             or NativeMethods.WM_MBUTTONDOWN)
                {
                    OnMouseButton?.Invoke();
                }
            }
            catch
            {
                // Never let an observer take the process down.
            }
        }

        IntPtr hook;
        lock (_gate) hook = _mouseHook;
        return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);
    }
}

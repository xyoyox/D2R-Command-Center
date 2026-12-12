using System.Runtime.InteropServices;

namespace D2RLoader.App.Native;

/// <summary>
/// Raw Win32 / NT interop. Nothing in here modifies a game executable, injects a
/// DLL, or patches memory. Every call is something a user could do by hand with
/// built-in Windows tools.
/// </summary>
internal static class NativeMethods
{
    // ---------------------------------------------------------------- windows
    public const int SW_HIDE = 0;
    public const int SW_SHOWNORMAL = 1;
    public const int SW_SHOWMINIMIZED = 2;
    public const int SW_SHOWMAXIMIZED = 3;
    public const int SW_RESTORE = 9;

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;
    public const uint SWP_ASYNCWINDOWPOS = 0x4000;

    public const int GWL_STYLE = -16;
    public const int WS_MINIMIZEBOX = 0x00020000;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool SetWindowText(IntPtr hWnd, string lpString);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    public static extern IntPtr GetParent(IntPtr hWnd);

    // ------------------------------------------------- bringing a game forward
    //
    // Windows only lets the process that owns the foreground window, or one that
    // received the last input event, change the foreground window. A click in the
    // Switchboard is neither, so SetForegroundWindow on its own is silently
    // ignored and the game stays behind. Attaching our input queue to the current
    // foreground thread's queue makes Windows treat us as that thread for the
    // duration of the call, which is the documented way around the restriction.
    // Nothing is injected and no keystrokes are synthesised.

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetFocus(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    // ---------------------------------------------------------------- monitors
    public const uint MONITOR_DEFAULTTONULL = 0;
    public const uint MONITOR_DEFAULTTOPRIMARY = 1;
    public const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    /// <summary>
    /// Work area of the monitor that contains a point. Used when restoring a
    /// saved window rectangle: a layout built across two monitors must be
    /// clamped against the monitor it was saved on, not the primary one, or
    /// every second-monitor window gets dragged back onto the first screen.
    /// </summary>
    public static (int Left, int Top, int Right, int Bottom) GetWorkAreaForPoint(int x, int y)
    {
        var pt = new POINT { X = x, Y = y };
        IntPtr mon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi))
            return (mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom);
        return GetPrimaryWorkArea();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    // ---------------------------------------------------------------- win events
    public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    public const uint EVENT_OBJECT_DESTROY = 0x8001;
    public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    [DllImport("user32.dll")]
    public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    // ---------------------------------------------------------------- processes
    public const uint PROCESS_TERMINATE = 0x0001;
    public const uint PROCESS_DUP_HANDLE = 0x0040;
    public const uint PROCESS_SET_QUOTA = 0x0100;
    public const uint PROCESS_SET_INFORMATION = 0x0200;
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    public const uint PROCESS_SUSPEND_RESUME = 0x0800;

    public const uint IDLE_PRIORITY_CLASS = 0x00000040;
    public const uint BELOW_NORMAL_PRIORITY_CLASS = 0x00004000;
    public const uint NORMAL_PRIORITY_CLASS = 0x00000020;

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CloseHandle(IntPtr hObject);

    // ------------------------------------------------------- token elevation
    //
    // Used for one diagnostic: a low-level keyboard hook installed by an ordinary
    // program cannot see keystrokes destined for a window owned by an elevated
    // one. Windows enforces that (UIPI) and gives no error, so the hook simply
    // never fires and every hotkey appears dead - but only while the game has
    // focus, which reads exactly like "it works after I click another window".
    //
    // Knowing which side of that line a game is on is the difference between a
    // bug report nobody can act on and one sentence of advice.
    public const uint PROCESS_QUERY_INFORMATION = 0x0400;
    public const uint TOKEN_QUERY = 0x0008;
    public const int TokenElevation = 20;

    [StructLayout(LayoutKind.Sequential)]
    public struct TOKEN_ELEVATION
    {
        public int TokenIsElevated;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    public static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    public static extern bool GetTokenInformation(IntPtr TokenHandle, int TokenInformationClass,
        out TOKEN_ELEVATION TokenInformation, int TokenInformationLength, out int ReturnLength);


    [DllImport("kernel32.dll")]
    public static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool SetPriorityClass(IntPtr hProcess, uint dwPriorityClass);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern uint GetPriorityClass(IntPtr hProcess);

    // ---------------------------------------------------------------- power throttling
    public const int ProcessPowerThrottling = 4;
    public const uint PROCESS_POWER_THROTTLING_CURRENT_VERSION = 1;
    public const uint PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 0x1;
    public const uint PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION = 0x4;

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESS_POWER_THROTTLING_STATE
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool SetProcessInformation(IntPtr hProcess, int ProcessInformationClass,
        ref PROCESS_POWER_THROTTLING_STATE ProcessInformation, uint ProcessInformationSize);

    // ---------------------------------------------------------------- handle duplication
    public const uint DUPLICATE_CLOSE_SOURCE = 0x0001;
    public const uint DUPLICATE_SAME_ACCESS = 0x0002;

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool DuplicateHandle(IntPtr hSourceProcessHandle, IntPtr hSourceHandle,
        IntPtr hTargetProcessHandle, out IntPtr lpTargetHandle, uint dwDesiredAccess,
        bool bInheritHandle, uint dwOptions);

    // ---------------------------------------------------------------- ntdll
    public const int SystemExtendedHandleInformation = 64;
    public const int ObjectNameInformation = 1;
    public const int ObjectTypeInformation = 2;

    [StructLayout(LayoutKind.Sequential)]
    public struct UNICODE_STRING
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX
    {
        public IntPtr Object;
        public IntPtr UniqueProcessId;
        public IntPtr HandleValue;
        public uint GrantedAccess;
        public ushort CreatorBackTraceIndex;
        public ushort ObjectTypeIndex;
        public uint HandleAttributes;
        public uint Reserved;
    }

    [DllImport("ntdll.dll")]
    public static extern int NtQuerySystemInformation(int SystemInformationClass,
        IntPtr SystemInformation, int SystemInformationLength, out int ReturnLength);

    [DllImport("ntdll.dll")]
    public static extern int NtQueryObject(IntPtr Handle, int ObjectInformationClass,
        IntPtr ObjectInformation, int ObjectInformationLength, out int ReturnLength);

    [DllImport("ntdll.dll")]
    public static extern int NtDuplicateObject(IntPtr SourceProcessHandle, IntPtr SourceHandle,
        IntPtr TargetProcessHandle, out IntPtr TargetHandle, uint DesiredAccess,
        uint HandleAttributes, uint Options);

    // ---------------------------------------------------------------- events (for type-index probe)
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr CreateEvent(IntPtr lpEventAttributes, bool bManualReset,
        bool bInitialState, string lpName);

    // ---------------------------------------------------------------- shell
    public const uint SEE_MASK_NOCLOSEPROCESS = 0x00000040;
    public const int SW_SHOW = 5;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SHELLEXECUTEINFO
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpVerb;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpFile;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpParameters;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr hProcess;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO lpExecInfo);

    // ---------------------------------------------------------------- helpers
    public static (int Left, int Top, int Width, int Height) GetRect(IntPtr hWnd)
    {
        if (!GetWindowRect(hWnd, out var r)) return (0, 0, 0, 0);
        return (r.Left, r.Top, r.Width, r.Height);
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    /// <summary>
    /// The picture area inside a window, i.e. what the game actually draws into.
    /// The difference between this and <see cref="GetRect"/> is the title bar and
    /// the borders, and it is the number that decides whether D2R's render
    /// surface is being clipped.
    /// </summary>
    public static (int Width, int Height) GetClientSize(IntPtr hWnd)
    {
        if (!GetClientRect(hWnd, out var r)) return (0, 0);
        return (r.Width, r.Height);
    }

    public static string GetTitle(IntPtr hWnd)
    {
        int len = GetWindowTextLength(hWnd);
        if (len <= 0) return string.Empty;
        var sb = new System.Text.StringBuilder(len + 2);
        GetWindowText(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public static uint GetPid(IntPtr hWnd)
    {
        GetWindowThreadProcessId(hWnd, out uint pid);
        return pid;
    }

    public static (int Left, int Top, int Right, int Bottom) GetWorkArea(IntPtr hWnd)
    {
        IntPtr mon = MonitorFromWindow(hWnd, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi))
            return (mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom);
        return (0, 0, 1920, 1080);
    }

    public static (int Left, int Top, int Right, int Bottom) GetPrimaryWorkArea()
    {
        IntPtr mon = MonitorFromWindow(IntPtr.Zero, MONITOR_DEFAULTTOPRIMARY);        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi))
            return (mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom);
        return (0, 0, 1920, 1080);
    }

    // ------------------------------------------------------------ readiness
    //
    // Nothing here talks to the game. SendMessageTimeout sends WM_NULL, which
    // every window in existence ignores; it is only used to ask "is this
    // window's message loop answering yet". That is the same question Windows
    // asks when it greys a window out and puts "(Not Responding)" in its title.

    public const uint WM_NULL = 0x0000;
    public const uint SMTO_ABORTIFHUNG = 0x0002;
    public const uint SMTO_BLOCK = 0x0001;

    // ------------------------------------------------------------- intro skip
    //
    // The intro skip posts a key to one specific game window. PostMessage puts
    // the message in that window's queue and returns; it never moves focus, never
    // touches another process's input state, and cannot reach any window other
    // than the handle it is given. This is the same mechanism D2RML uses, done
    // per-process instead of by window class so six clients cannot cross-talk.

    public const uint WM_KEYDOWN = 0x0100;
    public const uint WM_KEYUP = 0x0101;
    public const uint WM_CHAR = 0x0102;
    public const int VK_SPACE = 0x20;
    public const int VK_ESCAPE = 0x1B;

    /// <summary>Bit 30 of lParam: the key was already down before this message.</summary>
    public const int KEY_PREVIOUSLY_DOWN = 0x40000000;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// Post one full key press (down then up) to a single window. Returns true
    /// only when Windows accepted both messages, so a caller can tell "posted"
    /// from "the window is gone".
    /// </summary>
    // ------------------------------------------------------- synthetic keys
    //
    // D2R reads input through DirectInput / Raw Input, not through window
    // messages, so PostMessage(WM_KEYDOWN) is silently ignored by the game - the
    // window procedure never sees it because the game never pumps those messages
    // for gameplay. SendInput puts the key into the same system input queue a
    // physical keyboard writes to, which is what DirectInput and Raw Input both
    // read. It is the identical code path a real key press takes.
    //
    // This is only ever called when the target game window is already the
    // foreground window (checked by the caller), so the key cannot land in any
    // other program.

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    public const uint INPUT_KEYBOARD = 1;
    public const uint KEYEVENTF_KEYUP = 0x0002;
    public const uint KEYEVENTF_SCANCODE = 0x0008;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    /// <summary>
    /// Press and release one key through the real input queue. Returns true only
    /// when Windows accepted both events.
    /// </summary>
    public static bool SendKeyPress(int virtualKey)
    {
        var inputs = new INPUT[2];

        inputs[0].type = INPUT_KEYBOARD;
        inputs[0].U.ki = new KEYBDINPUT
        {
            wVk = (ushort)virtualKey,
            wScan = 0,
            dwFlags = 0,
            time = 0,
            dwExtraInfo = IntPtr.Zero
        };

        inputs[1].type = INPUT_KEYBOARD;
        inputs[1].U.ki = new KEYBDINPUT
        {
            wVk = (ushort)virtualKey,
            wScan = 0,
            dwFlags = KEYEVENTF_KEYUP,
            time = 0,
            dwExtraInfo = IntPtr.Zero
        };

        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        return sent == inputs.Length;
    }

    /// <summary>
    /// True when the given window, or one of its children, currently holds the
    /// foreground. Used as a guard so a synthetic key can only ever be delivered
    /// to the game that was just launched.
    /// </summary>
    public static bool IsForegroundWindowOrChild(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return false;
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        if (fg == hWnd) return true;
        IntPtr root = GetAncestor(fg, GA_ROOT);
        return root == hWnd;
    }

    public const uint GA_ROOT = 2;

    [DllImport("user32.dll")]
    public static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    /// <summary>The window class name, or an empty string if it cannot be read.</summary>
    public static string ClassNameOf(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return "";
        try
        {
            var sb = new System.Text.StringBuilder(256);
            int n = GetClassName(hWnd, sb, sb.Capacity);
            return n > 0 ? sb.ToString(0, n) : "";
        }
        catch { return ""; }
    }

    public static bool PostKeyPress(IntPtr hWnd, int virtualKey)
    {
        if (hWnd == IntPtr.Zero || !IsWindow(hWnd)) return false;
        bool down = PostMessage(hWnd, WM_KEYDOWN, (IntPtr)virtualKey, IntPtr.Zero);
        bool up = PostMessage(hWnd, WM_KEYUP, (IntPtr)virtualKey, (IntPtr)KEY_PREVIOUSLY_DOWN);
        return down && up;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam,
        IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    /// <summary>
    /// True when the window answers a do-nothing message within the timeout,
    /// i.e. its message loop is running rather than blocked loading something.
    /// </summary>
    public static bool IsResponding(IntPtr hWnd, uint timeoutMs = 300)
    {
        if (hWnd == IntPtr.Zero || !IsWindow(hWnd)) return false;
        IntPtr answer;
        IntPtr ok = SendMessageTimeout(hWnd, WM_NULL, IntPtr.Zero, IntPtr.Zero,
            SMTO_ABORTIFHUNG | SMTO_BLOCK, timeoutMs, out answer);
        return ok != IntPtr.Zero;
    }

    // ------------------------------------------------------- window chrome
    //
    // Lock to Grid needs to take the title bar and the resize frame off a game
    // window so the tiled layout has no gaps and cannot be dragged out of
    // place. This is pure window chrome - the same thing a borderless-window
    // setting in a game's own options does. It never touches the game's memory
    // or its rendering.

    public const int GWL_EXSTYLE = -20;

    /// <summary>
    /// GWL_HWNDPARENT. On a top-level window this is the window's <b>owner</b>.
    /// Setting it makes Windows keep the window directly above its owner and
    /// destroy it with the owner, which is what makes a game's border follow
    /// that game and never climb in front of another game.
    /// </summary>
    public const int GWL_HWNDPARENT = -8;

    public const int WS_BORDER = 0x00800000;
    public const int WS_DLGFRAME = 0x00400000;
    public const int WS_CAPTION = 0x00C00000;   // WS_BORDER | WS_DLGFRAME
    public const int WS_THICKFRAME = 0x00040000;
    public const int WS_SYSMENU = 0x00080000;
    public const int WS_MAXIMIZEBOX = 0x00010000;

    /// <summary>
    /// WS_MAXIMIZE. 2.0.41: a maximised window is clamped by Windows to the
    /// work area, so it can never cover the taskbar no matter what
    /// SetWindowPos is asked for. Lock to Grid has to clear this first.
    /// </summary>
    public const int WS_MAXIMIZE = 0x01000000;

    public const int WS_EX_TOPMOST = 0x00000008;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public const uint SWP_FRAMECHANGED = 0x0020;
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public static readonly IntPtr HWND_TOP = IntPtr.Zero;

    /// <summary>GW_HWNDPREV - the window immediately above this one in z-order.</summary>
    public const uint GW_HWNDPREV = 3;

    /// <summary>
    /// GW_HWNDNEXT - the window immediately below this one in z-order.
    ///
    /// 2.0.40: this is the direction that matters for an owned frame. "Is the
    /// game directly below me?" is true whenever the frame is correctly sitting
    /// on its owner, including when the frame is the topmost window in the band
    /// (where GW_HWNDPREV returns NULL and the old test never settled).
    /// </summary>
    public const uint GW_HWNDNEXT = 2;

    /// <summary>
    /// GetTopWindow(NULL) - the first window in the desktop's top-level z-order.
    /// Walk it with <see cref="GW_HWNDNEXT"/> to enumerate the real stacking
    /// order from front to back in one pass.
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr GetTopWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    // -------------------------------------------------- layered overlay window
    /// <summary>LWA_COLORKEY - every pixel of this exact colour is transparent and click-through.</summary>
    public const uint LWA_COLORKEY = 0x00000001;

    /// <summary>
    /// Give a layered window a colour key. Anything painted in <paramref name="crKey"/>
    /// becomes fully transparent, so the border overlay can be a plain rectangle
    /// over the whole monitor while only its frames are ever seen.
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    /// <summary>DWMWA_BORDER_COLOR - draws the thin accent border around a window (Windows 11 22000+).</summary>
    public const int DWMWA_BORDER_COLOR = 34;

    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    // ------------------------------------------------------------- hotkeys
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;
    public const uint MOD_NOREPEAT = 0x4000;
    public const int WM_HOTKEY = 0x0312;
    /// <summary>Posted to a window to ask it to close politely, as the X button does.</summary>
    public const uint WM_CLOSE = 0x0010;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    // -------------------------------------------------- low-level keyboard hook
    //
    // RegisterHotKey cannot be used for a bare key: with no modifier Windows
    // hands that key to the registering program in every application, so a
    // single-key "swap to account 3" would stop the game from ever receiving
    // that key, chat box included. A WH_KEYBOARD_LL hook sees the key first and
    // can decide per press, which is what lets a single key work only while one
    // of the loader's own game windows is in front.
    //
    // Nothing here reads or writes game memory. The hook only observes a key
    // code and, at most, swallows that one press.

    public const int WH_KEYBOARD_LL = 13;

    // WM_KEYDOWN, WM_KEYUP and VK_ESCAPE are already declared further up, where
    // the key-posting helper uses them. Only the system-key variants and the
    // remaining virtual-key codes are new here.
    public const int WM_SYSKEYDOWN = 0x0104;
    public const int WM_SYSKEYUP = 0x0105;

    /// <summary>LLKHF_INJECTED - the key came from SendInput, not a real finger.</summary>
    public const uint LLKHF_INJECTED = 0x00000010;

    [StructLayout(LayoutKind.Sequential)]
    public struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    // ---------------------------------------------------- low-level mouse hook
    //
    // Needed for one job only: noticing that the user clicked, so the loader can
    // forget that D2R's chat line is open.
    //
    // D2R's chat is opened with Enter and closed with Enter, Escape - or by
    // clicking anywhere in the game world, which is how most people close it. The
    // loader only ever saw the two keys, so after opening chat once and clicking
    // it shut, its idea of "chat is open" stayed true and every single-key
    // binding was swallowed until the user clicked outside the game entirely.
    // That is exactly the report "it will not hotkey after entering a game, only
    // after clicking anywhere but that game window".
    //
    // This hook never swallows anything. It only observes.
    public const int WH_MOUSE_LL = 14;

    /// <summary>WM_LBUTTONDOWN - the left button went down.</summary>
    public const int WM_LBUTTONDOWN = 0x0201;
    /// <summary>WM_RBUTTONDOWN - the right button went down.</summary>
    public const int WM_RBUTTONDOWN = 0x0204;
    /// <summary>WM_MBUTTONDOWN - the middle button went down.</summary>
    public const int WM_MBUTTONDOWN = 0x0207;

    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT
    {
        public int ptX;
        public int ptY;
        public uint mouseData;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn,
        IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn,
        IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    // ------------------------------------------------- hook thread message loop
    //
    // A low-level hook is delivered on the thread that installed it, and Windows
    // silently removes it if that thread does not pump messages promptly (the
    // default LowLevelHooksTimeout is 300 ms). Installing on the UI thread was
    // therefore fragile: launching a game, writing settings or a native RTSS
    // call all block that thread, and the hook was dropped with no error at all.
    // The hook now owns a thread whose only job is to pump these messages.

    public const int WM_QUIT = 0x0012;

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
        public uint lPrivate;
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    public static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    public static extern IntPtr DispatchMessage(ref MSG lpMsg);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool PostThreadMessage(uint idThread, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr GetModuleHandle(string? lpModuleName);

    /// <summary>
    /// High bit set means the key is down right now. Used to tell a bare key
    /// press from the last key of a chord, so a bare binding never fires while
    /// Ctrl, Alt, Shift or Win is held.
    /// </summary>
    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vKey);

    public const int VK_SHIFT = 0x10;
    public const int VK_CONTROL = 0x11;
    public const int VK_MENU = 0x12;
    public const int VK_LWIN = 0x5B;
    public const int VK_RWIN = 0x5C;
    public const int VK_RETURN = 0x0D;
}

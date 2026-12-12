# Windows API inventory

Every Windows API this program declares, generated from the source in
[`NativeMethods.cs`](NativeMethods.cs) and the other native files.

**75 declarations across 8 DLLs.** This is the complete list of things the
program is capable of asking Windows to do. There is no second mechanism.

## What is *not* in the list

These are the calls that would let a program tamper with a game, and none of
them appear anywhere in the codebase:

- `ReadProcessMemory` — The program cannot read another process's memory.
- `WriteProcessMemory` — The program cannot write to another process's memory.
- `CreateRemoteThread` — The program cannot start a thread inside another process.
- `VirtualAllocEx` — The program cannot allocate memory inside another process.
- `VirtualProtect` — The program cannot change memory protection.
- `LoadLibrary` — The program cannot load a DLL into any process.

## The two that need explaining rather than hiding

### `SetWindowsHookEx`

Declared, and worth understanding. Used only with `WH_KEYBOARD_LL` (13) and `WH_MOUSE_LL` (14) so the program can see hotkeys while you are in another window. It is a pure observer: the callback always returns `CallNextHookEx`, so no keystroke is ever swallowed. It writes nothing to disk, and it ignores keys flagged `LLKHF_INJECTED`. See `KeyboardHook.cs`.

### `SendInput`

Declared, and used by exactly one opt-in feature: `IntroSkipper`. It presses Space or Esc at the game window that was just launched, to skip the Blizzard logo videos. It is **off by default**, stops the moment the client signs in, and never fires once the character screen is up. See `IntroSkipper.cs`.

## The full list

### `advapi32.dll` — 2

| API | Notes |
| --- | --- |
| `GetTokenInformation` |  |
| `OpenProcessToken` |  |

### `dwmapi.dll` — 1

| API | Notes |
| --- | --- |
| `DwmSetWindowAttribute` |  |

### `dxgi.dll` — 1

| API | Notes |
| --- | --- |
| `CreateDXGIFactory1` | Used to read the graphics adapter's name and video memory, for the hardware summary. Read-only. |

### `kernel32.dll` — 13

| API | Notes |
| --- | --- |
| `CloseHandle` |  |
| `CreateEvent` |  |
| `CreateFileW` | Used to open the program's own configuration and log files. |
| `DuplicateHandle` | Used to copy the `DiabloII Check For Other Instances` event handle out of `D2R.exe`, so the copy can be closed. This is the multibox mechanism. |
| `GetCurrentProcess` |  |
| `GetCurrentThreadId` |  |
| `GetModuleHandle` |  |
| `GetPriorityClass` |  |
| `GetSystemTimes` |  |
| `GlobalMemoryStatusEx` |  |
| `OpenProcess` | Used to obtain `PROCESS_DUP_HANDLE` and `PROCESS_QUERY_LIMITED_INFORMATION` on `D2R.exe`. Never `PROCESS_VM_WRITE` or `PROCESS_VM_READ`. |
| `SetPriorityClass` |  |
| `SetProcessInformation` | Used to declare the process as DPI-aware. No effect on other processes. |

### `ntdll.dll` — 3

| API | Notes |
| --- | --- |
| `NtDuplicateObject` | The same operation as `DuplicateHandle`, via ntdll. Used as a fallback where the kernel32 path is refused. |
| `NtQueryObject` | Used to read the *name* of a handle, so the program can identify the instance event. Read-only. |
| `NtQuerySystemInformation` | Used to enumerate process handles. Read-only. |

### `pdh.dll` — 5

| API | Notes |
| --- | --- |
| `PdhAddEnglishCounterW` | Used to read GPU utilisation from Windows Performance Counters. Read-only. |
| `PdhCloseQuery` |  |
| `PdhCollectQueryData` |  |
| `PdhGetFormattedCounterArrayW` |  |
| `PdhOpenQueryW` |  |

### `shell32.dll` — 2

| API | Notes |
| --- | --- |
| `SetCurrentProcessExplicitAppUserModelID` |  |
| `ShellExecuteEx` | Used to open a folder or a URL in your default browser, only when you click something that asks it to. |

### `user32.dll` — 48

| API | Notes |
| --- | --- |
| `AttachThreadInput` | Used to give focus to a game window when you ask the program to bring it forward. |
| `BringWindowToTop` |  |
| `CallNextHookEx` |  |
| `DispatchMessage` |  |
| `EnumChildWindows` |  |
| `EnumDisplayMonitors` |  |
| `EnumWindows` |  |
| `GetAncestor` |  |
| `GetAsyncKeyState` | Used to read modifier-key state while a hotkey chord is being evaluated. |
| `GetClassName` |  |
| `GetClientRect` |  |
| `GetForegroundWindow` |  |
| `GetMessage` |  |
| `GetMonitorInfo` |  |
| `GetParent` |  |
| `GetTopWindow` |  |
| `GetWindow` |  |
| `GetWindowLong` |  |
| `GetWindowLongPtr` |  |
| `GetWindowRect` |  |
| `GetWindowText` |  |
| `GetWindowTextLength` |  |
| `GetWindowThreadProcessId` |  |
| `IsIconic` |  |
| `IsWindow` |  |
| `IsWindowVisible` |  |
| `IsZoomed` |  |
| `MonitorFromPoint` |  |
| `MonitorFromWindow` |  |
| `PostMessage` |  |
| `PostThreadMessage` |  |
| `RegisterHotKey` | Used for the optional global hotkey chords. |
| `SendInput` | Declared, and used by exactly one opt-in feature: `IntroSkipper`. It presses Space or Esc at the game window that was just launched, to skip the Blizzard logo videos. It is **off by default**, stops the moment the client signs in, and never fires once the character screen is up. See `IntroSkipper.cs`. |
| `SendMessageTimeout` |  |
| `SetFocus` |  |
| `SetForegroundWindow` |  |
| `SetLayeredWindowAttributes` |  |
| `SetWinEventHook` | Used to notice when a game window appears or changes, so the account list stays current. |
| `SetWindowLong` |  |
| `SetWindowLongPtr` |  |
| `SetWindowPos` | Used to move and resize game windows, to restore a remembered layout. |
| `SetWindowText` | Used to set each game window's title to the account name. Window text only — no game data. |
| `SetWindowsHookEx` | Declared, and worth understanding. Used only with `WH_KEYBOARD_LL` (13) and `WH_MOUSE_LL` (14) so the program can see hotkeys while you are in another window. It is a pure observer: the callback always returns `CallNextHookEx`, so no keystroke is ever swallowed. It writes nothing to disk, and it ignores keys flagged `LLKHF_INJECTED`. See `KeyboardHook.cs`. |
| `ShowWindow` | Used to minimise and restore game windows. |
| `TranslateMessage` |  |
| `UnhookWinEvent` |  |
| `UnhookWindowsHookEx` |  |
| `UnregisterHotKey` |  |

## Verifying this list against the shipped binary

This file is generated from published source, so it is only as trustworthy as
the claim that the shipped binary matches it. You can check that directly:

```
7z e "d2r-command-center-setup-<version>.exe" "D2R Command Center.exe"
```

Open the extracted executable in ILSpy and search for `DllImport`. Every
declaration you find should be in the table above. If you find one that is not,
that is a real discrepancy — please open an issue.

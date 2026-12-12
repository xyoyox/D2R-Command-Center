# Safety review

This folder exists so you can check what D2R Command Center does to your PC and
your game **without taking anyone's word for it**, and without the full source
being published.

The application is proprietary. That is a commercial decision, not a security
one, and it is a bad reason for you to have to trust a stranger with your
Battle.net accounts. So the part that actually matters for that question is
published here in full.

## What is in here

| File | Why it is here |
|---|---|
| [`WINDOWS-API-INVENTORY.md`](WINDOWS-API-INVENTORY.md) | Every Windows API the program declares, all 75 of them, grouped by DLL, with what each is used for. This is the complete list of things the program is capable of doing to your machine. |
| [`NETWORK-EGRESS.md`](NETWORK-EGRESS.md) | Every hostname the program can contact, and what it sends there. |
| [`src/HandleCloser.cs`](src/HandleCloser.cs) | The one operation that touches another process. Published in full. |
| [`src/WindowService.cs`](src/WindowService.cs) | How it finds and moves game windows. |
| [`src/KeyboardHook.cs`](src/KeyboardHook.cs) | The global hotkey listener, and why it cannot log your keystrokes. |
| [`src/IntroSkipper.cs`](src/IntroSkipper.cs) | The only feature that sends a keystroke into the game. Read it and decide for yourself. |
| [`src/SwitchWalk.cs`](src/SwitchWalk.cs) | The "next window" walk, with its tests. |
| [`src/SwitchMinimizer.cs`](src/SwitchMinimizer.cs) | Background window minimising. |
| [`src/RealmProbe.cs`](src/RealmProbe.cs) | The reachability check: a DNS lookup and a TCP connect, nothing sent. |
| [`src/NativeMethods.cs`](src/NativeMethods.cs) | The raw P/Invoke declarations the inventory above is generated from. |

## The short version

- **No memory is read or written.** `ReadProcessMemory` and `WriteProcessMemory`
  are not declared anywhere in the program.
- **Nothing is injected.** `CreateRemoteThread`, `VirtualAllocEx`, `VirtualProtect`
  and `LoadLibrary` are not declared.
- **No game file is modified.** The program never opens a file inside the Diablo
  II: Resurrected install folder for writing.
- **One process operation exists:** opening `D2R.exe` with `PROCESS_DUP_HANDLE`,
  duplicating the handle named `DiabloII Check For Other Instances`, and closing
  the copy. That is the multibox mechanism. It is the same thing Shupershuff's
  loader does with `handle64.exe`, and the same thing you can do by hand in
  Process Explorer.
- **Your credentials never leave the machine.** They are written to an encrypted
  vault (AES-256-GCM, key derived with Argon2id) and passed to `D2R.exe` as
  command-line parameters at launch, exactly as a desktop shortcut would. No
  server ever receives them.

## How to verify the inventory yourself

The inventory is generated from `NativeMethods.cs`, which is published here. If
you do not trust the generation, you can check it against the shipped binary:

```
7z e "d2r-command-center-setup-<version>.exe" "D2R Command Center.exe"
```

Then open the extracted executable in [ILSpy](https://github.com/icsharpcode/ILSpy)
and search for `DllImport`. Every declaration you find should appear in
`WINDOWS-API-INVENTORY.md`. If you find one that does not, that is a real
discrepancy and we want to hear about it.

## Licence

These files are published for **inspection only**. See
[`LICENSE-INSPECTION.md`](LICENSE-INSPECTION.md). You may read them, quote them,
and build them for the purpose of reviewing them. You may not use them to
repackage, redistribute or resell the application.

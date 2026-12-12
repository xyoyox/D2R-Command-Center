<div align="center">

# D2R Command Center

**A multibox loader for Diablo II: Resurrected that behaves like a program.**

No PowerShell. No execution policy. One installer, not a script you have to read first.

[**Download the installer →**](https://casalabs.info/#download) &nbsp;·&nbsp; [Website](https://casalabs.info/) &nbsp;·&nbsp; [Support](mailto:chefyo@gmail.com)

</div>

---

![The Accounts page](images/accounts.jpg)

D2R Command Center launches and manages a whole roster of Diablo II: Resurrected
accounts from one window. It is a native Windows application — one installer, a
real interface, and every setting remembered — rather than a PowerShell script
with a text menu.

It replaces the *workflow* of Shupershuff's Diablo2RLoader. It does not contain,
bundle, patch, or modify his script, and it does not touch the game.

## What it actually does

**Call to Front, on one key.** A separate always-on-top panel lists every loaded
account by the name you gave it. Click one and it comes forward while the others
drop back. Or press a single key — `Num 1` for the first account, `Num 2` for the
second, up to `Num 9`. No chord to hold down. The numpad is used because Diablo II
Resurrected binds nothing to it, so nothing in the game is taken away.

**Batch launch, in your order.** Pick 2, 4, 6 or 8 accounts and fire. Each game
waits for the previous one to finish loading before the next starts, so tokens
never collide. Drag the list to change the order — position 1 loads first.

**Remembered windows.** Every account keeps its own window size, position,
monitor and title. Set it once and it comes back that way, including on negative
coordinates for a monitor to the left of the primary.

**Frame rate limiting.** Background games drop to a low cap; the one you are
playing runs at full speed. The card shows the frame rate each game is really
hitting, not just the number you asked for.

**See what each game costs.** CPU, RAM, GPU and VRAM per account, plus totals for
the whole PC. If one window is the reason your machine is struggling, this tells
you which one.

**One encrypted account file.** Passwords or tokens, region, window title,
position and size all live in one file. Export it, import it on another PC, and
your whole setup comes with you.

**Everything is a dropdown.** No XML editing, no config files, no command lines.
Every setting is a list you pick from, and it saves the moment you change it. The
advanced options are all off by default.

![Launch & Presets](images/launch.jpg)

## Safe by design

Command Center never reads or writes the game's memory, never injects anything,
and never patches a file. It starts `D2R.exe` with the arguments the game already
supports, and it moves windows around with the standard Windows API — the same
things you could do by hand.

The one thing it does to the game process is close a Windows event handle named
`DiabloII Check For Other Instances`. That is how a second copy of the game is
allowed to start at all, and it is the same thing the PowerShell loader does with
`handle64.exe` and the same thing you could do yourself in Process Explorer. No
code is injected and no memory is written.

**It cannot change how the game plays.** That is a deliberate design limit, not a
marketing line: there is no code in the program that could alter gameplay, drops,
or difficulty, because none was ever written.

One feature is worth naming rather than hiding: **Skip Intro** sends a single
keystroke — the same `Space` or `Esc` you would press yourself — into that one
client's own window while it is starting, so the logo videos pass without you
sitting there. It is off by default, it stops at the sign-in screen, it cannot
reach any other window, and it is published in full in the safety folder below.

## Admin rights, and your Battle.net password

Two things people ask, answered directly.

**Yes, it asks for administrator.** There is one reason: closing that
`DiabloII Check For Other Instances` handle means opening another process with
`PROCESS_DUP_HANDLE`, and Windows will not grant that to a normal-privilege
process. Shupershuff's loader re-launches itself with `-Verb RunAs` for exactly
the same reason. Elevation is not a gameplay change and it is not used for
anything else — the API inventory in `safety/` is the complete list of what the
elevated process can call.

**Your password does not go to us.** If you use sign-in capture, the program
opens an embedded browser on Blizzard's own login page and your password is typed
into *their* page. What the program reads is the token Blizzard sends back on the
redirect. It is encrypted into your local vault and handed to `D2R.exe` at
launch, the same way the Battle.net launcher does it. The program never contacts
casalabs.info at all, so there is no server of ours that could receive it — see
[`safety/NETWORK-EGRESS.md`](safety/NETWORK-EGRESS.md).

**And no, tokens are not required to multibox.** They are one way to skip the
login prompt on each launch. If you would rather type your password each time, or
launch through Battle.net, that works too.

## Verify it yourself

You should not have to take any of the above on trust. The part of the program
that matters for "is this safe" is published, in full, under an inspection-only
licence:

**[→ `safety/`](safety/)** — every Windows API the program declares (all 75,
grouped by DLL), every hostname it can contact, and the full source of the eight
files that touch the game, the keyboard, and the network.

Start with [`safety/WINDOWS-API-INVENTORY.md`](safety/WINDOWS-API-INVENTORY.md).
It is the complete list of things the program is capable of doing to your
machine, and it shows what is *absent*: no `ReadProcessMemory`, no
`WriteProcessMemory`, no `CreateRemoteThread`, no `VirtualAllocEx`, no
`VirtualProtect`, no `LoadLibrary`. Then
[`safety/NETWORK-EGRESS.md`](safety/NETWORK-EGRESS.md) lists every socket the
program can open — and notes that it never contacts casalabs.info at all.

The application itself stays proprietary, so it cannot be cloned and resold. But
"closed source" should never mean "trust me". It means: here is the surface, read
it and check the binary against it.

## Works with the accounts file you already have

If you are coming from Shupershuff's loader, point Command Center at the same
`Accounts.csv` and your accounts, labels and batches come across. It reads the
file in the same order, so existing batch IDs keep working. You can also import
and export, so nothing is locked in.

![Configuration](images/configuration.jpg)

## Free, or a $20 donation

Two accounts and the core loader are **free forever**. A one-off donation of $20
or more unlocks unlimited accounts, the Advanced tab, frame rate limiting, PC
utilization, per-account game settings and every future update — for both this
program and its World of Warcraft sibling, Window Assistant. There is no
subscription and no renewal, and $20 is a minimum rather than a set amount: any
amount from $20 up unlocks exactly the same thing, so there is no need to give
more than you want to.

Donate on the website and your licence is issued on the spot.

## Install

1. Download the installer from [casalabs.info](https://casalabs.info/#download).
2. Run it. It installs to Program Files and leaves an uninstaller behind.
3. Open **Configuration**, point it at your `D2R.exe`, and load your accounts.

There is no portable zip to get out of step with your install. Upgrading is an
install over the top rather than an uninstall first, which is the one step that
can lose a window layout.

**Requirements:** Windows 10 or 11, 64-bit. Diablo II: Resurrected installed. The
runtime is bundled, so there is nothing else to install.

## Support

Email **chefyo@gmail.com**, or open an issue here. Bug reports with the log from
**Command Log** are the fastest to fix.

## Credits

- **Shupershuff** — [Diablo2RLoader](https://github.com/shupershuff/Diablo2RLoader),
  the original PowerShell multibox loader, and the source of the workflow this
  program reproduces. His `D2Loader.ps1` is untouched by this project and is not
  included in it.
- **Rp_Casanova** — the original D2R Command Center interface, released under the
  MIT licence, which this program's UI derives from.

The application itself is proprietary. This repository is a front page for it,
not its source — but the safety surface is published in [`safety/`](safety/) so
you can audit it rather than trust it.

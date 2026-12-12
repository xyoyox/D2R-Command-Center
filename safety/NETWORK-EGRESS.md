# Network egress

Every network connection D2R Command Center is capable of making, where it goes,
and what it carries. This list was produced by grepping the source for
`HttpClient`, `TcpClient`, `Dns.`, `Socket`, `WebClient` and every literal
`http://` or `https://` string, then reading each call site.

There are **four** things in the program that can open a socket. There is no
telemetry, no analytics, no crash reporter, no "phone home", and no update
checker that contacts us on its own.

---

## 1. `casalabs.info` — never contacted by the program

This is worth stating plainly because it is the thing people assume.

The program contains the string `casalabs.info` in a handful of places: licence
messages, the "Unlock" button, and the integrity warning. **None of them are
network calls.** They are passed to `Process.Start` with `UseShellExecute`, which
opens the URL in *your* default browser, and only when you click the button.

There is no `HttpClient`, no `WebClient` and no `TcpClient` anywhere in the
program that points at `casalabs.info`. The application does not know when it was
last run, cannot be shut off remotely, and does not report anything back to us.
If you never click a link, the program never speaks to our site at all.

You can confirm this yourself: open the shipped `D2R Command Center.exe` in
ILSpy and search for `casalabs`. Every hit is a string literal in a message box
or a button handler.

---

## 2. `d2emu.com` — the DClone / Terror Zone ticker

Used only by the optional live-status panel. Read-only `GET`s, no credentials.

| Request | Purpose |
|---|---|
| `GET https://d2emu.com/api/v1/shupertoken/aes` | Fetch the AES key used to decrypt the token below |
| `GET https://d2emu.com/api/v1/shupertoken/token` | Fetch the token itself (base64 ciphertext) |
| `GET https://d2emu.com/api/v1/tz` | Current and next Terror Zone, all regions |
| `GET https://d2emu.com/api/v1/dclone` | DClone walk status, all regions |

Headers sent: a fixed `User-Agent` (D2Emu only issues tokens to a known client),
`Accept: application/json`, `x-emu-username: shupershuff`, and the decrypted
`x-emu-token` on the two data calls.

Nothing about you is in any of these requests. No account name, no email, no
licence key, no install ID, no hardware ID. The token is held in memory for
thirty minutes and never written to disk. The decryption key and IV are fetched
from D2Emu itself, which means the token is only ever readable by a client that
is talking to D2Emu — it is not a secret of yours being handled.

If you never open the live-status panel, this client is never constructed.

---

## 3. Blizzard's own login pages — only when you ask it to sign in for you

This is the one that touches your account, so it deserves the most detail.

The program can capture a Battle.net session token so it does not have to prompt
you for a password on every launch. When you use that feature it opens an
**embedded WebView2 browser** and navigates to Blizzard's real login page:

| Region | Host |
|---|---|
| Americas | `us.account.battle.net` |
| Europe | `eu.account.battle.net` |
| Asia / Korea / Taiwan | `kr.account.battle.net` |
| China | `cn.account.battlenet.com.cn` |

The URL is `https://<host>/login/en/?app=osi` — the same OAuth page Battle.net's
own client uses.

**Your password is typed into Blizzard's page, in Blizzard's browser control, and
goes to Blizzard.** It does not pass through our code. What our code watches for
is the *redirect*: when Blizzard finishes, it sends the browser to
`http://localhost:0/?ST=<token>`, and the token is read out of that address.

`localhost:0` is not a server we run and not a port we listen on. It is the
redirect URI Blizzard's OAuth flow is configured to use; the browser is told to
go there and the address bar is read before anything tries to connect. Nothing
leaves the machine at that point.

The captured token is encrypted into your local vault (AES-256-GCM, key derived
with Argon2id) and handed to `D2R.exe` as a command-line argument at launch,
exactly as the Battle.net launcher does. **No server of ours ever receives it.**
There is no endpoint on `casalabs.info` that accepts a token, because the program
never contacts `casalabs.info` at all (see section 1).

If you would rather not use this feature, do not use it. The program will prompt
you for credentials at launch instead, or you can launch through Battle.net.

---

## 4. `download-eu2.guru3d.com` — the RTSS installer

RivaTuner Statistics Server is what makes the FPS cap work. It is a third-party
program by Guru3D, not something we wrote, and it is not bundled.

If you press the "install RTSS" button, the program downloads the official
installer from Guru3D's own CDN:

```
https://download-eu2.guru3d.com/rtss//RTSSSetup735.exe
```

and runs it. If you would rather install RTSS yourself, the button also opens
`https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download/` in
your browser. Either way the file comes from Guru3D, and you can check its
signature the same way you would if you downloaded it by hand.

---

## 5. Links opened in your browser

These are never fetched by the program. They are handed to your default browser
when you click them, and nothing else happens.

| URL | Where |
|---|---|
| `https://casalabs.info/` | "Unlock" button, licence messages |
| `https://www.youtube.com/@YOYOCrescendo` | About panel |
| `https://www.twitch.tv/rp_casanova` | About panel |
| `https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download/` | RTSS help |
| `https://developer.microsoft.com/microsoft-edge/webview2/` | Shown only if the WebView2 runtime is missing |

---

## 6. Realm reachability probe — a TCP connect, nothing sent

When a launch fails to connect, the log runs a reachability check so it can tell
"the loader pointed the client at the wrong host" apart from "this network cannot
reach that host". It does two things:

1. A DNS lookup of the realm's login host.
2. A TCP connect to that host on port **1119**, falling back to **443**.

**No bytes are sent.** It opens a socket, sees whether it completes, and closes
it. It does not authenticate, does not send a packet, and does not touch the game
process. The hosts are the same ones the launcher itself uses, taken from the
same mapping, so the probe can never report on a different host from the one the
client will dial.

---

## 7. `localhost` — not a network connection

The string `localhost:0` appears in the token capture code and in the UI
JavaScript. It is the Battle.net OAuth redirect URI described in section 3, and
it is also the pattern used to recognise the token in a URL. No socket is opened
to it and nothing is listening.

---

## Summary table

| Host | Contacted by the program? | What it carries |
|---|---|---|
| `casalabs.info` | **No** — browser only, on click | Nothing |
| `d2emu.com` | Yes, if live status is on | Read-only GETs, no user data |
| `*.account.battle.net` | Yes, if you use sign-in capture | Blizzard's own login page |
| `download-eu2.guru3d.com` | Yes, if you install RTSS | A download request |
| `www.guru3d.com` | **No** — browser only | Nothing |
| `developer.microsoft.com` | **No** — browser only | Nothing |
| `www.youtube.com` | **No** — browser only | Nothing |
| `www.twitch.tv` | **No** — browser only | Nothing |
| Realm login hosts (TCP 1119/443) | Yes, on a failed launch | Nothing — connect and close |

## How to verify this yourself

The egress points are four files. Three are published in this folder:

- [`src/RealmProbe.cs`](src/RealmProbe.cs) — the TCP probe in section 6
- [`WINDOWS-API-INVENTORY.md`](WINDOWS-API-INVENTORY.md) — confirms no other
  networking API is declared

The D2Emu client and the RTSS installer are not published here, but both are
small and both appear in the shipped binary. Extract it and read them in ILSpy:

```
7z e "d2r-command-center-setup-<version>.exe" "D2R Command Center.exe"
```

Search for `HttpClient`. You will find exactly two construction sites — the
D2Emu client and the RTSS installer — and neither one points at a host that is
not listed above. If you find a third, that is a real discrepancy and we want to
hear about it.

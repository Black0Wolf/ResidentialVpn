# Residential VPN — local settings companion

A small Windows GUI that edits the two settings the Residential VPN desktop app
does not expose in its own UI:

- **Local proxy port** — the port the app's local SOCKS5 forwarder listens on.
- **Set as the Windows system proxy** — one click to point Windows'
  per-user proxy settings at `127.0.0.1:<port>`, with the previous values
  snapshotted so you can put them back.

It never rebuilds, patches or replaces the app. It only edits the app's own
config file and the same registry values the app itself writes.

---

## What the app actually does (reverse-engineered)

The install is a Flutter Windows desktop app (`residential_vpn.exe` + AOT
snapshot `data/app.so`) wrapped in a [Velopack](https://velopack.io) updater,
with a Rust side-car SDK.

| Piece | File | Role |
| --- | --- | --- |
| Flutter UI | `current/residential_vpn.exe`, `current/data/app.so` | Screens, settings, country picker, sounds |
| SDK bindings | `current/sdk_ffi.dll` | [uniffi](https://mozilla.github.io/uniffi-rs/) exports `sdk_create`, `sdk_start`, `sdk_stop`, `sdk_status`, … |
| SDK agent | `current/sdk-agent.exe` | Rust agent: `run --app-id … --data-dir … --client-id … --endpoint wss://thrum.residentialvpn.io` plus a `crash-monitor` mode |
| Local forwarder | inside `app.so` | Dart `LocalForwarder` / `ForwarderIsolate` — SOCKS5 on the loopback interface, string `PROXY 127.0.0.1:` |
| Updater | `Update.exe`, `current/sq.version` | package `ResidentialVpn`, version `1.0.13`, build `13`, channel `win` |

### Where it keeps state

```
%APPDATA%\Residential VPN\Residential VPN\
    settings.json          version, consentVersion, connectOnLaunch,
                           bypassHosts, lastCountry, language
    acquisition.json       installation_id, platform, occurred_at
    proxy.json             runtime proxy description (only while configured)
    sdk\                   SDK data dir (sdk-id.db, logs)
```

`RESIDENTIAL_VPN_CONFIG` overrides the config location. This tool honours it
too, so it always edits the same file the running app would.

### How the system proxy is set

The app writes these values under
`HKCU\Software\Microsoft\Windows\CurrentVersion\Internet Settings`:

| Value | Meaning |
| --- | --- |
| `ProxyEnable` | DWORD `1` while the VPN is on |
| `ProxyServer` | `127.0.0.1:<port>` |
| `ProxyOverride` | bypass list (mirrors `bypassHosts`) |
| `AutoConfigURL` | a PAC url, when one is in use |

After changing them it calls `InternetSetOptionW(NULL, 39, …)` and
`InternetSetOptionW(NULL, 37, …)` from `wininet.dll` so already-running
browsers pick the change up.

For safety it snapshots the previous values into `proxy-backup.json`, drops a
`restore-proxy.ps1` next to it, and registers
`HKCU\…\RunOnce\ResidentialVPNRestore` so the original settings come back on the
next sign-in even if the app crashes while connected.

### The port

The Dart side validates a `requestedPort` against `0..65535`
(`requestedPort is not in the range 0..65535`) and carries it into
`ProxyConfig(…, localPort: …)`. There is **no port key in `settings.json`
today** — the app currently picks the port itself.

> **This is the honest limitation.** The companion tool can only write a value
> into `settings.json`; whether the shipped build reads that value back is not
> something I can confirm without the Flutter source, which is not on this
> machine. Treat the port field as *"record and remember my chosen port"* until
> you can verify a connection actually lands on it. The key name is editable for
> that reason — try `localProxyPort`, `proxyPort`, `port`, `requestedPort`,
> `localPort` and see which one the app reacts to in its log (`PROXY 127.0.0.1:`
> in `%APPDATA%\Residential VPN\Residential VPN\sdk\` or in the app's log pane).
>
> The system-proxy toggle, by contrast, works unconditionally: it edits the
> registry values Windows itself uses.

---

## Using the tool

1. Close Residential VPN (it rewrites `settings.json` atomically, so a save
   while it is running can be overwritten).
2. Run `ResidentialVpnConfig.exe`.
3. Pick a port and press **Save port to settings.json**. Every key the tool does
   not recognise is preserved; the write is atomic (`settings.json.tmp` then a
   rename), exactly like the app's own writer.
4. Tick **Set as the Windows system proxy** to point Windows at
   `127.0.0.1:<port>`.
5. Use **Restore previous proxy** to put your old registry values back. The
   first time you tick the checkbox, the current values are saved to
   `companion-proxy-backup.json` next to `settings.json`.

Cancelling changes: nothing is written until you press a button. Removing the
port key is **Remove key**.

---

## Building

Needs the .NET 8 SDK.

```powershell
cd companion\ResidentialVpnConfig
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o ..\out
```

The result is a single self-extracting `ResidentialVpnConfig.exe`; no .NET
runtime needed on the target machine.

### CI

`.github/workflows/build-companion.yml` builds the same executable on
`windows-latest` for every push and pull request that touches `companion/`, and
attaches it to a GitHub Release when a `v*` tag is pushed. Artifacts are
uploaded as `ResidentialVpnConfig-win-x64`.

> The workflow builds *this tool*. It deliberately does not build the VPN app —
> that needs the Flutter source and the vendors' SDK headers, neither of which is
> available here.

---

## Layout

```
companion/ResidentialVpnConfig/
    ResidentialVpnConfig.csproj
    Program.cs            entry point
    MainForm.cs           the window
    AppPaths.cs           locates settings.json (honours RESIDENTIAL_VPN_CONFIG)
    SettingsStore.cs      additive, atomic settings.json reader/writer
    SystemProxy.cs        registry read/write + backup/restore + WinINet refresh
    CompanionState.cs     remembers the chosen key name / last port
.github/workflows/build-companion.yml
```

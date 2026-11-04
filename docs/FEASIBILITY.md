# Feasibility spikes

One entry per spike, newest first. Written by `/spike <ID>`; I fill in the decision.

Template:

## <ID>: <question> (<date>)
- Result: works / partial / no
- Evidence: commands, screenshots, doc links
- Constraints: admin? package identity? OS build? antivirus impact?
- Recommendation: <primary approach>. Fallback: <fallback>
- Effort: <hours>
- Decision (owner): primary / fallback / defer

## ACT-13: can Islet tell short-form feeds from music reliably? (2026-11-03)
- Result: partial (heuristics, by design)
- Evidence: `NowPlayingPolicy` + 11 tests, including "scrolling Shorts for a minute produces no banners". Signals: title or artist words (#shorts, shorts, reels, tiktok, #fyp); browser sessions under 90 s; 3+ track changes in 60 s from one session → quiet for 2 min.
- Constraints: GSMTC gives no "this is a Short" flag; titles vary by site. A 60 s song in a browser tab is muted too, while players like Spotify are never muted by duration.
- Recommendation: keep the heuristics (banners only; the music view still shows the clip). Fallback from SPEC: a per-site mute switch if the owner finds misses.
- Effort: done (1 h)
- Decision (owner): primary (confirmed in M2 planning)

## MUS-15: VLC metadata and control (2026-11-03)
- Result: partial
- Evidence: VLC 4 (nightly) publishes Windows media controls, so it appears through the same GSMTC route as every other player. VLC 3.0.x does not; its only control surface is the HTTP "web interface" (Lua, localhost:8080, Basic auth with a password and no user name) that the owner must switch on.
- Constraints: no admin; VLC 3 needs the owner to enable the web interface and set a password (to be stored in Credential Manager). Polling `/requests/status.json` is needed (no push), ~1 s while VLC plays.
- Recommendation: GSMTC now (done). Fallback: an opt-in VLC 3 connector later.
- Effort: fallback ≈ 2 h
- Decision (owner): primary now, fallback deferred (M2 planning)

## AGT-12, AGT-13, AGT-14: island decisions for permissions, questions and plans (2026-11-03)
- Result: works (per the current docs; live check in the M3 exit demo)
- Evidence: code.claude.com/docs/en/hooks (read 2026-11-03).
  - Command hooks support exec form (`command` + `args`, no shell), `async: true` and `onFailure: "continue"` (needs v2.1.295+; the dev machine has 2.1.317).
  - PermissionRequest input: `tool_name`, `tool_input`, optional `permission_suggestions` (no `tool_use_id`). Output: `hookSpecificOutput.decision.behavior` "allow"/"deny", optional `updatedInput` (allow), `message` and `interrupt` (deny).
  - PreToolUse output: `hookSpecificOutput.permissionDecision` "allow"/"deny"/"ask"/"defer", `permissionDecisionReason`, `updatedInput`.
  - AskUserQuestion is answered with permissionDecision "allow" plus `updatedInput` that echoes `questions` and adds `answers` {question text: label}; "allow" alone is not enough.
  - ExitPlanMode `tool_input` has `plan` (Markdown) and `planFilePath`.
  - StopFailure: `error` (rate_limit, overloaded, authentication_failed, billing_error, invalid_request, server_error, max_output_tokens, …), `error_details`, `last_assistant_message`. Stop: `last_assistant_message`, `stop_hook_active`. PostToolUseFailure: `error`, `is_interrupt`. Notification: `message`, `title`, `notification_type`.
- Constraints: no admin, no package identity. Command hook timeout defaults to 600 s, so Islet sets 60. Differences from SPEC §5.7.1: PermissionRequest has no tool_use_id (match by session + tool + input); StopFailure carries `error_details`. `defer` exists as a PreToolUse decision but Islet doesn't need it.
- Recommendation: build as specified, keeping the "Answer in terminal" path (no decision) for everything. Fallback: "Open terminal" only.
- Effort: within M3 tasks 2 and 5
- Decision (owner): primary (spec default; no owner change requested)

## CTL-05 / CTL-15 brightness (M5 task 3, 2026-11-04)
- Built-in panel: WMI `root\WMI` WmiMonitorBrightness (read) and WmiMonitorBrightnessMethods.WmiSetBrightness (write) work as a standard user. Verified on the dev laptop (50%).
- External monitors: DDC/CI through dxva2 (GetPhysicalMonitorsFromHMONITOR, Get/SetMonitorBrightness), range mapped to percent. Calls take tens of milliseconds, so they run off the UI thread. A monitor that doesn't answer stays listed, disabled, with "turn on DDC/CI in its on-screen menu". Not yet tried on the owner's external monitor.
- OSD: WmiMonitorBrightnessEvent fires on every built-in panel change (keys, Windows, Islet), so Islet shows its own OSD. Result of the spike: Windows' native brightness OSD is drawn by the shell after firmware or driver handling and can't be suppressed by a standard-user app; both OSDs appear. Documented as infeasible, as SPEC CTL-15 expected.

## CTL-10 battery saver (M5 task 4, 2026-11-04)
- State: `PowerManager.EnergySaverStatus` reads correctly as a standard user (also used by MUS-19).
- Toggle: Windows has no public API to switch battery saver (or Energy Saver on 24H2+) from an app; the setting lives in the shell. Islet shows the state and its button opens `ms-settings:batterysaver`. Documented fallback, as SPEC CTL-10 allows.

## CTL-01 / CTL-02 / CTL-03 / CTL-11 radios, DND, network (M5 task 5, 2026-11-04)
- Network: `NetworkInformation.GetInternetConnectionProfile()` with `NetworkStatusChanged` gives offline, limited and online live; SSID and signal bars from the profile; the band from Native WiFi's channel number (`WlanQueryInterface`, channel 1–14 = 2.4 GHz). On the dev laptop: "Wi-Fi · GharConnect · 5 GHz".
- Radios: `Windows.Devices.Radios` works for this unpackaged app. `RequestAccessAsync` returns Allowed, and Wi-Fi and Bluetooth both read as on and switchable. Switching wasn't exercised automatically, to avoid cutting the connection mid-session; owner check. When access is denied or the adapter is disabled, the button opens `ms-settings:network-wifi` or `ms-settings:bluetooth` with the reason.
- Do Not Disturb: Windows 11's notification DND has no public API to set it, and reading it needs undocumented WNF state, so Islet doesn't pretend. The Controls toggle is Islet's own DND (ACT-14), which always works, and the button links to `ms-settings:notifications`. Documented fallback, as SPEC CTL-03 allows.

## CTL-12 / CTL-19 / CTL-20 / CTL-21 devices and earbuds (M5 task 6, 2026-11-04)
- Devices: DeviceWatcher with the StorageDevice selector (removable drives) and an AQS on Bluetooth association endpoints (classic and LE, paired, with IsConnected). Devices present at start are listed and never announced. On the dev laptop: 0 USB drives, 4 paired Bluetooth devices (none connected at the time).
- USB alerts: one drive raises several events, so alerts are gated once per device name and direction per second (DeviceAlertGate, unit-tested). Owner check: plug and unplug a flash drive.
- Earbud battery, spike result so far: the association endpoints didn't carry a battery level ({104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2) for the 4 paired devices, none of which was connected. Windows Settings shows battery for some headsets through the hands-free PnP device of the same container; the next try reads that property on DeviceInformationKind.Device matched by ContainerId, with the earbuds connected (owner). Windows exposes one level per device, not left, right and case, so the case illustration (CTL-21) stays off until a device gives those three. CTL-20 and CTL-21 are P2.
- Update with earbuds connected (same day): the level is on the headset's PnP devices, the "Hands-Free AG" device of the same container, not on the association endpoint. Reading `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2` on DeviceInformationKind.Device gave OnePlus Nord Buds 3 Pro 100%, Stone Ignite 60% and JBL Tune 770NC 80%, matching Windows Settings. CTL-20 is feasible: one level per device, matched to the Bluetooth entry by ContainerId. Left, right and case levels aren't exposed, so the case illustration (CTL-21) stays off.

## SYS-10 / SYS-11 / SYS-12 temperatures and the Sensor Helper (M6 task 8, 2026-11-04)
- GPU temperature (SYS-11): read from WDDM (`D3DKMTQueryAdapterInfo`, `KMTQAITYPE_ADAPTERPERFDATA`), the source Task Manager uses. It works for any vendor as a standard user. The RTX 4060 Laptop GPU read 47 °C in Islet against 47 °C from `nvidia-smi`.
  - NVML was tried first and also works (45 °C against 45 °C), but it was dropped. It adds about 14 MB private to the process, and it can't be unloaded: after `nvmlShutdown` and `FreeLibrary`, both nvml.dll copies stay loaded, even in an isolated test process. With WDDM, memory matched the build without temperatures (99.2 MB against 106.8 MB, within run-to-run noise), and no vendor DLL is loaded.
  - Because WDDM works for any vendor, it also covers AMD, so the ADLX spike isn't needed.
  - Hybrid laptops: querying a sleeping dGPU could wake it and cost battery. For each adapter, Islet first reads the matching PnP device's last power state (`DEVPKEY_Device_PowerData` through CfgMgr32, which doesn't touch the device). An adapter not in D0 isn't queried, and the tile says "asleep".
    - During the spike the dGPU stayed in D0 (it was in use), so the asleep path still needs a check with the GPU idle (owner).
  - Temperatures are read only while a view that shows them is on screen (`SystemSampler.WantTemperatures`).
- Fans (owner request, 2026-11-04). On this HP OMEN 16:
  - WDDM's GPU `FanRPM` is 0: the laptop's fans belong to the embedded controller, not the GPU. Desktop cards with their own fan report it (`GpuFanRpm`).
  - `Win32_Fan` lists one "Cooling Device" with no speed.
  - The Sensor Helper now also enables LibreHardwareMonitor's motherboard and controller readers and reports any fan sensors, which works on desktops with SuperIO chips. Whether LHM sees the OMEN's EC fans can only be checked elevated with PawnIO (owner); HP laptops are often not covered.
  - HP's BIOS WMI interface (`root\wmi` `hpqBIntM`, present here) is how OMEN Gaming Hub reads fan speeds. Its command codes aren't publicly documented, and a wrong code could send a set command, such as changing the fan mode. It would need a verified, read-only command map, inside the elevated helper only. Not attempted.
- CPU temperature and package power (SYS-10, SYS-12): `Islet.SensorHelper.exe` uses LibreHardwareMonitorLib 0.9.6 (MPL-2.0, only in the helper) on the owner-installed PawnIO driver. Never WinRing0, and Islet never asks to turn off Defender.
  - Trust model: Islet owns the pipe (CurrentUserOnly), and the elevated helper only connects out and writes one JSON line every 2 s, with a 256-bit token from its launch arguments. It reads nothing from any pipe or process, so a medium-integrity process has nothing to drive on the elevated side. It exits when Islet exits (checked: gone within 3 s).
  - Started from Settings > Status > Start Sensor Helper through UAC (`runas`). If the prompt is declined, nothing changes.
  - Verified without elevation (`--dev sensor-helper-plain`): the pipe, token and report all work, and it reports "not elevated". Without driver access LHM returns 0 °C rather than nothing, so values at or below 0 are treated as no reading. The helper uses 8 MB.
  - Verified elevated with PawnIO 2.2.0 (`winget install namazso.PawnIO`; the SPEC's `PawnIO.PawnIO` id doesn't exist): "CPU 64°C · 29.2 W" on the Ryzen 7 7840HS (Tctl/Tdie and package power).
    - First attempt failed: the client-side `PipeOptions.CurrentUserOnly` check rejects Islet's pipe when the helper is elevated, because the elevated token's owner is Administrators.
    - The helper now checks that `GetNamedPipeServerProcessId` is the Islet process that launched it.
  - Fans: none. LHM's motherboard and controller readers see no fan sensors on the OMEN 16.
- Before release: the helper must be installed to an admin-only folder (Program Files) by the install step. Launching an elevated exe from a user-writable folder lets any same-user process swap the binary before the UAC prompt.
  - Today it is launched from the build output, which is fine for development only.
  - Starting it with Windows without a UAC prompt each time needs a scheduled task with highest privileges, created by that same install step.
- FPS (SYS-13, PresentMon ETW) is not attempted yet; it is P2 and would live in the same helper.

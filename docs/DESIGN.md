# Islet design system (v1, M1)

Expands SPEC §4. Status: **approved by the owner on 2026-11-03**. Values marked *(proposal)* aren't in SPEC; I picked them.

## 1. Principles in practice
- The island is hardware. The notch is always true black (#000000) and never shows a gradient or a tinted black. Capsule and minimal use the same surface at the owner's opacity.
- Boldness lives in two places only: the shape's spring morph and Pip. Content inside the island stays calm: one accent, no decoration.
- Glance first. Collapsed shows one fact at most; peek adds one line; expanded holds the controls.
- Settings and dashboards are native Windows 11 (WPF-UI, Mica, system accent). They don't borrow the island's look.

## 2. Tokens

### 2.1 Colour
| Token | Dark | Light | Use |
|---|---|---|---|
| island.surface | #000000 | #FFFFFF | Island background. Notch stays #000000 in both themes |
| island.raised | #17191E | #EEF0F3 *(proposal)* | Tiles, slider tracks, mode row inside the expanded island |
| island.stroke | #FFFFFF at 8% | #000000 at 8% *(proposal)* | 1 DIP hairline on capsule and expanded card so they separate from busy wallpapers |
| text.primary | #F3F5F7 | #111318 | Titles, values |
| text.secondary | #8D95A3 | #5B6270 | Labels, timestamps |
| accent.default ("lagoon") | #2FD3C0 | #2FD3C0 | Used only when no dynamic accent applies |
| accent.on | #000000 | #000000 | Text and icons on an accent fill |
| pet.affection ("coral") | #FF7A6B | #FF7A6B | Hearts and In Love only; never errors |
| state.success | #34C77B | #34C77B | Agent done, healthy |
| state.attention | #FFB020 | #FFB020 | Waiting for me, warnings |
| state.danger | #FF4D4F | #FF4D4F | Errors, critical |

Contrast (WCAG, computed): dark: text.primary on surface 19.2:1, text.secondary on surface 7.0:1 and on raised 5.8:1, lagoon on black 11.2:1. Light: #111318 on white 18.6:1, #5B6270 on white 6.1:1 and on #EEF0F3 5.4:1. All AA or better. Light theme and notch: notch content keeps the dark-theme text colours because the notch stays black.

**Accent sources (CUS-06), in order of what the owner picks:** fixed colour, album art (M2), wallpaper (ISL-15), Windows accent (UISettings). Every dynamic accent passes a contrast guard: if it's under 3:1 against the surface, lighten (dark theme) or darken (light theme) it in OKLab until it reaches 3:1.

### 2.2 Type
Segoe UI Variable only (Display for titles and big numbers, Text for body). Tabular figures on every changing number. Sentence case everywhere. No all-caps labels.

| Style | Font | Size / line (DIP) | Weight | Use |
|---|---|---|---|---|
| display | Variable Display | 28 / 34 | Semibold | Big numbers (timer, temperature) |
| title | Variable Display | 17 / 22 | Semibold | Track title, card title |
| body | Variable Text | 13 / 18 | Regular | Most content |
| caption | Variable Text | 12 / 16 | Regular | Secondary lines, timestamps |
| compact | Variable Text | 12 / 14 | Semibold | Text inside the collapsed pill |

Icons: Segoe Fluent Icons 16 DIP in content, 14 DIP in the collapsed pill; fallback Segoe MDL2 Assets.

### 2.3 Space and shape
- Spacing grid: 4 DIP (4, 8, 12, 16, 20, 24).
- Expanded card: corner 26, padding 16, gap between blocks 12.
- Tiles and slider tracks: corner 14 *(proposal)*. Buttons inside the island: pill-shaped, 32 DIP tall, hit target ≥32×32.
- Hairline: 1 DIP island.stroke on capsule and expanded; none on the notch (it should melt into the bezel).

## 3. Geometry (SPEC §4.5)
| Shape | Size (DIP) | Placement |
|---|---|---|
| Notch, collapsed | 184 × 30, concave 8 DIP ears | Flush with the top edge, centred |
| Capsule, collapsed | 204 × 34, fully rounded | 6 DIP below the top edge |
| Minimal, collapsed | 56 × 5 bar, fully rounded | 4 DIP below the top edge *(proposal)* |
| Peek *(proposal)* | collapsed width + 76, height + 8 (notch 260 × 38) | Grows from the same anchor |
| Expanded | 420 wide (360–640), 160–340 tall, corner 26 | Same anchor; notch stays flush with the edge |
| Side dock, collapsed *(proposal)* | 30 × 120 vertical pill (minimal: 5 × 56) | Flush with the left or right edge, at the owner's position |
| Side dock, expanded *(proposal)* | 360 × mode height | Opens toward the screen centre, vertically centred on the pill, clamped to the work area |

Expanded height per mode *(proposal)*: Music 180, Command center 300, System status 220, Calendar 260.

Only the shape hit-tests; the rest of the window is transparent to clicks (ISL-01).

## 4. Wireframes

Legend: `▓` notch black, `░` raised tile, `●` accent, `·` window area that passes clicks through.

### 4.1 Collapsed (top dock)
```
Notch                         Capsule                          Minimal
════╗▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓╔════   ·····╭────────────────────╮·····  ·······╭──────╮·······
····╚▓▓ ● Islet       ▓╝····   ·····│ ●  Islet            │·····  ·······╰──────╯·······
                               ·····╰────────────────────╯·····
```
Collapsed content, in priority order: active activity (icon + one short value) > ambient (music bars, timer) > nothing (empty shape). M1 shows the accent dot only.

### 4.2 Peek (hover after the hover delay)
```
════╗▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓╔════
····╚▓▓ ●  Music · Nothing playing ▓╝····
```
One line: mode name and its one-line summary (or the top activity's title). No buttons in peek; click expands.

### 4.3 Expanded (top dock, 420 wide)
```
╭──────────────────────────────────────────────╮
│  Music        Controls    Status    Calendar │  ← mode row; current mode in text.primary + accent underline 2 DIP
│                                              │
│  ░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░  │  ← mode content (placeholders in M1)
│  ░  Nothing playing                       ░  │
│  ░  Start music in any app to see it here ░  │
│  ░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░  │
│                                          ⇲   │  ← resize grip (ISL-04)
╰──────────────────────────────────────────────╯
```
Placeholder bodies in M1 (empty states that invite an action):
- Music: "Nothing playing" / "Start music in any app to see it here."
- Command center: "Controls" / "Volume, brightness and quick toggles arrive here."
- System status: "System status" / "CPU, memory and battery arrive here."
- Calendar: "No calendar yet" / "Add a calendar feed in settings to see today here."

### 4.4 Side dock (right edge)
```
                 ╭──────────────────────────╮ ┃
                 │ Music  Controls  Status … │ ┃▓
                 │  ░░░░░░░░░░░░░░░░░░░░░░  │ ┃▓  ← collapsed vertical pill stays visible
                 │  ░ Nothing playing     ░  │ ┃▓
                 │  ░░░░░░░░░░░░░░░░░░░░░░  │ ┃
                 ╰──────────────────────────╯ ┃
```

### 4.5 Activity (developer menu posts these in M1)
```
════╗▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓╔════     glow in the activity colour (24 DIP, 35%)
····╚▓▓ ⚠  Build failed      2 s   ▓╝····     priority decides who owns the pill
```

## 5. Motion

### 5.1 Springs
| Preset | Response (s) | Damping | Used for |
|---|---|---|---|
| Snappy | 0.30 | 0.86 | Hover peek, press feedback |
| Smooth | 0.45 | 1.00 | Expand, collapse, resize, mode slide, dock change |
| Bouncy | 0.50 | 0.70 | Celebrations only (agent done, achievements) |

The spring animates width, height, corner radius, vertical offset and surface opacity independently. It's retargetable: a new target mid-flight keeps the current velocity (no jumps).

### 5.2 Sequences
- Expand: content fades out 90 ms → shape springs (Smooth) → new content fades in (120 ms) once the shape is ~85% of the way.
- Collapse: content fades out 90 ms → shape springs back.
- Mode switch: old content slides 24 DIP and fades out, new content slides in from the other side (Smooth), shape height springs to the new mode's height.
- Peek: Snappy grow after the hover delay (default 150 ms); leaving a peek collapses after a 300 ms grace. Leaving an expanded island collapses it after the auto-collapse delay (default 3 s, 1–30 s). Pinned never auto-collapses.
- Activity arrival: Snappy pulse (+4% size, then back) and the glow fades to the activity colour over 400 ms. Minimum on screen 1.5 s.
- Hide for fullscreen: 120 ms fade out, no shape motion; return ≤500 ms after fullscreen ends.

### 5.3 Reduced motion and safe mode
- Windows animation effects off (UISettings.AnimationsEnabled false) → no springs; 120 ms opacity cross-fades only.
- Safe graphics mode → same as reduced motion, and no glow.
- Battery-saving mode → glow off.

### 5.4 Performance rules
Render hook attached only while a spring is moving. Brushes and geometries frozen. Glow is a cached bitmap, never a live BlurEffect. Zero render callbacks when idle (HUD shows it).

## 6. Interaction map
| Input | Collapsed | Expanded |
|---|---|---|
| Hover (after delay) | Peek | — |
| Click | Expand | Nothing (buttons inside work); collapse with Esc, a click elsewhere or the auto-collapse delay |
| Double-click | Pin / unpin expanded | — |
| Middle click | Play/pause (M2) | Play/pause (M2) |
| Right click | Island menu: style, dock, pin, settings | Same |
| Wheel | Volume (M5) | Scroll content |
| Shift + wheel | — | Previous / next mode |
| ← / → | — | Previous / next mode (keyboard focus only, see below) |
| Esc / click elsewhere | — | Collapse |
| Alt + drag | Move along the docked edge | Same |
| Ctrl+Alt+I | Open (shows the island first if hidden) | Close |
| Tray menu | Show island / Hide island | Same |

**Focus:** the island never takes focus from a mouse action. When I expand it with the keyboard shortcut, it takes keyboard focus so ←/→, Tab and Esc work, then gives focus back to the previous window on collapse. Owner decision (2026-11-03): this is a setting, "Take keyboard focus when opened with the shortcut", on by default; switching it off keeps the island mouse-only.

## 7. Accessibility
- Every control has an AutomationProperties.Name; the island announces mode changes and activities through UIA live regions.
- Focus ring: 2 DIP accent outline, 2 DIP offset, visible on the black surface.
- Keyboard: everything in the expanded island is reachable with Tab, Enter, Space, ←/→ and Esc.
- Colour is never the only signal: state icons always carry a shape (✓, !, ✕).

## 8. Copy glossary
| Use | Say | Don't say |
|---|---|---|
| Mode names | Music, Agents, Command center, System status, Calendar (mode row: Music, Agents, Controls, Status, Calendar) | Dashboard, Hub |
| Shape names (settings) | Notch, Capsule, Minimal | Dynamic Island, pill thing |
| Show / hide | Show island, Hide island | Toggle |
| Pinning | Pin open, Unpin | Lock |
| Placement | Top, Left, Right; Main display, All displays, Follow active window | Primary monitor (in UI) |
| Fullscreen hide | Hide in fullscreen apps | Game mode |
| Maximized | Use Minimal when a window is maximized | Compact mode |
| Errors | What happened + how to fix ("Ctrl+Alt+I is taken by another app. Choose another shortcut.") | "Oops", "Sorry", "Something went wrong" |

Verbs keep their names through a flow: "Pin open" → "Pinned open".

## 9. Avoid (SPEC §4.8)
ALL-CAPS labels, identical grey-shadow cards, decorative gradients, monospace mini-labels, "→" on buttons, linear easing, tinted near-black notch.

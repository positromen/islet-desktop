# Pet v2 and colour refresh: plan

Source: `Dynamic_Iand/Dynamic island interactive prototype.zip` (owner's design prototype).
- The pet art is `assets/pet`: 44 PNG poses.
- The behaviour and trigger table is in "Islet Top and Pet.dc.html": the `poses` list, `eventPose()`, `next()` and the click, double-click and hover handlers.
- The `uploads` folder in the zip is a copy of the project and is not used.

## What the prototype changes

**Colour.** The new look is monochrome. Islet's teal accent (Lagoon `#2FD3C0`) is not used anywhere.
- The selected tab is a white pill (`#F3F5F7`) with black text.
- Tiles and chips that are on are white with black icons.
- Raised surfaces are `#16181D`.
- Status colours: green `#34C77B` (done), red `#FF4D4F` (failed), amber `#FFB020` (waiting), blue `#7FA2FF` (running). Music keeps the album colours.

**Pet art.** 44 single poses, transparent, feet on the bottom edge.
- Dance has 6 frames (d0–d5, with headphones). Walk has 2 frames (walk, walk2).
- New poses: laptop, charger, music (headphones), droop, sweat, scared, tantrum, sorry, joy, excited, wave, eating, jumpUp, dizzy2, asleep.

**The scale problem (must fix).** Each pose was resized to 300 px tall on its own, so Shin-chan's size changes between poses.
- Measured by face size: sleep is drawn at 1.9×, sit, laptop and nap at about 1.2×, sorry at 1.25×.
- The prototype draws every pose at the same height, so he would balloon every time he sits or lies down.
- The fix: a scale per pose, so the head is the same size in all of them.
  - The face (the largest skin-coloured area) is measured automatically.
  - The outliers are corrected by hand in a reviewed table: back views (climb, wiggle), the blue face (shiver), and the headphone frames (d0–d5, music).
  - Standing full-body poses are 1.0.
  - Checked on a contact sheet drawn at the corrected scale on one taskbar line.

## Event → pose (the prototype's own trigger table, mapped to Islet's real events)

| Islet event | Pose (motion) | Line |
|---|---|---|
| Charger plugged in | charger (bob 1.2 s) | — |
| Battery low (≤ 20%) / very low (< 10%) | droop / shiver (fast shake) | — |
| Battery full | victory | — |
| Music playing (beats detected) | dance: 6 frames, stepped on the beat, otherwise 5 fps | "♪ ♪" |
| New track | excited (quick bob) | — |
| Volume at 100% | dizzy2 (sway) | — |
| Headphones connected | music (headphones pose) | existing line |
| An agent working, or the Agents mode open | laptop (slow bob 1.6 s) | "Typing typing…" |
| Agent needs input (permission or question) | scared (shake) | — |
| Decision approved / denied | victory / sorry | — |
| Agent done | joy (jump) | existing line |
| Tool failed / agent error | tantrum (shake) | existing line |
| High CPU (alert or ≥ 85% for 30 s) | sweat (shake) | "hot" |
| Island opened on Status / Calendar / Controls / Music paused | think (sweat if CPU > 55%) / flowers / sit / sit | — |
| Pointer over the island (peek) | wave | — |
| USB in / out | surprised / tongue | existing |
| Offline / back online | scared / victory | existing |
| Hover over Shin-chan | love (bob, floating hearts) | — |
| Click | one of laugh, tongue, victory, kamen, joy, excited | "Hehehe!", "Beeeh~", "Peace!", "Action beam!", "Wheee!", "Ooh!" |
| Double-click | wiggle (wiggle) | "Buri buri~!" |
| Woken up | surprised | "Huh?! I wasn't sleeping!" |
| Falling asleep (Islet's "sleep after" setting) | yawn → nap → asleep → sleep (breathing, floating Z's) | "*yaaawn*" |
| Drag / thrown / landing / shaken | jumpUp / jump / crouch / dizzy | existing |
| Idle behaviours | walk (main), idle, sit, sassy, laugh, wiggle, eating, think, kamen, tongue, peek, crouch, jumpUp, flowers (walks with them) | "Chocobi!", "Hmph.", "For you~"… |

Motions are ported from the prototype's keyframes, with their amplitude and period:
- bob: 3 px up
- jump: 24 px
- shake: ±2 px and ±3°
- sway: ±4°
- wiggle: ±7°
- breath: 3.5% taller

Islet's own physics stays as it is: drag, throw, gravity, walking at its own pace.

## Tasks
1. **Import.** `scripts/import-pet-v2.py` copies the poses into `Assets/Pets/shinchan` and writes pet.json with each pose's scale and frame list. The current art moves to a "Shin-chan (classic)" choice. Check: the contact sheet at the corrected scale.
2. **Clips and motion.**
   - SpriteClips and SpriteVisual learn per-pose scale, multi-frame dance and walk, and the motion styles.
   - The Z and heart effects.
   - Check: unit tests for the clip mapping and motion maths; every pose shown through `--dev pet-pose-<name>`.
3. **Events.** PetReactions and PetController use the table above (charging, battery, dance, laptop, scared, joy, tantrum, sweat, love, click, double-click, sleep sequence). Check: each event fired through the existing developer actions, plus a replayed agent, with screenshots.
4. **Colour refresh.** The monochrome selection (tabs, tiles, chips, the Calendar and Timers pages) and the new status colours across the island. The accent setting keeps working for anyone who picks a colour. Check: screenshots of every mode.
5. **Measure.** Idle CPU with the pet asleep and while dancing, memory (about +5 MB of decoded frames), and the full test suite.

## Decisions to confirm
- The new art replaces the current Shin-chan as the default, with the old set kept as "Shin-chan (classic)". The Shin-chan art is third-party IP, as before (DECISIONS.md 2026-11-03), and stays out of any public push.
- The monochrome look becomes the default; the teal accent stays available in settings.
- The prototype falls asleep after 30 s; Islet keeps its own "sleep after" setting (default 5 min), with the prototype's yawn → nap → asleep → sleep sequence.

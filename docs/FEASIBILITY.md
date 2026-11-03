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

"""Generates Islet's bundled notification sounds (ACT-15) from plain sine tones.

Everything is synthesised here, so the sounds are original and ship under the repo's licence.
Run: python scripts/make-sounds.py   (writes src/Islet.App/Assets/Sounds/*.wav)
Output: 44.1 kHz, 16-bit, mono, peaks at about -6 dBFS, short fades so nothing clicks.
"""
import math
import os
import struct
import wave

RATE = 44100
PEAK = 0.5  # about -6 dBFS
OUT = os.path.join(os.path.dirname(__file__), "..", "src", "Islet.App", "Assets", "Sounds")


def tone(freq, seconds, decay=6.0, partials=((1.0, 1.0),), attack=0.004):
    """A note: a few partials (ratio, weight) under an exponential decay with a short attack."""
    n = int(RATE * seconds)
    out = []
    for i in range(n):
        t = i / RATE
        env = math.exp(-decay * t) * min(1.0, t / attack)
        s = sum(w * math.sin(2 * math.pi * freq * r * t) for r, w in partials)
        out.append(env * s / sum(w for _, w in partials))
    # A 10 ms fade at the end so a cut note never clicks.
    fade = min(n, int(RATE * 0.01))
    for i in range(fade):
        out[n - fade + i] *= 1 - i / fade
    return out


def silence(seconds):
    return [0.0] * int(RATE * seconds)


def mix_at(base, sound, start):
    """Adds `sound` into `base` from `start` seconds (base grows if needed)."""
    offset = int(RATE * start)
    need = offset + len(sound)
    if len(base) < need:
        base.extend([0.0] * (need - len(base)))
    for i, s in enumerate(sound):
        base[offset + i] += s
    return base


def write(name, samples):
    top = max(abs(s) for s in samples) or 1.0
    frames = b"".join(struct.pack("<h", int(max(-1.0, min(1.0, s / top * PEAK)) * 32767)) for s in samples)
    path = os.path.join(OUT, name + ".wav")
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(frames)
    print(f"{name}.wav  {len(samples) / RATE:.2f} s")


BELL = ((1.0, 1.0), (2.0, 0.35), (2.76, 0.18))  # a soft bell: fundamental, octave, inharmonic partial
WARM = ((1.0, 1.0), (2.0, 0.2))


def main():
    os.makedirs(OUT, exist_ok=True)
    # chime: the default; one bell note with a quieter fifth above it.
    write("chime", mix_at(tone(880.0, 0.9, 5.0, BELL), [s * 0.45 for s in tone(1318.5, 0.7, 6.5, BELL)], 0.06))
    # done: a rising major third, C6 then E6.
    write("done", mix_at(tone(1046.5, 0.5, 7.0, BELL), tone(1318.5, 0.6, 6.0, BELL), 0.11))
    # attention: two short, even A5 taps (an agent is waiting).
    write("attention", mix_at(tone(880.0, 0.22, 14.0, WARM), tone(880.0, 0.3, 12.0, WARM), 0.16))
    # error: a falling fourth, low and short.
    write("error", mix_at(tone(392.0, 0.3, 9.0, WARM), tone(293.7, 0.45, 7.0, WARM), 0.14))
    # timer: three bright beeps, twice.
    beeps = []
    for k in range(6):
        mix_at(beeps, tone(1568.0, 0.11, 10.0, WARM), (k % 3) * 0.16 + (k // 3) * 0.7)
    write("timer", beeps + silence(0.05))
    # soft: one quiet low bell for Low-priority sources.
    write("soft", [s * 0.6 for s in tone(659.3, 0.5, 8.0, BELL)])


if __name__ == "__main__":
    main()

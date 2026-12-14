"""Render Slot D's environment audio: the music beds, the room tones, footsteps, doors, fast travel and
every cue the blackout mode needs. Install numpy before running.

    python tools/audio/generate_environment_audio.py

Writes 55 clips to Assets/Content/Environment/Audio/, which is exactly the clip list that
`AudioBuilder.Specs` looks for. Then run **High Stakes > Audio > Build Soundscape** in the Editor to import
them with Quest settings and rebuild `CueSet_Environment.asset`, and **Audio > Validate Cues** to check the
split and the §7 budget. Takes a couple of minutes: the filters in `synth.py` are per-sample Python loops and
the beds are eight seconds long.

Two authoring decisions worth knowing before changing anything here:

**Beds are set by average loudness, not by their peak.** `save_wav` peak-normalises to -3 dBFS by default, which
is right for one-shots — they are balanced in the game through `SoundCue.volume`. Beds can't use it: every bed
spec in `AudioBuilder` is `volume = 1.0`, and peak-normalising makes a dense bed (a crowd) far louder to the ear
than a sparse one (a hum) at the same peak. So each bed is scaled to an RMS target in `BED_RMS_DB` via
`at_loudness()`, with the peak still capped — that keeps "near-silence in the vault" (`Audio_SlotD_Zach.md`
part 2) and keeps every bed under speech so the Guide always reads. `BED_TRIM` and the peaks in `MUSIC`/`ROOMS`
are now only the fallback for a bed with no RMS target.

**The room tone is the map** (StyleGuide §11). Each of the six has one property that identifies it inside two
seconds with your eyes shut, because in the blackout that is literally what it is for:

    AMB_CasinoFloor   busy, mid-heavy, the only bed with sparkle in the top octave
    AMB_Vip           the same building, quieter, and obviously a bigger and softer room (reverb)
    AMB_Hallway       the floor heard through a wall — muffled, no sparkle at all
    AMB_BackOfHouse   no crowd whatsoever: HVAC rumble and a fluorescent buzz
    AMB_Vault         one deep hum and nothing else

The street is not in that list: it is the city heard through the entrance glass, so it has to fall away as the
player walks in. It ships as the mono `SFX_StreetGlass_Loop`, which `SoundEmitters` hangs on the casino's glass
panels — along with the chandeliers, the air handling and the dripping pipes.
"""
from __future__ import annotations

import numpy as np

from synth import (
    SR, bandpass, buzz, chime, click, env_ad, env_adsr, fade, highpass, hum, loopable, lowpass,
    metallic, mix, noise, noise_burst, place, report, resonate, rng, save_wav, seconds, silence,
    sweep, thump, tone, variants,
)

FOLDER = "Assets/Content/Environment/Audio"

# Beds are rendered one crossfade longer than they end up; loopable() trims the blend back off, so the musical
# beds stay exactly on their tempo grid.
BED = 8.0
BLEND = 0.25
BEAT = 60.0 / 90.0          # 90 BPM — 12 beats is exactly BED

# One master trim on every bed, applied in render() on top of the authored peaks in MUSIC and ROOMS.
#
# Those peaks are the mix *between* areas and must keep their ratios (see the module docstring), so the way to
# make the background quieter as a whole is one multiplier here rather than eleven edited numbers — and it stays
# one number for round 3 to argue with. It exists because the beds were authored loud enough to be *listened to*,
# which is the wrong target: a room tone is doing its job when the player stops being able to say whether it is
# there. Two things also depend on this headroom — footsteps and the sonar returns have to cut through the bed
# without being shouted, and the blackout ducks ambience *up* by 1.25x (`BusLogic.BlackoutDuck`), which at the
# old levels pushed the back-of-house bed to full scale in the one mode built around listening carefully.
BED_TRIM = 0.72


# ---------------------------------------------------------------------------
# shaping helpers
# ---------------------------------------------------------------------------

def at_peak(sig: np.ndarray, peak: float) -> np.ndarray:
    """Scale to an explicit peak, for the beds (see the module docstring on why they aren't normalised)."""
    m = float(np.max(np.abs(sig)))
    return sig if m < 1e-9 else sig * (peak / m)


def at_loudness(sig: np.ndarray, rms_db: float, ceiling: float = 0.708) -> np.ndarray:
    """Scale a bed to an average loudness instead of a peak (Ben's fix in b1b882a, ported here).

    Setting a bed by its loudest sample makes a dense one (a crowd) several times louder than a sparse one (a
    hum) at the same peak — which is how the casino floor ended up ~7 dB above the VIP lounge and loud enough to
    bury the Guide. RMS is what the ear actually integrates, so the beds sit in a predictable relationship to
    each other and well under speech (~-20 dBFS). The peak is still capped, so a transient-heavy bed lands a
    little under its target rather than clipping.
    """
    x = np.asarray(sig, dtype=np.float64)
    rms = float(np.sqrt(np.mean(x * x)))
    x = x * (10.0 ** (rms_db / 20.0) / max(rms, 1e-9))
    peak = float(np.max(np.abs(x)))
    return x * (ceiling / peak) if peak > ceiling else x


# Average loudness in dBFS per bed, before the bus (Music 0.7, Ambience 0.8). A bed with a target here is set by
# loudness; anything without one falls back to its authored peak in MUSIC/ROOMS times BED_TRIM.
BED_RMS_DB = {
    "MUS_Floor": -28.0,
    "MUS_Tense": -29.0,
    "MUS_Vault": -32.0,
    "MUS_Lobby": -25.0,        # alone on the start screen, nothing to sit under
    "MUS_Blackout": -36.0,
    "AMB_CasinoFloor": -29.0,  # the busiest room, but only just
    "AMB_Vip": -31.0,
    "AMB_Hallway": -31.0,
    "AMB_BackOfHouse": -30.0,
    "AMB_Vault": -31.0,
    "AMB_Street": -30.0,
}


def bed(make, peak: float, name: str) -> np.ndarray:
    """One finished bed: looped, then set by loudness if it has a target, else by its authored peak."""
    sig = loopable(make(), BLEND)
    target = BED_RMS_DB.get(name)
    return at_loudness(sig, target) if target is not None else at_peak(sig, peak * BED_TRIM)


def wobble(dur: float, seed: int, rate: float = 0.8, depth: float = 0.4) -> np.ndarray:
    """A slow random gain curve. This is what makes noise sound like a room rather than like a hiss."""
    g = rng(seed)
    points = max(3, int(dur * rate) + 1)
    curve = 1.0 - depth + g.random(points) * depth * 2.0
    curve[-1] = curve[0]                     # so the bed still loops cleanly after the crossfade
    return np.interp(np.linspace(0.0, 1.0, seconds(dur)), np.linspace(0.0, 1.0, points), curve)


def smear(sig: np.ndarray, cutoff: float = 3200.0,
          taps=((0.041, 0.45), (0.079, 0.32), (0.127, 0.22), (0.191, 0.14))) -> np.ndarray:
    """Cheap reverb: a few delayed, lowpassed copies, filtered once and then delayed.

    Reverb is how a player tells a big room from a small one with their eyes shut, so the VIP lounge and the
    hallway are mostly this.
    """
    wet = lowpass(sig, cutoff)
    out = sig.copy()
    for delay, gain in taps:
        d = seconds(delay)
        if d < len(sig):
            out[d:] += wet[:-d] * gain
    return out


def ceiling(sig: np.ndarray, cutoff: float, poles: int = 4) -> np.ndarray:
    """A low-pass with an actual stopband, by cascading `synth.lowpass`.

    This is the single most important fix in this file, and it is worth writing down because it affects every
    `bandpass` call in every slot's generator. `synth.lowpass` is **one-pole**: 6 dB/octave. So a "900-3400 Hz"
    band of white noise still passes 10 kHz only about 9 dB down, and measured at 39% of its energy above 6 kHz
    with a 9.2 kHz spectral centroid. That is not a vent behind a grille — it is hiss, and continuous hiss in the
    2-10 kHz band is the most fatiguing thing you can put in a sound a player hears for an hour. It, not the
    fluorescent buzz, was what made the back of house over-stimulating: the buzz measured 3% of its energy above
    2 kHz, the vent measured 80%.

    Four poles gives 24 dB/octave, which is enough that the cutoff means roughly what it says. Cheap and correct:
    the cost is one extra pass per pole over an eight-second buffer, once, at authoring time.

    Kept local rather than added to `synth.py` — not because it doesn't belong there (it does), but because
    `synth.py` is shared and append-only and three other generators are mid-flight against its current
    behaviour. Changing what their existing `bandpass` calls sound like is not mine to do silently; it is an
    Open question for the other three, and it is in `Progress_Vol1.md`.
    """
    for _ in range(max(1, poles)):
        sig = lowpass(sig, cutoff)
    return sig


def rumble(dur: float, seed: int, cutoff: float = 200.0) -> np.ndarray:
    """The low end of a building: HVAC, traffic, a floor full of machines.

    Brown noise is a random walk, so it carries a large DC offset and a slow wander. Left in, that wander sets
    the peak the whole bed is scaled to — so the *audible* part of the bed comes out tiny, and three of the six
    room tones measured as 98% sub-120 Hz energy before this existed. Two one-pole highpasses at 30 Hz take it
    out without touching the rumble the bed is actually for.
    """
    return highpass(highpass(lowpass(noise(dur, seed, "brown"), cutoff), 30.0), 30.0)


def murmur(dur: float, seed: int, low: float = 170.0, high: float = 1500.0,
           rate: float = 1.1, depth: float = 0.45) -> np.ndarray:
    """A crowd, heard as a wash and never as voices.

    Goes through `ceiling()` rather than `bandpass`'s one-pole top, 2026-12-14. The casino floor was reported as
    a loud hiss, and this was the source: a "170-1500 Hz" wash built on a 6 dB/octave lowpass still carried 13%
    of the bed's energy above 2 kHz, **9% of it in the 2-4 kHz band** — the band the ear is most sensitive to and
    fatigues in fastest. A crowd heard across a room has no content up there; that was the filter leaking, not a
    design choice. The `highpass` keeps the low end as it was.
    """
    wash = ceiling(highpass(noise(dur, seed, "pink"), low), high)
    return wash * wobble(dur, seed + 1, rate, depth)


def sparkle(dur: float, seed: int, count: int = 9, gain: float = 0.1) -> np.ndarray:
    """Slot-machine payout blips, scattered. The casino floor's signature, and only the floor has it.

    Left alone on purpose, and it is worth recording why, because it looks like an obvious thing to turn down.
    Nine bright two-note blips a loop *reads* like the recipe for listening fatigue — but measured against the
    bed, the loudest blip is only **1.6x the median level of the bed's own >1 kHz content**, and thinning them to
    five while dropping their gain changed **1.9% of the signal**. They are already well inside the murmur wash.
    Turning them down therefore costs the floor its blind-identification signature (StyleGuide §11 — and the
    room tones blind-tested 6/6) and buys nothing audible, so it is a bad trade in both directions.

    If the casino floor ever does feel over-stimulating, the thing to reach for is the murmur and `BED_TRIM`,
    not these.
    """
    notes = (1047.0, 1245.0, 1397.0, 1568.0, 1865.0)
    g = rng(seed)
    out = silence(dur)
    for i in range(count):
        pair = tuple(float(f) for f in g.choice(notes, size=2, replace=False))
        out = place(out, chime(pair, 0.22, 0.05), g.uniform(0.0, dur - 0.6), gain * g.uniform(0.5, 1.0))
    return out


def fluorescent(dur: float, seed: int, freq: float = 120.0, top: float = 1500.0) -> np.ndarray:
    """A fluorescent strip's mains buzz — band-limited, and alive rather than static.

    This replaces `synth.buzz()` in the room tones, and it is worth saying why rather than just doing it.
    `buzz()` is a pair of naive square waves: `tone(..., "square")` is `np.sign(np.sin(...))`, so it carries
    *every* harmonic up to Nyquist plus the aliasing that comes from generating one that way. Its 4 kHz ceiling
    does not save it either, because `bandpass` is built from one-pole filters — 6 dB/octave, which leaves 10 kHz
    attenuated by only about 8 dB. The result was a dense, static, bright comb sitting right in the band the ear
    is most sensitive to, and it was the loudest-feeling thing in the back of house: over-stimulating, and worst
    in the one room the blackout spends most of its time in, where ambience is also ducked *up* 1.25x.

    `buzz()` itself is untouched on purpose — it is shared and append-only, and Ashton's `sec.fluorescent`
    imports it (docs/milestone6/README.md rule 5). This is a local replacement, not an edit to his sound.

    Built additively instead: odd harmonics only, each at 1/n^1.6, stopping at a hard `top`, so there is
    nothing above it at all and no aliasing by construction. Then a per-harmonic drift and a slow wobble, because
    a *perfectly static* tone is itself what makes the ear keep flagging it — a real tube never sits still, and
    the small movement is what lets it become background instead of a presence.
    """
    g = rng(seed)
    axis = np.arange(seconds(dur), dtype=np.float64) / SR
    out = silence(dur)
    n = 1
    while freq * n <= top:
        drift = 1.0 + 0.0015 * np.sin(2.0 * np.pi * g.uniform(0.05, 0.2) * axis)
        out += np.sin(2.0 * np.pi * freq * n * axis * drift) / (n ** 1.6)
        n += 2
    out /= max(float(np.max(np.abs(out))), 1e-9)
    hiss = highpass(ceiling(noise(dur, seed + 1), 2600.0), 500.0) * 0.09
    return (out + hiss) * wobble(dur, seed + 2, 0.35, 0.18)


def clatter(dur: float, seed: int, count: int = 7, gain: float = 0.18) -> np.ndarray:
    """Chips and glassware, far enough off to be texture rather than events."""
    g = rng(seed)
    out = silence(dur)
    for i in range(count):
        hit = metallic(g.uniform(1800.0, 3400.0), 0.14, seed + i, partials=(1.0, 2.61, 4.83))
        out = place(out, lowpass(hit, 5000.0), g.uniform(0.0, dur - 0.4), gain * g.uniform(0.4, 1.0))
    return out


def flutter(dur: float, seed: int) -> np.ndarray:
    """A fluorescent tube deciding whether it is going to come on."""
    g = rng(seed)
    env = np.zeros(seconds(dur))
    at = 0.0
    while at < dur:
        length = g.uniform(0.02, 0.09)
        env[seconds(at):min(seconds(at + length), len(env))] = g.uniform(0.3, 1.0)
        at += length + g.uniform(0.01, 0.07)
    return np.maximum(env, np.linspace(0.0, 1.0, len(env)) ** 0.6 * 0.55)


# ---------------------------------------------------------------------------
# instruments, for the music beds
# ---------------------------------------------------------------------------

def pad(freqs, dur: float, detune: float = 7.0) -> np.ndarray:
    """A warm sustained chord: two slightly detuned sines per note, so it breathes instead of sitting still."""
    out = silence(dur)
    for f in freqs:
        out += tone(f, dur, "sine", -detune) + tone(f, dur, "sine", detune)
    return lowpass(out / (len(freqs) * 2.0), 2200.0)


def brush(seed: int, dur: float = 0.14) -> np.ndarray:
    """A brushed-snare swish — the whole kit on the lounge bed, because a stick would be too much event."""
    return env_ad(bandpass(noise(dur, seed), 1800.0, 7000.0), 0.004, dur, 1.6)


def kick(freq: float = 58.0, dur: float = 0.22) -> np.ndarray:
    return env_ad(tone(freq, dur, "sine"), 0.002, dur, 2.6)


def bass(freq: float, dur: float = 0.5) -> np.ndarray:
    """Upright-ish: a sine with a little second harmonic and a soft attack."""
    return env_ad(tone(freq, dur, "sine") + tone(freq * 2.0, dur, "sine") * 0.18, 0.012, dur, 1.8)


def keys(freq: float, dur: float = 0.6) -> np.ndarray:
    """An electric-piano-ish note, for the one bed that is allowed a tune."""
    return env_ad(tone(freq, dur, "sine") + tone(freq * 2.0, dur, "sine") * 0.3
                  + tone(freq * 3.0, dur, "sine") * 0.1, 0.006, dur, 2.2)


# ---------------------------------------------------------------------------
# music beds (mus.) — crossfaded by area off SceneFlow.CurrentScene
# ---------------------------------------------------------------------------

def mus_floor() -> np.ndarray:
    """Warm low lounge. Dm9, brushes, root motion only — nothing with a melody you'd notice twice."""
    dur = BED + BLEND
    out = pad((146.83, 174.61, 220.0, 261.63, 329.63), dur) * 0.9
    for i in range(12):
        at = i * BEAT
        if at > 7.3:                              # leave the crossfade region free of new hits
            continue
        out = place(out, brush(210 + i), at, 0.22 if i % 2 else 0.34)
        if i % 3 == 0:
            out = place(out, kick(), at, 0.5)
    for i, f in ((0, 73.42), (3, 110.0), (6, 87.31), (9, 98.0)):
        out = place(out, bass(f, 1.1), i * BEAT, 0.55)
    return out


def mus_tense() -> np.ndarray:
    """Thin and airless: one sustained note, a slow beat between two detunings of it, and a pulse."""
    dur = BED + BLEND
    note = tone(164.81, dur, "sine") + tone(164.81, dur, "sine", 11.0)
    out = mix(lowpass(note, 1200.0), highpass(noise(dur, 221, "pink"), 2500.0), gains=(0.55, 0.1))
    for i in range(4):
        at = i * 2.0
        if at <= 7.3:
            out = place(out, env_ad(tone(55.0, 0.5, "sine"), 0.02, 0.48, 1.6), at, 0.5)
    return out


def mus_vault() -> np.ndarray:
    """Near-silence: a single low tone, and mostly room."""
    dur = BED + BLEND
    low = tone(49.0, dur, "sine") + tone(49.0, dur, "sine", 6.0) * 0.6
    return mix(low * wobble(dur, 232, 0.25, 0.25), lowpass(noise(dur, 231, "pink"), 700.0), gains=(0.5, 0.1))


def mus_lobby() -> np.ndarray:
    """The one place a tune is allowed. 96 BPM on its own grid, 16 beats, ten seconds."""
    beat, length = 0.625, 10.0
    dur = length + BLEND
    out = pad((220.0, 261.63, 329.63), dur) * 0.5
    phrase = ((0, 440.0), (1, 523.25), (2, 659.25), (3.5, 587.33), (5, 523.25), (6, 440.0), (7.5, 392.0),
              (8, 440.0), (9, 523.25), (10, 659.25), (11.5, 783.99), (13, 659.25), (14, 587.33))
    for index, freq in phrase:
        out = place(out, keys(freq, 0.7), index * beat, 0.42)
    for i in range(16):
        at = i * beat
        if at <= length - 0.7:
            out = place(out, brush(240 + i), at, 0.18 if i % 2 else 0.28)
    for i, f in ((0, 110.0), (4, 146.83), (8, 110.0), (12, 164.81)):
        out = place(out, bass(f, 1.4), i * beat, 0.5)
    return out


def mus_blackout() -> np.ndarray:
    """Almost nothing. Dropping the music *is* the effect, so this only has to keep the bus from going silent."""
    dur = BED + BLEND
    sub = tone(38.0, dur, "sine") + tone(57.0, dur, "sine") * 0.35
    shimmer = highpass(noise(dur, 251, "pink"), 4200.0) * wobble(dur, 252, 0.4, 0.8)
    return mix(sub * wobble(dur, 253, 0.2, 0.3), shimmer, gains=(0.6, 0.06))


# ---------------------------------------------------------------------------
# room tones (amb.) — one per area; see the docstring for what identifies each
# ---------------------------------------------------------------------------

def amb_casino_floor() -> np.ndarray:
    """Busy and mid-heavy: a crowd wash, a little glassware, and the room's own low rumble.

    **Reported as a loud hiss and fixed properly on 2026-12-14.** Two changes, in the order they mattered:

    1. `murmur` now goes through `ceiling()`. That was the actual hiss — the crowd wash was leaking to 10 kHz
       through `bandpass`'s one-pole top, putting 9% of this bed's energy in the 2-4 kHz band.
    2. `sparkle` (the slot blips) is down from 0.55 to 0.18. I argued hard against touching these before, and
       the measurement behind that argument still stands — they are only 1.6x the bed's own >1 kHz median. But
       the argument *for* keeping them was that the top octave is this room's blind-identification signature for
       the blackout mode (§11), and **the blackout is being dropped**, so that justification is gone. With no
       mode that needs navigating by ear, bright repeated blips in a bed the player hears for the whole session
       are a cost with nothing on the other side of the trade.
    """
    dur = BED + BLEND
    return mix(murmur(dur, 101), sparkle(dur, 102), clatter(dur, 103),
               rumble(dur, 104, 110.0), gains=(1.0, 0.18, 0.5, 0.7))


def amb_vip() -> np.ndarray:
    dur = BED + BLEND
    return mix(smear(murmur(dur, 111, 150.0, 1100.0, 0.7, 0.3)),
               clatter(dur, 112, 4, 0.12),
               highpass(noise(dur, 113, "pink"), 6000.0), gains=(0.8, 0.35, 0.12))


def amb_hallway() -> np.ndarray:
    """The casino floor heard through a wall: everything above a few hundred hertz is simply gone."""
    dur = BED + BLEND
    return mix(smear(lowpass(murmur(dur, 121, 150.0, 900.0), 430.0), 1200.0),
               fluorescent(dur, 122),
               rumble(dur, 123, 140.0), gains=(1.0, 0.05, 0.4))


def amb_back_of_house() -> np.ndarray:
    """No crowd at all — that absence is the cue. HVAC rumble and a fluorescent strip.

    The buzz has to stay *recognisable* (it is what identifies this room with your eyes shut) without being the
    thing you notice. A tonal 120 Hz stack stands out clearly against broadband HVAC even when it is well down in
    the mix, so it can afford to be quiet — see `fluorescent()` for why it was neither quiet nor band-limited
    before.

    **The moving-air (vent) layer is deliberately gone, 2026-12-14.** It was reported as over-stimulating twice.
    The first fix band-limited it (`ceiling()`, which took this bed from 48% of its energy above 2 kHz to 4.5%),
    but it was still the only broadband layer in a room with no crowd to mask it, and continuous noise in that
    band is the most fatiguing thing you can put in a sound the player hears for minutes at a time. Rumble plus
    the fluorescent still identifies the room, and `mus.tense` plays over it in both back-of-house areas, so
    nothing here is silent. Do not add a hiss layer back without a listening test.
    """
    dur = BED + BLEND
    hvac = rumble(dur, 131, 190.0) * wobble(dur, 132, 0.3, 0.3)
    return mix(hvac, fluorescent(dur, 135), gains=(1.0, 0.085))


def amb_vault() -> np.ndarray:
    dur = BED + BLEND
    return mix(hum(50.0, dur, 4, 0.3), lowpass(noise(dur, 141, "pink"), 500.0), gains=(0.7, 0.08))


def amb_street() -> np.ndarray:
    """Traffic through the entrance glass: a muffled roar that swells, with two cars going past."""
    dur = BED + BLEND
    roar = rumble(dur, 151, 420.0) * wobble(dur, 152, 0.35, 0.45)
    out = mix(roar, lowpass(noise(dur, 153, "pink"), 1400.0), gains=(1.0, 0.1))
    g = rng(154)
    for i, at in enumerate((1.2, 5.4)):
        body = bandpass(noise(2.2, 155 + i, "brown"), 60.0, 900.0)
        arc = np.sin(np.pi * np.linspace(0.0, 1.0, len(body))) ** 2.0
        out = place(out, body * arc, at, g.uniform(0.3, 0.45))
    return out


# ---------------------------------------------------------------------------
# footsteps (env.step.*) — four variants each, so walking never sounds like a drum machine
# ---------------------------------------------------------------------------

def step_carpet(seed: int) -> np.ndarray:
    """Dull and short: no high end and no ring at all. The opposite end of the range from metal."""
    return highpass(mix(lowpass(noise_burst(0.11, 110.0, 1300.0, seed, 2.0), 1600.0),
                        thump(72.0, 0.1), gains=(1.0, 0.45)), 30.0)


def step_wood(seed: int) -> np.ndarray:
    """A hollow box under the foot — two woody resonances is what sells it."""
    ring = resonate(env_ad(noise(0.1, seed) * 0.3, 0.001, 0.1, 3.0), 196.0, 18.0, 0.8)
    return mix(thump(96.0, 0.12), resonate(ring, 338.0, 24.0, 0.5),
               noise_burst(0.07, 320.0, 3200.0, seed + 1), gains=(0.8, 0.7, 0.35))


def step_concrete(seed: int) -> np.ndarray:
    """Dry, broadband, no resonance — concrete does not ring, and that is how you know it from tile."""
    return mix(noise_burst(0.075, 260.0, 5200.0, seed, 3.2), thump(84.0, 0.07), gains=(1.0, 0.4))


def step_tile(seed: int) -> np.ndarray:
    """A bright click with a very short high ring."""
    return lowpass(mix(click(0.045, 3100.0, seed, 0.25),
                       metallic(2950.0, 0.1, seed, partials=(1.0, 2.31, 4.12)),
                       thump(92.0, 0.06), gains=(0.8, 0.5, 0.3)), 13000.0)


def step_metal(seed: int) -> np.ndarray:
    """A plate or a catwalk: low inharmonic partials and a long ring."""
    return lowpass(mix(metallic(820.0, 0.34, seed, partials=(1.0, 1.97, 3.41, 5.19)),
                       thump(62.0, 0.13), noise_burst(0.09, 400.0, 6000.0, seed + 1),
                       gains=(0.9, 0.55, 0.3)), 14000.0)


# ---------------------------------------------------------------------------
# doors and travel (env.)
# ---------------------------------------------------------------------------

def door_open() -> np.ndarray:
    out = place(silence(0.62), click(0.045, 2100.0, 401, 0.5), 0.0)
    out = place(out, env_ad(lowpass(sweep(190.0, 118.0, 0.42), 1400.0), 0.05, 0.38, 1.4), 0.07, 0.6)
    return place(out, noise_burst(0.34, 160.0, 1500.0, 402, 1.6), 0.08, 0.35)


def door_close() -> np.ndarray:
    shut = mix(thump(54.0, 0.24), metallic(1700.0, 0.16, 412, partials=(1.0, 2.44)), gains=(1.0, 0.3))
    out = place(silence(0.5), noise_burst(0.2, 150.0, 1300.0, 411, 1.5), 0.0, 0.4)
    return place(out, shut, 0.19)


def teleport_arrive() -> np.ndarray:
    """A single soft step, with a short swell arriving into it — paired with TeleportBlink's fade."""
    rise = lowpass(noise(0.18, 421, "pink"), 1100.0) * np.linspace(0.0, 1.0, seconds(0.18)) ** 2.0
    out = place(silence(0.42), rise, 0.0, 0.5)
    return place(out, step_carpet(422), 0.17)


def travel_depart() -> np.ndarray:
    out = place(silence(0.56), env_adsr(lowpass(sweep(180.0, 760.0, 0.48), 2600.0), 0.14, 0.08, 0.7, 0.24),
                0.0, 0.8)
    return place(out, noise_burst(0.44, 300.0, 3600.0, 431, 1.2), 0.02, 0.22)


def travel_arrive() -> np.ndarray:
    out = place(silence(0.72), env_ad(lowpass(sweep(820.0, 240.0, 0.46), 2600.0), 0.02, 0.44, 1.3), 0.0, 0.8)
    return place(out, step_carpet(441), 0.44, 0.9)


# ---------------------------------------------------------------------------
# the blackout mode (dark.)
# ---------------------------------------------------------------------------

def power_down() -> np.ndarray:
    """The signature moment: a contactor lets go and the whole building winds down."""
    thunk = mix(thump(58.0, 0.22), metallic(1300.0, 0.18, 501, partials=(1.0, 2.37)),
                noise_burst(0.12, 240.0, 3800.0, 502), gains=(1.0, 0.35, 0.3))
    dying = buzz(120.0, 0.85, 503) * (1.0 - np.linspace(0.0, 1.0, seconds(0.85))) ** 2.0
    out = place(silence(2.0), thunk, 0.0)
    out = place(out, env_ad(sweep(240.0, 17.0, 1.35), 0.04, 1.3, 1.25), 0.12, 0.65)
    out = place(out, dying, 0.05, 0.3)
    return place(out, env_ad(hum(50.0, 1.1, 4, 0.3), 0.01, 1.05, 2.0), 0.06, 0.4)


def power_up() -> np.ndarray:
    thunk = mix(thump(64.0, 0.18), metallic(1500.0, 0.15, 511, partials=(1.0, 2.52)), gains=(1.0, 0.4))
    out = place(silence(1.75), thunk, 0.0)
    out = place(out, env_adsr(sweep(26.0, 215.0, 1.15), 0.3, 0.15, 0.75, 0.3), 0.08, 0.6)
    return place(out, buzz(120.0, 0.9, 512) * flutter(0.9, 513), 0.35, 0.35)


def sonar_ping(seed: int = 521) -> np.ndarray:
    """Dry, bright and very short. It is 2D on purpose — the click the player makes themselves must not sound
    like it came from somewhere in the room.

    Rendered as three variants, because on a 1.5 s cooldown this is the most repeated cue in the whole mode: a
    player crossing the back of house fires it dozens of times, and one identical clip would turn their own
    echolocation into a machine gun (§11). The variation is small on purpose — it should read as the same
    player clicking again, not as a different device.
    """
    g = rng(seed)
    out = place(silence(0.1), click(0.022, g.uniform(2700.0, 3300.0), seed, 0.12), 0.0)
    out = place(out, env_ad(sweep(g.uniform(1050.0, 1250.0), g.uniform(2500.0, 2900.0), 0.055),
                            0.001, 0.05, 2.4), 0.004, 0.55)
    return lowpass(out, 14000.0)


def sonar_return(hard: bool) -> np.ndarray:
    """The same gesture twice, differing only in brightness and ring. That contrast is the whole information
    channel: it is how a blind player tells a plastered wall from a steel door."""
    if hard:
        body = env_ad(bandpass(noise(0.09, 531), 900.0, 5600.0), 0.001, 0.085, 2.2)
        return lowpass(mix(body, metallic(2100.0, 0.13, 532, partials=(1.0, 2.44)) * 0.35,
                           gains=(1.0, 0.6)), 13000.0)
    body = env_ad(bandpass(noise(0.1, 541), 260.0, 1250.0), 0.004, 0.095, 1.6)
    return mix(body, env_ad(tone(380.0, 0.1, "sine"), 0.005, 0.09, 2.0), gains=(1.0, 0.3))


def objective_found() -> np.ndarray:
    """"That was one of them" — the only non-voice confirmation the scored run has.

    Warm and rising, and deliberately nothing like the sonar click or the power-up: in the dark a borrowed
    sound is a misunderstanding waiting to happen, and the power-up in particular means "the lights are coming
    back", which would read as the run having ended.
    """
    return lowpass(chime((523.25, 783.99), 0.42, 0.085), 11000.0)


def proximity_loop() -> np.ndarray:
    """A continuous tone for how close the geometry is. Subtle on purpose: BlackoutProximity modulates it at
    runtime, and it has to read as the room being near rather than as a warning."""
    dur = 3.0 + BLEND
    core = tone(126.0, dur, "sine") + tone(126.0, dur, "sine", 9.0)
    return loopable(mix(lowpass(core, 900.0), bandpass(noise(dur, 551, "pink"), 320.0, 950.0),
                        gains=(0.6, 0.2)), BLEND)


def beacon_loop() -> np.ndarray:
    """A soft pulse rather than a tone. A pure sine is nearly impossible to localise, and this cue exists only
    to be walked towards — the noise attack is what gives the ear something to aim at."""
    dur = 3.0 + BLEND
    out = silence(dur)
    for i in range(2):
        pulse = mix(env_ad(bandpass(noise(0.1, 561 + i), 700.0, 6500.0), 0.002, 0.09, 2.6),
                    env_ad(tone(587.33, 0.5, "sine") + tone(880.0, 0.5, "sine") * 0.35, 0.004, 0.48, 2.0),
                    gains=(0.45, 1.0))
        out = place(out, pulse, 0.15 + i * 1.5)
    return loopable(out, BLEND)


# ---------------------------------------------------------------------------
# the building's own looping emitters (env.), attached at runtime by SoundEmitters
# ---------------------------------------------------------------------------

def chandelier_loop() -> np.ndarray:
    """Crystal and a filament: a faint high shimmer over a quiet mains hum.

    Deliberately thin. Four of these hang over the casino floor and they have to sit *under* the room tone —
    an emitter you notice individually in a lit casino is an emitter that will be maddening in the dark.

    These loops are peak-normalised by `save_wav`, so the generator cannot set their absolute level (that is the
    cue volume's job, in `AudioBuilder.Specs`). What it *can* set is the balance inside the clip, and that is the
    part that matters here: weighting it towards the filament hum and away from the crystal shimmer means the
    peak is set by the low end, which leaves the bright half quieter in absolute terms at the same peak. The
    shimmer is also capped lower now — 9 kHz through a one-pole filter is a wide-open bright hiss, and four of
    them overlapping is a lot of top end to have running permanently.
    """
    dur = 4.0 + BLEND
    shimmer = highpass(ceiling(noise(dur, 601, "pink"), 7000.0), 3200.0) * wobble(dur, 602, 1.6, 0.6)
    return loopable(mix(shimmer, lowpass(hum(120.0, dur, 3, 0.5), 600.0), gains=(0.32, 0.3)), BLEND)


def air_handling_loop() -> np.ndarray:
    """A big fan behind a grille: low rumble, plus just enough airflow to say it is actually moving air.

    Broadband noise at an equal peak dominates the *perceived* sound even when the rumble looks bigger on a
    meter — the first version measured a 9.6 kHz spectral centroid, which is a hairdryer, not a plant room. The
    fix for that was a 6 kHz `lowpass`, which turns out to have been half a fix: one pole at 6 kHz is 6 dB/octave
    and leaves 12 kHz only 6 dB down, so most of the hairdryer was still there. It now goes through `ceiling()`,
    which actually has a stopband, and the airflow can come up because it is no longer carrying the top octave.
    """
    dur = 4.0 + BLEND
    airflow = highpass(ceiling(noise(dur, 612), 2200.0), 400.0) * wobble(dur, 613, 0.4, 0.2)
    return loopable(ceiling(mix(rumble(dur, 611, 260.0), airflow, hum(100.0, dur, 3, 0.4),
                                gains=(1.0, 0.18, 0.22)), 5000.0), BLEND)


def pipe_drip_loop() -> np.ndarray:
    """Drips at uneven intervals across eight seconds.

    Even spacing would read as a metronome, and in the dark a metronome sounds like a machine rather than a
    place. The rising pitch is what makes a drop sound like water — a falling one sounds like a plucked string.
    """
    dur = 8.0 + BLEND
    g = rng(621)
    out = silence(dur)
    at, i = 0.4, 0
    while at < dur - 0.6:
        plink = mix(env_ad(sweep(700.0, 1700.0, 0.05), 0.001, 0.048, 2.0),
                    env_ad(bandpass(noise(0.05, 630 + i), 1200.0, 7000.0), 0.0005, 0.045, 3.0),
                    gains=(1.0, 0.35))
        ring = resonate(env_ad(noise(0.3, 640 + i) * 0.15, 0.001, 0.28, 3.0),
                        g.uniform(300.0, 460.0), 45.0, 0.9)
        out = place(out, mix(plink, ring, gains=(1.0, 0.4)), at, g.uniform(0.7, 1.0))
        at += g.uniform(1.3, 2.6)
        i += 1
    return loopable(out, BLEND)


def street_glass_loop() -> np.ndarray:
    """The street, mono, for a positioned source on the entrance glass rather than a 2D bed."""
    return loopable(amb_street(), BLEND)


def breath(seed: int, inhale: bool) -> np.ndarray:
    """Filtered noise with a breath arc. In is shorter and brighter and tightens; out is longer, darker and
    lets go. Paced by BlackoutBreath, so these only have to be the two gestures."""
    dur = 0.52 if inhale else 0.72
    band = (280.0, 2900.0) if inhale else (200.0, 2100.0)
    body = bandpass(noise(dur, seed), *band)
    x = np.linspace(0.0, 1.0, len(body))
    arc = np.sin(np.pi * x) ** (1.6 if inhale else 2.2)
    arc *= (0.6 + 0.4 * x) if inhale else (1.0 - 0.35 * x)
    return fade(body * arc, 0.02)


# ---------------------------------------------------------------------------
# what gets written
# ---------------------------------------------------------------------------

# name -> (builder, peak). Peaks are the authored mix between areas; see the module docstring.
MUSIC = {
    "MUS_Floor": (mus_floor, 0.55),
    "MUS_Tense": (mus_tense, 0.40),
    "MUS_Vault": (mus_vault, 0.12),
    "MUS_Lobby": (mus_lobby, 0.60),
    "MUS_Blackout": (mus_blackout, 0.08),
}

ROOMS = {
    "AMB_CasinoFloor": (amb_casino_floor, 0.50),
    "AMB_Vip": (amb_vip, 0.30),
    "AMB_Hallway": (amb_hallway, 0.28),
    "AMB_BackOfHouse": (amb_back_of_house, 0.42),
    "AMB_Vault": (amb_vault, 0.16),
    # No AMB_Street: the street is a positioned emitter on the entrance glass, not an area bed — it ships as
    # the mono SFX_StreetGlass_Loop below. See AudioBuilder's note on amb.street.
}

STEPS = {
    "SFX_StepCarpet": (step_carpet, 301),
    "SFX_StepWood": (step_wood, 311),
    "SFX_StepConcrete": (step_concrete, 321),
    "SFX_StepTile": (step_tile, 331),
    "SFX_StepMetal": (step_metal, 341),
}

ONE_SHOTS = {
    "SFX_DoorOpen": door_open,
    "SFX_DoorClose": door_close,
    "SFX_TeleportArrive": teleport_arrive,
    "SFX_TravelDepart": travel_depart,
    "SFX_TravelArrive": travel_arrive,
    "SFX_PowerDown": power_down,
    "SFX_PowerUp": power_up,
    "SFX_SonarReturnSoft": lambda: sonar_return(False),
    "SFX_SonarReturnHard": lambda: sonar_return(True),
    "SFX_Objective": objective_found,
}

# Named _Loop so AudioImport.KindFor classifies them as looping emitters (compressed in memory) rather than
# as one-shots. AudioBuilder.Specs refers to them by these names.
LOOPS = {
    "SFX_Proximity_Loop": proximity_loop,
    "SFX_Beacon_Loop": beacon_loop,
    "SFX_Chandelier_Loop": chandelier_loop,
    # SFX_AirHandling_Loop (env.ac) removed 2026-12-14 — over-stimulating in play. air_handling_loop() is kept
    # below in case a future room wants it, but nothing renders or ships it.
    "SFX_PipeDrip_Loop": pipe_drip_loop,
    "SFX_StreetGlass_Loop": street_glass_loop,
}


def render() -> None:
    paths = []

    print("music beds (mus.) — stereo, streamed, set by average loudness (see BED_RMS_DB)")
    for name, (make, peak) in MUSIC.items():
        paths.append(save_wav(f"{FOLDER}/{name}.wav", bed(make, peak, name), stereo=True, norm=False))

    print("\nroom tones (amb.) — the map the blackout navigates by")
    for name, (make, peak) in ROOMS.items():
        paths.append(save_wav(f"{FOLDER}/{name}.wav", bed(make, peak, name), stereo=True, norm=False))

    print("\nfootsteps (env.step.*) — four variants each")
    for name, (make, seed) in STEPS.items():
        for i, clip in enumerate(variants(make, 4, seed, 1.1), start=1):
            paths.append(save_wav(f"{FOLDER}/{name}_{i}.wav", clip))

    print("\ndoors, travel and the blackout one-shots")
    for name, make in ONE_SHOTS.items():
        paths.append(save_wav(f"{FOLDER}/{name}.wav", make()))

    print("\nthe sonar click, in three variants")
    for i in range(1, 4):
        paths.append(save_wav(f"{FOLDER}/SFX_SonarPing_{i}.wav", sonar_ping(520 + i * 7)))

    print("\nthe player's own breathing (dark.breath.*)")
    for i in range(1, 4):
        paths.append(save_wav(f"{FOLDER}/SFX_BreathIn_{i}.wav", breath(570 + i, True)))
        paths.append(save_wav(f"{FOLDER}/SFX_BreathOut_{i}.wav", breath(580 + i, False)))

    print("\nlooping emitters")
    for name, make in LOOPS.items():
        paths.append(save_wav(f"{FOLDER}/{name}.wav", make()))

    report(paths)
    print("\nNow run High Stakes > Audio > Build Soundscape, then Audio > Validate Cues.")


if __name__ == "__main__":
    render()

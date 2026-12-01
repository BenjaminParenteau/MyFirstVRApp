"""Render Slot D's environment audio: music beds, room tones, footsteps, doors / travel and the blackout cues.

Every name here is one `Environment/Audio/Editor/AudioBuilder.cs` -> `Specs` asks for; a clip that is missing is
just skipped by the builder, so this file and that list can grow independently. Seeded throughout, so a re-run is
byte-identical and git stays quiet.

    py -3 tools/audio/generate_environment_audio.py     (from the repository root; needs numpy)
    then High Stakes > Audio > Build Soundscape          (imports them and builds CueSet_Environment)

Beds (`MUS_`, `AMB_`) are stereo, seamless loops and imported streaming; everything else is mono. The room tones
matter most: in the blackout they are the map, so each one has to be recognisable in two seconds with your eyes
shut (StyleGuide section 11).
"""
from __future__ import annotations

import math

import numpy as np

from synth import (
    SR, bandpass, buzz, chime, env_ad, env_adsr, fade, hum, loopable, lowpass, metallic, mix,
    noise, noise_burst, place, report, rng, save_wav, seconds, silence, sweep, t, thump, tone, variants,
)

FOLDER = "Assets/Content/Environment/Audio"
BED = 16.25          # seconds rendered per bed; loopable() trims the 0.25 s crossfade, leaving a 16 s loop
paths = []


def out(name: str, sig: np.ndarray, stereo: bool = False, rms_db: float | None = None) -> None:
    """Save one clip. One-shots are peak-normalised (synth's -3 dBFS default) and balanced in the game.

    Beds pass `rms_db` instead: they are set by average loudness, not by their loudest sample. Peak-normalising a bed
    makes a dense one (a crowd) several times louder than a sparse one (a hum) at the same peak, which is how the
    casino floor ended up 7 dB louder than the VIP lounge and loud enough to bury the Guide. The targets sit well
    under speech so his voice always reads; the peak is still capped at -3 dBFS.
    """
    if rms_db is None:
        paths.append(save_wav(f"{FOLDER}/{name}.wav", sig, stereo=stereo))
        return
    x = np.asarray(sig, dtype=np.float64)
    rms = float(np.sqrt(np.mean(x * x)))
    x = x * (10.0 ** (rms_db / 20.0) / max(rms, 1e-9))
    peak = float(np.max(np.abs(x)))
    if peak > 0.708:
        x = x * (0.708 / peak)       # never clip: a transient-heavy bed lands a little under its target instead
    paths.append(save_wav(f"{FOLDER}/{name}.wav", x, stereo=stereo, norm=False))


def hz(midi: float) -> float:
    return 440.0 * 2.0 ** ((midi - 69) / 12.0)


def note(midi: float, dur: float, kind: str = "sine", attack=0.02, release=0.4, sustain=0.7) -> np.ndarray:
    """A soft keyboard-ish note: two detuned partials under an ADSR."""
    f = hz(midi)
    body = tone(f, dur, kind) + 0.35 * tone(f * 2, dur, "sine", detune=4) + 0.12 * tone(f * 3, dur, "sine")
    return env_adsr(body, attack=attack, decay=0.25, sustain=sustain, release=release)


def chord(midis, dur, kind="sine", gain=1.0, **kw) -> np.ndarray:
    return mix(*[note(m, dur, kind, **kw) for m in midis]) * gain / max(1, len(midis))


def murmur(dur: float, seed: int, low=250.0, high=2200.0, rate=1.7, depth=0.55) -> np.ndarray:
    """A crowd: band-limited noise whose loudness swells irregularly, like many conversations at once."""
    g = rng(seed)
    base = bandpass(noise(dur, seed, "pink"), low, high)
    knots = max(4, int(dur * rate))
    swell = np.interp(np.linspace(0, 1, len(base)), np.linspace(0, 1, knots), 1.0 - depth * g.random(knots))
    return base * swell


def scatter(base: np.ndarray, make, count: int, seed: int, gain_range=(0.3, 1.0), margin=0.6) -> np.ndarray:
    """Drop `count` one-shots at random times into a bed (kept clear of the loop seam)."""
    g = rng(seed)
    dur = len(base) / SR
    for i in range(count):
        at = float(g.uniform(margin, dur - margin - 0.5))
        base = place(base, make(seed + 7 * i), at, float(g.uniform(*gain_range)))
    return base


# ---------------------------------------------------------------------------------------------- music beds

def mus_floor() -> np.ndarray:
    """Warm lounge: a slow ii-V-I-VI in D minor-ish jazz voicings, walking bass, brushed hats."""
    bar = 4.0
    prog = [(50, [62, 65, 69, 72, 76]), (43, [59, 62, 65, 69, 76]),
            (48, [60, 64, 67, 71, 74]), (45, [61, 64, 67, 70, 76])]
    sig = silence(BED)
    for i, (root, voicing) in enumerate(prog):
        sig = place(sig, chord(voicing, bar, "tri", 0.55, attack=0.06, release=0.9, sustain=0.55), i * bar)
        for beat in range(4):                                    # walking bass: root, fifth, octave, approach
            step = [0, 7, 12, 11][beat]
            sig = place(sig, env_ad(tone(hz(root - 12 + step), 0.9, "sine") + 0.3 * tone(hz(root + step), 0.9),
                                    0.01, 0.9, 1.6), i * bar + beat, 0.55)
    for k in range(int(BED / 0.5)):                              # brushes on every off-beat eighth, softer on 1/3
        at = k * 0.5 + (0.0 if k % 2 else 0.04)
        sig = place(sig, noise_burst(0.12, 3000, 11000, seed=900 + k, curve=3.0), at, 0.10 if k % 2 else 0.05)
    return loopable(lowpass(sig, 6500))


def mus_tense() -> np.ndarray:
    """Back of house: a low minor-second drone and a heartbeat-slow pulse, nothing melodic to latch on to."""
    tt = t(BED)
    drone = (tone(hz(38), BED, "saw") * 0.35 + tone(hz(39), BED, "sine") * 0.5) * (0.8 + 0.2 * np.sin(2 * math.pi * 0.11 * tt))
    sig = lowpass(drone, 380)
    for k in range(int(BED / 0.8)):                              # 75 bpm low tick
        sig = place(sig, thump(55, 0.25), k * 0.8, 0.5 if k % 4 == 0 else 0.28)
    for k, at in enumerate((3.1, 9.4, 13.8)):                   # rare high glint
        sig = place(sig, env_ad(tone(hz(86), 1.5) + 0.4 * tone(hz(87), 1.5), 0.3, 1.2, 1.8), at, 0.08)
    return loopable(sig)


def mus_vault() -> np.ndarray:
    """Near-silence: a sub drone that breathes, and a single cold bell partial now and then."""
    tt = t(BED)
    sig = (tone(hz(31), BED) * 0.7 + tone(hz(43), BED) * 0.18) * (0.75 + 0.25 * np.sin(2 * math.pi * 0.0625 * tt))
    for at in (2.0, 10.5):
        sig = place(sig, metallic(hz(91), 3.0, seed=int(at * 10)), at, 0.12)
    return loopable(sig)


def mus_lobby() -> np.ndarray:
    """Start screen: a short, hooky tune over soft pads, so the menu has a theme of its own."""
    bar = 4.0
    pads = [[57, 60, 64, 67], [53, 57, 60, 64], [55, 59, 62, 65], [52, 56, 59, 64]]   # Am7 Fmaj7 G7 E7
    melody = [(0.0, 76, 0.5), (0.5, 74, 0.5), (1.0, 72, 1.0), (2.0, 69, 1.5),
              (4.0, 72, 0.5), (4.5, 74, 0.5), (5.0, 76, 1.0), (6.0, 77, 1.5),
              (8.0, 79, 0.5), (8.5, 77, 0.5), (9.0, 76, 1.0), (10.0, 74, 1.5),
              (12.0, 71, 0.5), (12.5, 72, 0.5), (13.0, 74, 1.0), (14.0, 68, 1.6)]
    sig = silence(BED)
    for i, p in enumerate(pads):
        sig = place(sig, chord(p, bar, "sine", 0.5, attack=0.4, release=1.0, sustain=0.8), i * bar)
        sig = place(sig, env_ad(tone(hz(p[0] - 24), bar, "sine"), 0.02, bar, 1.2), i * bar, 0.45)
    for at, m, d in melody:
        sig = place(sig, note(m, d + 0.3, "tri", attack=0.01, release=0.3, sustain=0.5), at, 0.32)
    return loopable(lowpass(sig, 7000))


def mus_blackout() -> np.ndarray:
    """Almost nothing: a felt-more-than-heard rumble, so silence never sounds like a bug."""
    tt = t(BED)
    return loopable(lowpass(noise(BED, 77, "brown"), 120) * (0.8 + 0.2 * np.sin(2 * math.pi * 0.125 * tt)))


# ---------------------------------------------------------------------------------------------- room tones

def amb_casino_floor() -> np.ndarray:
    """Busy and bright: crowd murmur, slot chimes and chip clinks all over the room."""
    sig = murmur(BED, 11) + 0.25 * lowpass(noise(BED, 12, "pink"), 500)
    sig = scatter(sig, lambda s: chime((hz(84 + s % 5), hz(88 + s % 4), hz(91)), 0.35, 0.06) * 0.5, 9, 13, (0.08, 0.2))
    sig = scatter(sig, lambda s: metallic(2600 + (s % 7) * 180, 0.18, seed=s), 14, 14, (0.08, 0.22))
    return loopable(sig)


def amb_vip() -> np.ndarray:
    """Hushed and warm: a smaller, quieter murmur, glass clinks, nothing electronic."""
    sig = murmur(BED, 21, 200, 1400, rate=0.9, depth=0.4) * 0.6 + 0.3 * lowpass(noise(BED, 22, "brown"), 200)
    sig = scatter(sig, lambda s: metallic(3800 + (s % 5) * 250, 0.4, seed=s, partials=(1.0, 2.32, 4.25)), 6, 23, (0.12, 0.25))
    return loopable(lowpass(sig, 4500))


def amb_hallway() -> np.ndarray:
    """Long and empty: air handling and a far-off strip light, with the casino bleeding through a wall."""
    air = bandpass(noise(BED, 31, "pink"), 120, 1500)
    bleed = lowpass(murmur(BED, 32), 400) * 0.35
    return loopable(air + bleed + buzz(100, BED, 33) * 0.05)


def amb_back_of_house() -> np.ndarray:
    """Hard and electrical: fluorescent buzz, equipment hum and computer fans, no people."""
    fans = bandpass(noise(BED, 41), 300, 3500) * 0.35
    sig = buzz(120, BED, 42) * 0.4 + hum(60, BED, 5) * 0.35 + fans
    sig = scatter(sig, lambda s: noise_burst(0.05, 1500, 7000, seed=s) * 0.4, 5, 43, (0.1, 0.25))   # relay ticks
    return loopable(sig)


def amb_vault() -> np.ndarray:
    """Dead and heavy: a deep 50 Hz hum with almost no air at all."""
    sig = hum(50, BED, harmonics=6, wobble=0.6) + lowpass(noise(BED, 51, "brown"), 90) * 0.4
    return loopable(lowpass(sig, 900))


def amb_street() -> np.ndarray:
    """Outside: traffic rumble, wind and a couple of cars passing."""
    rumble = lowpass(noise(BED, 61, "brown"), 180)
    wind = bandpass(noise(BED, 62, "pink"), 300, 2500) * (0.6 + 0.4 * np.sin(2 * math.pi * 0.19 * t(BED)))
    sig = rumble + wind * 0.4
    for at, seed in ((3.0, 63), (10.0, 64)):
        car = lowpass(noise(4.0, seed, "pink"), 900) * np.hanning(seconds(4.0))
        sig = place(sig, car, at, 1.2)
    return loopable(sig)


# ---------------------------------------------------------------------------------------------- one-shots

STEP = {   # surface: (low Hz, high Hz, body Hz, body gain, length s, ring Hz or 0)
    "Carpet":   (150, 1200, 70, 0.6, 0.10, 0),
    "Wood":     (200, 4000, 110, 0.8, 0.12, 380),
    "Concrete": (300, 7000, 90, 0.5, 0.09, 0),
    "Tile":     (500, 9000, 140, 0.4, 0.08, 1900),
    "Metal":    (400, 8000, 160, 0.5, 0.14, 1250),
}


def step(surface: str, seed: int) -> np.ndarray:
    low, high, body, body_gain, length, ring = STEP[surface]
    hit = noise_burst(length, low, high, seed=seed, curve=3.0) + thump(body, length) * body_gain
    if ring:
        hit = mix(hit, metallic(ring, length * 1.6, seed=seed), gains=(1.0, 0.25))
    scuff = noise_burst(0.05, low * 2, high, seed=seed + 1, curve=2.0) * 0.3       # heel then toe
    return fade(place(np.concatenate([hit, silence(0.08)]), scuff, 0.05), 0.002)


def door_open() -> np.ndarray:
    latch = mix(metallic(1700, 0.12, seed=71), noise_burst(0.04, 800, 6000, seed=72))
    swing = lowpass(noise(0.7, 73, "pink"), 700) * np.hanning(seconds(0.7)) * 0.6
    return place(place(silence(0.8), latch, 0.0), swing, 0.08)


def door_close() -> np.ndarray:
    swing = lowpass(noise(0.35, 74, "pink"), 600) * np.hanning(seconds(0.35)) * 0.4
    return place(place(silence(0.7), swing, 0.0), mix(thump(65, 0.35), metallic(1500, 0.1, seed=75), gains=(1.0, 0.5)), 0.3)


def whoosh(dur: float, rising: bool, seed: int) -> np.ndarray:
    n = noise(dur, seed, "pink")
    lo = lowpass(n, 2500 if rising else 900)
    shape = np.linspace(0, 1, len(n)) ** (2 if rising else 0.5)
    return fade(lo * np.hanning(len(n)) * (0.5 + 0.5 * (shape if rising else shape[::-1])), 0.01)


def teleport_arrive() -> np.ndarray:
    return mix(whoosh(0.35, False, 81), env_ad(sweep(900, 600, 0.3), 0.005, 0.3, 2.0) * 0.15)


def travel_depart() -> np.ndarray:
    return mix(whoosh(0.9, True, 82), env_ad(sweep(400, 1200, 0.9), 0.3, 0.6, 1.5) * 0.25)


def travel_arrive() -> np.ndarray:
    return mix(whoosh(0.8, False, 83), chime((hz(76), hz(83)), 0.5, 0.09) * 0.3)


def power_down() -> np.ndarray:
    """The breaker trips: a clunk, then every hum in the building sags and dies."""
    dur = 2.6
    sag = np.exp(-t(dur) * 1.6)
    f = 120 * (0.25 + 0.75 * sag)
    hum_down = np.sin(2 * math.pi * np.cumsum(f) / SR) * sag
    return fade(place(silence(dur), mix(thump(45, 0.5), noise_burst(0.12, 200, 4000, seed=91)), 0.0) + hum_down * 0.6, 0.005)


def power_up() -> np.ndarray:
    dur = 2.2
    rise = 1.0 - np.exp(-t(dur) * 2.2)
    f = 120 * (0.25 + 0.75 * rise)
    hum_up = np.sin(2 * math.pi * np.cumsum(f) / SR) * rise * np.linspace(1, 0.4, len(f))
    tick = scatter(silence(dur), lambda s: noise_burst(0.03, 2000, 9000, seed=s) * 0.3, 6, 92, (0.3, 0.7), 0.1)
    return fade(place(silence(dur), thump(50, 0.4), 0.0) + hum_up * 0.5 + tick, 0.005)


def sonar_ping() -> np.ndarray:
    """The player's own click: short, bright, pitched so it cuts through every room tone."""
    ping = env_ad(tone(1500, 0.12) + 0.4 * tone(3000, 0.12), 0.001, 0.12, 2.5)
    return fade(mix(ping, noise_burst(0.02, 2000, 9000, seed=93), gains=(1.0, 0.4)), 0.001)


def sonar_return(hard: bool) -> np.ndarray:
    """What came back: soft (fabric, people) is dull and low; hard (walls, metal) is a bright tick."""
    if hard:
        return mix(metallic(2200, 0.16, seed=94), noise_burst(0.02, 2500, 9000, seed=95), gains=(1.0, 0.5))
    return mix(lowpass(noise_burst(0.09, 200, 2000, seed=96), 900), thump(140, 0.08), gains=(1.0, 0.4))


def proximity() -> np.ndarray:
    """Loop: a low pulsing tone whose rate and level BlackoutProximity drives as a wall gets near."""
    dur = 2.25
    pulse = 0.5 + 0.5 * np.sin(2 * math.pi * 2.0 * t(dur))
    return loopable(tone(180, dur) * pulse + tone(270, dur) * pulse * 0.2)


def beacon() -> np.ndarray:
    """Loop: the way out, a soft two-note chirp every second. Has to be findable by ear from across a room."""
    dur = 2.1                                                     # 2.0 s once loopable() takes its 0.1 s
    sig = silence(dur)
    for at in (0.1, 1.1):
        sig = place(sig, chime((hz(81), hz(88)), 0.25, 0.08), at, 0.8)
    return loopable(sig, 0.1)


def breath(inhale: bool, seed: int) -> np.ndarray:
    dur = 1.3 if inhale else 1.6
    air = bandpass(noise(dur, seed, "pink"), 400 if inhale else 250, 4500 if inhale else 3000)
    g = rng(seed)
    shape = np.sin(np.linspace(0, math.pi, len(air))) ** (1.4 if inhale else 0.8)
    wobble = np.interp(np.linspace(0, 1, len(air)), np.linspace(0, 1, 8), 0.8 + 0.4 * g.random(8))
    return fade(air * shape * wobble, 0.02)


# ---------------------------------------------------------------------------------------------- render

def main() -> None:
    print("Music beds")
    # Average loudness in dBFS before the bus (Music 0.7, Ambience 0.8). Speech sits around -20, so beds stay under it.
    out("MUS_Floor", mus_floor(), stereo=True, rms_db=-28)
    out("MUS_Tense", mus_tense(), stereo=True, rms_db=-29)
    out("MUS_Vault", mus_vault(), stereo=True, rms_db=-32)
    out("MUS_Lobby", mus_lobby(), stereo=True, rms_db=-25)      # alone on the start screen, nothing to sit under
    out("MUS_Blackout", mus_blackout(), stereo=True, rms_db=-36)

    print("Room tones")
    out("AMB_CasinoFloor", amb_casino_floor(), stereo=True, rms_db=-29)   # the busiest room, but only just
    out("AMB_Vip", amb_vip(), stereo=True, rms_db=-31)
    out("AMB_Hallway", amb_hallway(), stereo=True, rms_db=-31)
    out("AMB_BackOfHouse", amb_back_of_house(), stereo=True, rms_db=-30)
    out("AMB_Vault", amb_vault(), stereo=True, rms_db=-31)
    out("AMB_Street", amb_street(), stereo=True, rms_db=-30)

    print("Footsteps")
    for n, surface in enumerate(STEP):
        for i, clip in enumerate(variants(lambda s, sf=surface: step(sf, s), 4, base_seed=500 + n * 1000, semitone_spread=1.5)):
            out(f"SFX_Step{surface}_{i + 1}", clip)

    print("Doors and travel")
    out("SFX_DoorOpen", door_open())
    out("SFX_DoorClose", door_close())
    out("SFX_TeleportArrive", teleport_arrive())
    out("SFX_TravelDepart", travel_depart())
    out("SFX_TravelArrive", travel_arrive())

    print("Blackout")
    out("SFX_PowerDown", power_down())
    out("SFX_PowerUp", power_up())
    out("SFX_SonarPing", sonar_ping())
    out("SFX_SonarReturnSoft", sonar_return(False))
    out("SFX_SonarReturnHard", sonar_return(True))
    out("SFX_Proximity_Loop", proximity())   # _Loop: AudioImport keeps loops compressed in memory
    out("SFX_Beacon_Loop", beacon())
    for i in range(3):
        out(f"SFX_BreathIn_{i + 1}", breath(True, 300 + i))
        out(f"SFX_BreathOut_{i + 1}", breath(False, 400 + i))

    report(paths)


if __name__ == "__main__":
    main()

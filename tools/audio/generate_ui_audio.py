"""Render Slot C's interface cues (ui.*): mono, 48 kHz, into Assets/Content/UI/Audio/. Needs numpy.

    python tools/audio/generate_ui_audio.py

File names are the cue ids; extra variants of a cue are <id>_2.wav, <id>_3.wav, ... and
High Stakes > Audio > Build UI Audio (UiAudioBuilder.cs) picks them all up.

Palette (docs/milestone6/Audio_SlotC_Pak.md): the notebook is paper, leather and brass, so it sounds warm and woody;
the watch is a hologram, so it gets soft sine tones. Interface sound belongs to the player and is heard dozens of
times, so it stays quiet and quick (under ~200 ms). The one exception is ui.tier.up, which is rare and is the game
telling the player they have become someone.
"""

import math

import numpy as np

from synth import (
    SR, chime, click, env_ad, fade, highpass, lowpass, mix, noise_burst, paper, place, report, rng, save_wav,
    seconds, silence, sweep, t, thump, tone,
)

FOLDER = "Assets/Content/UI/Audio"


def note(midi):
    return 440.0 * 2.0 ** ((midi - 69) / 12.0)


def glide(f0, f1, dur):
    """Sine whose pitch moves linearly from f0 to f1 (either direction; synth.sweep only rises)."""
    freq = np.linspace(f0, f1, seconds(dur))
    return np.sin(2.0 * math.pi * np.cumsum(freq) / SR)


def soft(freq, dur, attack=0.004, curve=2.2, octave=0.2):
    """A rounded sine blip with a little octave on top: the watch's voice."""
    return env_ad(tone(freq, dur) + octave * tone(2 * freq, dur), attack, dur, curve)


# --- buttons -----------------------------------------------------------------------------------------------------

def press(seed):
    """Brass button with a woody body. Heard more than anything else in the game, so it is tiny."""
    return mix(click(0.035, 1700.0 + seed % 7 * 40.0, seed, body=0.5),
               env_ad(tone(1250.0, 0.03), 0.0005, 0.03, 3.0), gains=(1.0, 0.12))


def deny():
    """Two dull falling blips: 'not that one', without sounding like an error alarm."""
    blip = lambda f: lowpass(env_ad(tone(f, 0.075, "tri"), 0.003, 0.075, 2.0), 1800.0)
    return place(silence(0.19), blip(note(57)), 0.0) + place(silence(0.19), blip(note(52)), 0.095)


# --- notebook ----------------------------------------------------------------------------------------------------

def book_open():
    """Leather cover lifting, then the paper settling."""
    cover = mix(thump(95.0, 0.09), noise_burst(0.05, 300, 2500, 3), gains=(0.7, 0.35))
    return place(silence(0.21), cover, 0.0) + place(silence(0.21), paper(0.17, 11), 0.035, 0.8)


def book_close():
    """Shorter and lower: the cover coming down on the pages."""
    flap = paper(0.09, 23)
    slap = mix(thump(80.0, 0.1), noise_burst(0.04, 200, 1800, 5), gains=(0.9, 0.4))
    return place(silence(0.15), flap, 0.0, 0.6) + place(silence(0.15), slap, 0.045)


def page(seed):
    return paper(0.19, seed)


def item(seed):
    """An item card sliding in or out of its pocket, ending on a small tap."""
    slide = noise_burst(0.12, 900, 6000, seed, curve=1.2)
    slide = slide * np.linspace(0.4, 1.0, len(slide))
    tap = click(0.025, 1400.0, seed + 1, body=0.35)
    return place(silence(0.15), slide, 0.0, 0.7) + place(silence(0.15), tap, 0.115)


def pencil(seed):
    """Two or three quick pencil strokes: the notebook writing the Guide's lead down."""
    g = rng(seed)
    out = silence(0.26)
    at = 0.0
    for _ in range(3):
        dur = float(g.uniform(0.045, 0.07))
        stroke = highpass(noise_burst(dur, 2500, 9000, int(g.integers(1, 10_000)), curve=0.8), 2000.0)
        out = place(out, env_ad(stroke, 0.008, dur, 1.2), at, float(g.uniform(0.6, 1.0)))
        at += dur + float(g.uniform(0.015, 0.03))
    return out


# --- watch -------------------------------------------------------------------------------------------------------

def watch_raise():
    """The hologram lighting up: a short, quiet upward shimmer."""
    rise = env_ad(sweep(1100.0, 1750.0, 0.12) * 0.7 + sweep(2200.0, 3500.0, 0.12) * 0.15, 0.03, 0.12, 1.6)
    return lowpass(rise, 6000.0)


def watch_alert():
    """Incoming from the Guide: two soft notes, a fifth apart."""
    return chime((note(88), note(95)), dur=0.22, spacing=0.09)


def travel():
    """Fast travel: a rising three-note figure over a soft whoosh."""
    out = silence(0.38)
    for i, m in enumerate((79, 83, 86)):
        out = place(out, soft(note(m), 0.2), i * 0.06, 0.8)
    whoosh = noise_burst(0.32, 600, 5000, 41, curve=1.0)
    whoosh = whoosh * np.sin(np.linspace(0.0, math.pi, len(whoosh)))
    return place(out, whoosh, 0.02, 0.35)


# --- start screen ------------------------------------------------------------------------------------------------

def start_select():
    return mix(click(0.03, 1900.0, 61, body=0.3), soft(note(81), 0.07, 0.002, 2.5), gains=(0.7, 0.5))


def start_confirm():
    """Press START NIGHT: a three-note major chime, warm rather than bright."""
    return chime((note(72), note(76), note(79)), dur=0.32, spacing=0.07)


# --- tier up -----------------------------------------------------------------------------------------------------

def tier_up():
    """The player's body has just upgraded. A rising arpeggio lands on a warm, slightly detuned chord with a
    shimmer on top: an arrival, not a notification."""
    dur = 1.25
    out = silence(dur)
    for i, m in enumerate((60, 64, 67, 72)):
        out = place(out, soft(note(m), 0.28, 0.003, 2.0, 0.3), i * 0.075, 0.55)
    chord_len = dur - 0.3
    chord = silence(chord_len)
    for m in (60, 64, 67, 72, 76):
        for cents in (-6.0, 6.0):
            voice = lowpass(tone(note(m), chord_len, "saw", cents), 2200.0)
            chord = chord + 0.12 * voice
    chord = env_ad(chord, 0.04, chord_len, 1.8)
    out = place(out, chord, 0.3)
    sparkle = silence(chord_len)
    g = rng(77)
    for i in range(6):
        f = note(int(g.choice((84, 88, 91, 96))))
        sparkle = place(sparkle, soft(f, 0.25, 0.002, 3.0, 0.0), 0.05 + i * 0.08, 0.25)
    return fade(place(out, sparkle, 0.3), 0.005)


# --- speech bubble -----------------------------------------------------------------------------------------------

def bubble():
    """A soft pop as a speech bubble appears over someone's head."""
    pop = env_ad(glide(520.0, 900.0, 0.06), 0.002, 0.06, 2.4)
    return mix(pop, click(0.015, 2000.0, 91, body=0.0), gains=(0.8, 0.15))


# -----------------------------------------------------------------------------------------------------------------

def render():
    cues = {
        "ui.press": [press(s) for s in (1, 2, 3, 4)],
        "ui.press.deny": [deny()],
        "ui.notebook.open": [book_open()],
        "ui.notebook.close": [book_close()],
        "ui.notebook.page": [page(s) for s in (101, 202, 303)],
        "ui.notebook.item": [item(s) for s in (7, 8)],
        "ui.lead.written": [pencil(s) for s in (5, 6)],
        "ui.watch.raise": [watch_raise()],
        "ui.watch.alert": [watch_alert()],
        "ui.travel": [travel()],
        "ui.start.select": [start_select()],
        "ui.start.confirm": [start_confirm()],
        "ui.tier.up": [tier_up()],
        "ui.bubble": [bubble()],
    }
    paths = []
    for cue_id, clips in cues.items():
        for i, clip in enumerate(clips):
            name = cue_id if i == 0 else f"{cue_id}_{i + 1}"
            paths.append(save_wav(f"{FOLDER}/{name}.wav", fade(clip, 0.003)))
    report(paths)


if __name__ == "__main__":
    render()

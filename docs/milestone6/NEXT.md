# Milestone 6 — pick up here

Handoff note for the next session (updated 2026-11-22, Slot D / Zach). Everything below is Slot D's work unless
it says otherwise. Status and the full checklist live in
[Progress_Vol1.md](../../Progress_Vol1.md#milestone-6--audio-spatial-sound-and-the-blackout-mode); the split and
the per-member briefs are in [README.md](README.md).

## Update 2026-12-01 (Ben) - steps 1 to 3 below are done

`Validate Cues` passes (0 errors), `Build Soundscape` has run on `MVP_Main`, and
`tools/audio/generate_environment_audio.py` exists and has been run, so the game is no longer silent. A new
**High Stakes > Audio > Run Audio Play Check** passes 25/25, including the blackout restoring lighting after a
door swap in the dark. Several integration bugs were fixed on the way (the blackout fighting SceneFlow's fade
quad, lightmap bookkeeping, breathing always at maximum, double UI sounds) - see the Slot A log in
Progress_Vol1.md. Next for Slot D is step 4: `FootstepAudio`, `SoundEmitters`, `BlackoutRun`.

## The one-line summary

**The system is built, the content exists, and the room tones have been heard — but nothing has run in Play
mode yet.** The gate, the validator, the whole blackout mode, 52 Slot D clips, footsteps and the runtime
emitters are all on `dev` and verified by compile + unit tests + measurement. The six room tones blind-tested
6/6. What has *never* happened: Play mode with sound, a footstep actually firing, the darkness on screen, and an
APK.

## Do these first, in this order

**1. ~~Re-run `Build Soundscape`~~ — done (2026-11-22).** All 55 clips have `.meta` files, the cue set is at
**33 cues**, and `Validate Cues` ran at **0 errors, 0.61 MB of the 8 MB §7 budget**, with cross-slot discovery
confirmed against Ashton's 47 cues.

**1b. The beds were re-rendered on 2026-11-24 — let Unity re-import them.** 12 clips changed (the 10 beds plus
`SFX_Chandelier_Loop` and `SFX_AirHandling_Loop`); same names, so just focus the Editor and let it reimport. No
rebuild needed — no cue was added or removed. The change was a real fix, not a tweak: `bandpass` turned out to
have no stopband, and the back-of-house bed measured **48% of its energy above 2 kHz** (centroid 8.9 kHz) — it
was hiss, and it was reported as over-stimulating. Now 4.5% and 1.6 kHz. See the Slot D log for the numbers and
the two things I got wrong on the way.

**2. Press Play in `MVP_Main` and listen.** ← the whole remaining risk lives here

Now with one more thing to listen *for*: the back of house should read as a plant room — rumble, a quiet tube
buzz, some moving air — and **not** as hiss. If it still does, `BED_TRIM` and the vent gain in
`amb_back_of_house()` are the two knobs, in that order.

Everything below this line is verified by measurement and tests, not by ears in the game. Specifically worth
checking first:
- Do footsteps fire at a sane rate, and can you hear carpet → concrete change as you cross a door?
- Do the beds crossfade cleanly through a door, or is there a gap or a double-bed?
- Walk the casino: are the chandelier emitters audible but *under* the room tone, and does the street fall away
  as you walk in from the entrance?
- Enter the blackout. **It has never been on screen.** Check it is genuinely black, then check every lighting
  value comes back — a blackout that fails to restore leaves the casino permanently dark.

**3. `BlackoutRun`** — the scored replayable challenge and the Guide's nudge escalation. `BlackoutLogic` already
has the scoring, ranks and nudge timings, all tested; this is the component that drives them.

**4. Then:** `AudioPlayCheck` (headless-runnable like `LocomotionPlayCheck`, results to `Logs/AudioQA/`) ·
`UserTesting.md` §12 round 3 protocol · the GDD Sound Design rewrite · then the APK and the sessions.

## Tell the team

- **Ashton must re-run `generate_security_audio.py`.** A bug in `synth.py`'s `sweep()` meant every *falling*
  sweep rendered as a ~12 kHz aliasing screech instead of a glide. It is fixed, but his three affected cues were
  rendered with the broken version: `sec.door.heavy`, `sec.vault.door` and **`sec.breaker.throw`** — which is the
  blackout's own story trigger. One command, no code changes on his side.
- **Pak — the `BLACKOUT RUN` start-screen row.** Still unanswered. `StartScreen.cs` is hers, and it was
  deliberately asked for rather than added. Until it lands, a grader has to solve the whole back-room puzzle
  chain to see the headline feature. **Chase this one.**
- **Pak — the Guide bypasses the VOICE bus** (one line in `GuideVoice.cs`), and **`ui.tier.up`**.
- **Ashton — `sec.npc.step`**: the Pit Boss still patrols in silence, which is worse in the dark.
- **Ashton — the three Milestone 4 lightmap bakes.** Round 3 runs on the same build.

## How verification works here (worth knowing before you trust anything)

**The Editor is usually open, which blocks `-batchmode` entirely.** Don't kill it. Three routes, all used:

1. **Compile the whole project outside Unity.** A `dotnet build` of all 190 files in `Assets/Scripts` against
   `<Editor>/Data/Managed/**/*.dll` plus `Library/ScriptAssemblies/*.dll` (excluding `Assembly-CSharp*` and
   `HighStakes.*`, or every type is defined twice) compiles clean and catches real errors in seconds.
2. **Run the logic tests outside Unity.** Every `Logic/` assembly is `noEngineReferences: true` by design, so a
   `dotnet test` project over all `Logic/` + `Tests/` sources runs **372 tests in 48 s**. Target `net10.0` —
   `net8.0` fails because only the 10.x runtime is installed.
3. **Measure the audio.** Clips can be checked for silence, clipping, DC offset, loop seams, aliasing and
   spectral separation without hearing them. This caught all three `synth.py` bugs, the brown-noise DC wander
   that was crushing three beds, and an air-handling loop that measured like a hairdryer. It cannot tell you
   whether something sounds *good*.

**What is proven:** 190 files compile with 0 errors · 372 logic tests pass · 52 clips measured clean · 52/52 clip
names match `AudioBuilder.Specs` · cross-slot cue discovery observed working with two real cue sets · room tones
blind-tested 6/6.
**What is NOT proven:** nothing has been played in Play mode, footsteps and emitters have never run, the blackout
has never been on screen, and **no APK has ever been built by anyone on this team** — so the §7 audio memory and
voice count are still unmeasured. Be careful not to let the green tests read as "the audio works".

## Two things to know about the clip set

- **Beds are authored at relative levels, not normalised.** `save_wav` peak-normalises by default, which is right
  for one-shots (balanced in-game via `SoundCue.volume`), but every bed spec is `volume = 1.0`, so normalising
  would make the vault as loud as the casino floor. The peaks in `MUSIC` and `ROOMS` in the generator *are* the
  mix between areas. Don't "fix" them by normalising.
- **`_Loop` in a clip name is load-bearing.** `AudioImport.KindFor` reads it and imports the clip
  compressed-in-memory as an emitter instead of decompress-on-load as a one-shot. `AMB_`/`MUS_` mean streamed
  stereo bed. A positioned loop must *not* be `AMB_`-prefixed, or it imports as stereo — which is why the street
  is `SFX_StreetGlass_Loop`.

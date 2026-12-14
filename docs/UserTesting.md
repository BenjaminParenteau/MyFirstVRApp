# User testing — High Stakes

Where every play test is recorded: what we tested, who tested it, what they said, and what we changed because of it. The before/after goes into the GDD and the individual videos. Round owner: Zach (Slot D); everyone helps run sessions.

Status: **Round 1 not yet run.** Fill the tables in as sessions happen — don't wait until both rounds are done.

- Current focus: **movement and comfort** (Milestone 4 — teleport, smooth movement, motion sickness).
- The menus / notebook / dialogue questions from Milestone 3 ride along in the same sessions (section 7), so testers are only recruited once.
- Plan and checklist: [Progress_Vol1.md](../Progress_Vol1.md). What the mechanics actually are: [StyleGuide.md §10](StyleGuide.md#10-locomotion-and-comfort).

---

## 1. What we are trying to find out

Two rounds, five or more testers each, on the Quest 3 APK.

| # | Question | How we answer it |
|---|---|---|
| Q1 | Can a player who has never used VR move around the casino without being told how? | Tasks T1–T3 with no coaching; count how many need a hint |
| Q2 | Which mode do people actually choose, and does it match what is comfortable for them? | Mode chosen at the start screen vs. their nausea score |
| Q3 | Does anything make people feel sick, and what specifically? | Comfort score after each block + the "when did it feel worst?" question |
| Q4 | Does teleport always have somewhere to go, and does it land where they aimed? | T2, T5, T6 — observer notes any rejected or surprising landing |
| Q5 | Can they find and change the comfort settings when they want to? | T4 |
| Q6 | Does the movement get in the way of playing (betting, talking, reading the notebook)? | T7 + the open questions |

**Success bar for the milestone:** every tester completes T1–T5 unaided or with one hint; no tester scores worse than 2 on the nausea scale; no tester is unable to reach somewhere they wanted to go.

---

## 2. Who tests

- **At least 5 per round**, at least **3 from outside the team**, and ideally at least one who has **never used VR**.
- Record only a first name or initials, whether they have used VR before, and whether they wear glasses (it affects fit and comfort).
- Say up front: this is a student game, it is being recorded in notes only, they can stop at any second for any reason, and stopping is useful data, not a failure.
- **Stop immediately** if they report nausea above 3, go quiet, sweat, or ask to sit down. Note where it happened. That is the single most valuable result we can get.

## 3. Setting up a session (15 min before the first tester)

1. Build and install the APK (`High Stakes > Build MVP World (all scenes)` first if the scenes changed, then File > Build Profiles > Android > Build and Run). Record the commit hash in the round's table.
2. Headset: clean the lenses, set the IPD, fresh battery, guardian/boundary set for a standing play space of at least 1.5 × 1.5 m with a chair behind the tester.
3. Reset the saved comfort choices between testers — they are kept in PlayerPrefs on the headset, so tester 2 would otherwise inherit tester 1's settings. (Uninstall/reinstall the APK, or clear the app's data from the headset's app settings.)
4. Cast the headset view to a laptop so the observer can see what they see.
5. One observer per session, with this page and a blank copy of the sheet in section 6.

## 4. The script (about 12 minutes)

Read the words in quotes and nothing else. **The observer stays quiet**: no coaching, no "try the other stick", no reacting to mistakes. Only note where they hesitate, ask for help, or fail. If they are stuck for **30 seconds**, give the one hint written next to that task, and mark the task as "with help".

> "You're a gambler on their last good night. You'll start in a dark room with a console in front of you. Take as long as you like, and tell me whenever something feels uncomfortable — I'll be asking about that at the end."

| # | Task | What you say | Done when | Your one hint if they stall |
|---|---|---|---|---|
| T1 | Start the night | "Have a look around, then start when you're ready." | They press START NIGHT | "Everything on the console can be pressed by pointing at it and pulling the trigger." |
| T2 | Cross the casino floor | "Get yourself over to the roulette table on the far side." | They are standing at the table | "Both thumbsticks do something." |
| T3 | Turn around | "Have a look at the room behind you." | They turn ~180° | "Try pushing a stick sideways." |
| T4 | Change the movement mode | "Switch to the other way of moving — whichever one you aren't using." | The mode changed (start screen rows, or the notebook's SETTINGS tab) | "Your notebook has a settings tab." |
| T5 | Cross back in the new mode | "Now get back to where you started." | They are at the entrance aisle | — |
| T6 | Through a door | "Find the VIP door and go through it." | They are in the VIP lounge | "Walk into a door to use it." |
| T7 | Move and play at once | "Place a bet at a table, then go and talk to the man in the suit." | A bet is placed and the Pit Boss has spoken | — |
| T8 | Free play (2 min) | "Last two minutes — do whatever you like." | Time up | — |

After T2 and after T5, ask: **"How does your stomach feel, 1 to 5?"** (1 = completely fine, 5 = I need to stop.) Write both numbers down — the comparison between the two modes is the point.

## 5. The questions at the end (2 minutes)

1. Comfort, 1–5 (1 fine, 5 awful) — **overall**, and **when did it feel worst?**
2. Which way of moving would you pick if you played again, and why?
3. Easy to move where you wanted, 1–5 (1 impossible, 5 effortless).
4. Did you ever try to go somewhere and not get there? Where?
5. Did anything make you lose your balance or want to reach for something?
6. What confused you?
7. What would you change?

## 6. Per-tester sheet (copy one per tester)

```
Round __   Tester ____________   Date ________   Build (commit) ________
VR before? none / some / lots      Glasses? y / n     Standing / seated

T1 start screen      done / with help / failed    time ____   notes ______________
T2 cross the floor   done / with help / failed    time ____   mode used: smooth / teleport
   nausea after T2: 1 2 3 4 5
T3 turn around       done / with help / failed    turn used: snap / smooth
T4 change the mode   done / with help / failed    time ____   found it in: start screen / notebook
T5 cross back        done / with help / failed    time ____   mode used: smooth / teleport
   nausea after T5: 1 2 3 4 5
T6 through a door    done / with help / failed
T7 move while playing done / with help / failed
T8 free play         stopped early? y / n   why ______________

Overall nausea 1-5 ____   worst moment ____________________________
Preferred mode: smooth / teleport   why ____________________________
Ease of moving 1-5 ____   Immersion 1-5 ____
Tried to go somewhere and couldn't: _______________________________
Confused by: ______________________________________________________
Would change: _____________________________________________________
Observer noticed: _________________________________________________
```

## 7. Riding along: menus, notebook, dialogue (Milestone 3)

Same session, after T8 if there is time. Ask them to open the notebook (N / left Y), find an item in it, and read the map page. Record ease 1–5 each for **menu**, **notebook**, **dialogue**, plus immersion 1–5. Anything they say about those goes in section 9 tagged `[UI]` so Slot C can pick it up.

---

## 8. Round 1 — results

Build: _(commit)_ · Date(s): _(dd mm)_ · Testers: _(n)_

| Tester | VR before | T1 | T2 | T3 | T4 | T5 | T6 | T7 | Nausea T2 / T5 / overall | Preferred mode | Ease | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| | | | | | | | | | | | | |

**What they said** (verbatim, one line each):

**Totals:** tasks unaided __ / __ · with help __ · failed __ · worst nausea __ · teleport preferred by __ of __

## 9. What we changed because of round 1

| # | What testers hit | Change | Where | Who |
|---|---|---|---|---|
| | | | | |

Every row here also goes under **Decisions** in `Progress_Vol1.md` as `Playtest R1 → change`, and the before/after into the GDD.

## 10. Round 2 — results

Build: _(commit)_ · Date(s): _(dd mm)_ · Testers: _(n)_ · Same script as round 1.

| Tester | VR before | T1 | T2 | T3 | T4 | T5 | T6 | T7 | Nausea T2 / T5 / overall | Preferred mode | Ease | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| | | | | | | | | | | | | |

**Round 1 → round 2 comparison** (this table is what the GDD write-up is built from):

| Measure | Round 1 | Round 2 |
|---|---|---|
| Tasks completed unaided | | |
| Testers needing a hint to move at all (T2) | | |
| Worst nausea score | | |
| Average nausea, smooth / teleport | | |
| Testers who couldn't reach somewhere | | |
| Preferred mode | | |

## 11. What we changed because of round 2

| # | What testers hit | Change | Where | Who |
|---|---|---|---|---|
| | | | | |

---

# Round 3 — audio, spatial sound and the blackout (Milestone 6)

## 12. Round 3 protocol

**What round 3 is for.** Rounds 1 and 2 asked whether the player could move without feeling sick. Round 3 asks something harder to get at: whether the building *sounds like a place*, and whether a player with no picture at all can still act. Most of it cannot be answered by watching — a tester who is lost in the dark looks identical to a tester who is thinking — so this round leans on **what they say out loud while playing** and on two before/after comparisons.

**Who.** Same bar as before: ≥ 5 testers, ≥ 3 from outside the team, ideally one who has never used VR. **One addition: at least one tester who has not played our game before at all**, because the room-tone test is worthless on anyone who already knows the building's layout by sight.

**Build.** Standalone APK on Quest 3, for the reasons in Decisions (2026-11-11) and one more specific to audio: **voice count and audio memory cannot be judged in the simulator**, and the DSP buffer and doppler settings changed this milestone have never run on device.

**Headphones.** The Quest's built-in speakers leak badly and roll off the low end — which is where four of our six room tones live. **Every round 3 session uses headphones.** A session run on the open speakers is not evidence about the mix.

### Setup (10 min before the first tester)

The usual, plus:

- Set the four bus volumes to their defaults and **do not touch them between testers**, or the mix data is worthless.
- Check **SOUND CUES** is off at the start of each session (it is an accessibility option, and we want to know whether the game works without it).
- Confirm the blackout restores: enter it once and leave it once before anyone arrives. **If the lighting does not come back, stop — do not run sessions on that build.**
- Have `Logs/AudioQA/play-check.txt` showing a PASS for the build you are about to test.

### 12a. The listening pass (about 4 minutes, eyes closed)

Done **first**, before they have seen anything, and it is the one part of the round that must not be reordered — it only works once per tester.

> "I'm going to put you in four different rooms in our casino, with your eyes closed. Don't open them. After each one, just tell me what kind of room you think you're in and anything you think is in there with you."

Move the rig to each of four areas (casino floor, VIP lounge, back of house, vault) and hold for **about 20 seconds** each, in an order you vary per tester. Record for each: **what they called it**, **whether it was right**, and anything they named that is actually in the bed.

| What you are measuring | Pass looks like |
|---|---|
| Can they place the room by sound alone? | **3 of 4 correct.** This is the premise the blackout rests on; below 3 the beds need another pass before the dark mode means anything |
| Do they describe it as a *place* or as a *sound*? | "a big echoey bar" rather than "some low noise" |
| Does anything in a bed read as a bug? | Nothing described as "a buzz", "a hum that shouldn't be there", or "something broken" |

### 12b. The lit game (about 7 minutes)

Run **T1–T7 from §4 unchanged**, so round 3's comfort numbers stay comparable with rounds 1 and 2 — the DSP buffer change and the whole emitter load are new CPU cost, and the honest check is whether comfort got worse. Ask for the **stomach score after T2 and T5 exactly as before**.

Add these, which only exist now that there is sound:

| # | Task | What you say | What you are measuring |
|---|---|---|---|
| T9 | Footsteps | — (ask nothing; watch) | Does anyone mention them unprompted? **An unprompted comment is a bad sign** — correct footsteps are not noticed |
| T10 | Find something by ear | "Somewhere in this room a machine is humming. Walk to it." | Whether a runtime emitter is actually locatable, which is the whole premise of the spatial audio work |
| T11 | A door | "Go through any door." | Does the door sound land with the travel, or feel detached from it? |

### 12c. The blackout (about 6 minutes)

> "The power is about to go out. When it does, you'll only have sound. There's no time limit and nothing can hurt you. Please say out loud what you're hearing and what you're trying to do."

**Thinking aloud is the actual instrument here.** Prompt once if they go quiet for 20 seconds: *"what are you hearing?"* — that is allowed and is not coaching.

| # | Task | Done when | Your one hint if stalled 45 s |
|---|---|---|---|
| B1 | React | — | — (record their first words; this is where you learn whether it read as deliberate or as a bug) |
| B2 | Find the ping | They press it | "One of the controller buttons makes a noise." |
| B3 | Reach the first objective | Beacon reached | "Something in the room is making a sound. It gets more insistent as you face it." |
| B4 | Finish the run | All objectives reached, or they give up | — |

Record: **whether they finished**, **time**, **bumps and pings** (the run logs these — `[BlackoutRun]` in the Console), **how many Guide nudges fired**, and **whether they ever moved confidently** rather than shuffling.

**Then, immediately, the nausea question again — 1 to 5.** This is the single most important number in round 3 and it is the easiest to forget. People move differently when they cannot see: slower, with more head turning, and with no horizon. That interacts with everything milestone 4 tuned, and a blackout that is comfortable for four people and sickening for the fifth is a finding we need before submission, not after.

### 12d. The questions at the end (3 minutes)

Keep §5 questions 1–7, then:

8. Could you tell which room you were in with your eyes closed? Which one was obvious, which was vague?
9. Did the footsteps feel like **yours**? (Wrong-surface or wrong-rate footsteps are worse than no footsteps.)
10. In the dark: could you get out? **How did it feel** — tense, frustrating, boring, unpleasant?
11. Was anything too loud, or did anything drown out something you were trying to hear?
12. Did the Guide help, or get in the way? Did he ever tell you something you had already worked out?
13. Was there a moment you knew you were going the right way? What told you?
14. Did anything sound wrong, broken, or like a bug?

Question 11 is Pak's data and question 9 is Zach's; 10 and 13 decide whether the blackout is a feature or a gimmick.

### 12e. Per-tester sheet (round 3)

```
Round 3   Tester ____________   Date ________   Build (commit) ________
VR before? none / some / lots     Played our game before? y / n
Headphones: y   Bus volumes at defaults: y   SOUND CUES: off

12a LISTENING (eyes closed, 20 s each, order varied)
  room 1 ________  called it ______________________  right? y / n
  room 2 ________  called it ______________________  right? y / n
  room 3 ________  called it ______________________  right? y / n
  room 4 ________  called it ______________________  right? y / n
  correct: __ / 4      described as a place / as a sound
  anything they thought was broken: ____________________________

12b LIT GAME (T1-T7 as rounds 1-2)
  nausea after T2: 1 2 3 4 5     after T5: 1 2 3 4 5
  T9  mentioned footsteps unprompted? y / n   what they said ________
  T10 found the humming emitter? done / with help / failed  time ____
  T11 door sound felt: attached / detached / not noticed

12c BLACKOUT
  first words when the lights died: ____________________________
  read as deliberate? y / n / unsure
  B2 found the ping: done / with help / failed   time ____
  B3 first objective:  done / with help / failed  time ____
  B4 finished the run: y / n (gave up at ___)     run log: ______________
  Guide nudges fired: ____   moved confidently? y / n / eventually
  NAUSEA AFTER THE DARK: 1 2 3 4 5   <-- do not skip

END QUESTIONS
  room tones obvious / vague: _________________________________
  footsteps felt like mine? 1-5 ____
  in the dark it felt: ________________________________________
  too loud / masked something: ________________________________
  the Guide: helped / got in the way / both ____________________
  "I knew I was going the right way when": ____________________
  sounded broken: _____________________________________________
  Immersion 1-5 ____ (compare with rounds 1-2)
  Observer noticed: ___________________________________________
```

## 13. Round 3 — results

| Tester | VR exp. | Room tones (/4) | Nausea T2 / T5 / dark | Blackout finished | Footsteps felt theirs (1-5) | Immersion (1-5) |
|---|---|---|---|---|---|---|
| | | | | | | |

| Measure | Round 2 | Round 3 |
|---|---|---|
| Average nausea, smooth / teleport | | |
| Average nausea, in the dark | — | |
| Room tones identified unseen | — | /4 |
| Finished the blackout run unaided | — | |
| Mentioned footsteps unprompted | — | |
| Immersion | | |

## 14. What we changed because of round 3

| # | What testers hit | Change | Where | Who |
|---|---|---|---|---|
| | | | | |

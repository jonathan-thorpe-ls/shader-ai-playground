# Virtual Instrument - Backlog

The candidates for Virtual Instrument's work, highest priority first.
When an item is taken up it moves into a phase plan and leaves this
file; when a phase finishes, what it left open is added here.

Written on 2026-12-19, when the section was started. Phase 1 was
built and finished the same day; what it left open is below (source
"P1"). No phase is in progress.
Sources: "Brief" is the owner's brief ([Done/Ideas.md](Done/Ideas.md));
"Answers" are the owner's answers of 2026-12-19
([Design](Design.md) §11.1); "Design" is [Design.md](Design.md); "P1"
is the [Phase 1 plan and log](Done/Phase1-ContactsToNotes.md).

## Contents

1. [Checks only the owner can make](#1-checks-only-the-owner-can-make)
2. [Decisions to confirm](#2-decisions-to-confirm)
3. [The phases planned](#3-the-phases-planned)
4. [P1: next](#4-p1-next)
5. [P2: soon](#5-p2-soon)
6. [P3: later](#6-p3-later)
7. [P4: ideas](#7-p4-ideas)
8. [For other sections](#8-for-other-sections)

## 1. Checks only the owner can make

| From | Check |
| --- | --- |
| P1 §7 | Confirm or change the eighteen defaults of the Phase 1 plan (§2.2). The phase started on 2026-12-19 at the owner's request with them as written; D3 and D5 were corrected while building (P1 §9.1, §9.4) |
| P1 M9 | Play `3 Bars And Strikers` with the mouse: is it an instrument. The mouse of scenes 2 and 3 was not tried by anyone: no test drives it ([Demos](Demos.md) §3, §4) |
| P1 M9 | Listen to `4 Mapping Comparison`: does *Heavy is dark* make the mass heard as more than level, and is the comparison one after the other useful ([Demos](Demos.md) §5) |
| P1 M11 | Judge the phase: is the gesture vocabulary right, and is it ready for a hand |
| P1 M10 | Read the measurements of delay and cost ([Design](Design.md) §9, §10): the delay after the physics step was the same for every strike to 1 to 2.6 ms; the path costs about 2 µs a stream a frame |

The checkpoints of Phase 1 are added here by the milestones that
reach them. Checkpoint 1a (the strike bench) was passed on 2026-12-19:
the owner found it fine and accepted the delay of spike S1 (P1 §9.8).
Checkpoint 1b (hold and twist) was passed the same day, the owner
asking for the phase to be completed with nothing changed (P1 §9.9).

## 2. Decisions to confirm

The documents were written with these. None is confirmed.

| What | Where | Note |
| --- | --- | --- |
| The eighteen defaults of Phase 1 | [P1](Done/Phase1-ContactsToNotes.md) §2.2 | Among them: the order of the three phases (D1); one contact stream is one note, and an object is of one kind (D7); the response belongs to this package and not to the patch (D9); the four patches (D12); takes in this package (D13) |
| Three choices of Checkpoint 1b, kept as built | [P1](Done/Phase1-ContactsToNotes.md) §9.9 | A faster lift lengthens the release on all four patches; damping reads the depth when touching, so a deeper press also damps; the streamed values are ramped (spike S4), and P in `2 Hold And Twist` switches them to predicted. The owner passed the checkpoint without choosing |
| What Phase 1 decided while building | [Design](Design.md) §11.3 | The runtime on the interaction package; the geometric mean; `surface.x` and `surface.y`; a ramped stream by default; the cut of a stolen note; the held patches' level; scene 4's lanes heard one after the other, and its second mapping |
| The cut into phases after the first | [Overview](Overview.md) §4 | The owner chose hands and controllers in VR as Phase 2. What follows, and its order, are the planner's |
| Which headset | [Overview](Overview.md) §4 | The owner said PC VR from a Windows machine. The model is not named, and the development machine is a Mac: how Phase 2 is built and checked across the two machines is for its plan |
| The brief is kept as written | [Done/Ideas.md](Done/Ideas.md) | It was `Docs/VirtualIntrument/Ideas.md`; the folder was renamed with the owner's word and the brief moved to `Done/` as the Link section's was |

## 3. The phases planned

| # | Item | State |
| --- | --- | --- |
| 1 | **Phase 1: Contacts to notes.** The package `com.sonosthesia.instrument`: the `gesture` schema, the gesture map and its mapping asset, a response per patch, the consumer that plays the wavetable instrument, takes, four patches and four scenes of primitives in the Editor | **Finished** on 2026-12-19 ([plan and log](Done/Phase1-ContactsToNotes.md), its summary at the top of §9). Its defaults are unconfirmed (§2), and the owner's checks of M9 to M11 are in §1 |
| 2 | **Phase 2: Hands and controllers in VR.** No plan. The same contacts under hands and controllers: the hand's touch actors of `com.sonosthesia.channels.xr` with contact profiles of their own (a fingertip sharp and light, a palm blunt and heavy), the scenes of Phase 1 at a hand's scale, the delay from a hand to its sound | To plan; Phase 1 is finished. A PC VR headset from a Windows machine (§2). Control Channels has not had its hand tracking checked on a headset; its thresholds are first guesses |

## 4. P1: next

| Item | Note | From |
| --- | --- | --- |
| **The subtractive synth played from a gesture channel** | Sound Phase 6 gave it stage factors too. The consumer of Phase 1 is written for the wavetable instrument; a second instrument shows whether the gesture vocabulary is tied to one | Answers |
| **The scraped resonator played from contacts** | It has no notes: a strike and a contact map onto it directly, and the sound section's `ScrapeTable` already does so without channels. Whether it reads the gesture channel or the contact channel is the first question | Answers |

## 5. P2: soon

| Item | Note | From |
| --- | --- | --- |
| Sharpness from the primitive's geometry, with an authored trim | A small sphere is sharp and a large one blunt; a box has a corner, an edge and a face; a capsule an end and a side. Scaling a primitive would then change its sound. The owner chose authored values for Phase 1. It belongs in the collision and touch sources | Answers |
| One note across both kinds of contact | A strike through the physics collision that becomes a hold through an overlap volume, on one object, as one note. Phase 1 gives an object one kind (P1 D7) | Design §12 |
| More gestures on the same vocabulary: bowing and rubbing, a continuous surface whose position is the pitch, two bodies on one note | Each needs a scene of its own and may need a field (a grain, a weight apart from energy, a bend). The owner chose ten fields; a thirteen-field list was offered with these three | Answers |
| A MIDI or MPE note mapped into the gesture channel | So that a keyboard plays the same responses. A mapping from the `note` schema of `com.sonosthesia.midi.channels`; a dependency on that package, for the owner to decide | Design §11.1 |
| **The cost in a player build** | Phase 1 measured the map and the consumer in the Editor, Edit Mode: about 1.7 µs and 0.25 µs a stream a frame ([Design](Design.md) §10). Measure them in a Release player, with the synth's side, before a hand puts many contacts on at once | P1 M10 |
| **A take written by the scene that records it** | Scene 4's take is recorded by scene 1's live test into `Unity/Temp/VirtualInstrument` and copied by hand to `Phase1/Takes`. A menu item that records a scene's pass would keep it in step when scene 1 changes | P1 M9 |
| Morphing between two drawn envelopes | A patch with a soft and a hard version of each envelope and a morph position per note. Offered as the envelope model and not taken; it belongs to Sound | Answers |

## 6. P3: later

| Item | Note | From |
| --- | --- | --- |
| Voice from a microphone as a source of gestures | Level, pitch and brightness of the voice as energy, pressure and brightness. No design yet. It needs audio input and analysis at a low delay | Brief |
| Facial expressions as a source of gestures | No design yet. It needs a headset or a camera that gives them | Brief |
| Control Signals: visuals that follow a note, through the bridge of Control Channels | The gesture channel can already feed `com.sonosthesia.channels.signals` with no change. The owner kept Control Signals out of Phase 1 | Answers |
| Control Signals: signals that shape the instrument | A slow swell that every note follows, a mapping whose ranges move with the music. It needs the bridge between Sound and Control Signals that the owner deferred, or operation parameters read from a channel (Control Channels backlog) | Brief; Answers |
| Sharpness measured from the contact patch | From the depth and the contact points that physics reports, for any collider. Noisy and hard to test | Answers |
| **A rise of 705 ms on one struck bar note** | In scene 4's offline report, strike 11 of the take (0.58 of energy, a middle striker) rises in 705 ms on the struck bar, in lanes 1 and 2, where its neighbours rise in 6 to 13 ms; its onset (1.6 ms) is like theirs. Likely the harness's 90 % point found on a later swell of the note's level, as the onset note of [Design](Design.md) §10 says of the breath. Look at the note's level curve before trusting rise times above 50 ms | P1 M9 |
| Haptics from the gesture channel | A controller that answers the strike it made. Haptics belong to XR Interaction | Design §1 |

## 7. P4: ideas

Recorded so that they are not proposed again as new. None has a plan.

- **A mapping drawn as a graph.** Control Channels plans a graph in
  which a wire is a channel (its Phase 5). A gesture map would be a
  node of it.
- **A response edited beside the patch**, in the sound section's
  generated panel, with the gesture fields as sources.
- **A standalone headset.** The sound section has not measured Burst
  or the output delay on one.

## 8. For other sections

What Phase 1 found that the sound engine or the channels packages
lack (its rule 2). Each item was copied to that section's backlog
when the phase closed: the one item below is in Control Channels'
[Backlog](../ControlChannels/Backlog.md) §4. Nothing was found for
Sound.

| Section | Item | From |
| --- | --- | --- |
| Control Channels | **`FollowOperation` throws after a domain reload.** With a scene open that holds a follower (this section's gesture map; the core's operations too), a recompile and the next bind throw `IndexOutOfRangeException` in `EnsureSlots`: Unity keeps `_freeSlots` and `_freeCount` across the reload, as private fields of supported types, but not `_slots`, whose `Slot` type is not serializable, so the count overruns the array. Resetting the free list in `OnBind` (or marking the fields `[NonSerialized]`) would fix it. Opening the scene again clears it | P1 §9.9 |

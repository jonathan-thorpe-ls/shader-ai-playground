# Control Channels - Backlog

The work planned for Control Channels and the candidates after it,
highest priority first. When an item is taken up it moves into a phase
plan and leaves this file; when a phase finishes, what it left open is
added here.

Rewritten on 2026-12-16, the day the section started, after the owner
separated channels from Control Signals. Phases 1 and 2 were built and
finished the same day, Phase 3 on 2026-12-17 and Phase 6 on 2026-12-19
(their logs are
[Done/Phase1-ChannelCore.md](Done/Phase1-ChannelCore.md),
[Done/Phase2-OperationsAndSignalsBridge.md](Done/Phase2-OperationsAndSignalsBridge.md),
[Done/Phase3-InteractionAndR3.md](Done/Phase3-InteractionAndR3.md)
and [Done/Phase6-ContactDetail.md](Done/Phase6-ContactDetail.md)). Sources:
"Study" is [Done/Preliminary.md](Done/Preliminary.md); "Design" is
[Design.md](Design.md); "P1" to "P3" are the phase plans; "the first
design" is the design and the three plans as committed at `05cffa0`,
which git keeps.

On 2026-12-19 the owner had a further phase planned and built,
**Phase 6 (contact detail)**, for the new
[Virtual Instrument](../VirtualInstrument/Overview.md) section. "Answers" are the owner's answers of that day,
recorded in that plan's §2.1.

The same day the owner had **Phase 7 (pitched contacts)** planned,
for Virtual Instrument's Phase 2, and had it built on 2026-12-20; its
log is [Done/Phase7-PitchedContacts.md](Done/Phase7-PitchedContacts.md)
(summary and hand-over note at the top of its §9).

## Contents

1. [Checks only the owner can make](#1-checks-only-the-owner-can-make)
2. [Decisions to confirm](#2-decisions-to-confirm)
3. [The phases planned](#3-the-phases-planned)
4. [P1: next, after the phases](#4-p1-next-after-the-phases)
5. [P2: soon](#5-p2-soon)
6. [P3: later](#6-p3-later)
7. [P4: ideas](#7-p4-ideas)
8. [For other sections](#8-for-other-sections)

## 1. Checks only the owner can make

Each phase plan lists its checks in its §7, and the milestone that
names one adds it here. None has been reported yet. Those of phases 1
to 3 are all open; how to make each is in its plan's §7 and
[Demos](Demos.md) §5 to §7.

| From | Check |
| --- | --- |
| P1 M0 | Confirm or change the defaults D1 to D15 of [Phase 1](Done/Phase1-ChannelCore.md) §2.2 (also §2 below) |
| P1 M4 | Look at the hub's Inspector while a scene plays: is the live table readable; is one row per channel the right way to declare them; are 16 and 1024 the right defaults |
| P1 M5 | Read the two ten-line examples ([Demos](Demos.md) §2): is this the amount of code a consumer should take |
| P1 M9 | `2 Pointer Pad` with a mouse, then on a touch screen with several fingers: does each finger keep its marker; do the lines start where the finger did. Also: should a pointer pressed off the pad that slides onto it begin a stream (it does) |
| P1 M9 | `3 Collisions`: do the bursts match what is seen. Is a minimum impulse of 1 N·s right, or should a contact at rest be told apart another way (taken up by Phase 6: the hold of a parting, [Design](Design.md) §10.4 and §20.21, which found that in this scene no bounce comes back within it) |
| P1 M9 | `4 Limits And Growth`: are the three policies the ones wanted, and are their names right; is growth the behaviour wanted |
| P1 M11 | Judge the core against the 1.x set-up it replaces: the number of components, and what is still missing before the bridge and the operations of Phase 2 (the Phase 1 log's summary has a first answer) |
| P2 M0 | Confirm or change the defaults D1 to D15 of [Phase 2](Done/Phase2-OperationsAndSignalsBridge.md) §2.2 |
| P2 M5 | Set up the mapping of [Demos](Demos.md) §3 by hand from an empty scene: is it few enough steps; are the names of the operations and their options right; what is missed most without a drawn graph |
| P2 M6 | Read what the four spikes found ([Design](Design.md) §12.5). All four answers were yes, so nothing is asked of Control Signals from them |
| P2 M8 | Open a signal graph with *Channel Summary* and *Channel Strands* (`Unity/Assets/Scenes/ControlChannels/Phase2/Graphs`) in the Graph Toolkit window: are the nodes readable; is anything of channels showing in the signals library that should not |
| P2 M10 | `1 Map` and `2 Envelopes` with a mouse or a touch screen ([Demos](Demos.md) §6.1, §6.2): does the held envelope feel right; is the fixed step what was wanted |
| P2 M10 | `6 Stream Graphs` against `7 Strand Lanes` ([Demos](Demos.md) §6.6, §6.7): is a graph per stream the right main road, and is the lanes form worth keeping. Also: are the lamps' brightness and colours right now that their emission shows (both phases' scenes were lit through their base colour alone until M10) |
| P2 M12 | Judge the separation: does anything in the bridge pull the two libraries towards each other |
| P3 M0 | Confirm or change the defaults D1 to D9 of [Phase 3](Done/Phase3-InteractionAndR3.md) §2.2 (also §2 below) |
| P3 M1 | Is a player build with IL2CPP wanted for R3? No Windows IL2CPP module is installed; the Android one is the sound section's target. And should NuGetForUnity stay in the manifest (it restores R3 on a fresh clone)? ([Design](Design.md) §20.16) |
| P3 M6 | Set up a touch pad by hand from an empty scene (the steps are in the M6 hand-over note of [Phase 3](Done/Phase3-InteractionAndR3.md) §9). Are they few enough; are the names of the components and their options right |
| P3 M7 | Confirm the XR packages (XR Hands 1.10.0, XR Management 6.0.0, OpenXR 1.19.0) and that OpenXR is set up for the desktop only, with *Initialize XR on Startup* off. Hand tracking and the Oculus Touch profile were turned on for Standalone as defaults: keep them, or name the headset's profile. OpenXR keeps a feature list for Android in its settings asset, every feature off ([Design](Design.md) §20.17) |
| P3 M9 | `6 Hands` with a headset ([Demos](Demos.md) §7.6): start XR by hand, enable the *XR Hands Pose Provider* on `Hands` and give it to both *Hand Touch Actors*. Do the fingertips touch the pads where they are seen; do `pinch` and `curl` follow the hand; is *Smooth* (One Euro, 1 Hz, β 2) tuned. No test uses a headset |
| P3 M9 | `7 Double Tap` ([Demos](Demos.md) §7.7): is the rule written with R3 easier to read than the same rule written on the channel would be, and is the adapter worth keeping as a package |
| P3 M9 | Look at the seven scenes of Phase 3 ([Demos](Demos.md) §7): are they what the plan meant. Scene 5 deforms a tube, not a plane as the plan's table suggests (vertex deformers do not run on a parametric plane) |
| P3 M11 | The order of what follows: notes (Phase 4) before the graph (Phase 5), or the other way (§2, §3) |
| P6 M0 | Confirm or change the defaults D1 to D12 of [Phase 6](Done/Phase6-ContactDetail.md) §2.2 (also §2 below). The owner said the phase may start on 2026-12-19; its defaults were taken as written |
| P6 M1 | Read what the spikes found ([Design](Design.md) §20.20): what physics tells a source at the first contact, while it lasts and at the end; that a collision's first impulse is not the whole impact; that a touch's depth is the shortest way out |
| P6 M7 | Open `1 Strike Detail` and `2 Touch Detail` in Play Mode ([Demos](Demos.md) §8): are the readings believable, and are these the right things to know about a contact. At the checkpoint the owner asked for bouncier strikes (done: [Design](Design.md) §20.20, S5) and to measure and close; this question was not answered |
| P6 S5 | **The project's bounce threshold.** PhysX bounces nothing slower than `Physics.bounceThreshold` along the normal, whatever the materials; the project has Unity's default, 2 m/s (`ProjectSettings/DynamicsManager.asset`). Scene `1 Strike Detail` lowers it to 0.2 m/s while it plays. Lower it for the whole project (every section's physics would change: check the sound and Reactive Geometry scenes that use physics), or keep it per scene. Virtual Instrument's strikes will want it low |
| P6 M9 | Judge Phase 6: may Virtual Instrument Phase 1 start on it ([Phase 6](Done/Phase6-ContactDetail.md) §9.0, the hand-over notes §9.8 and §9.13) |
| P7 M0 | Confirm or change the defaults D1 to D8 of [Phase 7](Done/Phase7-PitchedContacts.md) §2.2 (also §2 below). The owner asked for the phase to be built on 2026-12-20; its defaults were taken as written. Its rule 2 asked for the owner's word before `LinkPitchedSchemas` (Link's bridge) was changed, because Link's Phase 3 was then uncommitted; that phase was committed and finished by then, and the change was made with the request to build the phase (its §9.1). Say if it should have waited |
| P7 M4 | Open `1 Pitched Targets` in Play Mode ([Demos](Demos.md) §9): does each contact show the pitch of what it met; does a pitch changed in the Inspector while it plays show at the next contact. Say whether Virtual Instrument Phase 2 may start on it ([Phase 7](Done/Phase7-PitchedContacts.md) §9, the hand-over note) |
| P2 M12 | Remove `com.sonosthesia.channels.signals` from the project in a scratch copy, compile, run the other channels assemblies, and put it back (the plan's fifth aim). Not done by the agent: with the shared Editor, the section's scene tests and the bridge builder in `Assets` would stop compiling and the Editor would not reload. What was checked instead: no channels package assembly names the bridge (only the bridge's own four and the section's two scene-test assemblies do), and `ChannelsDependencyTests` passes |

## 2. Decisions to confirm

The documents were written with these defaults. None is confirmed.

| What | Where | Note |
| --- | --- | --- |
| The fifteen defaults of Phase 1 | [P1](Done/Phase1-ChannelCore.md) §2.2 | Among them: 16 strands at start and 1024 at most, doubling (D3); the lowest free strand first (D4); the section's own field types (D6); the core ships no general handlers (D10) |
| The fifteen defaults of Phase 2 | [P2](Done/Phase2-OperationsAndSignalsBridge.md) §2.2 | Among them: an operation is a component and a derived channel a row of the hub (D1); what *Map* can express (D5); the three forms of the bridge (D9); the bridge goes without what the public API of Control Signals does not offer (D12) |
| The nine defaults of Phase 3 | [P3](Done/Phase3-InteractionAndR3.md) §2.2 | Among them: how R3 is installed (D1); XR code in a channels package (D5); which XR packages, and for the desktop only (D6) |
| The twelve defaults of Phase 6 | [P6](Done/Phase6-ContactDetail.md) §2.2 | Among them: the fields in the registered schemas (D1, kept after S2: [Design](Design.md) §20.22); incidence from 0 to 1 (D3); the pair's effective mass (D4); the hold of a contact at rest, 0.1 s and 5 mm by default after M4 (D9) |
| The eight defaults of Phase 7 | [P7](Done/Phase7-PitchedContacts.md) §2.2 | Among them: `ContactPitch`, a note number 0 to 127 with fractions, beside `ContactProfile` (D2); the nearest enabled pitch on the source's object or above, read at each begin (D3); a `defaultPitch` of 60 on each source (D4); the pitched schemas built from the plain ones (D5) |
| The cut into five phases, and notes before the graph | [Design](Design.md) §20.7 | The owner said the core comes first, the graph later, and that parity may come after Phase 3. The rest is the planner's |
| The six packages | [Design](Design.md) §3 | The owner decided a core, a bridge, an R3 adapter and extension packages; the cut into six is the planner's |
| The first three plans were replaced, not moved to `Done/` | This folder | They were never started, so they are no log of work. Git keeps them at `05cffa0`, and [Design](Design.md) §20.2 records what they showed. The plans have new file names; phase numbers 1 to 3 are kept |

## 3. The phases planned

| # | Item | State |
| --- | --- | --- |
| 4 | **Phase 4: Notes. The next phase.** No plan yet: Phase 3 finished on 2026-12-17 ([Done/Phase3-InteractionAndR3.md](Done/Phase3-InteractionAndR3.md)), so it can be written now. A package `com.sonosthesia.channels.midi` over `jp.keijiro.rtmidi` with scripted ports for tests; the `note` schema (pitch in MIDI note numbers with fractions, the 0 to 1 values, bend in semitones); MIDI and MPE note sources (the same key twice is two streams; a note-off ends the oldest); MIDI and MPE outputs as listeners (every note that starts, stops; the MPE output gives each stream a member channel and holds 15); the *Arpeggio* operation (a schedule of derived streams per held stream, at times that do not depend on the frame rate, parents kept); the 1.x instrument mappings as chains of *Map*; `Aftertoucher` and the spawn packages; and an account of every runtime type of the 1.x channel and interaction packages and of those built on them, `sculpt` and `visualflow` included, as ported, replaced or left out with the reason. No test opens a real MIDI port | To plan. The notes half of the first design's third plan (`Phase3-ChannelWiresAndNotes.md` §5.5 to §5.11 at `05cffa0`) is a text to start from; its graph nodes are not. What Phase 3 learned that the plan needs: (1) **look at every scene's capture**, since four Phase 3 scenes passed every test while wrong ([Design](Design.md) §20.18), and read what a host or engine of another section actually runs before building on it; (2) **measure allocation in frames that allocate**, not in bytes over a long window: the Editor allocates on its own threads; (3) **restart the Editor after installing a package** before allocation tests; (4) `jp.keijiro.rtmidi` is already in the manifest for the sound section (`com.sonosthesia.sound.midi`); depending on it from a channels package is fine, but changing its entry is the sound section's business; (5) a source that is a function of the time (`TouchMover`, `TapPattern`) makes scene tests exact at any frame rate, and a scripted MIDI port should be one |
| 5 | **Phase 5: A graph for channels.** No plan yet. An editor graph of this section's own, in which a wire is a channel and a node an operation, a source or a consumer; drawing it declares what a hub and its operation components hold by hand, and the same operation code runs it. It starts with spikes on what Graph Toolkit allows | To plan, against the operations and consumers that exist by then. Direction in [Design](Design.md) §14 |

## 4. P1: next, after the phases

| Item | Note | From |
| --- | --- | --- |
| **The hand's pose in the `touch` schema: spread, tension, grasp** (asked by the owner on 2026-12-19, for Virtual Instrument's hands) | The `touch` schema has three hand fields today, set by `HandTouchActors` in `com.sonosthesia.channels.xr`: `pinch` and `grip` for the hand, `curl` for the joint (a controller gives its trigger and grip, `curl` 0). Wanted: **spread** (how far the fingers are apart), **tension** (how tense the hand is, which no tracker reports as such: to be found from the joints) and **grasp** (whether it is `grip` as it stands or a measure of its own is to be settled). Each new field needs a definition from the joints of XR Hands, a value for a controller and for a scripted hand (tests need no headset), and its place in the schema. The gesture map reads any field of its input schema as a term, so the mappings need no code: the default touch mapping and the responses decide which gesture fields the pose shapes (a tense hand harder, a spread hand brighter, for example), or the gesture vocabulary gains a field. Virtual Instrument judged its Phase 1 not ready for a hand without it | [Virtual Instrument Backlog](../VirtualInstrument/Backlog.md) §4 |
| **`FollowOperation` throws after a domain reload** (found by Virtual Instrument on 2026-12-19) | With a scene open that holds a follower (the core's operations, Virtual Instrument's gesture map), a recompile and the next bind throw `IndexOutOfRangeException` in `EnsureSlots`: Unity keeps `_freeSlots` and `_freeCount` across the reload, as private fields of supported types, but not `_slots`, whose `Slot` type is not serializable, so the count overruns the array. Resetting the free list in `OnBind`, or marking the fields `[NonSerialized]`, would fix it. Opening the scene again clears it. Met again by Virtual Instrument's Phase 2 (its M9), after a script reload with a scene of pitched keys open: the scene stays silent until it is opened again | [Virtual Instrument Phase 1](../VirtualInstrument/Done/Phase1-ContactsToNotes.md) §9.9; [Phase 2](../VirtualInstrument/Done/Phase2-PitchedLayouts.md) §9.8 |
| **A speculative contact begins a collision stream with no impulse** (found by Virtual Instrument on 2026-12-20) | A body whose collision detection is *Continuous Speculative* makes contacts with colliders near its path, not only with what it strikes. A `CollisionChannelSource` on such a collider gets `OnCollisionEnter` and, with `minimumImpulse` at its default of 0, begins a stream: in Virtual Instrument's `3 Kit And Bars`, a mallet falling on one bar of a marimba (bars 1 cm apart) began a stream on the two bars beside it too, 26 strikes for 10 mallets. With *Continuous* (swept) detection there were none. Options: a default minimum impulse above 0, or the source leaving out a contact whose impulse is 0 at the enter and beginning the stream at the first step with an impulse; either needs Phase 6's hold and gentle strikes measured again | [Virtual Instrument Phase 2](../VirtualInstrument/Done/Phase2-PitchedLayouts.md) §9.13 |
| **Report a schema that does not fit what a component needs** (a field missing, or of another type), on the component and on the hub, as [Design](Design.md) §8 describes | Phase 2's operations and the bridge report a field that does not fit, on themselves (and the operations on the hub). Phase 1's sources and handlers still leave out a field their channel lacks, without a word | P1 M4 |
| **A burst larger than the maximum in one frame is dropped before the policy sees it** | The pending list is bounded by the maximum ([Design](Design.md) §5.5). Scene 4 spreads its bursts over frames to avoid it; a long frame in Play Mode, or an operation that fans one stream out, can still drop. Options: let refused begins be decided at issue time, or let the pending list hold more than the maximum | P1 M3, M9 |
| **Notes from an XAS file as a channel.** A source that is a function of the time: the table follows the playhead, so it scrubs where a live channel does not | Needs a rule that gives a note the same strand whether it is reached by playing or by a seek (study spike K5), and a clock to follow. `com.sonosthesia.xas` (the readers) has no dependency on signals, so the package can depend on it and on channels alone | Study §5 (S3), §12.1 |
| **What Phase 4's account of 1.x leaves unported** | Filled by that phase | §3 item 4 |

## 5. P2: soon

| Item | Note | From |
| --- | --- | --- |
| Setting a row of fields at once | With five fields set per stream, the step with every strand in use costs about 1.5 µs per stream in Debug code ([Design](Design.md) §20.14); each `Set` looks up the stream and the field. Phase 2's operations write every field of every stream each frame and cost about the same, 1 to 2.5 µs a stream ([Design](Design.md) §20.15): a faster write would speed them up too. Time the writes apart from the step first. Phase 6 did (S2): about 85 ns per `Set` at 256 streams, against 3 to 4 % for the width of the row; a Phase 6 touch row costs 1.4 µs a stream a step, 0.8 µs of it the writes it added ([Design](Design.md) §20.22) | P1 M10, P2 M11, P6 M1 |
| The cost of a pool's turnover | Every stream replaced in one frame: 2.4 ms at 256 streams with two handlers per object (Debug). Activation of the objects is the likely part and was not timed apart; a pool set not to deactivate would show it. With a target per object (*Stream Signals*), the first begin of an object costs 12.6 to 14.5 KB and later begins 1.4 to 2.3 KB ([Design](Design.md) §20.15) | P1 M10, P2 M11 |
| A broad phase for touch sources | A touch step tests every actor against every pad from the transforms: about 6 µs per actor and pad in Debug code, 0.76 ms for 32 actors and four pads ([Design](Design.md) §20.19). Fine at a hand's scale; a room of pads and many actors would want physics triggers or a grid of the pads. Virtual Instrument's Phase 2 measured it on its layouts (its spike S3, its [Design](../VirtualInstrument/Design.md) §13.5): 128 touch volumes cost 30 µs a physics step with no actor, 201 µs with 2 actors near and 889 µs with 10, about 0.7 µs per volume and actor; each source also samples each actor again. A broad phase (an actor's bounds against the volume's, or one overlap query per actor that finds the volumes) and one sample per actor per step would let a keyboard of 128 keys under two hands cost little | P3 M10; Virtual Instrument P2 M1 |
| What allocates on the Editor's other threads | On 2026-12-17 the Editor allocated about 3.5 KB/s with the main thread asleep, before and after a restart (*GC Allocated In Frame* counts every thread). Phase 3's scene tests count the frames that allocate rather than the bytes, so the scenes still show they allocate nothing; a long window measured in bytes no longer reads 0. Find the source with the Profiler (the CLI's Pipeline server, the XR packages and NuGetForUnity are the candidates) and tell the other sections, whose allocation tests read the same counter ([Design](Design.md) §20.18) | P3 M9 |
| **The pitch counters in an Inspector** | The three sources count the streams that took their `defaultPitch` (`Defaulted`), which the plan meant for their Inspectors; none of the three has an Inspector of its own, so the counter is a property, read by the tests. An Inspector that shows it in Play Mode (with `StreamsBegun`, `Rejoined` and the touch source's counters) would tell an author which target has no pitch | P7 M2 |
| **The parting of a gentle strike** | A collision's `partSpeed` is 0 when the strike is too slow to bounce (below `Physics.bounceThreshold` along the normal, [Design](Design.md) §10.4, S5). Besides the threshold itself (§1, P6 S5): decide whether the section says more, a field for "bounced", or the speed the solver left along the normal at the step after the enter | P6 M7, S5 |
| **The hold with a low bounce threshold** | M4 measured the hold with the project's threshold, at which a body at rest never parts. With the threshold low (scene 1 of Phase 6, or the project if the owner lowers it), a settling body bounces more often and more lightly; measure its gaps again and check the defaults (0.1 s, 5 mm) | P6 S5 |
| **Profiles for hands and controllers** | `HandTouchActors` gives its joints no `ContactProfile` (D10): a fingertip reads 0.5, 0.5 and no mass. For the phase that puts a headset on (Virtual Instrument's hands in VR, postponed on 2026-12-19 and without a number) | P6 D10 |
| **The collision source's cost** | 0.96 µs a stream a step with the detail, 0.41 without ([Design](Design.md) §20.22): most of it is reading every contact point and two point velocities. A source option to skip the changing detail (`slide`, `twist`) would halve it for scenes of many resting bodies | P6 M8 |
| Numbers in a player build | The numbers of Phase 1 are of Debug code in the Editor. Measure the step and the pool in a Release player | P1 M10 |
| Operation parameters that vary: an arpeggio whose rate follows the music, a range set by another stream | Constants in Phase 2. A parameter read from a channel fits the core; one read from a signal would come through the bridge | P2 D4 |
| A library of general stream handlers in the core (transform, material property, light, particle burst) | Phase 1 ships the contract and the scenes' own handlers. Phase 2's graph per stream (*Stream Signals*) reaches every slot of Control Signals, at about 5 to 6 µs an object a frame and a rebuild at each begin (scene 6). Decide whether plain handlers are still wanted for scenes without Control Signals | P1 D10; Design §11.1 |
| A signal graph that writes a channel | Not in the bridge of Phase 2. The public `TryGetOutput<T>(name)` of a target reads an output by name; whether that is enough without a lookup per frame is to be found out | Design §12.4 |
| *Delay*: every begin, end and value of a channel later by a fixed time | Needs a bounded history of values per stream. Not a 1.x feature | P2 D8 |
| *Channel Envelope*'s scale that follows its field | The scale field is read at the begin. Scene `1 Map` wanted the envelope times a brightness that changes, and multiplies them in its handler (`StreamGlow`) instead. A scale read every frame is an option to add | P2 M12 |
| A schema authored as an asset | Schemas are made in code; a hub row can add fields as text | P1 D9 |
| Quantising streams to a beat | Needs musical time, which an XAS 2 file provides | Study §10.1 |
| A burst per stream in Visual Effect Graph | A handler, or a slot through the bridge; Control Signals has no such slot yet. Particle systems are used meanwhile | Design §18 |
| Gestures written on the R3 adapter: sequences, two-hand shapes | The recognition belongs to XR Interaction; the adapter is what they would be written on | Design §13 |

## 6. P3: later

| Item | Note | From |
| --- | --- | --- |
| A log of every update of a field, for a consumer that needs more than one value per frame | Nothing planned needs it | Design §20.11 |
| `ContactPitch.TryFind` and the sources may disagree for a pitch below an endpoint | A source looks for the pitch from its own object up; `TryFind` from the endpoint's object up ([Design](Design.md) §10.4, *Pitched contacts*). A collision source on a collider below the bar's endpoint, with the pitch on the collider, is pitched on a pitched channel and not through `TryFind`. Put the pitch on or above the endpoint, or have `TryFind` look below it too | P7 M2 |
| `ExamplePulseWriter` (the ten-line example) does not end its pulse on the old channel when its channel changes | It makes a new writer and leaves the old pulse live on the old channel until that channel is reset or the object is destroyed. Kept short on purpose; the sequencer and the sources do end theirs. Say so in the example, or add the two lines | P1 M5 |
| An `.Editor` assembly for the interaction package (an Inspector for the pointer pad: its rectangle drawn in the Scene view) | Nothing needed one in Phase 1 | P1 M7 |
| Giving memory back: a table or a pool that shrinks on request | The owner asked that allocated space stay for reuse; a scene change may want it back | Design §4.3 |
| MIDI output at the event's time within the frame | Needs a scheduler on a thread of its own | Design §19 |
| MIDI clock, MIDI files, control surfaces | Beyond what a note needs | §3 item 4 |
| Recording a performance from a channel onto a Timeline, where it becomes a file source | The owner decided that live channels do not scrub; a recording would | Study §12.2 |
| Channels over a network | Fields are plain data, so a stream can be sent | Study §3.1 |
| A hub that lasts across scenes | 1.x used `ScriptableChannel` for this | Study §3.2 |
| The cost of *Channel Signals*' `Contribute` alone | Measured with the graph it feeds, one evaluation of the target ([Design](Design.md) §20.15); timing it apart needs a hook inside Control Signals' evaluation, which the bridge does not have | P2 M11 |
| The numbers of the operations and the bridge in a player build | As P1's item in §5, for Phase 2's measurements | P2 M11 |

## 7. P4: ideas

Recorded so that they are not proposed again as new. None has a
design.

- **Strands as lanes of the Control Signals graph**, with or without
  changes to that library. This was the first design. The owner
  rejected it on 2026-12-16 ([Design](Design.md) §20.2). The bridge's
  *Channel Strands* node keeps a small, optional form of it, with its
  limits stated.
- A third signal kind in the executor of Control Signals. Rejected
  with the above.
- Merging the channels core into `com.sonosthesia.signals`. The owner
  mentioned it for the first design; the separation rules it out.
- A channel whose strands are found by a key (one strand per piano
  key) in place of the first free one.
- Haptics as a consumer of touch streams.
- A channel view in the Game view, for demos and for debugging on a
  device.

## 8. For other sections

Found while planning. They belong to other sections and are not this
section's to change. What the bridge's spikes find missing in the
public API of Control Signals (P2 M6) is added here.

- **Reactive Geometry: procgeo's shaders warn on Metal** (P6 M0, M7,
  M9). On the Mac, `PathPipeline.compute` (`ResolvedTwist`,
  `BasePosition`, `BaseDirection`) and `VertexNormalOffset`
  (`PG_FalloffShape`) log *use of potentially uninitialized variable*
  when compiled for Metal, so Phase 3's scene `5 Deform` fails its
  Play Mode test (no warning allowed) although it renders right. Seen
  in every run of Phase 6, before any change. For that section.
- **Control Signals: a target rebuilds when its object is activated**
  (P2 M9). `ControlSignalTarget.OnEnable` rebuilds its executor even
  when the graph is unchanged. A target on a pooled object whose pool
  deactivates free objects (*Stream Signals*, [Design](Design.md)
  §12.3) therefore allocates 1.4 to 2.3 KB at each stream it is given
  (as measured: the more routes, the more),
  and resets its state, which *Stream Signals* does anyway. The bridge
  goes without: such a pool either pays that at each begin, or keeps
  its objects active, and then every object evaluates every frame. A
  target that keeps its executor across a disable and an enable with
  the same graph, and resets it, would remove the choice. This is for
  the owner of Control Signals to decide, for that library's own
  reasons.
- **Control Signals: the allocation tests may prove nothing.** They
  measure with `GC.GetAllocatedBytesForCurrentThread`
  (`ControlSourceTests`, `ControlLaneTests`, `ControlShapingTests`,
  `ControlRouteGroupTests`, the slot tests, `Xas2EditorTests`).
  Reactive Geometry found that this counter returns 0 in this Editor
  whatever is allocated, and measures with the profiler counter *GC
  Allocated In Frame* instead (its [Design](../ReactiveGeometry/Design.md)
  §13.1). Not verified for the Control Signals tests: one deliberate
  allocation inside one of them would settle it. Invariant 2 of
  Control Signals rests on these tests.
- **Control Signals: two operations this section no longer brings.**
  The first design would have added a *Gate Envelope* (sustain held by
  an open gate, which the Control Signals backlog already lists as an
  idea) and a *One Euro* filter to that library. Channels now has both
  as operations of its own. Whether the signal graph should have them
  too is that section's question.
- **Emission in other sections' scene builders may not show** (P2
  M10). URP checks a material each time it loads it, and keeps
  `_EMISSION` on only when the material's lighting flags include
  *Realtime Direct Emission* (`BaseShaderGUI.SetMaterialKeywords` in
  this URP). This section's builder set the indirect flag alone, so
  the keyword went at the next load and no emission showed, in either
  phase, until M10 found it. `Phase9DemoKit.Material` (Control
  Signals) sets `RealtimeEmissive`, and `SoundSceneBuilders` sets
  `None`, each with `EnableKeyword("_EMISSION")`. Not checked: load
  one of their emissive materials again and read
  `IsKeywordEnabled("_EMISSION")`.
- **Link: `LinkPitch` and `LinkPitchOperation` can retire** (Phase 7,
  its §5.4). Since Phase 7 the pitched schemas are the core's, the
  three sources write `pitch` themselves from a `ContactPitch`, and
  `LinkPitchedSchemas` hands back the core's schemas and registers
  nothing (the one change Phase 7 made in Link's package). `LinkPitch`
  and `LinkPitchOperation` work as before, and Link's scenes 5 to 7 of
  its Phase 3 still use them; a source on a pitched channel with a
  `ContactPitch` on its target would replace both. Link's Design
  §24.9 still says that its bridge registers the schemas. Written for
  Link in its [Backlog](../Link/Backlog.md) §4.
- **Virtual Instrument: `GesturePitch` can retire**, in that
  section's Phase 2 as its plan says: its gesture map reads `pitch`
  from a pitched channel and calls `ContactPitch.TryFind` for a plain
  one. That section's documents still say its Phase 2 waits for this
  phase.
- **XR Interaction** has an overview and no plan. Phase 3 of this
  section builds hands and controllers as touch actors in a channels
  package; that overview is not edited by it. The owner may want a
  line there.
- **Sound.** A voice consumer no longer needs the sound engine to
  depend on Control Signals.
- **Virtual Instrument: the synthesizer's voices as a consumer.** This
  was the first item of §4 (study §5 (S1), §12.2;
  [Design](Design.md) §11.4): a strand is a voice, a begin with its
  offset a note start at a sample frame, the changing fields per-voice
  values, the end its release. On 2026-12-19 the owner gave it to a
  new section, [Virtual Instrument](../VirtualInstrument/Overview.md),
  whose package `com.sonosthesia.instrument` depends on the channels
  core and on the sound engine; that settles the decision that §2
  listed ("what a synthesizer voice consumer depends on"). Its
  [Phase 1](../VirtualInstrument/Done/Phase1-ContactsToNotes.md) was
  built and finished on 2026-12-19. No channels package depends on it
  or on the sound engine.

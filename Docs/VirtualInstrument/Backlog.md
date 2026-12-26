# Virtual Instrument - Backlog

The candidates for Virtual Instrument's work, highest priority first.
When an item is taken up it moves into a phase plan and leaves this
file; when a phase finishes, what it left open is added here.

Written on 2026-12-19, when the section was started. Phase 1 was
built and finished the same day; what it left open is below (source
"P1"). [Phase 2: Pitched Layouts](Done/Phase2-PitchedLayouts.md),
written on 2026-12-19, was built and finished on 2026-12-20 at the
owner's request; what it left open is below (source "P2").
[Phase 3: Shaping Layouts](Done/Phase3-ShapingLayouts.md), written on
2026-12-23, was finished on 2026-12-26; what it left open is below
(source "P3").
[Phase 4: Sound As Channels](Done/Phase4-SoundAsChannels.md), written on
2026-12-25, was finished on 2026-12-26; what it left open is below (source
"P4"). It took up the subtractive synth and the scraped resonator played from
gestures. No phase is in progress, and the next has no plan.
Sources: "Brief" is the owner's brief ([Done/Ideas.md](Done/Ideas.md));
"Answers" are the owner's answers of 2026-12-19
([Design](Design.md) §11.1); "Design" is [Design.md](Design.md); "P1"
is the [Phase 1 plan and log](Done/Phase1-ContactsToNotes.md); "P2"
is the [Phase 2 plan and log](Done/Phase2-PitchedLayouts.md); "P3" is
the [Phase 3 plan and log](Done/Phase3-ShapingLayouts.md); "P4" is the
[Phase 4 plan and log](Done/Phase4-SoundAsChannels.md); "Tutorial" is
[Play a synth from a channel](Tutorials/PlayASynthFromAChannel.md).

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
| P3 M11 | **Judge Phase 3**: can an instrument now be shaped by eye, and is the next step the hand in VR? Say, if you listened, how the three scenes in `Unity/Assets/Scenes/VirtualInstrument/Phase3` sound: only tests are recorded as having heard them |
| P3 §2.4 | Answer what Phase 3 left open: what "shape" of an object means (O2; taken as the choice of a primitive); which width objects take between two curves (O4; taken as the template's, with *Fill* a choice); whether a layout between two curves should begin on Unity's splines (taken: it begins on its own curves, and a button makes splines of them) |
| P4 O3 | **Which way the older scenes play their synth from now on.** The eleven scenes of phases 1 to 3 (the strike bench, the keyboard, the harp and so on) send a contact's gesture to the wavetable instrument through *Gesture Voices* and a *response*: a list of rows written for one patch, naming that patch's own parameters. Phase 4 added a second way: a *Sound Map* and a *Voice Player*, whose mapping uses the common words and plays any synth. Either the older scenes are rebuilt on the second way, and *Gesture Voices* can be retired in time, or both ways are kept. For moving: one way to learn and maintain, and any scene could play any synth. Against: those scenes were tuned by ear with their responses, which reach details the seven words do not; a contact costs about twice as much (4.4 µs a frame and not 2.0). A response can be turned into a sound mapping that sends the synth the same events ([Design](Design.md) §15.5), so moving need not change how they sound. The owner asked on 2026-12-26 what the question means; until answered both are kept |
| P4 M12 | Follow the [tutorial](Tutorials/PlayASynthFromAChannel.md) by hand: its steps were run by a script, and nobody listened |
| P1 §7 | Confirm or change the eighteen defaults of the Phase 1 plan (§2.2). The phase started on 2026-12-19 at the owner's request with them as written; D3 and D5 were corrected while building (P1 §9.1, §9.4) |
| P2 §7 | Confirm or change the twenty-four defaults of the Phase 2 plan (§2.2). The owner asked for the phase on 2026-12-20; its defaults were taken as written. Two were changed at its M0 and are in its §9.1: the library's folder is `PitchLibrary/`, and the octave of middle C is set per layout, not for the project |
| P2 M1, M13 | Read what the measurements found ([Design](Design.md) §13.5 to §13.7): 128 touch volumes under 10 actors cost 0.9 ms of each physics step, so a practical touch layout is about 100 elements for two hands, and collision sources cost nothing at rest; making 128 elements again costs under 1 ms when only pitches change, 5 ms for a new arrangement in a player and 180 ms with the Editor's undo, and allocates at least 120 KB |
| P2 M11 | **Checkpoint 2b** (not held: the owner asked on 2026-12-20 for the phase to be completed; [P2](Done/Phase2-PitchedLayouts.md) §9.11). Starting from an empty scene and the window (*Sonosthesia > Virtual Instrument > Pitched Layouts > Window*), make a harp and a drum kit by hand: from a preset, then changed, or from nothing with the Inspector and the five templates. Play `3 Kit And Bars` and `4 Dome And Grid` in `Unity/Assets/Scenes/VirtualInstrument/Phase2`, and listen. Say where the tools were in the way, and which arrangement or preset is missing |
| P2 M14 | Judge the phase: are these the tools to build an instrument with, and what should be edited in VR first |
| P1 M10 | Read the measurements of delay and cost ([Design](Design.md) §9, §10): the delay after the physics step was the same for every strike to 1 to 2.6 ms; the path costs about 2 µs a stream a frame |

Checkpoint 4a (the seven words on the factory patches, and the names) was
passed on 2026-12-26: no old name comes back, and three of this section's
patches were given the words (P4 §10). Checkpoint 4b (the four scenes, the
mappings and the return to rest) was passed the same day: "checkpoint 4b ok, give
Breath the common words too, continue". After the close, the owner judged Phase 4 a
good basis for the mappings between synths and touches and collisions, which will then
be used in VR; confirmed its sixteen defaults; left the graph instruments out of
scope (they are in Sound's [Backlog](../Sound/Backlog.md) §5); and left the copies of
patches in the scenes of XR Interaction and Reactive Geometry as they are for the
moment.

Checkpoint 3a (a layout that follows its properties, the handles, the
shapes, no flicker) was passed on 2026-12-23: "the scaling is good", and,
once an object moved by Unity's Move tool took its arc along, "The arc
moves as expected now, go on to the curves" (P3 §9.6). Checkpoint 3b
(layouts on curves and on Unity's splines) was passed on 2026-12-26:
"The splines work as expected, finish the phase" (P3 §9.11).

Checkpoint 2a (`1 Keyboard` and `2 Raga Harp`: the pitch field, the
Inspector, the Scene view, the raga heard on the shruti and on 12
equal steps) was passed on 2026-12-20: "Checked scenes, all ok"
(P2 §9.11).

The checkpoints of Phase 1 are added here by the milestones that
reach them. Checkpoint 1a (the strike bench) was passed on 2026-12-19:
the owner found it fine and accepted the delay of spike S1 (P1 §9.8).
Checkpoint 1b (hold and twist) was passed the same day, the owner
asking for the phase to be completed with nothing changed (P1 §9.9).
After the close, the owner played with the phase's scenes and judged
it (the checks of M9 and M11): "good first step, not quite ready for
VR hand". What it lacks, the owner said the same day: a description
of the hand's pose (spread, tension, grasp) in the touch channel's
fields (§4).

## 2. Decisions to confirm

The documents were written with these. None is confirmed. The sixteen defaults of
Phase 4 were, on 2026-12-26.

| What | Where | Note |
| --- | --- | --- |
| The eighteen defaults of Phase 1 | [P1](Done/Phase1-ContactsToNotes.md) §2.2 | Among them: the order of the three phases (D1); one contact stream is one note, and an object is of one kind (D7); the response belongs to this package and not to the patch (D9); the four patches (D12); takes in this package (D13) |
| Whether takes move to Control Channels | [Code health](../General/CodeHealth.md) §6.4, 2026-12-23; [P1](Done/Phase1-ContactsToNotes.md) D13 | Open. `Runtime/Takes` (about 500 lines) records and replays a channel, and refers to no Sonosthesia package but the channels core, so any user of a channel could use it. It would leave this package for that section's |
| Three choices of Checkpoint 1b, kept as built | [P1](Done/Phase1-ContactsToNotes.md) §9.9 | A faster lift lengthens the release on all four patches; damping reads the depth when touching, so a deeper press also damps; the streamed values are ramped (spike S4), and P in `2 Hold And Twist` switches them to predicted. The owner passed the checkpoint without choosing |
| What Phase 1 decided while building | [Design](Design.md) §11.3 | The runtime on the interaction package; the geometric mean; `surface.x` and `surface.y`; a ramped stream by default; the cut of a stolen note; the held patches' level; scene 4's lanes heard one after the other, and its second mapping |
| Where the XR setup lives (§4) | [XR Interaction](../XRInteraction/Overview.md) | Settled for the rig, handles, selection and the panel by the owner's brief of 2026-12-24: they are XR Interaction's, started again that day. Which section takes *hands and controllers in VR* (§3) is still open; a proposal is in that section's [Backlog](../XRInteraction/Backlog.md) §1 |
| The twenty-four defaults of Phase 2 | [P2](Done/Phase2-PitchedLayouts.md) §2.2 | Among them: the three new assemblies (D1); the notations of a pitch (D3); C4 as note 60 (D4); a tuning as a Scala file and a scale as JSON (D8); generated objects that are real objects of the scene, with overrides (D13, D14); the seven arrangements (D12); what the scenes sound like (D21) |
| The eighteen defaults of Phase 3 | [P3](Done/Phase3-ShapingLayouts.md) §2.2 | Among them: a layout always follows its properties, with no switch (D1); changes made in Play Mode are lost (D5); a size handle changes every object of the template (D8); flicker removed by making objects smaller by a fraction of a millimetre (D9); overlaps allowed and counted (D10); places by distance along a curve (D12) |
| What Phase 3 decided while building | [Design](Design.md) §11.5 | Unity's Move tool on an object moves the arrangement; a layout keeps a copy of its splines; following a spline is no undo step of its own |
| What Phase 2 decided while building | [Design](Design.md) §11.4 | The library in `PitchLibrary/`; the octave of middle C per layout; arrangements as an enum and blocks of parameters; a rebuild only when the definition's hash changed; the channel names `layout-touch` and `layout-strike`; a cylinder's collider its mesh; presets made by code and written as assets; the run-time factory in Play Mode; the mallets of scene 3 swept; a finger that presses along an element's up |
| The cut into phases after the first | [Overview](Overview.md) §4 | The owner chose hands and controllers in VR as Phase 2 on 2026-12-19, then made Pitched Layouts Phase 2 the same day and postponed hands in VR, which has no number. What follows, and its order, are the planner's |
| Which headset | [Overview](Overview.md) §4 | Answered on 2026-12-24 for [XR Interaction](../XRInteraction/Overview.md) §7: mostly the Toolkit's simulator, and a Quest 2 or 3 over Quest Link on the Windows machine for now, compatible with others as far as OpenXR allows. How a phase of hands in VR is checked across the two machines is for its plan |
| What Phase 4 decided while building | [Design](Design.md) §11.6 | A lack is no problem; a merge for two mappings; a voice that waits for the audio |
| The brief is kept as written | [Done/Ideas.md](Done/Ideas.md) | It was `Docs/VirtualIntrument/Ideas.md`; the folder was renamed with the owner's word and the brief moved to `Done/` as the Link section's was |

## 3. The phases planned

| # | Item | State |
| --- | --- | --- |
| 1 | **Phase 1: Contacts to notes.** The package `com.sonosthesia.instrument`: the `gesture` schema, the gesture map and its mapping asset, a response per patch, the consumer that plays the wavetable instrument, takes, four patches and four scenes of primitives in the Editor | **Finished** on 2026-12-19 ([plan and log](Done/Phase1-ContactsToNotes.md), its summary at the top of §9). Its defaults are unconfirmed (§2), and the owner's checks of M9 to M11 are in §1 |
| 2 | **Phase 2: Pitched Layouts.** Tools in the Editor that make and arrange many objects playing one instrument, each with a pitch. Three assemblies in the package: pitch (the notations of a pitch, tunings, scales, pitch sets, a library of data files), layout (seven arrangements, the layout component, elements, overrides, templates, presets, control points) and the layout's Editor (an Inspector, Scene view tools, a window with the library and the presets). Four scenes | **Finished** on 2026-12-20 ([plan and log](Done/Phase2-PitchedLayouts.md), its summary at the top of §9). Its defaults (D1 to D24) are unconfirmed (§2); Checkpoint 2a was passed, Checkpoint 2b and the judgement of the phase are the owner's (§1). Built on [Control Channels Phase 7](../ControlChannels/Done/Phase7-PitchedContacts.md); `GesturePitch` was removed for that phase's component |
| 3 | **Phase 3: Shaping Layouts.** A layout that follows every change of its properties, in Edit Mode and Play Mode; Scene view handles for the size and shape of the objects; no z-fighting; objects laid out along a Bézier curve, or fitted between two, the layout's own curves or Unity's splines. Two presets, three scenes | **Finished** on 2026-12-26 ([plan and log](Done/Phase3-ShapingLayouts.md), its summary at the top of §9). The owner passed both checkpoints; its defaults are unconfirmed (§2), and the judgement of the phase is the owner's (§1) |
| 4 | **Phase 4: Sound As Channels.** A voice channel and a shared channel for every synthesizer, in a new bridge package `com.sonosthesia.sound.channels`; rest values, signed macros and macros per voice in the sound engine; seven common words in the factory patches; one mapping for every instrument; four scenes and a tutorial | **Finished** on 2026-12-26 ([plan and log](Done/Phase4-SoundAsChannels.md), its summary at the top of §10). The owner passed both checkpoints, confirmed its defaults and judged it a good basis for touches and collisions, and then for VR. Whether the older scenes move to it is open (§1) |
| No number | **Hands and controllers in VR.** No plan. It plays through the mappings between contacts and synths of Phase 4, which the owner judged a good basis for it (2026-12-26). Postponed by the owner on 2026-12-19, when Pitched Layouts took the number 2. The same contacts under hands and controllers: the hand's touch actors of `com.sonosthesia.channels.xr` with contact profiles of their own (a fingertip sharp and light, a palm blunt and heavy), the scenes of Phase 1 at a hand's scale, the delay from a hand to its sound | The owner judged Phase 1 not quite ready for a hand: the hand's pose in the touch channel comes first (§4). A PC VR headset from a Windows machine (§2). Control Channels has not had its hand tracking checked on a headset; its thresholds are first guesses |

## 4. P1: next

| Item | Note | From |
| --- | --- | --- |
| **Hand modes and tools. To be defined** | The owner, 2026-12-19: the XR setup is to be built on Unity's XR Interaction Toolkit, with hand modes and tools, and "this all needs defining, the specs are unclear". The Toolkit and the rig are now [XR Interaction's Phase 1](../XRInteraction/Phase1-HandlesAndLayouts.md), planned on 2026-12-24. Still to define: what a hand mode is (a hand that strikes, that holds, that plays a surface?) and how one is chosen; what a tool is (a mallet, a bow, a held striker with a contact profile of its own?). It is in that section's [Backlog](../XRInteraction/Backlog.md) §4 too | Owner, 2026-12-19 |
| **The hand's pose in the touch channel: spread, tension, grasp** | The `touch` schema has three hand fields today, set by `HandTouchActors` in `com.sonosthesia.channels.xr`: `pinch` and `grip` for the hand, `curl` for the joint (a controller gives its trigger and grip, `curl` 0). Wanted: **spread** (how far the fingers are apart), **tension** (how tense the hand is, which no tracker reports as such: to be found from the joints) and **grasp** (whether it is `grip` as it stands or a measure of its own is to be settled). Each new field needs a definition from the joints of XR Hands, a value for a controller and for a scripted hand (tests need no headset), and its place in the schema. The gesture map reads any field of its input schema as a term, so the mappings need no code: the default touch mapping and the responses decide which gesture fields the pose shapes (a tense hand harder, a spread hand brighter, for example), or the gesture vocabulary gains a field. The schema and the hand actors are Control Channels' (§8); this section's part is the mappings, the responses and a scene that plays them | Owner, 2026-12-19 |

## 5. P2: soon

| Item | Note | From |
| --- | --- | --- |
| **Editing a layout in VR** | Phase 2 builds layouts so that they can be edited while a scene runs: the definition is data, the solver is in a runtime assembly, each arrangement lists its control points, and `PitchedLayout.Change` changes one while the scene plays (tested on `4 Dome And Grid`, no object leaked). The tools are planned in [XR Interaction's Phase 1](../XRInteraction/Phase1-HandlesAndLayouts.md) (in progress since 2026-12-24, its handles and panel built): control points as things to grab, a panel to choose a scale and a root, an element moved by hand and pinned. **Left here: the rebuild's allocation**: every rebuild allocates at least 120 KB, 77 KB of it in the solver ([Design](Design.md) §13.7), which a handle dragged every frame would pay each frame. Reusable lists in the solver and the layout, or a move that changes poses without solving again. **And the pass against flicker, for a packed layout** (P3 M10, [Design](Design.md) §13.15): 128 objects that each overlap a dozen others take about 10 ms and up to 428 KB to make again, nearly all of it the pass; apart, 1.3 ms and 140 KB. It could be left out while a handle is held and run at the release | P2 §5.11, M13; P3 M10 |
| **Allocation of the Phase 2 scenes in a player** | In the Editor in Play Mode every frame allocates about 10 KB with or without the scene, so M12 could not show that the frames between changes allocate nothing ([Design](Design.md) §13.6); it showed it from the structure and from S3. A development player with the Profiler would | P2 M12 |
| **What reads a layout's channel, in its Inspector** | The plan wanted the Inspector to list what reads each of the layout's channels (a gesture map, a share with the Link hub, a MIDI note output) where the hub allows it. The hub lists channels and not their readers, so it was not built; the layout shows the channel's row and its problems. It needs a way to ask the hub, or a search of the scene for components that name the channel | P2 §5.9 |
| **The mouse and keys of the Phase 2 and 3 scenes, and the overlay's buttons** | Each scene can be played with the mouse and keys ([Demos](Demos.md) §6 to §12); no test drives them, and only the owner's Checkpoint 2a tried those of Phase 2's scenes 1 and 2. The tests make the calls of the overlay *Pitched Layout* (shape, *This One Only*) without pressing its buttons | P2 M9, M11; P3 M4, M9 |
| **Hearing a pitch in Edit Mode** | Click an element, or play a scale up, without entering Play Mode. Offered for Phase 2; the owner left it out on 2026-12-19. Sound in Edit Mode needs a spike first | Owner, 2026-12-19 |
| Sharpness from the primitive's geometry, with an authored trim | A small sphere is sharp and a large one blunt; a box has a corner, an edge and a face; a capsule an end and a side. Scaling a primitive would then change its sound. The owner chose authored values for Phase 1. It belongs in the collision and touch sources | Answers |
| One note across both kinds of contact | A strike through the physics collision that becomes a hold through an overlap volume, on one object, as one note. Phase 1 gives an object one kind (P1 D7) | Design §12 |
| More gestures on the same vocabulary: bowing and rubbing, a continuous surface whose position is the pitch, two bodies on one note | Each needs a scene of its own and may need a field (a grain, a weight apart from energy, a bend). The owner chose ten fields; a thirteen-field list was offered with these three | Answers |
| A MIDI or MPE note mapped into the gesture channel | So that a keyboard plays the same responses. A mapping from the `note` schema of `com.sonosthesia.midi.channels`; a dependency on that package, for the owner to decide. Since [Phase 4](Done/Phase4-SoundAsChannels.md) a note plays a voice channel directly, through the mapping *Note To Voice* and with no such dependency, which may make this unnecessary | Design §11.1 |
| **The cost in a player build** | Phase 1 measured the map and the consumer in the Editor, Edit Mode: about 1.7 µs and 0.25 µs a stream a frame ([Design](Design.md) §10). Measure them in a Release player, with the synth's side, before a hand puts many contacts on at once. A layout made again was measured in the Editor only too ([Design](Design.md) §13.15) | P1 M10; P3 M10 |
| **A take written by the scene that records it** | Scene 4's take is recorded by scene 1's live test into `Unity/Temp/VirtualInstrument` and copied by hand to `Phase1/Takes`. A menu item that records a scene's pass would keep it in step when scene 1 changes | P1 M9 |
| **A menu that puts a synth on channels** | Nine components and assets, dragged and typed, for one pad. A menu item on a synth could add the hub's rows, both players and a sound map, and leave the mapping as the only work. With it: a player that takes the synth on its own object when it is added, and field names chosen from a list in a mapping's row and not typed | Tutorial |
| **A mapping row that does nothing says so** | A new row has 0 for *At From* and *At To*, runs, and moves nothing. The mapping's Inspector could name it | Tutorial |
| **The cost of the voice map** | 1.45 µs a gesture a frame, most of the new path ([Design](Design.md) §15.7). It works every row in every step; rows whose input did not change could be left out | P4 M13 |
| Morphing between two drawn envelopes | A patch with a soft and a hard version of each envelope and a morph position per note. Offered as the envelope model and not taken; it belongs to Sound | Answers |
| **A drone does not come back after an audio reset** | A stream that is held when the audio device changes loses its voice, and the voice player does not begin it again, because it would strike the note twice in every other case. A drone wants it. A choice on the player, or a source that begins its stream again | P4 M10 |

## 6. P3: later

| Item | Note | From |
| --- | --- | --- |
| A layout added by hand finds the pitch library | *Add Component* leaves *Library* empty, and the layout says that it has only the 12 equal steps. The window's presets come with the library. The component could take the package's own when it is added | P3 M9 |
| Objects that taper between two curves | *Fill* leaves gaps at the wide end, because a primitive has one width. A tapered mesh would close them | P3 M7 |
| Voice from a microphone as a source of gestures | Level, pitch and brightness of the voice as energy, pressure and brightness. No design yet. It needs audio input and analysis at a low delay | Brief |
| Facial expressions as a source of gestures | No design yet. It needs a headset or a camera that gives them | Brief |
| Control Signals: visuals that follow a note, through the bridge of Control Channels | The gesture channel can already feed `com.sonosthesia.channels.signals` with no change. The owner kept Control Signals out of Phase 1 | Answers |
| Control Signals: signals that shape the instrument | A slow swell that every note follows, a mapping whose ranges move with the music. It needs the bridge between Sound and Control Signals that the owner deferred, or operation parameters read from a channel (Control Channels backlog) | Brief; Answers |
| Sharpness measured from the contact patch | From the depth and the contact points that physics reports, for any collider. Noisy and hard to test | Answers |
| **A rise of 705 ms on one struck bar note** | In scene 4's offline report, strike 11 of the take (0.58 of energy, a middle striker) rises in 705 ms on the struck bar, in lanes 1 and 2, where its neighbours rise in 6 to 13 ms; its onset (1.6 ms) is like theirs. Likely the harness's 90 % point found on a later swell of the note's level, as the onset note of [Design](Design.md) §10 says of the breath. Look at the note's level curve before trusting rise times above 50 ms | P1 M9 |
| Haptics from the gesture channel | A controller that answers the strike it made. Haptics belong to XR Interaction | Design §1 |
| An arrangement on the points of a mesh | They could come from procedural geometry, which is another area | P2 D12 |
| How a knot's rotation turns the objects | A Unity spline carries an up at each knot, which a layout along one does not read ([Design](Design.md) §13.14) | P3 §9.11 |
| Labels in the Game view | Phase 2 draws an element's label in the Scene view only. A player in VR needs to read it too | P2 D17 |
| A scale that rises and falls differently, and the modes of a scale by rotation | A raga's ascent and descent can differ; Phase 2's scale is one list of degrees. Starting a scale from another of its degrees is one more setting of a pitch set | P2 §5.4 |
| Retuning a MIDI device | A pitch between two keys reaches a MIDI instrument only through MPE bend. The MIDI Tuning Standard would retune the device itself. It belongs to MIDI or to Link's hub | P2 §4 |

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

What the phases found that
the sound engine or the channels packages lack (their rule 2). Each item was copied to that section's backlog when
its phase closed: to Control Channels'
[Backlog](../ControlChannels/Backlog.md) §4 and §5 and Sound's
[Backlog](../Sound/Backlog.md) §7. Phase 3 found nothing for any section. After Phase
1's close, the owner's item on the hand's pose (§4) was added to Control
Channels' backlog too.

| Section | Item | From |
| --- | --- | --- |
| Control Channels | **A touch volume tests every actor, with no broad phase.** Measured for Phase 2 (spike S3, [Design](Design.md) §13.5): 128 touch volumes cost 28 µs a physics step with no actor, 193 µs with 2 actors near and 831 µs with 10, about 0.65 µs per volume and actor; each source also samples each actor again. A broad phase (an actor's bounds against the volume's, or one overlap query per actor that finds the volumes) and one sample per actor per step would let a keyboard of 128 keys under two hands cost little. Measured again at M13 with a meter that sees allocation: 30, 201 and 889 µs, no allocation | P2 M1, M13 |
| Control Channels | **A speculative contact begins a collision stream with no impulse.** A body with *Continuous Speculative* detection makes contacts with colliders near its path; a `CollisionChannelSource` there, whose minimum impulse is 0 by default, begins a stream. In `3 Kit And Bars` a mallet on one marimba bar began streams on the bars beside it (1 cm away): 26 strikes for 10 mallets. The scene's mallets are swept (*Continuous*) instead. A minimum impulse above 0 by default, or a contact with no impulse left out at the enter, would fix it at the source | P2 M11 |
| Control Channels | **One operation writes a channel.** Two sound maps cannot write one voice channel; each writes its own and a *Channel Merge* joins them. It works, at the price of two more rows in the hub. Whether several operations may write one channel is that section's to decide | P4 M11 |
| Sound | **`space` on a bus moves the reverb's mix.** The dry sound reaches the output beside the bus, so a mix below 1 doubles it: scene 3 keeps the mix at 0.2 to be able to open the room. A send level that can be pulled would be the right thing for `space` to move on a bus | P4 M11 |
| Sound | **A semi-modular instrument with no tables or samples is silent and says nothing.** A patch that needs them should name what is missing | P4 M10 |
| Control Channels | **Small steps that a first scene stumbles over.** *Scene Default* is off on a new hub, even the only one of its scene; *Pointer Channel Source* does not take the collider on its own object, and says that it has none only in Play Mode | Tutorial |
| Sound | **A factory patch cannot be loaded in the Inspector**, and a macro cannot be named there. A synth set up by hand stays on *Init*, whose seven words move nothing, unless a script or a panel loads a patch | Tutorial |
| Visuals | **One stream, one visual voice.** High-level control of a visual for each stream of a channel, as a voice channel gives a synth: the owner named it on 2026-12-26 as a route for future work | Owner, 2026-12-26 |
| Sound | **The graph instruments on the channels.** Out of scope for Phase 4 by the owner's word: every graph is its own instrument, so how a graph declares its channel fields, and which are per voice and which are shared, has to be worked out first | Owner, 2026-12-26 |

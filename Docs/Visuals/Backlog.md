# Visuals - Backlog

The candidates for the section's work, highest priority first. When an
item is taken up it moves into a phase plan and leaves this file; when a
phase finishes, what it left open is added here.

Written on 2026-12-24, when the section was started. Sources: "Answers"
are the owner's answers of that day ([Design](Design.md) §10); "Design"
is [Design.md](Design.md); "Phase 1" is
[its plan and log](Done/Phase1-DrivenSamples.md).

## Contents

1. [Checks and decisions only the owner can make](#1-checks-and-decisions-only-the-owner-can-make)
2. [The phases planned](#2-the-phases-planned)
3. [P1: next](#3-p1-next)
4. [P2: soon](#4-p2-soon)
5. [P3: later](#5-p3-later)
6. [P4: ideas](#6-p4-ideas)
7. [For other sections](#7-for-other-sections)

## 1. Checks and decisions only the owner can make

| From | Check |
| --- | --- |
| Phase 1, M16 | **Judge the fifteen scenes, with the sound on** ([Demos](Demos.md) §3). Which are worth taking further, and what should the first original effect be? The agent saw still pictures only. Its own list of what is strong and weak is in [Design](Design.md) §13. Three questions to start with: is the contrast right now in `09 Hex Tiles`? Do the darts of `07 Darts` land on the drums? Is anything too dark between hits, above all in the first minute of Wrenched? |
| Phase 1 §2.2 | Confirm or change the plan's defaults D1 to D12 and answer its three open questions (§2.3). The phase was started with them as written |
| Answers | **The rights of the three tracks.** They come from Epidemic Sound. Check that the licence allows them in the repository, and who can read it, before the commit that adds them is pushed |
| Design §11 | Listen to Kepler against its analysis: is the tempo 140, and does it change once? The viewer of the audio pipeline shows a file against its audio |
| Overview §4 | Confirm the order of the three directions after Phase 1 |

## 2. The phases planned

| Phase | State |
| --- | --- |
| [1: Driven samples](Done/Phase1-DrivenSamples.md) | Finished on 2026-12-24. No phase is in progress, and the next has no plan |

## 3. P1: next

Each needs a plan of its own once Phase 1 has been judged.

| # | Item | Context | From |
| --- | --- | --- | --- |
| 1 | **Original effects** | Effects of our own design, open to controls, events and points from the start. Begin from the table of what each sample gave and what held it back ([Design](Design.md) §13): more strips, light that reaches every part, motion that uses time and not frames | Answers |
| 2 | **Composed pieces** | A track played from start to end: several effects, cameras and full-screen looks that change with sections, builds and drops. The analysis gives all of them ahead of time. The showcase of Control Signals already changes views while the music plays | Answers |
| 3 | **Touch in VR** | The effects under hands and controllers. `com.sonosthesia.channels.xr` already gives both as touch actors. First measure Phase 1's scenes in stereo at a headset's rate; on the Mac's screen each takes 1.5 to 4.5 ms of the graphics card (Design §14). A headset driven by a PC needs the Windows machine | Answers |

## 4. P2: soon

| # | Item | Context | From |
| --- | --- | --- | --- |
| 4 | **Full-screen looks** | Shader Graph's *Production Ready* sample has five for URP: edge detection, halftone, rain on the lens, underwater and VHS. They suit drops and changes of section. Edge detection and halftone expose values; the other three expose nothing. Offered for Phase 1 and not chosen | Answers |
| 5 | **A first tutorial**, `Tutorials/DriveAnEffect.md` | From an empty scene: open an effect's graph, expose a value, drive it from a track, then from a touch. It would show whether the tools can be used by hand | Root `AGENTS.md`, rule 9 |
| 6 | **More of the learning templates** | *Sample Skinned Mesh* (feathers on a walking creature), *Multi-Strip GPU Event* (cables from a wall of loudspeakers) and *Orient Fixed Axis* (a furry ball with eyes) have the strongest looks of those not taken | Design §9 |

| 13 | **The flow that is seen to flow** (scene 14) | The surge on a kick is hardly seen, because Unity's noise is too fine. A larger pattern would leave the sample's look, so it was not done | Phase 1, M14 |
| 14 | **The opening of Wrenched**, and passages like it | With no drums, every scene is nearly still. Something slow could carry them: the melody, the bass, the position in the section | Phase 1, M10 to M15 |

## 5. P3: later

| # | Item | Context | From |
| --- | --- | --- | --- |
| 7 | **Ice, lake water, rain and snow** | Also in *Production Ready*. Ice exposes some twenty values already. Lake water needs the depth and opaque textures, which the PC renderer has on | Answers |
| 8 | **Scrubbing particles** | Unity's own Timeline track for effects can play one backwards and forwards by simulating it again from the start of a clip. Whether controls written by a signal graph can take part is unknown | Design §8 |
| 9 | **The two effects on the hand** | *Sample SDF* (threads crawling over a hand) and *Collision Advanced* (162,000 grains of sand) are among the finest and were left out for their model's licence. Either works with another model whose distance field is baked with Unity's tool | Design §9 |
| 15 | **One stream, one visual voice** | High-level control of a visual for each stream of a channel, as a voice channel gives every synthesizer: a few common words that mean the same on every effect, one mapping from a touch, a collision or a gesture for all of them, and a shared channel for what they have in common. Sound's form of it is [Virtual Instrument's Design](../VirtualInstrument/Design.md#15-sound-channels) §15. To settle first: which words suit what is seen, and what a voice is in an effect of many particles. The owner named it as a route for future work | Owner, 2026-12-26 |

## 6. P4: ideas

| # | Item | Context | From |
| --- | --- | --- | --- |
| 10 | **Effects on Reactive Geometry's surfaces** | Particles born where a membrane is struck. Its touches already reach a channel (`surfaceTouch`), so events and points would work as they are | Offered on 2026-12-24, not chosen for now |
| 11 | **One touch, seen and heard** | The same stream drives an effect here and a note in Virtual Instrument | The same |
| 12 | **Notes from a keyboard or from Live** | The `note` channel of MIDI and the channels Link shares are channels like any other | Design §2 |

## 7. For other sections

What this section finds that another lacks. It does not change their
packages.

| Section | Item | From |
| --- | --- | --- |
| Control Signals | The music folder makes two items of its backlog possible: its fifteen track scenes on any machine, and a second and third track to build them on. Written there on 2026-12-24 (its items 2 and 6) | Answers |
| Control Signals | **An MP3 in Unity sounds 47 ms later than its analysis says**, because Unity's import keeps the encoder's silence. All three tracks: 2,257 samples at 48 kHz. An XAS clip beside such audio has to start at 0.04702 s, or every hit shows early. It could be done by the XAS track itself, or said in the Manual ([Design](Design.md) §11) | Phase 1, S5 |
| Control Signals | The helpers a slot component needs to know that nothing drives it any more (`ControlFreshness` and others) are in the Slots assembly, so a component that refers to the runtime only writes its own | Phase 1, M4 |
| Control Signals | The helpers that write a signal graph from code are internal to its demo builders. `SignalGraphKit` in `Assets/Editor/Visuals` repeats part of them | Phase 1, M6 |

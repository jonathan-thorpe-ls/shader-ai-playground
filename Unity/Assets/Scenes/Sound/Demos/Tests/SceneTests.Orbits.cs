// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M18: the Orbits environment's checks).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.PlayTests;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Demos.Tests
{
    public partial class SceneTests
    {
        static Orbits FindOrbits()
        {
            var orbits = Object.FindAnyObjectByType<Orbits>();
            Assert.That(orbits, Is.Not.Null, "no Orbits");
            Assert.That(orbits.director, Is.Not.Null, "Orbits has no director");
            return orbits;
        }

        static Ray Above(Vector3 point) => new Ray(point + Vector3.up * 10f, Vector3.down);

        /// <summary>Waits for the director's energy to settle and every body to have a note.</summary>
        static IEnumerator SettleOrbits(Orbits orbits, float energy, float seconds)
        {
            orbits.director.energy = energy;
            yield return LiveSynth.WaitRealtime(seconds);
            Assert.That(orbits.bodies.All(b => b.VoiceId > 0), Is.True, "a body has no note");
        }

        static IEnumerator CheckOrbits()
        {
            Orbits orbits = FindOrbits();
            List<SoundEmitter> emitters = orbits.director.emitters;
            Assert.That(emitters.Count(e => e.generator is WavetableSynthGenerator), Is.EqualTo(8), "eight bodies");
            Assert.That(emitters.Count(e => e.generator is ResonatorGenerator), Is.EqualTo(2), "two impact emitters");
            Assert.That(orbits.director.Problems, Is.Empty, "the moods' problems");
            orbits.director.SetMood(0);

            // The kit's checks (§5.13). The impact emitter captured is struck directly as well.
            yield return EnvironmentChecks.EmittersReportBlocks(emitters, "Orbits");
            List<SoundEmitter> chosen = EnvironmentChecks.OnePerInstrument(emitters);
            yield return EnvironmentChecks.StartCapture(chosen.Select(e => e.generator).ToList(), new Behaviour[] { orbits }, 10f);
            yield return LiveSynth.WaitRealtime(2f);
            int captured = orbits.impacts.FindIndex(i => chosen.Contains(i.emitter));
            Assert.That(captured, Is.GreaterThanOrEqualTo(0), "no impact emitter captured");
            Assert.That(orbits.StrikeImpact(captured, orbits.impacts[captured].transform.position, 0.6f), Is.True, "the captured impact emitter could not be struck");
            yield return LiveSynth.WaitRealtime(8f);
            foreach (SoundEmitter e in chosen) EnvironmentChecks.AssertLiveEqualsOffline(e.generator, "Orbits " + e.name, 9f);
            EnvironmentChecks.NothingLateOrNonFinite(emitters, "Orbits");

            // Tidal (free pitch): each body's Pitch offset is the mapping of its distance, every frame.
            yield return SettleOrbits(orbits, 0.5f, 3f);
            int readings = 0, mismatches = 0;
            float lowest = float.PositiveInfinity, highest = float.NegativeInfinity;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 4f)
            {
                yield return null;
                foreach (OrbitBody b in orbits.bodies)
                {
                    if (b.VoiceId <= 0 || !b.Synth.TryGetVoiceOffset(b.VoiceId, WavetableDestination.Pitch, out float offset)) continue;
                    readings++;
                    if (offset != orbits.mapping.Pitch(b.Distance) || offset != b.Sent.pitch) mismatches++;
                    lowest = Mathf.Min(lowest, b.Distance);
                    highest = Mathf.Max(highest, b.Distance);
                }
            }
            Debug.Log(Inv($"P5M18 Orbits free pitch: {readings} readings, distances {lowest:F2} to {highest:F2} m, offsets {orbits.mapping.Pitch(highest):F2} to {orbits.mapping.Pitch(lowest):F2} semitones, {mismatches} differ"));
            Assert.That(readings, Is.GreaterThan(400), "too few readings of the bodies' offsets");
            Assert.That(mismatches, Is.EqualTo(0), "a body's Pitch offset differs from the mapping of its distance");
            Assert.That(highest - lowest, Is.GreaterThan(0.3f), "the bodies' distances barely changed");

            // Clockwork (stepped pitch): every body sounds a note of the scale, and the modulators share the tempo.
            orbits.director.SetMood(1);
            yield return LiveSynth.WaitRealtime(2f);
            Assert.That(orbits.director.Mood.TryValue(Orbits.TempoValue, 0f, out float tempo) && tempo > 0f, Is.True, "Clockwork has no tempo");
            foreach (OrbitBody b in orbits.bodies)
            {
                Assert.That(b.Synth.GetParameterTarget(WavetableParam.Tempo), Is.EqualTo(tempo), b.name + ": tempo");
                Assert.That(b.Synth.GetParameterTarget(WavetableParam.Modulator1Sync), Is.EqualTo(1f), b.name + ": modulator sync");
            }
            int stepped = 0, offScale = 0;
            start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 3f)
            {
                yield return null;
                foreach (OrbitBody b in orbits.bodies)
                {
                    if (b.VoiceId <= 0 || !b.Synth.TryGetVoiceOffset(b.VoiceId, WavetableDestination.Pitch, out float offset)) continue;
                    float note = b.BaseNote + offset;
                    stepped++;
                    if (Mathf.Abs(note - Mathf.Round(note)) > 1e-4f || orbits.NearestScaleNote(note) != Mathf.Round(note)) offScale++;
                }
            }
            Debug.Log(Inv($"P5M18 Orbits stepped pitch: {stepped} readings, {offScale} off the scale; tempo {tempo:F0}"));
            Assert.That(stepped, Is.GreaterThan(300), "too few readings in Clockwork");
            Assert.That(offScale, Is.EqualTo(0), "a body sounds a note off the scale in Clockwork");

            // A forced collision far from the others: an impact emitter goes to the contact, and is struck at the record's frame.
            orbits.director.SetMood(0);
            yield return SettleOrbits(orbits, 0f, 3f);
            var meet = new Vector3(0f, orbits.planeHeight, 6f);
            OrbitBody first = orbits.bodies[0], second = orbits.bodies[1];
            int contactsBefore = first.Contacts;
            yield return new WaitForFixedUpdate();
            first.Body.position = meet - new Vector3(0.6f, 0f, 0f);
            second.Body.position = meet + new Vector3(0.6f, 0f, 0f);
            first.Body.linearVelocity = new Vector3(3f, 0f, 0f);
            second.Body.linearVelocity = new Vector3(-3f, 0f, 0f);
            int found = -1;
            StepStrikes.Record hit = default;
            Vector3 moved = default;
            long sent = orbits.Strikes.Sent;
            start = Time.realtimeSinceStartup;
            while (found < 0 && Time.realtimeSinceStartup - start < 2f)
            {
                yield return null;
                long fresh = orbits.Strikes.Sent - sent;
                sent = orbits.Strikes.Sent;
                for (int back = 0; back < fresh && found < 0; back++)
                {
                    StepStrikes.Record r = orbits.Strikes.Latest(back);
                    Vector3 at = orbits.impacts[r.source].transform.position;
                    if (Vector3.Distance(at, meet) < 0.6f) { found = r.source; hit = r; moved = at; }
                }
            }
            Assert.That(first.Contacts, Is.GreaterThan(contactsBefore), "the forced pair did not collide");
            Assert.That(found, Is.GreaterThanOrEqualTo(0), "no impact emitter went to the forced contact");
            yield return LiveSynth.WaitRealtime(0.5f);
            OrbitImpact impact = orbits.impacts[found];
            Debug.Log(Inv($"P5M18 Orbits forced collision: impact {found} at ({moved.x:F2}, {moved.z:F2}) for a meeting at ({meet.x:F2}, {meet.z:F2}), impulse {hit.impulse:F2}, strength {hit.strength:F2}, frame {hit.frame}, offset {hit.offset * 1000:F1} ms, struck {impact.StruckAt(hit.frame)}"));
            Assert.That(hit.frame, Is.GreaterThanOrEqualTo(0), "the strike has no frame");
            Assert.That(impact.StruckAt(hit.frame), Is.True, "the impact emitter was not struck at the frame sent");

            // A dragged attractor takes the bodies of its home with it, and returns to its circle when let go.
            yield return SettleOrbits(orbits, 0.5f, 4f);
            float radius = orbits.director.Value(Orbits.RadiusValue, 1.5f);
            Vector3 a0 = orbits.attractors[0].position, a1 = orbits.attractors[1].position;
            List<OrbitBody> followers = orbits.bodies.Where((b, i) => orbits.HomeOf(i) == 0).ToList();
            Assert.That(followers, Is.Not.Empty, "no body has attractor 0 for home");
            Vector3 away = a0 - a1;
            away.y = 0f;
            Vector3 target = a0 + away.normalized * 2.5f;
            Vector3 centroidBefore = Centroid(followers);
            Assert.That(orbits.TouchDown(7, Above(a0)), Is.True, "a press on attractor 0 did not take it");
            Assert.That(orbits.IsGrabbed(0), Is.True, "attractor 0 is not held");
            start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 5f)
            {
                float s = Mathf.Clamp01((Time.realtimeSinceStartup - start) / 5f);
                orbits.TouchMove(7, Above(Vector3.Lerp(a0, target, s)));
                yield return null;
            }
            orbits.TouchMove(7, Above(target));
            yield return LiveSynth.WaitRealtime(3f);
            Vector3 held = orbits.attractors[0].position;
            float meanDistance = followers.Average(b => Vector3.Distance(b.transform.position, held));
            Vector3 centroidAfter = Centroid(followers);
            float followed = Vector3.Dot(centroidAfter - centroidBefore, away.normalized);
            Debug.Log(Inv($"P5M18 Orbits drag: attractor 0 held {Vector3.Distance(held, target):F2} m from the target; {followers.Count} followers, mean distance {meanDistance:F2} m (rings up to {radius * 1.4f:F2}), centroid moved {followed:F2} m along the drag"));
            Assert.That(Vector3.Distance(held, target), Is.LessThan(0.05f), "the attractor is not where it was dragged");
            Assert.That(meanDistance, Is.LessThan(radius * 1.4f + 0.6f), "the bodies did not follow the dragged attractor");
            Assert.That(followed, Is.GreaterThan(1f), "the bodies' centre did not move with the drag");
            orbits.TouchUp(7);
            Assert.That(orbits.IsGrabbed(0), Is.False, "attractor 0 is still held");
            yield return LiveSynth.WaitRealtime(3f * orbits.returnSeconds);
            float off = Vector3.Distance(orbits.attractors[0].position, orbits.AttractorPath(0, Time.fixedTimeAsDouble));
            Debug.Log(Inv($"P5M18 Orbits release: attractor 0 {off:F2} m from its circle after {3f * orbits.returnSeconds:F0} s"));
            Assert.That(off, Is.LessThan(0.3f), "the released attractor did not return to its circle");
            EnvironmentChecks.NothingLateOrNonFinite(emitters, "Orbits");
        }

        static Vector3 Centroid(List<OrbitBody> bodies)
        {
            Vector3 sum = Vector3.zero;
            foreach (OrbitBody b in bodies) sum += b.transform.position;
            return sum / bodies.Count;
        }

        /// <summary>
        /// Phase 5, M18: <c>Orbits</c> plays: the kit's checks (every emitter reports; one body and one
        /// impact emitter sound live as offline), a body's Pitch offset is the mapping of its distance
        /// (Tidal) or a note of the scale (Clockwork), a collision moves an impact emitter to the contact
        /// and strikes it at the frame sent, and a dragged attractor takes its bodies with it.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(300000)] // Phase 5, M18
        public IEnumerator OrbitsWorks()
        {
            Open("Orbits");
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(CheckOrbits);
            yield return new ExitPlayMode();
            Close("Orbits");
        }

        static IEnumerator CheckOrbitsBounded()
        {
            Orbits orbits = FindOrbits();
            orbits.director.SetMood(0);
            const float Scale = 8f, Minutes = 5f, Near = 0.8f;
            var impacts = new int[2];
            var closeShare = new float[2];
            float[] energies = { 0f, 1f };
            try
            {
                for (int k = 0; k < energies.Length; k++)
                {
                    orbits.director.energy = energies[k];
                    Time.timeScale = Scale;
                    yield return LiveSynth.WaitRealtime(3f);
                    int impactsBefore = orbits.Impacts;
                    float farthest = 0f, nearestAttractor = float.PositiveInfinity, closeTime = 0f, time = 0f;
                    float start = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - start < Minutes * 60f / Scale)
                    {
                        yield return null;
                        float dt = Time.deltaTime;
                        time += dt;
                        bool anyClose = false;
                        foreach (OrbitBody b in orbits.bodies)
                        {
                            Vector3 p = b.transform.position;
                            farthest = Mathf.Max(farthest, new Vector2(p.x, p.z).magnitude);
                            nearestAttractor = Mathf.Min(nearestAttractor, b.Distance);
                            Assert.That(float.IsFinite(p.x) && float.IsFinite(p.z), Is.True, b.name + ": position not finite");
                            if (b.Distance < Near) anyClose = true;
                        }
                        if (anyClose) closeTime += dt;
                    }
                    impacts[k] = orbits.Impacts - impactsBefore;
                    closeShare[k] = closeTime / Mathf.Max(time, 1e-3f);
                    Debug.Log(Inv($"P5M18 Orbits {time:F0} s at energy {energies[k]:F0} (time scale {Scale:F0}): farthest {farthest:F2} m from the centre (bound {orbits.bound:F1}), nearest an attractor {nearestAttractor:F2} m, a body within {Near:F1} m of one {closeShare[k] * 100f:F0}% of the time, {impacts[k]} impacts"));
                    Assert.That(time, Is.GreaterThan(Minutes * 60f * 0.9f), "the minutes did not pass");
                    Assert.That(farthest, Is.LessThan(orbits.bound + 0.5f), "a body left the bound");
                    Assert.That(nearestAttractor, Is.GreaterThan(0.3f), "a body went into an attractor");
                }
            }
            finally
            {
                Time.timeScale = 1f;
            }
            Assert.That(impacts[1], Is.GreaterThan(impacts[0]), "collisions are not more frequent at energy 1");
            Assert.That(closeShare[1], Is.GreaterThan(closeShare[0]), "close passes are not more frequent at energy 1");
        }

        /// <summary>
        /// Phase 5, M18: five minutes of <c>Orbits</c> at energy 0 and five at energy 1 (time eight times
        /// faster): the bodies stay within the bound and out of the attractors, and collide and pass
        /// close more often at energy 1.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(300000)] // Phase 5, M18
        public IEnumerator OrbitsStayBounded()
        {
            Open("Orbits");
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(CheckOrbitsBounded);
            yield return new ExitPlayMode();
            Close("Orbits");
        }

        static IEnumerator MeasureOrbitsMoods()
        {
            Orbits orbits = FindOrbits();
            var listener = Object.FindAnyObjectByType<AudioListener>();
            Assert.That(listener, Is.Not.Null, "no listener");
            MixTap tap = listener.gameObject.AddComponent<MixTap>();
            int sampleRate = AudioSettings.outputSampleRate;
            const float Seconds = 30f;
            // §5.14: Tidal and Clockwork flow, Ember is charged.
            string[] expected = { "Flowing", "Flowing", "Charged" };
            var lines = new List<string>();
            var failures = new List<string>();
            for (int mood = 0; mood < orbits.director.moods.Count; mood++)
            {
                foreach (float energy in new[] { 0f, 1f })
                {
                    orbits.director.SetMood(mood);
                    orbits.director.energy = energy;
                    yield return LiveSynth.WaitRealtime(10f);
                    int impactsBefore = orbits.Impacts;
                    tap.Begin((int)(sampleRate * Seconds));
                    float start = Time.realtimeSinceStartup;
                    while (!tap.Full && Time.realtimeSinceStartup - start < Seconds + 5f) yield return null;
                    Assert.That(tap.Full, Is.True, "the mix was not captured");
                    tap.AddBuses();
                    SoundDescription d = SoundDescriptors.Describe(tap.left, tap.right, null, sampleRate);
                    bool calm = d.roughness < FactoryPatchTests.CalmRoughness && d.centroidHz <= FactoryPatchTests.CalmMaxCentroidHz;
                    bool charged = d.roughness >= FactoryPatchTests.ChargedRoughness || d.centroidHz >= FactoryPatchTests.ChargedMinCentroidHz;
                    string band = calm ? "Calm" : charged ? "Charged" : "Flowing";
                    string want = mood < expected.Length ? expected[mood] : band;
                    string line = Inv($"{orbits.director.Mood.name} at energy {energy:F0}: {d}; impacts {orbits.Impacts - impactsBefore}; {band} ({want} expected)");
                    lines.Add(line);
                    Debug.Log("P5M18 Orbits mix: " + line);
                    if (band != want) failures.Add(line);
                    if (d.nonFinite > 0) failures.Add(line + " (non-finite)");
                }
            }
            Object.Destroy(tap);
            System.IO.Directory.CreateDirectory("Temp/P5M18");
            System.IO.File.WriteAllLines("Temp/P5M18/orbits-descriptors.txt", lines);
            Assert.That(failures, Is.Empty, "outside the expected band");
        }

        /// <summary>
        /// Phase 5, M18: thirty seconds of <c>Orbits</c>' mix in each mood at energy 0 and 1, described
        /// and held to the mood's band (Tidal and Clockwork Flowing, Ember Charged; FactoryPatchTests).
        /// About four minutes; written to <c>Temp/P5M18/orbits-descriptors.txt</c>.
        /// </summary>
        [UnityTest, Explicit, Category("SoundLong"), Timeout(600000)] // Phase 5, M18
        public IEnumerator OrbitsMoodsHoldTheirBands()
        {
            Open("Orbits");
            CaptureBuses();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(MeasureOrbitsMoods);
            yield return new ExitPlayMode();
            Close("Orbits");
        }
    }
}

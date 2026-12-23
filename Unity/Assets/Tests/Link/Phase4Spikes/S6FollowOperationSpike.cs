using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Sonosthesia.Channels;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.Phase4.Spikes
{
    /// <summary>
    /// Link Phase 4, spike S6 (plan §5.13): can an operation outside Control Channels, on
    /// <see cref="FollowOperation"/>, keep a row of state for each stream, write through a tail and
    /// lengthen it, with no allocation, through the public interface alone? And does the error of
    /// <c>FollowOperation.EnsureSlots</c> at a domain reload (Docs/Link/Backlog.md §8) meet it?
    /// The hub runs on its manual clock, stepped by the test, as the channels core's own tests do.
    /// </summary>
    public sealed class S6FollowOperationSpike
    {
        private const double Frame = 1.0 / 60.0;
        private const float Attack = 0.05f, Decay = 0.1f;
        private const double Margin = 0.05;

        private readonly List<GameObject> _made = new();
        private ControlChannelHub _hub;
        private SpikeTrackedEnvelope _operation;

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        private void Make(int maximum = 1024)
        {
            GameObject root = new("S6 hub");
            _made.Add(root);
            _hub = root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false,
                new ChannelDeclaration("input", ChannelSchemas.EmptyName, "amplitude:float:fixed", 16, maximum),
                new ChannelDeclaration("output", ChannelSchemas.EmptyName, "level", 16, maximum));
            GameObject child = new("S6 envelope");
            child.SetActive(false);
            child.transform.SetParent(root.transform, false);
            _operation = child.AddComponent<SpikeTrackedEnvelope>();
            _operation.Configure("input", "output", Attack, Decay, Margin);
            child.SetActive(true);
        }

        private ControlChannel Channel(string name)
        {
            Assert.That(_hub.TryGetChannel(name, out ControlChannel channel), Is.True, name);
            return channel;
        }

        [Test]
        public void S6a_ARowPerStreamATailLengthenedUntilItLetsGo()
        {
            Make();
            Assert.That(_operation.IsBound, Is.True, string.Join("; ", _operation.Problems));
            Assert.That(_operation.Problems, Is.Empty);
            ControlChannel input = Channel("input"), output = Channel("output");
            ChannelFieldHandle amplitude = input.Schema.GetHandle("amplitude");
            ChannelFieldHandle level = output.Schema.GetHandle("level");
            ChannelWriter writer = input.CreateWriter(this);

            const double end = 0.5;
            const float a = 0.8f;
            double expectedLetGo = end + Decay * Math.Log(a / SpikeTrackedEnvelope.Floor);
            double lastSeen = double.NaN, inputFreed = double.NaN;
            float levelAtEnd = float.NaN, peak = 0;
            int frames = (int)(3.0 / Frame);
            StreamId inputId = default;
            for (int frame = 0; frame <= frames; frame++)
            {
                double t = frame * Frame;
                _hub.ManualTime = t; // writes made now carry this frame's time, as a source's would
                if (frame == 0)
                {
                    inputId = writer.Begin();
                    writer.Set(inputId, amplitude, a);
                }
                if (Math.Abs(t - end) < 1e-9) writer.End(inputId);
                _hub.StepManual(t);
                if (output.InUse == 1)
                {
                    StreamView view = output.View(output.ActiveStrands[0]);
                    float value = view.GetFloat(level);
                    peak = Math.Max(peak, value);
                    if (Math.Abs(t - end) < 1e-9) levelAtEnd = value;
                    if (frame == 1) Assert.That(view.Parent, Is.EqualTo(inputId), "the output stream's parent is the input");
                    lastSeen = t;
                }
                if (double.IsNaN(inputFreed) && t >= end - 1e-9 && input.InUse == 0) inputFreed = t;
            }
            Debug.Log($"[S6a] peak {peak}, level at the end {levelAtEnd}; input freed at {inputFreed:0.000} s; output last seen at " +
                      $"{lastSeen:0.000} s; expected let go {expectedLetGo:0.000} s (+ margin {Margin}); extensions {_operation.Extensions}, " +
                      $"let go {_operation.LetGo}; slots {_operation.SlotCapacity}, followed {_operation.FollowedCount}");
            Assert.That(peak, Is.EqualTo(a).Within(1e-5f), "attack to the amplitude read at the begin (the row of state)");
            Assert.That(inputFreed, Is.EqualTo(end).Within(1e-9), "the input had no tail");
            Assert.That(lastSeen, Is.GreaterThan(expectedLetGo - Frame), "the output outlived its input until the level let go");
            Assert.That(lastSeen, Is.LessThanOrEqualTo(expectedLetGo + Margin + Frame), "and was freed within a margin of letting go");
            Assert.That(_operation.LetGo, Is.EqualTo(1));
            Assert.That(_operation.Extensions, Is.GreaterThan(1), "the tail was lengthened step by step");
            Assert.That(output.InUse, Is.Zero);
            Assert.That(_operation.FollowedCount, Is.Zero);
        }

        [Test]
        public void S6b_NoAllocationPerStepOnceWarm()
        {
            Make();
            ControlChannel input = Channel("input");
            ChannelFieldHandle amplitude = input.Schema.GetHandle("amplitude");
            ChannelWriter writer = input.CreateWriter(this);
            StreamId[] ring = new StreamId[64];
            int frame = 0;
            double t = 0;

            // A stream begins every third frame and ends thirty frames later: about ten live and
            // ten more in their tails at any time.
            void Step()
            {
                _hub.ManualTime = t;
                if (frame % 3 == 0)
                {
                    StreamId id = writer.Begin();
                    writer.Set(id, amplitude, 0.5f + 0.01f * (frame % 40));
                    ring[(frame / 3) % ring.Length] = id;
                }
                int ending = frame - 30;
                if (ending >= 0 && ending % 3 == 0)
                    writer.End(ring[(ending / 3) % ring.Length]);
                _hub.StepManual(t);
                frame++;
                t += Frame;
            }

            for (int i = 0; i < 600; i++) Step();
            int followedWarm = _operation.FollowedCount;
            int slots = _operation.SlotCapacity;
            Action window = () => { for (int i = 0; i < 120; i++) Step(); };
            long smallest = long.MaxValue;
            List<long> runs = new();
            for (int attempt = 0; attempt < 3 && smallest > 0; attempt++)
            {
                long bytes = AllocatedBytes(window);
                runs.Add(bytes);
                smallest = Math.Min(smallest, bytes);
            }
            Debug.Log($"[S6b] GC Allocated In Frame over 120 steps: {string.Join(", ", runs)} bytes (smallest {smallest}); " +
                      $"followed {followedWarm} streams (live and in tails), slots {slots} -> {_operation.SlotCapacity}, " +
                      $"extensions {_operation.Extensions}, let go {_operation.LetGo}");
            Assert.That(_operation.LetGo, Is.GreaterThan(100));
            Assert.That(smallest, Is.Zero, "no allocation per step once warm");
        }

        [Test]
        public void S6c_TheMeterSeesAnAllocation()
        {
            object kept = null;
            Action allocate = () => kept = new int[1000];
            Assert.That(AllocatedBytes(allocate), Is.GreaterThanOrEqualTo(4000));
            Assert.That(kept, Is.Not.Null);
        }

        /// <summary>Bytes allocated on any thread while the action runs, from <c>GC Allocated In Frame</c> (the method of <c>ChannelsProbe</c>, copied).</summary>
        private static long AllocatedBytes(Action action)
        {
            using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            long start = recorder.CurrentValue;
            action();
            return recorder.CurrentValue - start;
        }

        // ------------------------------------------------------------------ the domain reload

        private const string ReloadHub = "S6 reload hub";

        /// <summary>
        /// The base's private state as a domain reload leaves it: Unity's reload keeps a
        /// MonoBehaviour's private fields of serializable types (int[], int) and not those of types
        /// that are not (the private struct Slot[]), so the free list says more free slots than there
        /// are slots. Read by reflection, for the diagnosis only.
        /// </summary>
        private static string BaseState(FollowOperation operation)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Type type = typeof(FollowOperation);
            Array slots = (Array)type.GetField("_slots", flags)!.GetValue(operation);
            Array free = (Array)type.GetField("_freeSlots", flags)!.GetValue(operation);
            object count = type.GetField("_freeCount", flags)!.GetValue(operation);
            return $"_slots {slots.Length}, _freeSlots {free.Length}, _freeCount {count}";
        }

        /// <summary>
        /// Explicit: it reloads the Editor's domain. An operation of this assembly, enabled in the
        /// open scene, meets a domain reload; the test reports how it comes back.
        /// </summary>
        [UnityTest]
        [Explicit("Reloads the domain")]
        [Category("LinkSpike")]
        public IEnumerator S6d_ADomainReloadWithTheOperationEnabled()
        {
            LogAssert.ignoreFailingMessages = true;
            GameObject root = new(ReloadHub);
            ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Manual, false,
                new ChannelDeclaration("input", ChannelSchemas.EmptyName, "amplitude:float:fixed", 16, 1024),
                new ChannelDeclaration("output", ChannelSchemas.EmptyName, "level", 16, 1024));
            GameObject child = new("S6 reload envelope");
            child.SetActive(false);
            child.transform.SetParent(root.transform, false);
            SpikeTrackedEnvelope operation = child.AddComponent<SpikeTrackedEnvelope>();
            operation.Configure("input", "output", Attack, Decay, Margin);
            child.SetActive(true);
            Debug.Log($"[S6d] before the reload: bound {operation.IsBound}, {BaseState(operation)}");

            EditorUtility.RequestScriptReload();
            yield return new WaitForDomainReload();
            LogAssert.ignoreFailingMessages = true;

            GameObject found = GameObject.Find(ReloadHub);
            Assert.That(found, Is.Not.Null, "the hub survived the reload");
            SpikeTrackedEnvelope after = found.GetComponentInChildren<SpikeTrackedEnvelope>(true);
            ControlChannelHub hubAfter = found.GetComponent<ControlChannelHub>();
            string state = BaseState(after);
            bool boundAfter = after.IsBound;
            string enable = $"enabled {after.Enables} times since the reload, last enable threw: {after.LastEnableError ?? "nothing"}";
            bool follows = false;
            string failure = null;
            try
            {
                hubAfter.TryGetChannel("input", out ControlChannel input);
                hubAfter.TryGetChannel("output", out ControlChannel output);
                ChannelWriter writer = input.CreateWriter(found);
                StreamId id = writer.Begin();
                writer.Set(id, input.Schema.GetHandle("amplitude"), 1f);
                hubAfter.StepManual(10.0);
                hubAfter.StepManual(10.0 + Frame);
                follows = output.InUse == 1;
            }
            catch (Exception e)
            {
                failure = e.GetType().Name + ": " + e.Message;
            }
            Debug.Log($"[S6d] after the reload: {enable}; bound {boundAfter}, problems [{string.Join("; ", after.Problems)}], {state}; " +
                      $"follows a new stream {follows}{(failure != null ? ", " + failure : "")}");
            Object.DestroyImmediate(found);
            LogAssert.ignoreFailingMessages = false;
            Assert.Pass($"{enable}; bound {boundAfter}, {state}, follows {follows}{(failure != null ? ", " + failure : "")}");
        }
    }
}

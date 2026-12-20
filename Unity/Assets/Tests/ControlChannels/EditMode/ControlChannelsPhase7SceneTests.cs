using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.ControlChannels.Demos;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = Sonosthesia.ControlChannels.Editor.ControlChannelsPhase7Builder;

namespace Sonosthesia.ControlChannels.SceneTests
{
    /// <summary>
    /// The scene test of Control Channels Phase 7 (plan §5.5, §5.6, M3). The pads and the keys
    /// are driven frame by frame as Play Mode would: the hopper places its actor, the pointer and
    /// touch sources tick, the pools follow and the hub steps on a manual clock. Every stream must
    /// carry the pitch of the target its <c>source</c> names, and the flashes must show it. The
    /// bars need the physics and play in the Play Mode test. A scene that has not been generated,
    /// or that is open in the Editor, is reported as ignored.
    /// </summary>
    public sealed class ControlChannelsPhase7SceneTests
    {
        private const double Frame60 = 1.0 / 60.0;
        private const double Start = 10.0;
        private Scene _scene;
        private ControlChannelHub _hub;
        private TargetHopper _hopper;
        private PointerChannelSource[] _pads;
        private TouchSource[] _keys;
        private StreamPool[] _pools;

        [TearDown]
        public void TearDown()
        {
            if (_scene.IsValid() && _scene.isLoaded)
                EditorSceneManager.CloseScene(_scene, true);
            _scene = default;
        }

        private void Open()
        {
            string path = B.ScenePath(B.PitchedTargets);
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Control Channels/Phase 7/Create All.");
            if (SceneManager.GetSceneByPath(path).isLoaded)
                Assert.Ignore($"{path} is open in the Editor.");
            _scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            _hub = One<ControlChannelHub>();
            Assert.That(_hub.Problems, Is.Empty, () => string.Join("\n", _hub.Problems));
            _hub.ClockMode = ChannelClockMode.Manual;
            _hub.ManualTime = Start;
            _hopper = One<TargetHopper>();
            _pads = All<PointerChannelSource>();
            _keys = All<TouchSource>();
            _pools = All<StreamPool>();
        }

        private T[] All<T>() where T : Component =>
            _scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

        private T One<T>() where T : Component
        {
            T[] found = All<T>();
            Assert.That(found.Length, Is.EqualTo(1), $"one {typeof(T).Name} in the scene");
            return found[0];
        }

        private void Step(double time)
        {
            _hub.ManualTime = time;
            _hopper.Place(time - Start);
            foreach (PointerChannelSource pad in _pads) pad.Tick();
            foreach (TouchSource key in _keys) key.Tick();
            foreach (StreamPool pool in _pools) pool.Refresh();
            _hub.StepManual(time);
        }

        private ControlChannel Channel(string name)
        {
            Assert.That(_hub.TryGetChannel(name, out ControlChannel channel), Is.True, name);
            return channel;
        }

        /// <summary>A stream as it began: the endpoint its source names and the pitch it carries.</summary>
        private readonly struct Begin
        {
            public readonly int Source;
            public readonly float Pitch;
            public readonly double Time;

            public Begin(int source, float pitch, double time)
            {
                Source = source;
                Pitch = pitch;
                Time = time;
            }
        }

        private static void Collect(ControlChannel channel, List<Begin> begins, double time)
        {
            ChannelFieldHandle source = channel.Schema.GetHandle("source");
            ChannelFieldHandle pitch = channel.Schema.GetHandle(ChannelSchemas.PitchedFields.Pitch);
            foreach (StrandEvent begun in channel.Begun)
            {
                StreamView view = channel.View(begun.Strand);
                begins.Add(new Begin(view.GetId(source), view.GetFloat(pitch), time));
            }
        }

        private static float PitchOfEndpoint(int id)
        {
            Assert.That(InteractionEndpoints.TryGet(id, out InteractionEndpoint endpoint), Is.True, $"endpoint {id}");
            return endpoint.GetComponent<ContactPitch>().Pitch;
        }

        [Test]
        public void PitchedTargets_HasItsParts()
        {
            Open();
            Assert.That(Channel(B.PadsChannel).Schema, Is.SameAs(ChannelSchemas.PitchedPointer));
            Assert.That(Channel(B.KeysChannel).Schema, Is.SameAs(ChannelSchemas.PitchedTouch));
            Assert.That(Channel(B.BarsChannel).Schema, Is.SameAs(ChannelSchemas.PitchedCollision));
            Assert.That(_pads.Length, Is.EqualTo(B.ColumnX.Length));
            Assert.That(_keys.Length, Is.EqualTo(B.ColumnX.Length));
            CollisionChannelSource[] bars = All<CollisionChannelSource>();
            Assert.That(bars.Length, Is.EqualTo(B.ColumnX.Length));
            Assert.That(_pads.Select(p => p.GetComponent<ContactPitch>().Pitch), Is.EqualTo(B.PadPitches));
            Assert.That(_keys.Select(k => k.GetComponent<ContactPitch>().Pitch), Is.EqualTo(B.KeyPitches));
            Assert.That(bars.Select(b => b.GetComponent<ContactPitch>().Pitch), Is.EqualTo(B.BarPitches));
            Assert.That(All<BallDropper>().Length, Is.EqualTo(B.ColumnX.Length), "a ball for each bar");
            PitchLabel[] labels = All<PitchLabel>();
            Assert.That(labels.Length, Is.EqualTo(3 * B.ColumnX.Length), "a label in front of each target");
            foreach (PitchLabel label in labels)
            {
                label.Refresh();
                Assert.That(label.Text.text, Is.EqualTo(label.Source.Pitch.ToString("0.##")));
            }
            Assert.That(_pools.Length, Is.EqualTo(3));
            foreach (StreamPool pool in _pools)
            {
                pool.Refresh();
                Assert.That(pool.Problem, Is.Null, pool.name);
                Assert.That(pool.Prefab.GetComponent<PitchFlash>(), Is.Not.Null);
            }
        }

        [Test]
        public void PitchedTargets_EachTapAndTouchCarriesThePitchOfWhatItMet()
        {
            Open();
            ControlChannel pads = Channel(B.PadsChannel), keys = Channel(B.KeysChannel);
            List<Begin> padBegins = new(), keyBegins = new();
            TargetTapper tapper = One<TargetTapper>();
            // The tapper's round and the hopper's, each twice; halfway, the first pad's pitch changes.
            double length = 2.0 * System.Math.Max(tapper.Count * tapper.Interval, _hopper.Count * _hopper.Interval);
            double change = Start + length / 2.0;
            ContactPitch first = _pads[0].GetComponent<ContactPitch>();
            int firstId = InteractionEndpoint.IdOf(first);
            bool changed = false, flashesChecked = false;
            for (double time = Start; time <= Start + length; time += Frame60)
            {
                if (!changed && time >= change)
                {
                    first.Configure(61.5f);
                    changed = true;
                }
                Step(time);
                Collect(pads, padBegins, time);
                Collect(keys, keyBegins, time);
                foreach (PitchFlash flash in All<PitchFlash>().Where(f => f.gameObject.activeInHierarchy && f.Target != 0))
                {
                    // The first pad's flash may still show the pitch it had before the change, over its tail.
                    bool before = changed && flash.Target == firstId && flash.Pitch == B.PadPitches[0];
                    Assert.That(before || flash.Pitch == PitchOfEndpoint(flash.Target), Is.True,
                        $"the flash over endpoint {flash.Target} shows {flash.Pitch}, the pitch of the target it is over");
                    Assert.That(flash.Text.text, Is.EqualTo(flash.Pitch.ToString("0.##")));
                    flashesChecked = true;
                }
            }
            Assert.That(flashesChecked, Is.True, "flashes were seen");

            foreach ((string row, List<Begin> begins, int expected) in new[]
                     {
                         (B.PadsChannel, padBegins, (int)(length / tapper.Interval)), (B.KeysChannel, keyBegins, (int)(length / _hopper.Interval)),
                     })
            {
                Assert.That(begins.Count, Is.EqualTo(expected).Within(1), $"{row}: a stream per tap or dip");
                Assert.That(begins.Select(b => b.Source).Distinct().Count(), Is.EqualTo(B.ColumnX.Length), $"{row}: every target met");
                foreach (Begin begin in begins)
                {
                    bool firstPadBefore = row == B.PadsChannel && begin.Time < change &&
                                          InteractionEndpoints.TryGet(begin.Source, out InteractionEndpoint e) && e.GetComponent<ContactPitch>() == first;
                    float expectedPitch = firstPadBefore ? B.PadPitches[0] : PitchOfEndpoint(begin.Source);
                    Assert.That(begin.Pitch, Is.EqualTo(expectedPitch), $"{row}: the pitch of endpoint {begin.Source} at {begin.Time - Start:0.00} s");
                }
            }
            Assert.That(padBegins.Any(b => b.Source == firstId && b.Time >= change && b.Pitch == 61.5f), Is.True,
                "a pitch changed while the scene runs is in the next tap");
            Assert.That(_pads.Sum(p => p.Defaulted) + _keys.Sum(k => k.Defaulted), Is.Zero, "every target has its pitch");
        }
    }
}

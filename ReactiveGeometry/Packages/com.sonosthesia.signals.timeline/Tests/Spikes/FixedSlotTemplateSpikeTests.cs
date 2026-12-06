using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Timeline.Tests.Spikes
{
    // Phase 5 spike S1: do curves authored on fixed template fields of a
    // custom clip (template.slotNN) reach the behaviour clones that the mixer
    // reads, for 1, 4 and 32 animated fields, before and after save/reload?
    public sealed class FixedSlotTemplateSpikeTests
    {
        private const string Root = "Assets/Phase5SlotSpikeOutput";
        private const string TimelinePath = Root + "/SlotSpike.playable";
        private GameObject _directorObject;

        [SetUp]
        public void SetUp()
        {
            if (!AssetDatabase.IsValidFolder(Root))
                AssetDatabase.CreateFolder("Assets", "Phase5SlotSpikeOutput");
            System.Array.Clear(SpikeSlotMixer.Recorded, 0, SpikeSlotMixer.Recorded.Length);
            SpikeSlotMixer.Frames = 0;
        }

        [TearDown]
        public void TearDown()
        {
            if (_directorObject != null)
                Object.DestroyImmediate(_directorObject);
            AssetDatabase.DeleteAsset(Root);
        }

        [TestCase(1, false)]
        [TestCase(4, false)]
        [TestCase(16, false)]
        [TestCase(16, true)]
        public void S1_AnimatedTemplateSlotsReachMixer(int animatedSlots, bool persisted)
        {
            TimelineAsset timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            if (persisted)
                AssetDatabase.CreateAsset(timeline, TimelinePath);
            var track = timeline.CreateTrack<SpikeSlotTrack>(null, "Slots");
            TimelineClip clip = track.CreateClip<ControlCurveClip>();
            clip.start = 0;
            clip.duration = 4;
            clip.CreateCurves("Slot Curves");
            for (int slot = 0; slot < animatedSlots; slot++)
            {
                // Timeline's own helper: strips the template field name,
                // giving the binding "slotNN" on the clip asset type.
                // Retargeted from the Phase 3 candidate B clip to ControlCurveClip.
                EditorCurveBinding binding = EditorCurveBinding.FloatCurve(
                    string.Empty, typeof(ControlCurveClip), ControlCurveClip.SlotProperty(slot));
                if (slot == 0)
                    Debug.Log($"[S1] binding type={binding.type.Name} property={binding.propertyName}");
                AnimationUtility.SetEditorCurve(
                    clip.curves,
                    binding,
                    AnimationCurve.Linear(0, slot, 4, slot + 4));
            }

            if (persisted)
            {
                EditorUtility.SetDirty(timeline);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(TimelinePath, ImportAssetOptions.ForceUpdate);
                timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
            }

            _directorObject = new GameObject("Slot Spike Director");
            var director = _directorObject.AddComponent<PlayableDirector>();
            director.playableAsset = timeline;
            director.RebuildGraph();
            director.time = 2.0;
            director.Evaluate();

            var report = new StringBuilder();
            int matched = 0;
            for (int slot = 0; slot < animatedSlots; slot++)
            {
                float expected = slot + 2f;
                float actual = SpikeSlotMixer.Recorded[slot];
                if (Mathf.Abs(actual - expected) < 1e-3f)
                    matched++;
                else
                    report.Append($" slot{slot:00}={actual} (expected {expected})");
            }
            Debug.Log($"[S1] slots={animatedSlots} persisted={persisted} frames={SpikeSlotMixer.Frames} " +
                      $"matched={matched}/{animatedSlots}{report}");
            Assert.That(SpikeSlotMixer.Frames, Is.GreaterThan(0), "mixer did not run");
            Assert.That(matched, Is.EqualTo(animatedSlots), report.ToString());
        }
    }
}

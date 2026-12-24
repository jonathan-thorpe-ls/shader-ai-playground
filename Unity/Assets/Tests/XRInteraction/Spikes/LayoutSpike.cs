using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.XR;
using Sonosthesia.XR.Tests;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.XRInteraction.Spikes
{
    /// <summary>
    /// Phase 1, S5: one interactable on a layout of 128 objects, holding the colliders of all of
    /// them. Whether a layout made again keeps answering to the ray, whether triggers do, and what a
    /// pull costs at each frame and at most 30 times a second.
    /// </summary>
    [Explicit, Category("Spike")]
    public sealed class LayoutSpike : RigFixture
    {
        private readonly List<Collider> _now = new();
        private readonly List<PitchedElement> _elements = new();
        private bool _triggers;

        private PitchedLayout Grid(int count, ContactKind contact)
        {
            LayoutDefinition d = new() { arrangement = ArrangementKind.Grid };
            d.pitches.scale = "";
            d.pitches.stepCount = count;
            d.pitches.firstStep = -36;
            d.grid.columns = 16;
            d.grid.rows = count / 16;
            d.grid.cell = new Vector2(0.06f, 0.06f);
            d.templates[0].size = new Vector3(0.05f, 0.02f, 0.05f);
            d.templates[0].contact = contact;
            GameObject root = Made(new GameObject("Layout"));
            root.transform.position = new Vector3(0.2f, 1f, 1.5f);
            PitchedLayout layout = root.AddComponent<PitchedLayout>();
            layout.Configure(d, AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath));
            layout.Rebuild();
            return layout;
        }

        /// <summary>What a change leaves to do: the colliders that are new are given to the interactable, those gone are taken.</summary>
        private void Follow(PitchedLayout layout, XRSimpleInteractable interactable)
        {
            _now.Clear();
            layout.GetElements(_elements);
            foreach (PitchedElement element in _elements)
                if (element.TryGetComponent(out Collider c))
                {
                    if (_triggers) c.isTrigger = true;
                    _now.Add(c);
                }
            for (int i = interactable.colliders.Count - 1; i >= 0; i--)
                if (interactable.colliders[i] == null || !_now.Contains(interactable.colliders[i])) interactable.UnregisterCollider(interactable.colliders[i]);
            foreach (Collider c in _now)
                if (!interactable.colliders.Contains(c)) interactable.RegisterCollider(c);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator DoesAChangedLayoutAnswer([Values(ContactKind.Touch, ContactKind.Collision)] ContactKind contact, [Values] bool triggers)
        {
            _triggers = triggers;
            Workspace.SetMode(XRMode.Edit);
            PitchedLayout layout = Grid(128, contact);
            XRSimpleInteractable interactable = layout.gameObject.AddComponent<XRSimpleInteractable>();
            int atStart = interactable.colliders.Count;
            Follow(layout, interactable);
            bool trigger = _now[0].isTrigger;
            int followed = interactable.colliders.Count;
            yield return Frames(3);

            IEnumerator Point()
            {
                layout.GetElements(_elements);
                Devices.PointAt(XRSide.Right, _elements[_elements.Count / 2].transform.position, 0.1f);
                yield return Arrive(30);
            }

            yield return Point();
            bool before = interactable.isHovered;
            layout.Change(d => d.grid.cell = new Vector2(0.08f, 0.07f));
            yield return Point();
            bool moved = interactable.isHovered;
            layout.Change(d => { d.pitches.stepCount = 96; d.templates[0].size = new Vector3(0.06f, 0.03f, 0.05f); });
            yield return null;
            yield return Point();
            bool fewerUntouched = interactable.isHovered;
            layout.Change(d => d.pitches.stepCount = 128);
            yield return null;
            Follow(layout, interactable);
            yield return Point();
            bool more = interactable.isHovered;
            string row = $"S5 {contact}: trigger={trigger}; colliders found by itself {atStart}, given {followed}; hovered: at first {before}, objects moved {moved}, fewer {fewerUntouched}, more and followed {more}";
            SpikeReport.Write(row);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator WhatAPullCosts([Values(32, 128)] int count, [Values(0, 30)] int perSecond)
        {
            _triggers = false;
            Workspace.SetMode(XRMode.Edit);
            PitchedLayout layout = Grid(count, ContactKind.Touch);
            XRSimpleInteractable interactable = layout.gameObject.AddComponent<XRSimpleInteractable>();
            Follow(layout, interactable);
            yield return Frames(20);
            ProfilerRecorder allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            List<double> steps = new(), frames = new();
            long bytes = 0;
            int changes = 0;
            float since = 1f;
            Stopwatch frame = Stopwatch.StartNew();
            for (int i = 0; i < 300; i++)
            {
                since += Frame;
                if (perSecond == 0 || since >= 1f / perSecond - 1e-4f)
                {
                    since = 0f;
                    float cell = 0.06f + 0.0001f * i;
                    Stopwatch step = Stopwatch.StartNew();
                    layout.Change(d => d.grid.cell = new Vector2(cell, 0.06f));
                    Follow(layout, interactable);
                    step.Stop();
                    steps.Add(step.Elapsed.TotalMilliseconds);
                    changes++;
                }
                yield return null;
                frames.Add(frame.Elapsed.TotalMilliseconds);
                frame.Restart();
                bytes += allocated.LastValue;
            }
            allocated.Dispose();
            steps.Sort();
            frames.Sort();
            string row = $"S5 {count} objects, {(perSecond == 0 ? "every frame" : perSecond + "/s")}: {changes} changes, one {steps[steps.Count / 2]:F2} ms (worst {steps[^1]:F2}); frame {frames[frames.Count / 2]:F2} ms (worst {frames[^1]:F2}); {bytes / 300 / 1024.0:F0} KB a frame";
            SpikeReport.Write(row);
        }
    }
}

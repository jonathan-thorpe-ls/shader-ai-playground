using System;
using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.Visuals.Demos
{
    /// <summary>The scene's pointers, without those that press the panel.</summary>
    public sealed class StagePointers : MonoBehaviour, IPointerProvider
    {
        [SerializeField, Tooltip("The mouse, then a script when nobody has pressed for a while.")]
        private MonoBehaviour provider;

        /// <summary>A rectangle of the screen, in pixels, where a press is not a touch of the effect.</summary>
        public Rect Excluded { get; set; }

        public void Configure(MonoBehaviour pointers) => provider = pointers;

        public int Fill(Span<PointerSample> samples, double now)
        {
            if (provider is not IPointerProvider source) return 0;
            int count = source.Fill(samples, now), kept = 0;
            bool live = provider is not ScriptedPointerProvider scripted || scripted.UsingLive;
            for (int i = 0; i < count; i++)
                if (!live || !Excluded.Contains(samples[i].ScreenPosition)) samples[kept++] = samples[i];
            return kept;
        }
    }
}

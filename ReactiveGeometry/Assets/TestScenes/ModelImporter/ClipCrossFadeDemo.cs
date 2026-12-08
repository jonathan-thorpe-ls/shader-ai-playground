using Sonosthesia.ProcGeo;
using UnityEngine;

namespace Sonosthesia.ReactiveGeometry.TestScenes
{
    /// <summary>
    /// Demo: switches a clip player from one clip to the next at regular intervals,
    /// fading between them.
    /// </summary>
    public sealed class ClipCrossFadeDemo : MonoBehaviour
    {
        [SerializeField] private PathClipPlayer player;
        [SerializeField, Tooltip("Clips to play in turn.")]
        private string[] clips = { "Curl", "Swirl" };
        [SerializeField, Min(0.1f), Tooltip("Seconds each clip plays before the next starts.")]
        private float interval = 3f;
        [SerializeField, Min(0f), Tooltip("Seconds each fade takes.")]
        private float fade = 1f;

        private float _remaining;
        private int _index;

        /// <summary>The clip that was started last.</summary>
        public string Current => clips.Length > 0 ? clips[_index] : string.Empty;

        private void OnEnable()
        {
            _remaining = interval;
            _index = 0;
        }

        private void Update()
        {
            if (player == null || clips.Length == 0)
                return;
            _remaining -= Time.deltaTime;
            if (_remaining > 0f)
                return;
            _remaining = interval;
            _index = (_index + 1) % clips.Length;
            player.Play(clips[_index], fade);
        }
    }
}

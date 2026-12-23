using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// Keeps the scripted strokes of a <see cref="ScriptedPointerProvider"/> on their pad whatever the
    /// shape of the view. The builders write a stroke in viewport coordinates, which the provider
    /// needs, from points of the pad seen at 16:9; in a Game view of another shape those land
    /// elsewhere and may miss the pad. This holds each point of the world and puts it through the
    /// camera again when the camera's pixel size changes, writing the strokes' points in place: no
    /// restart of the script and no allocation. Play Mode only.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Strokes Follow View")]
    public sealed class LinkStrokesFollowView : MonoBehaviour
    {
        [SerializeField] private ScriptedPointerProvider script;
        [SerializeField] private Camera view;
        [Tooltip("The point of the world of each point of each stroke, in the script's order.")]
        [SerializeField] private Vector3[] worldPoints = System.Array.Empty<Vector3>();

        private int _width = -1, _height = -1;

        public int Width => _width;
        public int Height => _height;

        public void Configure(ScriptedPointerProvider provider, Camera camera, Vector3[] points)
        {
            script = provider;
            view = camera;
            worldPoints = points ?? System.Array.Empty<Vector3>();
            _width = _height = -1;
        }

        private void OnEnable() => Refresh();

        private void Update() => Refresh();

        /// <summary>Projects the points again if the camera's pixel size changed since the last time.</summary>
        public void Refresh()
        {
            if (script == null || view == null) return;
            int w = view.pixelWidth, h = view.pixelHeight;
            if (w == _width && h == _height) return;
            _width = w;
            _height = h;
            int k = 0;
            var strokes = script.Strokes;
            for (int i = 0; i < strokes.Count; i++)
            {
                Vector2[] points = strokes[i]?.points;
                if (points == null) continue;
                for (int p = 0; p < points.Length && k < worldPoints.Length; p++)
                {
                    Vector3 v = view.WorldToViewportPoint(worldPoints[k++]);
                    points[p] = new Vector2(v.x, v.y);
                }
            }
        }
    }
}

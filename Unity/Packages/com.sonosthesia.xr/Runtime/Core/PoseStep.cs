using UnityEngine;

namespace Sonosthesia.XR
{
    /// <summary>An object put elsewhere: its pose in its parent before and after.</summary>
    public sealed class PoseStep : IXRStep
    {
        private readonly Transform _target;
        private readonly Pose _before, _after;

        public PoseStep(string name, Transform target, Pose localBefore, Pose localAfter)
        {
            Name = name;
            _target = target;
            _before = localBefore;
            _after = localAfter;
        }

        public string Name { get; }
        public bool IsAlive => _target != null;
        public void Undo() => Apply(_before);
        public void Redo() => Apply(_after);

        private void Apply(Pose pose)
        {
            _target.SetLocalPositionAndRotation(pose.position, pose.rotation);
            // A body that physics moves takes its pose from the rigidbody, and would go on as it was.
            if (!_target.TryGetComponent(out Rigidbody body)) return;
            body.position = _target.position;
            body.rotation = _target.rotation;
            if (body.isKinematic) return;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        /// <summary>Whether two poses differ by more than a hair, so that a hold that moved nothing is no step.</summary>
        public static bool Differ(Pose a, Pose b) =>
            (a.position - b.position).sqrMagnitude > 1e-10f || Mathf.Abs(Quaternion.Dot(a.rotation, b.rotation)) < 1f - 1e-7f;
    }
}

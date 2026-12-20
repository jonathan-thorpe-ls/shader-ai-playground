using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Where a touch is in its life, at the last step of the snapshot it was read from.</summary>
    public enum ContactTouchState
    {
        /// <summary>The sphere has left the surface.</summary>
        Clear = 0,
        /// <summary>The sphere struck and is still in contact.</summary>
        InContact = 1,
        /// <summary>In contact without having struck (it arrived slower than the rest speed).</summary>
        Resting = 2
    }

    /// <summary>Why a touch ended.</summary>
    public enum ContactTouchEnd
    {
        /// <summary>The sphere left the surface: <see cref="ContactTouch.PartSpeed"/> is the speed it left at.</summary>
        Clear,
        /// <summary>The simulation or the slot was reset, or the stage was disposed.</summary>
        Reset,
        /// <summary>
        /// The slot struck again before a snapshot saw this touch end: it ended, and its end was not
        /// read. The touch holds what was last read of it.
        /// </summary>
        Lost
    }

    /// <summary>
    /// A touch of a sphere on a contact surface, as read back from the GPU (Reactive Geometry
    /// Phase 9, plan §5.5): which sphere, the strike that began it, and where it is now. Points,
    /// normals and speeds are in the host's object space (<c>ContactSurface.TouchToWorld</c> gives
    /// them in the world).
    /// </summary>
    public struct ContactTouch
    {
        /// <summary>The sphere's slot in the stage.</summary>
        public int Slot;
        /// <summary>
        /// The index of the slot's group (a sphere set or a probe, in the order the surface gave
        /// them, <c>ContactStage.SetMeshGroups</c>), or −1 for a slot in no group.
        /// </summary>
        public int Group;
        /// <summary>The slot's index within its group.</summary>
        public int IndexInGroup;
        /// <summary>How many strikes the slot has made since its reset, this one included.</summary>
        public uint Sequence;

        public ContactSphereKind Kind;
        public float Radius;
        public float Mass;
        public float Softness;
        public float Bounciness;
        public Color Colour;
        public float Glow;

        /// <summary>The fixed step of the strike, counted from the simulation's reset.</summary>
        public uint StrikeStep;
        /// <summary>The strike's time on the host's simulation clock: the end of its step.</summary>
        public double StrikeTime;
        /// <summary>
        /// Seconds from the strike to this delivery: the simulation time from the strike's step to
        /// the snapshot's last step, plus the game time (<c>Time.timeAsDouble</c>) from the frame
        /// that asked for the snapshot to the frame it arrived in. A listener on another clock
        /// places the strike at its own <c>now − Age</c>.
        /// </summary>
        public double Age;
        /// <summary>
        /// Seconds from the snapshot's last step to this delivery, in game time: the state, depth,
        /// slide and part speed are as they were then.
        /// </summary>
        public double StateAge;
        /// <summary>The triangle struck.</summary>
        public int Triangle;
        /// <summary>The strike's point on the live surface.</summary>
        public Vector3 Point;
        /// <summary>The normal from the surface to the sphere, at the strike.</summary>
        public Vector3 Normal;
        /// <summary>The same barycentric point on the rest shape.</summary>
        public Vector3 RestPoint;
        /// <summary>The normal part of the sphere's speed towards the surface, relative to it, at the strike.</summary>
        public float ApproachSpeed;
        /// <summary>The tangential part of the sphere's speed relative to the surface, at the strike.</summary>
        public float GrazeSpeed;
        /// <summary>The surface's own speed towards the sphere, at the strike.</summary>
        public float SurfaceSpeed;
        /// <summary>The impulse given to the wave: signed along the rest normal, negative inward.</summary>
        public float Impulse;
        /// <summary>The seconds over which the strike enters the wave.</summary>
        public float ContactTime;

        public ContactTouchState State;
        /// <summary>Now: how far the sphere is in the surface; 0 when clear.</summary>
        public float Depth;
        /// <summary>Now: the sphere's tangential speed against the surface; 0 when clear.</summary>
        public float SlideSpeed;
        /// <summary>The speed at which the sphere left, once clear; 0 before.</summary>
        public float PartSpeed;

        /// <summary>Mass times approach speed: the momentum the strike carried into the surface.</summary>
        public float Momentum => Mass * ApproachSpeed;
    }

    /// <summary>
    /// Told of touches as a <see cref="ContactTouchReader"/> reads them back: on the main thread, in
    /// the frame a snapshot arrives (before <c>Update</c>), in slot order. A touch that began and
    /// ended between two snapshots gives both, in that order, in one delivery.
    /// </summary>
    public interface IContactTouchListener
    {
        void TouchBegan(in ContactTouch touch);
        /// <summary>A touch still in contact, at each snapshot after the one it began in.</summary>
        void TouchChanged(in ContactTouch touch);
        void TouchEnded(in ContactTouch touch, ContactTouchEnd reason);
    }

    /// <summary>The reader's counters, read on the CPU at no cost.</summary>
    public readonly struct ContactTouchCounters
    {
        public ContactTouchCounters(long requested, long received, long skipped, long discarded, long failed,
            long begun, long ended, long lost, int lastAgeFrames, double lastAgeMilliseconds,
            int largestAgeFrames, double largestAgeMilliseconds)
        {
            Requested = requested;
            Received = received;
            Skipped = skipped;
            Discarded = discarded;
            Failed = failed;
            Begun = begun;
            Ended = ended;
            Lost = lost;
            LastAgeFrames = lastAgeFrames;
            LastAgeMilliseconds = lastAgeMilliseconds;
            LargestAgeFrames = largestAgeFrames;
            LargestAgeMilliseconds = largestAgeMilliseconds;
        }

        /// <summary>Snapshots asked for.</summary>
        public long Requested { get; }
        /// <summary>Snapshots that arrived and were decoded.</summary>
        public long Received { get; }
        /// <summary>Frames that stepped with every array in flight: no snapshot asked for.</summary>
        public long Skipped { get; }
        /// <summary>Snapshots that arrived after a reset or the disposal, and were dropped.</summary>
        public long Discarded { get; }
        /// <summary>Snapshots that arrived with an error.</summary>
        public long Failed { get; }
        public long Begun { get; }
        public long Ended { get; }
        /// <summary>Strikes no snapshot saw: a slot's sequence rose by more than one between two (D13).</summary>
        public long Lost { get; }
        /// <summary>Frames between the request of the last snapshot decoded and its arrival.</summary>
        public int LastAgeFrames { get; }
        public double LastAgeMilliseconds { get; }
        public int LargestAgeFrames { get; }
        public double LargestAgeMilliseconds { get; }

        /// <summary>The counters in one sentence, as the Contact Surface's Inspector shows them.</summary>
        public override string ToString() =>
            $"{Begun} begun, {Ended} ended, {Lost} lost. Snapshots: {Received} of {Requested} received, " +
            $"{Skipped} skipped, {Discarded} discarded, {Failed} failed; age {LastAgeFrames} frames " +
            $"({LastAgeMilliseconds:0.0} ms), at most {LargestAgeFrames} ({LargestAgeMilliseconds:0.0} ms).";
    }
}

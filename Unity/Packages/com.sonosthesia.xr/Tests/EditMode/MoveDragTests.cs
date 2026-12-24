using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.XR.Tests
{
    /// <summary>The mathematics of an object held by one hand or two. No rig and no toolkit.</summary>
    public sealed class MoveDragTests
    {
        private static readonly Pose Target = new(new Vector3(0.3f, 0.9f, 0.5f), Quaternion.Euler(10f, 40f, -20f));
        private static readonly Pose Right = new(new Vector3(0.35f, 0.95f, 0.4f), Quaternion.Euler(-15f, 5f, 30f));
        private static readonly Pose Left = new(new Vector3(0.1f, 0.85f, 0.42f), Quaternion.Euler(20f, -10f, 0f));

        private static MoveRules Rules(MoveTurn turn, MovePath path = MovePath.Anywhere) => new() { turn = turn, path = path, axis = Vector3.right };

        private static void Near(Pose actual, Pose expected, string why = "")
        {
            Assert.That((actual.position - expected.position).magnitude, Is.LessThan(1e-4f), $"{actual.position:F5} is not {expected.position:F5} {why}");
            Assert.That(Quaternion.Angle(actual.rotation, expected.rotation), Is.LessThan(0.05f), $"{actual.rotation.eulerAngles} is not {expected.rotation.eulerAngles} {why}");
        }

        /// <summary>A pose carried by a rigid movement of the space it is in.</summary>
        private static Pose Carried(Pose pose, Quaternion turn, Vector3 about, Vector3 move) =>
            new(about + turn * (pose.position - about) + move, turn * pose.rotation);

        [TestCase(MoveTurn.Free)]
        [TestCase(MoveTurn.Upright)]
        [TestCase(MoveTurn.None)]
        public void NothingJumpsAtTheGrab(MoveTurn turn)
        {
            MoveRules rules = Rules(turn);
            Near(MoveDrag.Press(Target, Right).At(Right, default, rules), Target, "one hand");
            Near(MoveDrag.Press(Target, Right, Left).At(Right, Left, rules), Target, "two hands");
        }

        [Test]
        public void OneHandCarriesTheObjectAsIfTheyWereOnePiece()
        {
            MoveDrag drag = MoveDrag.Press(Target, Right);
            Quaternion turn = Quaternion.Euler(50f, 120f, -70f);
            Vector3 move = new(0.4f, -0.2f, 0.1f);
            Near(drag.At(Carried(Right, turn, Vector3.up, move), default, Rules(MoveTurn.Free)), Carried(Target, turn, Vector3.up, move));
        }

        [Test]
        public void TwoHandsCarryTheObjectAsIfTheyWereOnePiece()
        {
            MoveDrag drag = MoveDrag.Press(Target, Right, Left);
            Assert.That(drag.TwoHands, Is.True);
            Quaternion turn = Quaternion.Euler(-35f, 200f, 80f);
            Vector3 move = new(-0.2f, 0.3f, 0.5f);
            Near(drag.At(Carried(Right, turn, Vector3.zero, move), Carried(Left, turn, Vector3.zero, move), Rules(MoveTurn.Free)), Carried(Target, turn, Vector3.zero, move));
        }

        [Test]
        public void HandsThatPartTurnNothingAndChangeNoSize()
        {
            MoveDrag drag = MoveDrag.Press(Target, Right, Left);
            Vector3 out_ = (Right.position - Left.position) * 0.5f;
            Pose a = new(Right.position + out_, Right.rotation), b = new(Left.position - out_, Left.rotation);
            Near(drag.At(a, b, Rules(MoveTurn.Free)), Target);
        }

        [Test]
        public void AnUprightObjectTurnsAboutTheVerticalOnly()
        {
            MoveRules rules = Rules(MoveTurn.Upright);
            Pose hand = new(Right.position, Quaternion.AngleAxis(75f, Vector3.up) * Right.rotation);
            Pose upright = MoveDrag.Press(Target, Right).At(hand, default, rules);
            Near(upright, Carried(Target, Quaternion.AngleAxis(75f, Vector3.up), Right.position, Vector3.zero), "a turn about the vertical is taken whole");

            Quaternion tilt = Quaternion.AngleAxis(60f, Vector3.right);
            Pose tilted = MoveDrag.Press(Target, Right).At(new Pose(Right.position, tilt * Right.rotation), default, rules);
            Near(tilted, Target, "a tilt is not taken");

            MoveDrag two = MoveDrag.Press(Target, Right, Left);
            Quaternion turn = Quaternion.AngleAxis(-50f, Vector3.up);
            Near(two.At(Carried(Right, turn, Vector3.zero, Vector3.zero), Carried(Left, turn, Vector3.zero, Vector3.zero), rules), Carried(Target, turn, Vector3.zero, Vector3.zero), "by two hands");
        }

        [Test]
        public void AHandTurnedRightOverLeavesAnUprightObjectAsItWas()
        {
            MoveRules rules = Rules(MoveTurn.Upright);
            MoveDrag drag = MoveDrag.Press(Target, Right);
            drag.At(new Pose(Right.position, Quaternion.AngleAxis(30f, Vector3.up) * Right.rotation), default, rules);
            Pose over = drag.At(new Pose(Right.position, Quaternion.AngleAxis(180f, Vector3.right) * Right.rotation), default, rules);
            Near(over, Carried(Target, Quaternion.AngleAxis(30f, Vector3.up), Right.position, Vector3.zero));
        }

        [Test]
        public void OneOnARailStaysOnIt()
        {
            GameObject made = new("parent");
            try
            {
                made.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                Pose hand = new(Right.position + new Vector3(0.1f, 0.2f, 0.3f), Quaternion.Euler(0f, 60f, 0f) * Right.rotation);
                Pose pose = MoveDrag.Press(Target, Right).At(hand, default, Rules(MoveTurn.None, MovePath.Line), made.transform);
                // The parent's x is the world's −z.
                Near(pose, new Pose(Target.position + new Vector3(0f, 0f, 0.3f), Target.rotation));
                pose = MoveDrag.Press(Target, Right).At(hand, default, Rules(MoveTurn.None, MovePath.Plane), made.transform);
                Near(pose, new Pose(Target.position + new Vector3(0.1f, 0.2f, 0f), Target.rotation), "in a plane");
            }
            finally
            {
                Object.DestroyImmediate(made);
            }
        }

        [Test]
        public void SnappingIsInTheParent()
        {
            MoveRules rules = Rules(MoveTurn.Upright);
            rules.snapDistance = 0.05f;
            rules.snapAngle = 15f;
            Pose flat = new(new Vector3(0.12f, 0f, 0.21f), Quaternion.identity), hand = new(Vector3.zero, Quaternion.identity);
            Pose pose = MoveDrag.Press(flat, hand).At(new Pose(Vector3.zero, Quaternion.AngleAxis(20f, Vector3.up)), default, rules);
            Assert.That(Mathf.Repeat(pose.rotation.eulerAngles.y + 0.01f, 15f), Is.LessThan(0.02f));
            foreach (float value in new[] { pose.position.x, pose.position.y, pose.position.z })
                Assert.That(Mathf.Abs(value / 0.05f - Mathf.Round(value / 0.05f)), Is.LessThan(1e-3f));
        }

        [Test]
        public void ALongHoldThatComesBackDoesNotDrift()
        {
            MoveRules rules = Rules(MoveTurn.Free);
            MoveDrag drag = MoveDrag.Press(Target, Right, Left);
            for (int i = 0; i < 5000; i++)
            {
                Quaternion turn = Quaternion.Euler(i * 3f, i * 7f, i * 11f);
                drag.At(Carried(Right, turn, Vector3.up, Vector3.zero), Carried(Left, turn, Vector3.up, Vector3.zero), rules);
            }
            Near(drag.At(Right, Left, rules), Target);
        }
    }
}

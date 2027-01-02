using NUnit.Framework;
using PlanetX.Core;
using PlanetX.Game;
using UnityEngine;

namespace PlanetX.Tests
{
    public class PilotTests
    {
        private const float Frame = 1f / 60f;
        private GameObject _root;
        private PilotRig _pilot;

        [SetUp]
        public void MakePilot()
        {
            _root = new GameObject("Pilot");
            _pilot = new PilotRig(_root.transform, (name, parent) =>
            {
                var t = new GameObject(name).transform;
                t.SetParent(parent, false);
                return t;
            });
        }

        [TearDown]
        public void RemovePilot() => Object.DestroyImmediate(_root);

        private bool Pose(PilotRig.State state)
        {
            state.DeltaTime = Frame;
            return _pilot.Pose(state, _ => 0f);
        }

        [Test]
        public void FeetStepInTurnWithoutSliding()
        {
            for (int i = 0; i < 30; i++) Pose(new PilotRig.State { Walking = true });
            var was = new[] { Vector3.zero, Vector3.zero };
            var stood = new bool[2];
            var steps = new int[2];
            float highest = 0f;
            for (int i = 0; i < 240; i++)
            {
                _root.transform.position += Vector3.forward * (Balance.WalkSpeed * Frame);
                Pose(new PilotRig.State { Walking = true });
                Assert.IsFalse(_pilot.OnGround(0) && _pilot.OnGround(1), "never both at a jog");
                for (int side = 0; side < 2; side++)
                {
                    Vector3 sole = _pilot.Sole(side);
                    bool stands = _pilot.OnGround(side);
                    Assert.Greater(sole.y, -0.03f, "a boot went into the ground");
                    highest = Mathf.Max(highest, sole.y);
                    if (stands) Assert.AreEqual(0f, sole.y, 0.04f, "a standing boot floats");
                    if (stands && stood[side]) Assert.Less(Vector3.Distance(sole, was[side]), 0.012f, "a standing boot slides");
                    if (stands && !stood[side]) steps[side]++;
                    was[side] = sole;
                    stood[side] = stands;
                }
            }
            Assert.Greater(highest, 0.15f, "feet are lifted");
            Assert.GreaterOrEqual(steps[0], 5);
            Assert.AreEqual(steps[0], steps[1], 1);
        }

        [Test]
        public void BothHandsHoldThePickaxeAndItHitsTwicePerOre()
        {
            for (int i = 0; i < 30; i++) Pose(new PilotRig.State { Mining = true, Working = true });
            int hits = 0;
            float lowest = 9f, highest = 0f;
            int frames = Mathf.RoundToInt(Balance.MineSeconds / Frame);
            for (int i = 1; i <= frames; i++)
            {
                if (Pose(new PilotRig.State { Mining = true, Working = true, Work = i * Frame })) hits++;
                lowest = Mathf.Min(lowest, _pilot.Point.y);
                highest = Mathf.Max(highest, _pilot.Point.y);
                for (int side = 0; side < 2; side++)
                {
                    Vector3 hand = _pilot.Pickaxe.InverseTransformPoint(_pilot.Hand(side));
                    Assert.Less(new Vector2(hand.x, hand.z).magnitude, 0.06f, $"hand {side} left the handle at {i * Frame:0.00} s");
                    Assert.Less(Mathf.Abs(hand.y), 0.5f);
                }
            }
            Assert.AreEqual(2, hits);
            Assert.Greater(highest, 1.9f, "lifted over the shoulder");
            Assert.AreEqual(0.4f, lowest, 0.2f, "comes down to the rock");
        }

        [Test]
        public void ThePickaxeGoesBackWhenTheWorkIsDone()
        {
            Pose(new PilotRig.State());
            Vector3 stowed = _pilot.Pickaxe.localPosition;
            Assert.Less(stowed.z, -0.3f);
            for (int i = 0; i < 30; i++) Pose(new PilotRig.State { Mining = true, Working = true, Work = i * Frame });
            Assert.Greater(_pilot.Pickaxe.localPosition.z, 0f);
            for (int i = 0; i < 30; i++) Pose(new PilotRig.State());
            Assert.Less(Vector3.Distance(stowed, _pilot.Pickaxe.localPosition), 0.02f);
        }
    }
}

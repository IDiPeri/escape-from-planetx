using System;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>
    /// The jointed pilot. It is posed from what the simulation says, every frame: feet follow the distance really walked, so
    /// they do not slide, and the pickaxe follows the mining work, so it lands in time. Hands and feet are placed first;
    /// elbows and knees bend to fit.
    /// </summary>
    public sealed class PilotRig
    {
        /// <summary>What the pilot is doing right now.</summary>
        public struct State
        {
            public bool Walking, Mining, Working;
            /// <summary>Something is held in front of this hand.</summary>
            public bool CarryRight, CarryLeft;
            /// <summary>Seconds of work done on the current order.</summary>
            public float Work;
            public float Time, DeltaTime;
        }

        // Lengths in metres, as modelled in Tools/Blender/machine_assets.py.
        private const float Thigh = 0.44f, Shin = 0.40f, Ankle = 0.14f, UpperArm = 0.34f, Forearm = 0.34f;
        private const float HipHeight = 0.97f, HipWidth = 0.13f, ShoulderHeight = 0.58f, ShoulderWidth = 0.35f, NeckHeight = 0.74f;

        /// <summary>Metres covered by two steps, and the part of that time each foot is on the ground.</summary>
        public const float Stride = 2.5f, Stance = 0.3f;
        /// <summary>Two swings fit into <see cref="Core.Balance.MineSeconds"/>.</summary>
        public const float SwingSeconds = Core.Balance.MineSeconds / 2f;
        /// <summary>The moment within a swing when the point hits the rock.</summary>
        public const float Impact = 0.66f;

        private static readonly Vector3 BackPosition = new Vector3(0.02f, 0.40f, -0.47f);
        private static readonly Quaternion BackRotation = Quaternion.Euler(0, 0, -38f) * Quaternion.Euler(0, 90f, 0);

        private sealed class Limb
        {
            public Transform Upper, Lower;
            public float UpperLength, LowerLength;
        }

        private readonly Transform _root, _hips, _torso, _head;
        private readonly Limb[] _arms = new Limb[2], _legs = new Limb[2]; // left, right
        private readonly Transform[] _boots = new Transform[2];
        private Vector3 _last;
        private bool _placed;
        private float _phase, _walk, _mine, _work;
        private readonly float[] _carry = new float[2];
        private int _hits;

        public Transform Pickaxe { get; }
        /// <summary>0 when standing with empty hands or carrying, 1 when the pickaxe is in use.</summary>
        public float MiningWeight => _mine;
        /// <summary>The sole of a boot, in the world. 0 is left, 1 is right.</summary>
        public Vector3 Sole(int side) => _boots[side].position - _root.up * Ankle;
        public Vector3 Hand(int side) => _arms[side].Lower.TransformPoint(Vector3.down * Forearm);
        /// <summary>The foot carries weight at this point of the step.</summary>
        public bool OnGround(int side) => Cycle(side) < Stance;
        /// <summary>The tip of the pickaxe, in the world.</summary>
        public Vector3 Point => Pickaxe.TransformPoint(new Vector3(0, 0.38f, 0.38f));

        /// <param name="part">Makes an object from the name of a mesh, below a parent.</param>
        public PilotRig(Transform root, Func<string, Transform, Transform> part)
        {
            _root = root;
            _hips = part("PilotHips", root);
            _torso = part("PilotTorso", root);
            _head = part("PilotHead", root);
            for (int side = 0; side < 2; side++)
            {
                _arms[side] = new Limb { Upper = part("PilotUpperArm", root), Lower = part("PilotForearm", root), UpperLength = UpperArm, LowerLength = Forearm };
                _legs[side] = new Limb { Upper = part("PilotThigh", root), Lower = part("PilotShin", root), UpperLength = Thigh, LowerLength = Shin };
                _boots[side] = part("PilotBoot", root);
            }
            Pickaxe = part("Pickaxe", root);
        }

        private float Cycle(int side) => Mathf.Repeat(_phase + side * 0.5f, 1f);

        /// <summary>Poses the pilot; the root must already be in place. Returns true in the frame the pickaxe hits.</summary>
        /// <param name="heightAt">Height of the ground below a point in the world.</param>
        public bool Pose(State s, Func<Vector3, float> heightAt)
        {
            float moved = _placed ? new Vector2(_root.position.x - _last.x, _root.position.z - _last.z).magnitude : 0f;
            _last = _root.position;
            _placed = true;
            if (moved < 2f) _phase = Mathf.Repeat(_phase + moved / Stride, 1f); // further than that is not walking
            _walk = Ease(_walk, s.Walking, 6f);
            _mine = Ease(_mine, s.Mining, 5f);
            _work = Ease(_work, s.Working && !s.Mining, 5f);
            _carry[0] = Ease(_carry[0], s.CarryLeft, 5f);
            _carry[1] = Ease(_carry[1], s.CarryRight, 5f);

            // How far the swing has come: 0 is lifted over the shoulder, 1 is down in the rock.
            float beat = s.Work / SwingSeconds, u = Mathf.Repeat(beat, 1f);
            float down = u < Impact
                ? Mathf.Pow(Mathf.InverseLerp(0.42f, Impact, u), 2f)
                : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Impact + 0.08f, 1.25f, u));
            if (u < 0.42f) down = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Impact + 0.08f, 1.25f, u + 1f));
            int hits = Mathf.FloorToInt(beat + 1f - Impact);
            bool hit = s.Mining && _mine > 0.8f && hits != _hits && u >= Impact && u < Impact + 0.3f;
            _hits = hits;

            // Body.
            float idle = 1f - Mathf.Max(_walk, Mathf.Max(_mine, _work));
            float breath = Mathf.Sin(s.Time * 1.6f);
            float bounce = Mathf.Cos((_phase - Stance * 0.5f) * 4f * Mathf.PI); // lowest in the middle of each stance
            float step = Mathf.Sin(_phase * 2f * Mathf.PI);
            float height = HipHeight - 0.015f - _walk * (0.055f + 0.035f * bounce) - _mine * (0.07f + 0.09f * down) - _work * 0.10f;
            var hips = new Vector3(0, height, _mine * (-0.10f * down));
            _hips.localPosition = hips;
            _hips.localRotation = Quaternion.Euler(_walk * 6f + _mine * 12f * down, _walk * step * 9f, 0);
            Quaternion torso = Quaternion.Euler(
                1f + idle * breath * 0.7f + _walk * 12f + _mine * Mathf.Lerp(-8f, 38f, down) + _work * 22f - Mathf.Max(_carry[0], _carry[1]) * (1f - _mine) * 5f,
                -_walk * step * 11f + _mine * Mathf.Lerp(22f, -10f, down), 0);
            _torso.localPosition = hips + _hips.localRotation * new Vector3(0, 0.06f, 0);
            _torso.localRotation = torso;
            _head.localPosition = _torso.localPosition + torso * new Vector3(0, NeckHeight, 0);
            _head.localRotation = Quaternion.Slerp(torso, Quaternion.identity, 0.7f) * Quaternion.Euler(_mine * 14f + _work * 20f, idle * 24f * Mathf.Sin(s.Time * 0.37f) * Mathf.Sin(s.Time * 0.23f), 0);

            for (int side = 0; side < 2; side++) PoseLeg(side, heightAt);
            PosePickaxe(down, torso);
            for (int side = 0; side < 2; side++) PoseArm(side, s, breath);
            return hit;

            float Ease(float weight, bool on, float speed) => Mathf.MoveTowards(weight, on ? 1f : 0f, s.DeltaTime * speed);
        }

        private void PoseLeg(int side, Func<Vector3, float> heightAt)
        {
            float sign = side * 2 - 1, c = Cycle(side);
            const float reach = Stride * Stance / 2f;
            float forward, lift = 0f, pitch;
            if (c < Stance)
            {
                // On the ground the foot moves back exactly as fast as the body moves forward.
                float t = c / Stance;
                forward = reach - c * Stride;
                pitch = t < 0.2f ? Mathf.Lerp(-12f, 0f, t / 0.2f) : 0f;
            }
            else
            {
                float t = (c - Stance) / (1f - Stance);
                forward = Mathf.Lerp(-reach, reach, Mathf.SmoothStep(0f, 1f, t)) - 0.12f * Mathf.Sin(Mathf.PI * t) * (1f - t);
                lift = 0.34f * Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.75f));
                pitch = Mathf.Lerp(50f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 1.1f + 0.1f)), -12f, t * t);
            }

            var walking = new Vector3(0.11f * sign, lift, forward);
            var standing = new Vector3(0.15f * sign, 0, side == 0 ? 0.03f : -0.03f);
            var braced = new Vector3(0.21f * sign, 0, side == 0 ? 0.26f : -0.20f);
            Vector3 foot = Vector3.Lerp(Vector3.Lerp(standing, braced, Mathf.Max(_mine, _work * 0.7f)), walking, _walk);
            foot.y += Mathf.Clamp(heightAt(_root.TransformPoint(foot)) - _root.position.y, -0.3f, 0.3f);
            pitch *= _walk;
            float outwards = sign * Mathf.Lerp(12f, 3f, _walk);

            Vector3 hip = _hips.localPosition + _hips.localRotation * new Vector3(HipWidth * sign, -0.03f, 0);
            Vector3 ankle = foot + new Vector3(0, Ankle, 0);
            Solve(_legs[side], hip, ankle, new Vector3(0.12f * sign, 0.1f, 1f));
            _boots[side].localPosition = _legs[side].Lower.localPosition + _legs[side].Lower.localRotation * (Vector3.down * Shin);
            _boots[side].localRotation = Quaternion.Euler(pitch, outwards, 0);
        }

        private void PosePickaxe(float down, Quaternion torso)
        {
            // Hung across the life support, or swung from over the right shoulder to the ground in front.
            Vector3 onBack = _torso.localPosition + torso * BackPosition;
            Quaternion backTurn = torso * BackRotation;
            float angle = Mathf.Lerp(-38f, 99f, down);
            var grip = new Vector3(Mathf.Lerp(0.24f, 0.04f, down), Mathf.Lerp(1.52f, 0.86f, down) + 0.12f * Mathf.Sin(Mathf.PI * down), Mathf.Lerp(0.30f, 0.50f, down) + 0.14f * Mathf.Sin(Mathf.PI * down));
            Quaternion swing = Quaternion.Euler(angle, 0, 0) * Quaternion.Euler(0, 0, Mathf.Lerp(-20f, 0f, down));
            Vector3 inHands = grip + swing * new Vector3(0, 0.36f, 0);
            float t = Mathf.SmoothStep(0f, 1f, _mine);
            // On its way it passes the right shoulder, not the pilot's chest.
            Pickaxe.localPosition = Vector3.Lerp(onBack, inHands, t) + new Vector3(0.45f, 0.1f, 0) * Mathf.Sin(Mathf.PI * t);
            Pickaxe.localRotation = Quaternion.Slerp(backTurn, swing, t);
            _slide = Mathf.Lerp(0.02f, -0.14f, down);
        }

        private float _slide;

        private void PoseArm(int side, State s, float breath)
        {
            float sign = side * 2 - 1;
            Vector3 shoulder = _torso.localPosition + _torso.localRotation * new Vector3(ShoulderWidth * sign, ShoulderHeight, 0);

            // The arm swings against the leg on the same side.
            float swing = Mathf.Sin((_phase + side * 0.5f - Stance * 0.5f) * 2f * Mathf.PI);
            Vector3 hang = Body(new Vector3(0.43f * sign, 0.0f + breath * 0.006f, 0.07f));
            Vector3 jog = Body(new Vector3((0.37f - 0.06f * Mathf.Max(0, swing)) * sign, 0.20f + 0.10f * swing, 0.17f + 0.25f * swing));
            Vector3 hand = Vector3.Lerp(hang, jog, _walk);
            // Hands under whatever is being carried; see WorldView.Carry.
            hand = Vector3.Lerp(hand, new Vector3(0.35f * sign, 0.86f, 0.44f), _carry[side] * (1f - _mine) * (1f - _work));
            // Turning bolts and pushing things into place.
            float fiddle = s.Work * 7f + side * 2.1f;
            hand = Vector3.Lerp(hand, new Vector3((0.17f + 0.05f * Mathf.Cos(fiddle)) * sign, 0.92f + 0.07f * Mathf.Sin(fiddle), 0.50f + 0.05f * Mathf.Cos(fiddle * 0.7f)), _work);
            // The left hand holds the end of the handle, the right one slides along it.
            Vector3 onHandle = Pickaxe.localPosition + Pickaxe.localRotation * new Vector3(0, side == 0 ? -0.38f : _slide, 0);
            hand = Vector3.Lerp(hand, onHandle, Mathf.SmoothStep(0f, 1f, _mine));
            Solve(_arms[side], shoulder, hand, new Vector3(0.55f * sign, -0.7f, -0.55f));

            Vector3 Body(Vector3 p) => _torso.localPosition + _torso.localRotation * p;
        }

        /// <summary>Bends a limb so that it reaches from one point to another, with its joint pushed towards the pole.</summary>
        private static void Solve(Limb limb, Vector3 from, Vector3 to, Vector3 pole)
        {
            Vector3 way = to - from;
            float a = limb.UpperLength, b = limb.LowerLength;
            float distance = Mathf.Clamp(way.magnitude, Mathf.Abs(a - b) + 0.12f, a + b - 0.002f);
            way = way.sqrMagnitude < 1e-8f ? Vector3.down : way.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(pole, way).normalized;
            float along = (a * a - b * b + distance * distance) / (2f * distance);
            Vector3 joint = from + way * along + bend * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Vector3 end = from + way * distance;
            limb.Upper.localPosition = from;
            limb.Upper.localRotation = Aim(joint - from, bend);
            limb.Lower.localPosition = joint;
            limb.Lower.localRotation = Aim(end - joint, bend);
        }

        /// <summary>Limbs hang down from their joint; their front looks towards the side the joint is pushed to.</summary>
        private static Quaternion Aim(Vector3 down, Vector3 front) => Quaternion.LookRotation(Vector3.ProjectOnPlane(front, down), -down);
    }
}

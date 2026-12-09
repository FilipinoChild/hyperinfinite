using UnityEngine;

namespace HyperInfinite
{
    /// <summary>
    /// Shakes the player's view: an eruption underfoot, a boss going down, the ground giving way. Anything
    /// can call Add or AddAt; the first-person camera asks for this frame's offset with Sample and turns by it.
    ///
    /// Shakes add up, to a limit, and settle in well under a second. The offset changes 30 times a second and
    /// holds in between, like frames of animation, so it rattles the way the rest of the game moves.
    /// </summary>
    public static class ScreenShake
    {
        const float MaxDegrees = 2.2f;         // the most the view turns, at full shake
        const float SettlePerSecond = 1.7f;    // how fast the shake drains: full to nothing in about 0.6 s
        const float FramesPerSecond = 30f;

        static float shake, clock;
        static Vector2 offset;
        static Vector3 eye;
        static bool hasEye;

        /// <summary>Adds to the shake: 0.2 is a nudge, 0.5 a thump, 1 the most there is.</summary>
        public static void Add(float amount)
        {
            if (amount > 0f) shake = Mathf.Min(1f, shake + amount);
        }

        /// <summary>A shake from something at <paramref name="where"/>: full strength beside the player, fading to nothing <paramref name="range"/> meters away.</summary>
        public static void AddAt(Vector3 where, float amount, float range)
        {
            if (!hasEye || range <= 0f)
            {
                Add(amount);
                return;
            }
            float distance = Vector3.Distance(where, eye);
            if (distance < range) Add(amount * (1f - distance / range));
        }

        /// <summary>
        /// The camera calls this once a frame with where it is. Returns how far to turn the view this frame, in
        /// degrees: x up and down, y left and right.
        /// </summary>
        public static Vector2 Sample(Vector3 cameraPosition, float dt)
        {
            eye = cameraPosition;
            hasEye = true;
            if (shake <= 0f) return Vector2.zero;
            shake = Mathf.Max(0f, shake - SettlePerSecond * dt);
            clock += dt;
            if (clock >= 1f / FramesPerSecond)
            {
                clock = 0f;
                float power = shake * shake * MaxDegrees;   // squared, so a small shake stays small
                offset = new Vector2(Random.Range(-1f, 1f), Random.Range(-1f, 1f)) * power;
            }
            return shake > 0f ? offset : Vector2.zero;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            shake = clock = 0f;
            offset = Vector2.zero;
            hasEye = false;
        }
    }
}

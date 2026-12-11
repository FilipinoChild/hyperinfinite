using UnityEngine;

namespace HyperInfinite
{
    /// Sits in the level. If the player picked a boss on the level select (HIVE MOTHER or CORE WARDEN),
    /// it skips the waves and wakes that level's boss right away.
    public class LevelStart : MonoBehaviour
    {
        // "static" means this value belongs to the class, not to any one object,
        // so it survives loading a new scene. The title menu sets it; this reads it.
        public static bool StartAtBoss;

        [SerializeField] GameObject scuttlerSpawner;
        [Tooltip("The level's boss, switched off in the scene: the Hive Mother in level 1, the Core Warden in level 2.")]
        [SerializeField] GameObject hiveMother;

        void Awake()
        {
            if (!StartAtBoss) return;
            StartAtBoss = false;   // reset it so the next normal start isn't affected

            if (scuttlerSpawner) scuttlerSpawner.SetActive(false);   // no waves
            if (hiveMother) hiveMother.SetActive(true);              // boss appears now
        }
    }
}
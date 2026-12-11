using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace HyperInfinite
{
    /// <summary>
    /// Warrior reinforcements that appear only while Core Warden is active.
    /// Automatically attaches at scene load, including when the boss starts disabled.
    /// Does not modify the normal wave spawners or any existing scene/prefab.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoreWardenWarriorSupport : MonoBehaviour
    {
        const string PrefabResourcePath = "Enemies/CoreWardenWarrior";
        const float InitialDelay = 3f;
        const float ReinforcementInterval = 12f;
        const int InitialWarriors = 2;
        const int SubsequentWarriors = 1;
        const int MaxLivingWarriors = 3;

        readonly List<GameObject> living = new List<GameObject>(MaxLivingWarriors);
        CoreWardenAI warden;
        Health health;
        Transform player;
        GameObject warriorPrefab;
        float timer;
        bool firstSummon;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void RegisterForScenes()
        {
            // Works for both entering Hive Core from Level 1 and selecting Boss 2 directly.
            SceneManager.sceneLoaded -= AttachToScene;
            SceneManager.sceneLoaded += AttachToScene;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AttachToInitialScene()
        {
            AttachToScene(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        static void AttachToScene(Scene scene, LoadSceneMode mode)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            var wardens = Object.FindObjectsByType<CoreWardenAI>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (CoreWardenAI target in wardens)
            {
                if (!target || target.gameObject.scene != scene) continue;
                if (!target.GetComponent<CoreWardenWarriorSupport>())
                    target.gameObject.AddComponent<CoreWardenWarriorSupport>();
            }
        }

        void Awake()
        {
            warden = GetComponent<CoreWardenAI>();
            health = GetComponent<Health>();
            warriorPrefab = Resources.Load<GameObject>(PrefabResourcePath);
        }

        void OnEnable()
        {
            timer = InitialDelay;
            firstSummon = true;
            if (health) health.onDied.AddListener(ClearWarriors);
        }

        void OnDisable()
        {
            if (health) health.onDied.RemoveListener(ClearWarriors);
            ClearWarriors();
        }

        void Update()
        {
            if (!warden || !warden.isActiveAndEnabled || !health || health.IsDead) return;
            if (!warriorPrefab)
            {
                Debug.LogWarning("Core Warden Warrior prefab missing from Resources/Enemies/CoreWardenWarrior.", this);
                enabled = false;
                return;
            }
            timer -= Time.deltaTime;
            if (timer > 0f) return;

            living.RemoveAll(enemy => !enemy);
            int vacancies = MaxLivingWarriors - living.Count;
            if (vacancies <= 0)
            {
                timer = 2f; // Retry when a Warrior is defeated.
                return;
            }

            int requested = Mathf.Min(firstSummon ? InitialWarriors : SubsequentWarriors, vacancies);
            int spawned = 0;
            for (int i = 0; i < requested; ++i)
            {
                if (TrySpawnWarrior()) spawned++;
            }
            if (spawned > 0)
            {
                firstSummon = false;
                timer = ReinforcementInterval;
            }
            else timer = 3f; // NavMesh may not be ready or a safe spawn location may be unavailable.
        }

        bool TrySpawnWarrior()
        {
            if (!player)
            {
                PlayerControls controls = Object.FindAnyObjectByType<PlayerControls>();
                if (controls) player = controls.transform;
            }
            if (!player) return false;

            bool hasAnchor = NavMesh.SamplePosition(transform.position, out NavMeshHit anchor,
                5f, NavMesh.AllAreas);
            for (int attempt = 0; attempt < 24; ++attempt)
            {
                float angle = Random.value * Mathf.PI * 2f;
                float radius = Random.Range(5.5f, 9.5f);
                Vector3 desired = transform.position +
                    new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                if (!NavMesh.SamplePosition(desired, out NavMeshHit spot, 2.5f, NavMesh.AllAreas))
                    continue;
                if ((spot.position - player.position).sqrMagnitude < 4f * 4f) continue;
                PlayArea area = PlayArea.Current;
                if (area && !area.Contains(spot.position, -0.5f)) continue;
                if (hasAnchor && NavMesh.Raycast(anchor.position, spot.position,
                    out _, NavMesh.AllAreas)) continue;

                Vector3 facing = player.position - spot.position;
                facing.y = 0f;
                Quaternion rotation = facing.sqrMagnitude > 0.01f
                    ? Quaternion.LookRotation(facing.normalized) : Quaternion.identity;
                GameObject warrior = Instantiate(warriorPrefab, spot.position, rotation);
                living.Add(warrior);
                PixelFx.Burst(spot.position + Vector3.up * 0.2f,
                    Palette.Red, Palette.EggPink, 12, 5f, 0.4f, 0.15f);
                return true;
            }
            return false;
        }

        void ClearWarriors()
        {
            foreach (GameObject enemy in living)
                if (enemy) Destroy(enemy);
            living.Clear();
        }
    }
}

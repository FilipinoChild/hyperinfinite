using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace HyperInfinite
{
    /// <summary>
    /// Runs one level from its first moment to its last. Put one in each level's scene.
    ///
    /// The start: the level's name comes up as a card once play begins. With Drop In Height set, the player
    /// arrives falling in from above (the Hive Core is entered through the hole the last level left) and lands
    /// in a ring of dust. Coming from the level before, the screen fades up from black and the controls screen
    /// is skipped: you've seen it.
    ///
    /// The end: if the scene has a boss, the level is over when it falls; if it has none, when the last wave
    /// is cleared. Boss To Wake is the slot for a level's boss: drop the boss into the scene switched off, put
    /// it here, and it wakes once the waves are cleared. When a boss falls, what's left of the swarm falls
    /// apart with it.
    ///
    /// After the end, with a Next Scene: the ground breaks open where the boss fell (a HiveBreach), the HUD
    /// says to drop in, and walking into it fades to black and loads the next level. With no Next Scene, or
    /// one that isn't in the build, the victory screen comes up instead, with the time taken, the kills and
    /// the times you went down, and MAIN MENU and PLAY AGAIN.
    ///
    /// It makes its own canvas from UiKit's parts. The pause menu stays shut while a level is being left.
    /// </summary>
    /// <summary>Which theme a level plays through its waves.</summary>
    public enum LevelMusic { Arena, Hive }

    [DisallowMultipleComponent]
    public class LevelFlow : MonoBehaviour
    {
        [Header("This level")]
        [Tooltip("The small line of the name card.")]
        [SerializeField] string levelNumber = "LEVEL 1";
        [Tooltip("The big line of the name card. Capitals suit the pixel font.")]
        [SerializeField] string levelName = "THE SILK BARRENS";
        [Tooltip("The level's own color: its name card, its prompts and the way down.")]
        [SerializeField] Color accent = new Color(0.19f, 0.78f, 1f);
        [Tooltip("The player arrives falling in from this far above where they're placed, in meters. 0 starts them standing.")]
        [SerializeField, Min(0f)] float dropInHeight;
        [Tooltip("The theme that plays through this level's waves.")]
        [SerializeField] LevelMusic music = LevelMusic.Arena;

        [Header("How it ends")]
        [Tooltip("The slot for this level's boss. Put a boss here that sits in the scene switched off, and it wakes when the last wave is cleared; the level then ends when it falls. Leave empty if the scene wakes its boss another way, or has none.")]
        [SerializeField] GameObject bossToWake;
        [Tooltip("Seconds after the end before the way down opens or the victory screen comes up: time for a boss to finish dying.")]
        [SerializeField, Min(0f)] float endDelay = 3f;
        [Tooltip("The scene to go down into next. Leave empty on the last level: the victory screen comes up instead.")]
        [SerializeField] string nextScene = "";
        [Tooltip("What the HUD says once the way down is open.")]
        [SerializeField] string breachPrompt = "DROP INTO THE HIVE";

        [Header("Victory screen (the last level)")]
        [SerializeField] string victoryTitle = "LEVEL CLEARED";
        [SerializeField] string victoryNote = "THE SWARM IS BROKEN.";
        [Tooltip("The title screen's scene, for MAIN MENU.")]
        [SerializeField] string titleScene = "Title";

        /// <summary>The theme this level plays through its waves.</summary>
        public LevelMusic Music => music;

        /// <summary>True in the scene after walking into the way down: the next level fades up and skips its controls screen.</summary>
        public static bool Arriving;
        /// <summary>True while a level is being left or its victory screen is up. The pause menu stays shut.</summary>
        public static bool Leaving { get; private set; }

        const float CardTime = 3.4f;          // seconds the name card shows
        const float FadeTime = 0.7f;          // seconds a fade to or from black takes
        const int FadeSteps = 5;              // it darkens in this many steps, not smoothly
        static readonly Vector2 Middle = new Vector2(0.5f, 0.5f), TopMiddle = new Vector2(0.5f, 1f);
        static readonly Color VictoryTint = new Color(0.03f, 0.01f, 0.05f, 0.82f);

        PlayerControls controls;
        PlayerMotor motor;
        Health playerHealth;
        PlayerRespawn respawn;
        StartScreen startScreen;
        ScuttlerSpawner spawner;
        HiveBreach breach;

        // The canvas: name card, prompt, fade, victory screen
        Canvas canvas;
        GameObject card, prompt, victory;
        RectTransform cardBar;
        Text cardNumber, cardName, promptAction;
        Image fade;
        Button victoryFirst;
        int shownFade = -1, shownCard = -1;
        bool promptBright;

        // Where the level is
        bool hasBoss, bossSeen, bossWoken, bossIntroPlaying, ended, opened, dropping, landed;
        float beganAt = -1f, cardAt = -1f, endedAt, fadeFrom, fadeTo, fadeAt = -1f;
        Vector3 bossPosition;
        bool bossFell;
        int kills, downs;
        string loading;

        void Awake()
        {
            Leaving = false;
            Build();
        }

        void Start()
        {
            controls = FindAnyObjectByType<PlayerControls>();
            if (controls)
            {
                motor = controls.GetComponent<PlayerMotor>();
                playerHealth = controls.GetComponent<Health>();
                respawn = controls.GetComponent<PlayerRespawn>();
                startScreen = controls.GetComponent<StartScreen>();
            }
            spawner = FindAnyObjectByType<ScuttlerSpawner>();
            hasBoss = bossToWake || FindObjectsByType<Boss>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length > 0;
            if (respawn) respawn.onDown.AddListener(CountDown);
            Health.AnyDied += CountKill;

            // Falling in from above
            if (dropInHeight > 0f && motor)
            {
                motor.Teleport(motor.transform.position + Vector3.up * dropInHeight, motor.transform.eulerAngles.y);
                motor.onLand.AddListener(OnLand);
                dropping = true;
            }
            if (Arriving)
            {
                Arriving = false;
                SetFade(1f);
                FadeTo(0f);
                if (controls) controls.CaptureCursor();   // play carries on without a click
            }
        }

        void OnDestroy()
        {
            Health.AnyDied -= CountKill;
            if (respawn) respawn.onDown.RemoveListener(CountDown);
            if (motor) motor.onLand.RemoveListener(OnLand);
            if (Leaving && Time.timeScale == 0f) Time.timeScale = 1f;   // never leave the next scene frozen
            Leaving = false;
            if (canvas) Destroy(canvas.gameObject);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Arriving = false;
            Leaving = false;
        }

        void CountKill(Health died)
        {
            if (died && died != playerHealth) kills++;
        }

        void CountDown()
        {
            downs++;
        }

        /// <summary>The drop in ends: dust, a thump and a shake where the player comes down.</summary>
        void OnLand(float impactSpeed)
        {
            if (!dropping || landed) return;
            landed = true;
            Vector3 feet = motor.transform.position;
            PixelFx.Ring(feet, 3.2f, Color.Lerp(accent, Color.white, 0.4f), 26, 0.35f, 0.24f);
            PixelFx.Geyser(feet, Color.Lerp(accent, Color.black, 0.5f), Color.Lerp(accent, Color.black, 0.75f), 18, 6f, 0.6f, 0.22f, 0.8f);
            ScreenShake.Add(0.55f);
            Sfx.Play(Sound.DropLand);
        }

        void Update()
        {
            float now = Time.unscaledTime;
            TickFade(now);
            // The cutscene itself uses unscaled time; keep gameplay and wave/boss flow suspended.
            if (bossIntroPlaying) return;
            if (!string.IsNullOrEmpty(loading))
            {
                if (fadeAt < 0f) Load();   // black now: go
                return;
            }

            // Play begins when the controls screen is clicked away, or at once if there isn't one
            if (beganAt < 0f && !(startScreen && startScreen.IsShowing))
            {
                beganAt = Time.time;
                cardAt = now + 0.4f;
            }
            TickCard(now);
            if (ended) TickEnd();
            else Watch();
            if (prompt.activeSelf)
            {
                bool bright = Mathf.Repeat(now * 1.6f, 1f) < 0.6f;   // the prompt blinks
                if (bright != promptBright)
                {
                    promptBright = bright;
                    promptAction.color = bright ? accent : Palette.White;
                }
            }
            if (victory.activeSelf && victoryFirst)
            {
                var events = UnityEngine.EventSystems.EventSystem.current;
                if (events && !events.currentSelectedGameObject) UiKit.Select(victoryFirst);   // so Enter and the gamepad always work
            }
        }

        /// <summary>Watches for the level's end: its boss falling, or with no boss, its last wave cleared.</summary>
        void Watch()
        {
            bool wavesDone = spawner && spawner.AllCleared;
            if (bossToWake && wavesDone && !bossWoken)
            {
                bossWoken = true;
                // Both arenas play their existing three-panel boss introduction on wave clear.
                // Do not move the player or activate the boss until START is pressed.
                bool coreWarden = SceneManager.GetActiveScene().name == "Hive_Core";
                bossIntroPlaying = IntroCutscene.TryPlayInArena(coreWarden, FinishBossIntroduction);
                if (bossIntroPlaying) return;
                WakeBoss();   // missing cutscene assets: preserve the original boss fight
            }
            Boss boss = Boss.Current;
            if (boss)
            {
                bossSeen = true;
                bossPosition = boss.transform.position;
                if (boss.Health && boss.Health.IsDead) End(true);
            }
            else if (bossSeen) End(true);
            else if (!hasBoss && wavesDone) End(false);
        }

        void FinishBossIntroduction()
        {
            bossIntroPlaying = false;
            WakeBoss();
        }

        void WakeBoss()
        {
            if (bossToWake && !bossToWake.activeSelf) bossToWake.SetActive(true);
        }

        void End(bool afterBoss)
        {
            if (ended) return;
            ended = true;
            endedAt = Time.time;
            bossFell = afterBoss;
            // The swarm falls apart with its boss
            if (afterBoss) EnemyDeath.ClearField(this, bossPosition, 1.2f);
        }

        void TickEnd()
        {
            if (opened || Time.time - endedAt < endDelay) return;
            if (playerHealth && playerHealth.IsDead) return;   // wait until they're back up
            opened = true;
            if (!string.IsNullOrEmpty(nextScene) && Application.CanStreamedLevelBeLoaded(nextScene)) OpenBreach();
            else ShowVictory();
        }

        // ---- The way down ----------------------------------------------------------------------

        void OpenBreach()
        {
            breach = HiveBreach.Open(BreachPoint(), accent);
            breach.onEntered.AddListener(Descend);
            promptAction.text = breachPrompt;
            prompt.SetActive(true);
        }

        /// <summary>
        /// Where the ground breaks open: where the boss fell, on walkable ground and clear of the walls. With no
        /// boss, the middle of the play area.
        /// </summary>
        Vector3 BreachPoint()
        {
            PlayArea area = PlayArea.Current;
            Vector3 middle = area ? area.transform.position : Vector3.zero;
            Vector3 point = bossFell ? bossPosition : middle;
            // Pull it in from the walls a step at a time until there's room for the hole
            for (int i = 0; i < 8 && area && !area.Contains(point, -6f); i++) point = Vector3.Lerp(point, middle, 0.25f);
            if (NavMesh.SamplePosition(point, out NavMeshHit hit, 6f, NavMesh.AllAreas)) point = hit.position;
            return point;
        }

        /// <summary>The player has walked into the way down: fade to black, then load the next level.</summary>
        void Descend()
        {
            if (!string.IsNullOrEmpty(loading)) return;
            Leaving = true;
            if (playerHealth) playerHealth.Protect(30f);   // nothing can end the run during the fade
            prompt.SetActive(false);
            Sfx.Play(Sound.Descend);
            ScreenShake.Add(0.4f);
            loading = nextScene;
            FadeTo(1f);
        }

        void Load()
        {
            Arriving = true;
            StartScreen.SkipNext = true;
            Time.timeScale = 1f;
            if (SceneManager.GetActiveScene().name == "Aucturn_Arena" && loading == "Hive_Core" &&
                IntroCutscene.TryPlay(loading, hiveIntro: true, afterHiveMother: true, pauseGameplay: true))
            {
                // Cover the existing fade with the cutscene canvas until the player presses START.
                loading = null;
                return;
            }
            SceneManager.LoadScene(loading);
        }

        // ---- The victory screen -----------------------------------------------------------------

        void ShowVictory()
        {
            Leaving = true;
            GameAudio.Victory();
            UiKit.EnsureEventSystem();
            int seconds = Mathf.Max(0, Mathf.RoundToInt(endedAt - Mathf.Max(0f, beganAt)));
            Text stats = victory.transform.Find("Stats").GetComponent<Text>();
            stats.text = "TIME " + (seconds / 60) + ":" + (seconds % 60).ToString("00") + "     KILLS " + kills + "     TIMES DOWN " + downs;
            victory.SetActive(true);
            Time.timeScale = 0f;
            if (controls) controls.Block(this);   // no walking or shooting, and the cursor is free for the buttons
            UiKit.Select(victoryFirst);
        }

        void GoToMainMenu()
        {
            Time.timeScale = 1f;
            if (Application.CanStreamedLevelBeLoaded(titleScene)) SceneManager.LoadScene(titleScene);
            else PlayAgain();
        }

        void PlayAgain()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        // ---- The name card ----------------------------------------------------------------------

        /// <summary>The card comes in as a bar that wipes across, then the words; it blinks twice and goes.</summary>
        void TickCard(float now)
        {
            int stage = 0;   // 0 hidden, 1 the bar growing, 2 everything, 3 blinked off
            float bar = 1f;
            if (cardAt >= 0f && now >= cardAt)
            {
                float t = now - cardAt;
                if (t < 0.3f) { stage = 1; bar = Mathf.Ceil(t / 0.3f * 4f) / 4f; }
                else if (t < CardTime - 0.4f) stage = 2;
                else if (t < CardTime) stage = Mathf.Repeat(t * 10f, 1f) < 0.5f ? 2 : 3;
                else cardAt = -1f;
            }
            int shown = stage * 10 + Mathf.RoundToInt(bar * 4f);
            if (shown == shownCard) return;
            shownCard = shown;
            card.SetActive(stage == 1 || stage == 2);
            cardNumber.enabled = cardName.enabled = stage == 2;
            cardBar.localScale = new Vector3(bar, 1f, 1f);
        }

        // ---- Fading to and from black -----------------------------------------------------------

        void FadeTo(float target)
        {
            fadeFrom = shownFade < 0 ? 0f : shownFade / (float)FadeSteps;
            fadeTo = target;
            fadeAt = Time.unscaledTime;
        }

        void TickFade(float now)
        {
            if (fadeAt < 0f) return;
            float t = Mathf.Clamp01((now - fadeAt) / FadeTime);
            SetFade(Mathf.Lerp(fadeFrom, fadeTo, t));
            if (t >= 1f) fadeAt = -1f;
        }

        void SetFade(float amount)
        {
            int step = Mathf.RoundToInt(Mathf.Clamp01(amount) * FadeSteps);
            if (step == shownFade) return;
            shownFade = step;
            fade.color = new Color(0f, 0f, 0f, step / (float)FadeSteps);
            fade.enabled = step > 0;
        }

        // ---- Building the canvas ----------------------------------------------------------------

        void Build()
        {
            canvas = UiKit.NewCanvas("Level Flow (screen)", transform, 15);   // over the HUD, under the pause menu
            RectTransform root = UiKit.Cover("Root", canvas.transform);

            // The name card, a third of the way down
            RectTransform cardRect = UiKit.Area("Name Card", root, Middle, Middle, new Vector2(0f, 210f), new Vector2(1200f, 150f));
            card = cardRect.gameObject;
            cardNumber = UiKit.Label("Number", cardRect, Middle, Middle, new Vector2(0f, 54f), new Vector2(1200f, 36f), levelNumber, 24, TextAnchor.MiddleCenter, accent);
            cardName = UiKit.Label("Name", cardRect, Middle, Middle, new Vector2(0f, -3f), new Vector2(1200f, 84f), levelName, 64, TextAnchor.MiddleCenter, Palette.White);
            Image bar = UiKit.Box("Bar", cardRect, Middle, Middle, new Vector2(0f, -60f), new Vector2(660f, 2f * UiKit.Pixel), accent);
            cardBar = bar.rectTransform;
            card.SetActive(false);

            // The prompt once the way down is open, under the boss bar's place
            RectTransform promptRect = UiKit.Area("Way Down Prompt", root, TopMiddle, TopMiddle, new Vector2(0f, -138f), new Vector2(900f, 84f));
            prompt = promptRect.gameObject;
            UiKit.Label("Title", promptRect, Middle, Middle, new Vector2(0f, 21f), new Vector2(900f, 42f), "THE GROUND HAS GIVEN WAY", 32, TextAnchor.MiddleCenter, Palette.White);
            promptAction = UiKit.Label("Action", promptRect, Middle, Middle, new Vector2(0f, -21f), new Vector2(900f, 36f), breachPrompt, 24, TextAnchor.MiddleCenter, accent);
            prompt.SetActive(false);

            // The victory screen
            RectTransform cover = UiKit.Cover("Victory Screen", root);
            victory = cover.gameObject;
            var tint = victory.AddComponent<Image>();
            tint.color = VictoryTint;
            tint.raycastTarget = true;   // so clicks beside the buttons don't reach anything else
            UiKit.Label("Title", cover, Middle, Middle, new Vector2(0f, 174f), new Vector2(1500f, 96f), victoryTitle, 64, TextAnchor.MiddleCenter, accent);
            UiKit.Label("Note", cover, Middle, Middle, new Vector2(0f, 102f), new Vector2(1500f, 36f), victoryNote, 24, TextAnchor.MiddleCenter, Palette.White);
            UiKit.Label("Stats", cover, Middle, Middle, new Vector2(0f, 42f), new Vector2(1500f, 36f), "", 24, TextAnchor.MiddleCenter, Palette.Dim);
            var size = new Vector2(360f, 72f);
            victoryFirst = UiKit.NewButton("Main Menu", cover, new Vector2(0f, -54f), size, "MAIN MENU", accent, GoToMainMenu);
            UiKit.NewButton("Play Again", cover, new Vector2(0f, -144f), size, "PLAY AGAIN", accent, PlayAgain);
            victory.SetActive(false);

            // The fade, over everything else here
            RectTransform fadeRect = UiKit.Cover("Fade", root);
            fade = fadeRect.gameObject.AddComponent<Image>();
            fade.color = Color.clear;
            fade.raycastTarget = false;
            fade.enabled = false;
        }
    }
}

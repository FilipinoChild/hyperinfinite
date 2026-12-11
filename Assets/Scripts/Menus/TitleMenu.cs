using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace HyperInfinite
{
    /// Runs the title screen: shows the main menu, the level select or the options,
    /// and loads the level when the player picks how to start.
    ///
    /// The menus have one select bar, the cyan frame, and it is always on exactly one
    /// button. Pointing at a button with the mouse moves it there, and so do the arrow
    /// keys or a gamepad; Enter or a click presses the button it's on. Each button swaps
    /// between its plain and its framed picture (Textures/UI) as the bar comes and goes.
    ///
    /// The level select is a wide framed panel in the middle of the screen, over a dimmed title picture: four picture
    /// tiles in a row, in the order you'd play them (LEVEL 1, its boss the HIVE MOTHER, LEVEL 2, its boss the CORE
    /// WARDEN), with arrows between them, a line under them describing the one that's selected, and BACK. It's
    /// built here in code; the pictures are set on this component (Level Select Pictures). The old buttons in the
    /// Level Select object are switched off.
    ///
    /// OPTIONS opens a panel with the same five sliders the pause menu has: MUSIC, SOUND,
    /// SENSITIVITY, MAX FPS and GUN COLOR (see OptionsSliders), and BACK. It's built here in code from UiKit's parts,
    /// over the menu's corner of the picture. Esc, or B on a gamepad, also goes back.
    public class TitleMenu : MonoBehaviour
    {
        [Tooltip("The exact name of the level's scene file.")]
        [SerializeField] string levelScene = "Aucturn_Arena";
        [Tooltip("The exact name of the second level's scene file. HIVE CORE on the level select starts there.")]
        [SerializeField] string hiveScene = "Hive_Core";
        [Tooltip("The PLAY and QUIT buttons.")]
        [SerializeField] GameObject mainMenu;
        [Tooltip("The level select panel.")]
        [SerializeField] GameObject levelSelect;

        [Header("Level Select Pictures")]
        [SerializeField] Sprite level1Picture;
        [SerializeField] Sprite hiveMotherPicture;
        [SerializeField] Sprite level2Picture;
        [SerializeField] Sprite coreWardenPicture;

        GameObject lastSelected;   // the button the select bar was last on
        GameObject options;        // the options panel, made in Awake
        RectTransform tiles;       // the level select's panel, made in Awake
        Text tileInfo;             // the line describing the selected tile
        readonly System.Collections.Generic.Dictionary<GameObject, string> tileText = new System.Collections.Generic.Dictionary<GameObject, string>();
        GameObject describedTile;
        OptionsSliders sliders;

        // The picture has PLAY and QUIT painted into it, so the options panel is solid: nothing shows through.
        static readonly Color OptionsPlate = new Color(0.055f, 0.031f, 0.067f, 1f);
        static readonly Color OptionsEdge = new Color(0.36f, 0.33f, 0.4f);
        const float OptionsTop = 0.515f;      // where the panel's top sits, as a share of the screen's height: just over PLAY
        const float OptionsHeight = 616f;
        const float TileSide = 216f;
        static readonly Vector2 TilesSize = new Vector2(1240f, 620f);

        void Awake()
        {
            // MenuButton makes pointing at a button select it, so the mouse and the keys share one bar
            AddMenuButtons(mainMenu);
            AddMenuButtons(levelSelect);
            BuildOptions();
            BuildLevelSelect();
            BuildTitleFooter();
        }

        // Small credits in the corners of the main title menu only.
        // Main Menu is hidden for options, level selection and cutscenes, so these
        // labels never cover other screens or intercept input.
        void BuildTitleFooter()
        {
            Vector2 bottomLeft = new Vector2(0f, 0f);
            Vector2 bottomRight = new Vector2(1f, 0f);
            // Larger native-size Silkscreen text, brighter for the orange background.
            // Keep the labels anchored to opposite corners of the main menu only.
            Color footerColor = new Color(0.96f, 0.95f, 0.94f, 1f);

            UiKit.Label("Version", mainMenu.transform, bottomLeft, bottomLeft,
                        new Vector2(40f, 30f), new Vector2(200f, 48f),
                        "v 1.0", 30, TextAnchor.MiddleLeft, footerColor);

            UiKit.Label("Creator Credits", mainMenu.transform, bottomRight, bottomRight,
                        new Vector2(-40f, 30f), new Vector2(1140f, 48f),
                        "created by John Michael Libed, Branden Hough, & Diego Garcia",
                        26, TextAnchor.MiddleRight, footerColor);
        }

        void Start()
        {
            // The level locks the mouse for aiming, so free it for the menu
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            ShowMainMenu();
        }

        void Update()
        {
            // Clicking empty space takes the select bar off every button. Put it back where it was.
            if ((options.activeSelf || levelSelect.activeSelf) && BackPressed()) ShowMainMenu();

            EventSystem events = EventSystem.current;
            if (!events) return;
            GameObject selected = events.currentSelectedGameObject;
            if (levelSelect.activeSelf && selected != describedTile)
            {
                // The line under the tiles describes whichever one is selected
                describedTile = selected;
                tileInfo.text = selected && tileText.TryGetValue(selected, out string about) ? about : "";
            }
            if (selected && selected.activeInHierarchy) lastSelected = selected;
            else if (lastSelected && lastSelected.activeInHierarchy) events.SetSelectedGameObject(lastSelected);
        }

        public void ShowMainMenu()
        {
            mainMenu.SetActive(true);
            levelSelect.SetActive(false);
            options.SetActive(false);
            SelectFirst(mainMenu);      // the bar starts on PLAY
        }

        /// The OPTIONS button calls this.
        public void OpenOptions()
        {
            mainMenu.SetActive(false);
            levelSelect.SetActive(false);
            // On a wide, short screen the panel would run off the bottom: lift it just enough to fit.
            var panel = (RectTransform)options.transform;
            float room = ((RectTransform)panel.parent).rect.height * OptionsTop - panel.rect.height - 16f;
            panel.anchoredPosition = new Vector2(0f, room < 0f ? -room : 0f);
            options.SetActive(true);
            UiKit.Select(sliders.First);   // the bar starts on MUSIC
            lastSelected = sliders.First.gameObject;
        }

        /// Esc on the keyboard, or B on a gamepad.
        static bool BackPressed()
        {
            Keyboard keyboard = Keyboard.current;
            Gamepad gamepad = Gamepad.current;
            return (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                   || (gamepad != null && gamepad.buttonEast.wasPressedThisFrame);
        }

        /// Makes the options panel: a solid plate where the menu's buttons sit, wide enough to cover the
        /// PLAY and QUIT painted into the picture, with the four sliders and BACK. Its top is pinned
        /// just above the PLAY button's place, so it lines up with the picture at any screen shape.
        void BuildOptions()
        {
            var middle = new Vector2(0.5f, 0.5f);
            var size = new Vector2(504f, 72f);

            RectTransform panel = UiKit.Area("Options", mainMenu.transform.parent, middle, middle, Vector2.zero, Vector2.zero);
            panel.anchorMin = new Vector2(0.11f, OptionsTop);
            panel.anchorMax = new Vector2(0.41f, OptionsTop);
            panel.pivot = new Vector2(0.5f, 1f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(0f, OptionsHeight);
            options = panel.gameObject;
            var plate = options.AddComponent<Image>();
            plate.color = OptionsPlate;
            plate.raycastTarget = true;
            UiKit.Border(panel, OptionsEdge);

            Text title = UiKit.Label("Title", panel, middle, middle, new Vector2(0f, 262f), new Vector2(480f, 48f), "OPTIONS", 32, TextAnchor.MiddleCenter, Palette.Cyan);
            sliders = OptionsSliders.Build(panel, new Vector2(0f, 184f), size, 86f, Palette.Cyan);
            // Extend the menu when extra sliders (such as AMBIENCE) exist, keeping BACK below GUN COLOR.
            int extraRows = Mathf.Max(0, sliders.GetComponentsInChildren<Slider>(true).Length - 5);
            float extraHeight = extraRows * 86f;
            float offset = extraHeight * 0.5f;
            panel.sizeDelta = new Vector2(0f, OptionsHeight + extraHeight);
            title.rectTransform.anchoredPosition += Vector2.up * offset;
            ((RectTransform)sliders.transform).anchoredPosition = Vector2.up * offset;
            UiKit.NewButton("Back", panel, new Vector2(0f, -246f - offset), size, "BACK", Palette.Cyan, ShowMainMenu);
            options.SetActive(false);
        }

        public void OpenLevelSelect()
        {
            mainMenu.SetActive(false);
            options.SetActive(false);
            describedTile = null;
            levelSelect.SetActive(true);
            SelectFirst(levelSelect);   // the bar starts on LEVEL 1
        }

        /// <summary>
        /// Makes the level select: the title picture dimmed behind a wide panel in the middle of the screen. The panel
        /// has a double frame with cyan corner brackets, faint scanlines, a header strip with LEVEL SELECT between two
        /// rules, the four tiles in a row with arrows between them, the line describing the selected tile, BACK, and
        /// key hints. Each tile's frame lights up in its own color: cyan and red for level 1 and its boss, green and
        /// pink for level 2 and its boss.
        /// </summary>
        void BuildLevelSelect()
        {
            // The old picture buttons step aside for the tiles
            foreach (Transform child in levelSelect.transform) child.gameObject.SetActive(false);

            var middle = new Vector2(0.5f, 0.5f);
            var top = new Vector2(0.5f, 1f);
            var level2Green = new Color(0.36f, 0.9f, 0.46f);
            float px = UiKit.Pixel;

            // The title picture, dimmed, so the panel stands out and nothing painted on it shows through
            RectTransform dim = UiKit.Cover("Dim", levelSelect.transform);
            var shade = dim.gameObject.AddComponent<Image>();
            shade.color = new Color(0.02f, 0.01f, 0.03f, 0.72f);
            shade.raycastTarget = true;

            tiles = UiKit.Area("Level Tiles", levelSelect.transform, middle, middle, Vector2.zero, TilesSize);
            var plate = tiles.gameObject.AddComponent<Image>();
            plate.color = OptionsPlate;
            plate.raycastTarget = true;

            // Faint scanlines across the plate, like an old screen
            for (float y = TilesSize.y * 0.5f - 6f; y > -TilesSize.y * 0.5f; y -= 4f * px)
                UiKit.Box("Scanline", tiles, middle, middle, new Vector2(0f, y), new Vector2(TilesSize.x, px), new Color(1f, 1f, 1f, 0.025f));

            // The header strip, with a cyan rule under it
            UiKit.Box("Header", tiles, top, top, Vector2.zero, new Vector2(TilesSize.x, 96f), new Color(0.1f, 0.055f, 0.13f));
            UiKit.Box("Header Rule", tiles, top, top, new Vector2(0f, -96f), new Vector2(TilesSize.x, px), Palette.Cyan * 0.55f);
            UiKit.Label("Title", tiles, top, top, new Vector2(0f, -16f), new Vector2(600f, 48f), "LEVEL SELECT", 40, TextAnchor.MiddleCenter, Palette.Cyan);
            UiKit.Label("Subtitle", tiles, top, top, new Vector2(0f, -62f), new Vector2(600f, 24f), "CHOOSE WHERE TO DROP IN", 16, TextAnchor.MiddleCenter, Palette.Dim);
            for (int side = -1; side <= 1; side += 2)
            {
                // Rules either side of the title, each ending in a little square
                UiKit.Box("Title Rule", tiles, top, top, new Vector2(side * 380f, -40f), new Vector2(300f, px), Palette.Cyan * 0.6f);
                UiKit.Box("Title Stud", tiles, top, top, new Vector2(side * 222f, -39f), new Vector2(3f * px, 3f * px), Palette.Cyan);
            }

            // A double frame, with brackets on the corners
            UiKit.Border(tiles, OptionsEdge);
            RectTransform inner = UiKit.Cover("Inner Frame", tiles);
            inner.offsetMin = new Vector2(3f * px, 3f * px);
            inner.offsetMax = new Vector2(-3f * px, -3f * px);
            UiKit.Border(inner, new Color(0.36f, 0.33f, 0.4f, 0.45f));
            for (int corner = 0; corner < 4; corner++)
            {
                var at = new Vector2(corner % 2, corner / 2);
                UiKit.Box("Bracket", tiles, at, at, Vector2.zero, new Vector2(14f * px, 2f * px), Palette.Cyan);
                UiKit.Box("Bracket", tiles, at, at, Vector2.zero, new Vector2(2f * px, 14f * px), Palette.Cyan);
            }

            // The four tiles in a row, in the order they're played, with arrows between them
            float step = TileSide + 84f;
            float tileY = 16f;
            Button first = UiKit.NewTile("Level 1", tiles, new Vector2(-1.5f * step, tileY), TileSide, "LEVEL 1", level1Picture, Palette.Cyan, StartFromBeginning, "THE SILK BARRENS");
            Button second = UiKit.NewTile("Hive Mother", tiles, new Vector2(-0.5f * step, tileY), TileSide, "HIVE MOTHER", hiveMotherPicture, Palette.Red, StartAtBoss, "LEVEL 1 BOSS");
            Button third = UiKit.NewTile("Level 2", tiles, new Vector2(0.5f * step, tileY), TileSide, "LEVEL 2", level2Picture, level2Green, StartHiveCore, "THE HIVE CORE");
            Button fourth = UiKit.NewTile("Core Warden", tiles, new Vector2(1.5f * step, tileY), TileSide, "CORE WARDEN", coreWardenPicture, Palette.EggPink, StartCoreWarden, "LEVEL 2 BOSS");
            for (int i = -1; i <= 1; i++)
                UiKit.Picture("Arrow", tiles, middle, middle, new Vector2(i * step, tileY + 24f), new Vector2(5f, 7f) * px, PixelArt.Chevron, Palette.Dim);
            tileText[first.gameObject] = "THE STORY BEGINS. SURVIVE THE SWARM, THEN FACE THE HIVE MOTHER.";
            tileText[second.gameObject] = "SKIP THE WAVES. STRAIGHT TO THE HIVE MOTHER.";
            tileText[third.gameObject] = "DESCEND INTO THE HIVE. SURVIVE THE CAVERN, THEN FACE ITS GUARDIAN.";
            tileText[fourth.gameObject] = "SKIP THE WAVES. STRAIGHT TO THE CORE WARDEN.";

            // What the selected tile is, then BACK, with the keys either side
            tileInfo = UiKit.Label("Info", tiles, middle, middle, new Vector2(0f, -176f), new Vector2(TilesSize.x - 80f, 28f), "", 18, TextAnchor.MiddleCenter, Palette.White);
            Button back = UiKit.NewButton("Back", tiles, new Vector2(0f, -248f), new Vector2(360f, 56f), "BACK", Palette.Cyan, ShowMainMenu);
            UiKit.Label("Hint", tiles, middle, middle, new Vector2(-440f, -248f), new Vector2(300f, 24f), "ESC  BACK", 14, TextAnchor.MiddleLeft, Palette.Dim);
            UiKit.Label("Hint", tiles, middle, middle, new Vector2(440f, -248f), new Vector2(300f, 24f), "ENTER  START", 14, TextAnchor.MiddleRight, Palette.Dim);

            // Left and right move along the row; down from any tile goes to BACK, and up from BACK to the last tile used
            Button[] row = { first, second, third, fourth };
            for (int i = 0; i < row.Length; i++)
            {
                var nav = new Navigation { mode = Navigation.Mode.Explicit };
                nav.selectOnLeft = i > 0 ? row[i - 1] : null;
                nav.selectOnRight = i < row.Length - 1 ? row[i + 1] : null;
                nav.selectOnDown = back;
                row[i].navigation = nav;
            }
            back.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = first };
        }

        /// Puts the select bar on the first button in a panel.
        void SelectFirst(GameObject panel)
        {
            Selectable first = panel.GetComponentInChildren<Selectable>();
            if (!first || !EventSystem.current) return;
            EventSystem.current.SetSelectedGameObject(first.gameObject);
            lastSelected = first.gameObject;
        }

        static void AddMenuButtons(GameObject panel)
        {
            foreach (Button button in panel.GetComponentsInChildren<Button>(true))
                if (!button.GetComponent<MenuButton>()) button.gameObject.AddComponent<MenuButton>();
        }

        public void StartFromBeginning()
        {
            LevelStart.StartAtBoss = false;
            // The story plays over the title scene; the arena only loads after the last panel.
            if (IntroCutscene.TryPlay(levelScene))
            {
                mainMenu.SetActive(false);
                levelSelect.SetActive(false);
                lastSelected = null;
            }
            else SceneManager.LoadScene(levelScene);
        }

        public void StartAtBoss()
        {
            LevelStart.StartAtBoss = true;
            if (IntroCutscene.TryPlay(levelScene, true))
            {
                mainMenu.SetActive(false);
                levelSelect.SetActive(false);
                lastSelected = null;
            }
            else SceneManager.LoadScene(levelScene);
        }

        /// Starts at the second level, the Hive Core. No story plays: that belongs to the first.
        public void StartHiveCore()
        {
            LevelStart.StartAtBoss = false;
            if (IntroCutscene.TryPlay(hiveScene, hiveIntro: true))
            {
                mainMenu.SetActive(false);
                levelSelect.SetActive(false);
                lastSelected = null;
            }
            else SceneManager.LoadScene(hiveScene);
        }

        /// Starts at the second level's boss, the Core Warden: no waves.
        public void StartCoreWarden()
        {
            LevelStart.StartAtBoss = true;
            if (IntroCutscene.TryPlay(hiveScene, coreIntro: true))
            {
                mainMenu.SetActive(false);
                levelSelect.SetActive(false);
                lastSelected = null;
            }
            else SceneManager.LoadScene(hiveScene);
        }

        public void Quit()
        {
            Application.Quit();   // closes the built game
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;   // stops Play mode in the editor
#endif
        }
    }
}
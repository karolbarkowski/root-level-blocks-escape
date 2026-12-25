using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Serialization;
using BlocksEscape.Levels;

namespace BlocksEscape
{
    // Runs the game in one scene: the main menu, the settings page and the levels share the meadow and its scenery.
    // In the menu the board is cleared, the title sign stands at the top and the menu planks lie where the board was; starting a level hides them, builds the
    // level from the catalog and shows the level sign and back button. Each page is a GameObject whose children are the
    // planks, top to bottom. A solved level is marked in Progress and celebrated (Celebration) as the last block leaves;
    // then the next level follows (the menu after the last one).
    //
    // Every switch is animated: what goes away pops out (PopTransition; the blocks shrink into the board with
    // BlockAppear), then what comes pops in, one after another. Buttons are ignored until a switch has finished.
    //
    // Continue goes where Progress.ContinueLevel says; before the first level is ever started it reads START (and
    // starts level 1). Pick Level opens the farm map (LevelMap): regions, a region's fields, a field's levels, with the
    // back button and My Level below. Back zooms out one step at a time. The lower scenery makes way for the map.
    //
    // Only the first levels are free until the unlock is bought (Entitlements, LevelMap.FreeLevels). While locked, Continue
    // and the next level stay among them, and the unlock screen (the sign over a message plank, Buy and Not now) opens from
    // a locked region or field, a locked level, or once every free level is solved. It is built in Awake from copies of the main
    // menu's planks. When the unlock arrives there, the game goes on to where the player was heading.
    [DisallowMultipleComponent]
    public sealed class GameFlow : MonoBehaviour
    {
        enum Screen { Menu, Settings, Map, Level, Unlock }

        [SerializeField] LevelCatalog catalog;
        [SerializeField] Board board;
        [SerializeField] BoardCamera boardCamera;
        [SerializeField] BlockDragger dragger;
        [SerializeField] LevelSign levelSign;
        [SerializeField] WorldButton backButton;

        [Header("Main menu")]
        [Tooltip("The game's title sign at the top of the main menu.")]
        [SerializeField] ScreenAnchor title;
        [SerializeField] GameObject mainPage;
        [SerializeField] WorldButton continueButton;
        [SerializeField, FormerlySerializedAs("playButton")] WorldButton pickLevelButton;
        [SerializeField] WorldButton settingsButton;

        [Header("Level picker")]
        [SerializeField] LevelMap map;
        [Tooltip("Where the back button stands while the map shows.")]
        [SerializeField] Vector2 mapBackPlace = new Vector2(0.13f, 0.045f);
        [Tooltip("Scenery standing lower than this on screen makes way for the map.")]
        [SerializeField, Range(0f, 1f)] float mapSceneryBelow = 0.86f;

        [Header("Settings")]
        [SerializeField] GameObject settingsPage;
        [SerializeField] WorldButton musicButton;
        [SerializeField] WorldButton soundButton;

        [Header("Transitions")]
        [SerializeField, Min(0.01f)] float popInTime = 0.3f;
        [SerializeField, Min(0.01f)] float popOutTime = 0.16f;
        [Tooltip("Seconds between one plank or button starting to pop and the next.")]
        [SerializeField, Min(0f)] float popStagger = 0.05f;
        [Tooltip("Longest the stagger may spread one pop over, in seconds: long lists (the scenery) stagger faster.")]
        [SerializeField, Min(0f)] float maxStaggerSpread = 0.35f;
        [SerializeField, Min(0.01f)] float blockPopTime = 0.25f;
        [Tooltip("Seconds the blocks' pop-in takes to sweep from the top left corner of the board to the bottom right.")]
        [SerializeField, Min(0f)] float blockSweep = 0.35f;
        [Tooltip("Seconds the pen floor takes to grow out of the meadow; the fence starts rising halfway through.")]
        [SerializeField, Min(0.01f)] float floorGrowTime = 0.35f;
        [SerializeField, Min(0.01f)] float fencePopTime = 0.25f;
        [Tooltip("Seconds the fence's pop-in takes to sweep from the top left corner of the board to the bottom right.")]
        [SerializeField, Min(0f)] float fenceSweep = 0.3f;

        [Header("Level solved")]
        [SerializeField] Celebration celebration;
        [Tooltip("Seconds from solving a level to the celebration, so the last block slides out through its gate first.")]
        [SerializeField, Min(0f)] float celebrationDelay = 0.4f;
        [Tooltip("Seconds from solving a level to the next one, so the celebration plays out.")]
        [SerializeField, Min(0f)] float nextLevelDelay = 2.4f;

        [Header("Unlock")]
        [Tooltip("Seconds the unlock screen shows UNLOCKED! before going on.")]
        [SerializeField, Min(0f)] float unlockedDelay = 0.8f;

        Screen _screen;
        int _level = -1; // catalog index of the level being played
        bool _busy;      // a switch is animating
        ScreenAnchor _sign, _back;
        Vector2 _backPlace;
        readonly List<ScreenAnchor> _movedScenery = new(); // out of the map's way
        readonly Dictionary<GameObject, List<Vector2>> _slots = new(); // per page: the planks' places as laid out in the scene
        GameObject _unlockPage;
        WorldButton _unlockMessage, _buyButton, _notNowButton;
        Screen _unlockFrom;              // where the unlock screen was opened from, for Not now
        Func<IEnumerator> _afterUnlock;  // where the player was heading, once unlocked

        // Levels that can be played now: all of them once unlocked, otherwise the free ones.
        int Playable => Entitlements.IsUnlocked ? catalog.Count : Mathf.Min(catalog.Count, map.FreeLevels);

        // Locked with every free level solved: Continue and the next level lead to the unlock screen.
        bool MustUnlock => Playable < catalog.Count && Progress.AllSolved(Playable);

        void Awake()
        {
            _sign = levelSign.GetComponentInParent<ScreenAnchor>();
            _back = backButton.GetComponentInParent<ScreenAnchor>();
            _backPlace = _back.ViewportPoint;
            // The planks' places in the scene, top to bottom, are the slots the shown ones fill (LayOut).
            foreach (var page in new[] { mainPage, settingsPage })
                _slots[page] = Planks(page, false).ConvertAll(plank => plank.ViewportPoint);
            BuildUnlockPage();
            // Everything starts hidden and pops in as the first screen opens.
            mainPage.SetActive(true);
            settingsPage.SetActive(true);
            foreach (var plank in Planks(mainPage, false)) plank.gameObject.SetActive(false);
            foreach (var plank in Planks(settingsPage, false)) plank.gameObject.SetActive(false);
            _sign.gameObject.SetActive(false);
            _back.gameObject.SetActive(false);
            if (title != null) title.gameObject.SetActive(false);
            map.Setup(catalog != null ? catalog.Count : 0);
        }

        void OnEnable()
        {
            if (board != null) board.Completed += OnCompleted;
            Listen(backButton, Back);
            Listen(continueButton, Continue);
            Listen(_buyButton, Entitlements.Buy);
            Listen(_notNowButton, Back);
            Entitlements.Changed += OnEntitlementsChanged;
            Listen(pickLevelButton, ShowLevelPicker);
            Listen(settingsButton, ShowSettings);
            map.RegionPicked += ShowRegion;
            map.FieldPicked += ShowField;
            map.LevelPicked += StartLevel;
            map.Stepped += StepField;
            map.MyLevelPicked += ShowMyLevel;
            Listen(musicButton, () => GameSettings.MusicOn = !GameSettings.MusicOn);
            Listen(soundButton, () => GameSettings.SoundOn = !GameSettings.SoundOn);
            GameSettings.Changed += UpdateSettingsLabels;
        }

        void OnDisable()
        {
            if (board != null) board.Completed -= OnCompleted;
            foreach (var button in new[] { backButton, continueButton, pickLevelButton, settingsButton, musicButton, soundButton, _buyButton, _notNowButton })
                if (button != null) button.Clicked.RemoveAllListeners();
            GameSettings.Changed -= UpdateSettingsLabels;
            Entitlements.Changed -= OnEntitlementsChanged;
            map.RegionPicked -= ShowRegion;
            map.FieldPicked -= ShowField;
            map.LevelPicked -= StartLevel;
            map.Stepped -= StepField;
            map.MyLevelPicked -= ShowMyLevel;
        }

        static void Listen(WorldButton button, UnityEngine.Events.UnityAction action)
        {
            if (button != null) button.Clicked.AddListener(action);
        }

        void Start() => ShowMenu();

        public void ShowMenu() => Switch(ToMenu());
        public void ShowSettings() => Switch(ToSettings());

        public void ShowLevelPicker() => Switch(ToMap(map.FirstView, 0, 0));

        // A locked region or field opens the unlock screen first.
        public void ShowRegion(int region) =>
            Go(map.IsRegionLocked(region), () => ToMap(LevelMap.View.Region, region, region * 10));

        public void ShowField(int field) =>
            Go(map.IsFieldLocked(field), () => ToMap(LevelMap.View.Field, LevelMap.RegionOf(field), field));

        void Go(bool locked, Func<IEnumerator> there) => Switch(locked ? ToUnlock(there) : there());

        void StepField(int step)
        {
            int field = map.CurrentField + step;
            if (_screen == Screen.Map && map.CurrentView == LevelMap.View.Field && field >= 0 && field < map.FieldCount) ShowField(field);
        }

        // The level to play next, where the map's pin stands.
        int MyLevel => Progress.ContinueLevel(MustUnlock ? catalog.Count : Playable);

        // Zooms to the field of the level to play next; with that field open already, starts the level.
        void ShowMyLevel()
        {
            int field = map.FieldOf(MyLevel), region = LevelMap.RegionOf(field);
            if (map.CurrentView == LevelMap.View.Field && map.CurrentField == field) { StartLevel(MyLevel); return; }
            IEnumerator There()
            {
                if (_screen == Screen.Map && map.CurrentView == LevelMap.View.Countryside) yield return ToMap(LevelMap.View.Region, region, field);
                yield return ToMap(LevelMap.View.Field, region, field);
            }
            Go(map.IsFieldLocked(field), There);
        }

        // Continue: the level Progress.ContinueLevel picks among the playable ones, or the unlock screen when locked
        // with every free level solved (then the first unsolved level after them, once unlocked).
        void Continue()
        {
            if (MustUnlock) Switch(ToUnlock(() => ToLevel(Progress.ContinueLevel(catalog.Count))));
            else StartLevel(Progress.ContinueLevel(Playable));
        }

        public void StartLevel(int index)
        {
            if (catalog == null || index < 0 || index >= catalog.Count) return;
            Switch(index < Playable ? ToLevel(index) : ToUnlock(() => ToLevel(index)));
        }

        public void Back()
        {
            if (_screen == Screen.Map && map.CurrentView > map.FirstView)
                Switch(ToMap(map.CurrentView - 1, map.CurrentRegion, map.CurrentField));
            else if (_screen == Screen.Unlock) Switch(_unlockFrom == Screen.Map ? ToMap(map.CurrentView, map.CurrentRegion, map.CurrentField) : ToMenu());
            else if (_screen != Screen.Menu) ShowMenu();
        }

        // Runs a switch unless one is already running.
        void Switch(IEnumerator routine)
        {
            if (!_busy) StartCoroutine(Busy(routine));
        }

        IEnumerator Busy(IEnumerator routine)
        {
            _busy = true;
            dragger.enabled = false;
            map.Interactive = false;
            yield return routine;
            dragger.enabled = _screen == Screen.Level;
            map.Interactive = _screen == Screen.Map;
            _busy = false;
            // The unlock may have arrived while the unlock screen was still popping in.
            if (_screen == Screen.Unlock && Entitlements.IsUnlocked) Switch(AfterUnlock());
        }

        IEnumerator ToMenu()
        {
            _screen = Screen.Menu;
            _level = -1;
            var hide = new List<ScreenAnchor> { _sign, _back };
            hide.AddRange(Planks(settingsPage, false));
            hide.AddRange(Planks(_unlockPage, false));
            yield return Together(Pop(hide, false), Wait(TakeDownBoard()), LeaveMap());
            board.Clear();
            boardCamera.Frame(); // the cleared board has its own framing; the scenery and planks follow it
            SetLabel(continueButton, Progress.HasStarted ? "CONTINUE" : "START");
            yield return Pop(MainMenu(true), true);
        }

        IEnumerator ToSettings()
        {
            _screen = Screen.Settings;
            UpdateSettingsLabels();
            yield return Pop(MainMenu(false), false);
            var show = LayOut(settingsPage);
            show.Add(_back);
            yield return Pop(show, true);
        }

        // The farm map at one of its steps: opens it, or zooms there when it already shows.
        IEnumerator ToMap(LevelMap.View view, int region, int field)
        {
            bool open = _screen == Screen.Map;
            _screen = Screen.Map;
            string caption = map.Caption(view, region, field);
            if (open)
            {
                yield return Together(Pop(new List<ScreenAnchor>(map.StepProps), false), map.ZoomTo(view, region, field), Recaption(caption));
            }
            else
            {
                var hide = MainMenu(false);
                hide.Add(_sign);
                hide.Add(_back);
                hide.AddRange(Planks(_unlockPage, false));
                _movedScenery.Clear();
                foreach (var prop in FindObjectsByType<ScreenAnchor>())
                    if (prop.AvoidsBoard && prop != title && prop != _sign && prop.ViewportPoint.y < mapSceneryBelow && !hide.Contains(prop)) _movedScenery.Add(prop);
                hide.AddRange(_movedScenery);
                // Coming straight from a level, its pen comes down as on the way to the menu.
                yield return Together(Pop(hide, false), Wait(TakeDownBoard()));
                if (board.Content != null)
                {
                    board.Clear();
                    boardCamera.Frame();
                }
                levelSign.Caption = caption;
                map.Refresh(MyLevel);
                _back.ViewportPoint = mapBackPlace;
                yield return Together(Pop(new List<ScreenAnchor> { _sign, _back, map.MyLevelProp }, true), map.Open(view, region, field));
            }
            if (view == LevelMap.View.Field) yield return Pop(map.StepPropsFor(field), true);
        }

        // Swaps the sign's words halfway through a quick dip.
        IEnumerator Recaption(string caption)
        {
            if (levelSign.Caption == caption) yield break;
            for (float t = 0f; t < 0.12f; t += Time.deltaTime) { _sign.Pop = 1f - 0.12f * t / 0.12f; yield return null; }
            levelSign.Caption = caption;
            for (float t = 0f; t < 0.2f; t += Time.deltaTime) { _sign.Pop = 0.88f + 0.12f * Ease.OutBack(t / 0.2f, 3f); yield return null; }
            _sign.Pop = 1f;
        }

        // Puts the map away with its buttons, then brings the scenery back.
        IEnumerator LeaveMap()
        {
            if (!map.MyLevelProp.gameObject.activeSelf) yield break;
            var props = new List<ScreenAnchor>(map.StepProps) { map.MyLevelProp, _back };
            yield return Together(Pop(props, false), map.Close());
            _back.ViewportPoint = _backPlace;
            // While the next screen pops in; nothing waits for it.
            if (_movedScenery.Count > 0) StartCoroutine(Pop(new List<ScreenAnchor>(_movedScenery), true));
            _movedScenery.Clear();
        }

        IEnumerator ToLevel(int index)
        {
            _screen = Screen.Level;
            _level = index;
            Progress.LastPlayed = index;
            // The back button stays when going from level to level; the sign pops out and back in with the new number.
            // From level to level the old pen comes down first (its blocks are usually gone already).
            var hide = new List<ScreenAnchor>(MainMenu(false)) { _sign };
            hide.AddRange(Planks(_unlockPage, false));
            yield return Together(Pop(hide, false), Wait(TakeDownBoard()), LeaveMap());
            levelSign.Caption = null;
            levelSign.Number = index + 1;
            board.Initialize(LevelData.Parse(catalog.Json(index)));
            // The pen goes up first, the animals pop in once the floor is mostly there.
            float pen = BoardAppear.Sweep(board, true, floorGrowTime, fenceSweep, fencePopTime);
            float blocks = BlockAppear.Sweep(board, true, blockSweep, blockPopTime, floorGrowTime * 0.6f);
            var show = new List<ScreenAnchor> { _sign };
            if (!_back.gameObject.activeSelf) show.Add(_back);
            yield return Together(Pop(show, true), Wait(Mathf.Max(pen, blocks)));
        }

        // Shrinks the blocks into the board, then takes the fence and the floor down. Returns the seconds it takes.
        float TakeDownBoard()
        {
            float blocks = BlockAppear.Sweep(board, false, blockSweep * 0.5f, popOutTime);
            float pen = BoardAppear.Sweep(board, false, floorGrowTime * 0.6f, fenceSweep * 0.5f, popOutTime, blocks * 0.5f);
            return Mathf.Max(blocks, pen);
        }

        void OnCompleted()
        {
            if (_screen != Screen.Level || _busy) return;
            Progress.MarkSolved(_level);
            Switch(NextLevel());
        }

        IEnumerator NextLevel()
        {
            yield return Wait(celebrationDelay);
            if (celebration != null) celebration.Play();
            yield return Wait(nextLevelDelay - celebrationDelay);
            int next = _level + 1;
            if (next < Playable) yield return ToLevel(next);
            else if (Playable == catalog.Count) yield return ToMenu(); // the last level
            // Locked at the end of the free levels: the free ones still unsolved first, then the unlock screen.
            else if (!MustUnlock) yield return ToLevel(Progress.ContinueLevel(Playable));
            else yield return ToUnlock(() => ToLevel(Progress.ContinueLevel(catalog.Count)));
        }

        // The unlock screen; afterUnlock is where the player was heading, run once the unlock arrives.
        IEnumerator ToUnlock(Func<IEnumerator> afterUnlock)
        {
            _unlockFrom = _screen;
            _afterUnlock = afterUnlock;
            _screen = Screen.Unlock;
            var hide = MainMenu(false);
            hide.Add(_sign);
            yield return Together(Pop(hide, false), Wait(TakeDownBoard()), LeaveMap());
            if (board.Content != null)
            {
                board.Clear();
                boardCamera.Frame();
            }
            levelSign.Caption = "UNLOCK";
            UpdateUnlockLabels();
            var show = new List<ScreenAnchor> { _sign };
            show.AddRange(LayOut(_unlockPage));
            if (!_back.gameObject.activeSelf) show.Add(_back);
            yield return Pop(show, true);
        }

        IEnumerator AfterUnlock()
        {
            UpdateUnlockLabels();
            yield return Wait(unlockedDelay);
            Func<IEnumerator> next = _afterUnlock ?? (() => ToMap(map.FirstView, 0, 0));
            _afterUnlock = null;
            yield return next();
        }

        void OnEntitlementsChanged()
        {
            UpdateUnlockLabels();
            if (_screen == Screen.Map && !_busy) map.Refresh(MyLevel);
            if (_screen == Screen.Unlock && Entitlements.IsUnlocked) Switch(AfterUnlock());
        }

        // The unlock page: a copy of the main menu page whose first plank shows the offer (not a button), then Buy and
        // Not now, in the main menu's slots.
        void BuildUnlockPage()
        {
            _unlockPage = Instantiate(mainPage, mainPage.transform.parent);
            _unlockPage.name = "Unlock Page";
            _unlockPage.SetActive(true);
            var planks = Planks(_unlockPage, false);
            for (int i = 3; i < planks.Count; i++) Destroy(planks[i].gameObject);
            if (planks.Count > 3) planks.RemoveRange(3, planks.Count - 3);
            _slots[_unlockPage] = planks.ConvertAll(plank => plank.ViewportPoint);
            _unlockMessage = planks[0].GetComponent<WorldButton>();
            _unlockMessage.enabled = false; // shows the offer only
            _buyButton = planks[1].GetComponent<WorldButton>();
            _notNowButton = planks[2].GetComponent<WorldButton>();
            planks[0].name = "Unlock Message";
            planks[1].name = "Buy Button";
            planks[2].name = "Not Now Button";
            foreach (var plank in planks) plank.gameObject.SetActive(false);
            SetLabel(_notNowButton, "NOT NOW");
        }

        void UpdateUnlockLabels()
        {
            if (_buyButton == null || catalog == null) return;
            int free = Mathf.Min(catalog.Count, map.FreeLevels);
            int fields = (catalog.Count - free + map.LevelsPerField - 1) / map.LevelsPerField;
            SetLabel(_unlockMessage, TwoLines($"{(catalog.Count - free).ToString("N0", CultureInfo.InvariantCulture)} MORE LEVELS",
                fields == 1 ? "1 NEW FIELD" : $"{fields} NEW FIELDS"));
            string price = Entitlements.Price;
            SetLabel(_buyButton,
                Entitlements.IsUnlocked ? "UNLOCKED!" :
                Entitlements.IsPending ? TwoLines("PENDING", "WAITING FOR PAYMENT") :
                Entitlements.IsPurchasing ? "PLEASE WAIT" :
                Entitlements.LastResult == Entitlements.PurchaseResult.Failed ? "TRY AGAIN" :
                Entitlements.LastResult == Entitlements.PurchaseResult.Unavailable && price == null ? TwoLines("BUY", "STORE UNAVAILABLE") :
                price == null ? "BUY" : $"BUY {price}"); // one line: a short word over the price would letter far too big
        }

        // Two lines on a plank the second smaller; just the first without one.
        static string TwoLines(string top, string bottom) =>
            string.IsNullOrEmpty(bottom) ? top : $"<line-height=72%>{top}\n<size=62%>{bottom}</size>";

        IEnumerator Pop(List<ScreenAnchor> props, bool show)
        {
            int moving = 0; // hiding skips the props not shown
            foreach (var p in props) if (p != null && (show || p.gameObject.activeSelf)) moving++;
            float stagger = moving > 1 ? Mathf.Min(popStagger, maxStaggerSpread / (moving - 1)) : popStagger;
            return PopTransition.Run(props, show, show ? popInTime : popOutTime, stagger);
        }

        static IEnumerator Wait(float seconds)
        {
            if (seconds > 0f) yield return new WaitForSeconds(seconds);
        }

        // Runs the routines side by side and waits for all of them.
        IEnumerator Together(params IEnumerator[] routines)
        {
            var running = Array.ConvertAll(routines, StartCoroutine);
            foreach (var r in running) yield return r;
        }

        // The main menu in the order it pops: the title, then the planks. To show it, only the available planks, laid out
        // afresh; to hide it, all of them where they are (hiding skips the ones not shown), so none jumps as it goes.
        List<ScreenAnchor> MainMenu(bool show)
        {
            var menu = new List<ScreenAnchor>();
            if (title != null) menu.Add(title);
            menu.AddRange(show ? LayOut(mainPage) : Planks(mainPage, false));
            return menu;
        }

        // The page's planks, top to bottom; with availableOnly, only those that apply now (no Continue without levels).
        List<ScreenAnchor> Planks(GameObject page, bool availableOnly)
        {
            var planks = new List<ScreenAnchor>();
            foreach (Transform child in page.transform)
            {
                if (!child.TryGetComponent<ScreenAnchor>(out var anchor)) continue;
                if (availableOnly && child == continueButton.transform && catalog.Count == 0) continue;
                planks.Add(anchor);
            }
            return planks;
        }

        // Puts the page's available planks in its slots from the top, so a missing one leaves no gap, and returns them.
        // The slots are where the planks stand in the scene (all shown), so the scene shows the layout as played.
        List<ScreenAnchor> LayOut(GameObject page)
        {
            var planks = Planks(page, true);
            var slots = _slots[page];
            for (int row = 0; row < planks.Count && row < slots.Count; row++) planks[row].ViewportPoint = slots[row];
            return planks;
        }

        void UpdateSettingsLabels()
        {
            SetLabel(musicButton, GameSettings.MusicOn ? "MUSIC ON" : "MUSIC OFF");
            SetLabel(soundButton, GameSettings.SoundOn ? "SOUND ON" : "SOUND OFF");
        }

        static void SetLabel(WorldButton button, string text)
        {
            if (button != null && button.TryGetComponent<WorldLabel>(out var label)) label.Text = text;
        }
    }
}

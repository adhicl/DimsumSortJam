using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Commons;
using DG.Tweening;
using IClasses;
using Models;
using Ricimi;
using Spawners;
using UI;
using UnityEngine;
using UnityEngine.Serialization;
using Zenject;
using Random = UnityEngine.Random;

namespace Controllers
{
    public class GameController : MonoBehaviour
    {
        [Inject] DimsumSpawner _dimsumSpawner;
        [Inject] private CharacterSpawner _characterSpawner;
        public GameSetting _gameSetting;
        [Inject] BGMController _bgmController;
        [Inject] SoundController _soundController;

        [SerializeField] private MDropArea[] baskets;
        private List<MDropArea> _gameBaskets;
        [SerializeField] private PowerUpAnimationEffect powerUpAnimationEffect;

        private List<RequestCharacter> _requestCharacters = new(); 
        private readonly List<MCharacter> _characterSpawns = new();

        public GameObject successVFXPrefab;
        
        public Settings.GAME_STATUS gameStatus;
        private float _timer = 0f;
        private int _totalGoal = 0;
        private int _currentTotal = 0;

        // What the player has actually earned, counted the instant it is earned. _currentTotal is
        // the number the HUD counts up to and lags it by half a second, which is exactly the window
        // the no-move check runs in - reading the tweened value there judges a won level unfinished.
        private int _awardedTotal = 0;

        // Analytics bookkeeping for the current attempt, reset in ResetGame. Wall-clock rather
        // than the countdown: _timer is spent, paused by popups and topped up by revives, so
        // 300 - _timer is not how long the player was on the level.
        private float _levelStartTime;
        private int _reviveCount;

        private int LevelDurationSeconds => Mathf.RoundToInt(Time.time - _levelStartTime);

        public float Timer
        {
            get => _timer;
            set => _timer = value;
        }

        // Rebuilt only when the numbers move. This is read every frame by the HUD, and building
        // the string there handed the collector a dead one per frame for a counter that changes a
        // handful of times a level.
        private int _progressShownTotal = -1;
        private int _progressShownGoal = -1;
        private string _progressText = string.Empty;

        public string Progress
        {
            get
            {
                if (_progressShownTotal != _currentTotal || _progressShownGoal != _totalGoal)
                {
                    _progressShownTotal = _currentTotal;
                    _progressShownGoal = _totalGoal;
                    _progressText = $"{_currentTotal:D2}/{_totalGoal:D2}";
                }
                return _progressText;
            }
        }
        public float ProgressPercentage => (float)_currentTotal / _totalGoal;

        #region singleton
        public static GameController Instance { get; private set; }

        private void Awake() 
        { 
            // If there is an instance, and it's not me, delete myself.
    
            if (Instance != null && Instance != this) 
            { 
                Destroy(this); 
            } 
            else 
            { 
                Instance = this; 
            } 
        }
        #endregion
        
        public GameSetting GameSetting => _gameSetting;
        
        private void Start()
        {
            ResetGame();
        }

        private void ResetGame()
        {
            gameStatus = Settings.GAME_STATUS.pause;
            _currentTotal = 0;
            _awardedTotal = 0;
            
            _gameSetting.currentLevelData = _gameSetting.allLevelData[_gameSetting.currentLevel];
            _totalGoal = _gameSetting.currentLevelData.TotalGoal;

            _requestCharacters = new List<RequestCharacter>();
            for (int i = 0; i < _gameSetting.currentLevelData.requestMissions.Length; i++)
            {
                _requestCharacters.Add(_gameSetting.currentLevelData.requestMissions[i]);
            }
            
            _timer = 5f * 60f;
            isTimerPause = false;

            _levelStartTime = Time.time;
            _reviveCount = 0;
            GameAnalytics.LevelStarted(_gameSetting.currentLevel);

            CreateLevel();
        }

        public void ContinueGame()
        {
            gameStatus = Settings.GAME_STATUS.pause;

            foreach (var characterSpawn in _characterSpawns)
            {
                characterSpawn.SetAsFinish();
            }
        }

        private readonly float width_basket = 1.5f;
        private readonly float height_basket = 1.4f;
        
        private readonly float[] position_top = { 2.07f, 2.8f, 3.8f, 4.2f, 4.2f };
        private readonly float[] position_left = { -.75f, -1.5f, -2.25f, -3f };

        private void SetUpBaskets()
        {
            _gameBaskets = new List<MDropArea>();
            int totalBasket = _gameSetting.currentLevelData.currentDropArea.Length;
            
            int totalRow = Mathf.CeilToInt((float) totalBasket / 3f);
            float first_position_top = position_top[totalRow - 1];
            int basketIndex = 0;
            for (int i = 0; i < totalRow; i++)
            {
                int totalColumn = (totalBasket - basketIndex) >= 3 ? 3 : (totalBasket - basketIndex);
                float first_position_left = position_left[totalColumn];

                for (int j = 0; j < totalColumn; j++)
                {
                    baskets[basketIndex].gameObject.SetActive(true);
                    baskets[basketIndex].transform.localPosition = new Vector3(first_position_left + (j * width_basket), first_position_top - (i * height_basket), 0f);
                    _gameBaskets.Add(baskets[basketIndex]);
                    basketIndex++;
                }
            }

            for (int i = basketIndex; i < baskets.Length; i++)
            {
                baskets[i].gameObject.SetActive(false);
            }
        }
        
        private void CreateLevel()
        {
            int totalBasket = _gameSetting.currentLevelData.currentDropArea.Length;
            
            SetUpBaskets();
            
            DimsumCombination[] currentLevelData = _gameSetting.currentLevelData.currentLevel;
            DisplayedBasket[] displayedBaskets = _gameSetting.currentLevelData.firstDisplayed;
            BuildLevelSprites();
            
            // The first two levels are dealt exactly as authored, so the tutorial can talk about
            // specific pieces. Level 3 is too: it is the first level without a tutorial and where
            // players were dropping off, so its opening board is hand-arranged in the asset to be
            // gentle every run. Everything else is shuffled.
            if (_gameSetting.currentLevel > 2)
            {
                currentLevelData = ShuffleLevelData(currentLevelData);
            }

            // Cut the deal into one array per basket before anything is filled. The frozen and
            // hidden pieces are counted per level rather than per basket, so the pick has to see
            // the whole board at once - it cannot be made a basket at a time.
            //
            // Slices, not references: DimsumCombination is a struct, so Take().ToArray() copies.
            // That matters, because the array being sliced belongs to the LevelData asset and
            // writing the masks straight into it would bake this run's ice into the asset.
            List<DimsumCombination[]> deals = new List<DimsumCombination[]>();
            int index = 0;
            for (int b = 0; b < totalBasket; b++)
            {
                if (displayedBaskets[b] != DisplayedBasket.Displayed) continue;

                int totalTray = _gameSetting.currentLevelData.currentDropArea[b];
                deals.Add(currentLevelData.Skip(index).Take(totalTray).ToArray());
                index += totalTray;
            }

            ApplyBoardModifiers(deals);

            // Opened and filled one basket at a time, in order, because a Locked basket reads the
            // board as it is being built: MDropArea.SetOpen asks GetDimsumTypeOnTop for a dish the
            // player can already match, and on level 3 that answer depends on the baskets filled
            // before it. Opening them all first would leave it nothing to look at.
            int dealIndex = 0;
            for (int b = 0; b < totalBasket; b++)
            {
                baskets[b].SetOpen(displayedBaskets[b]);

                if (displayedBaskets[b] == DisplayedBasket.Displayed)
                {
                    baskets[b].SetDimsums(deals[dealIndex]);
                    dealIndex++;
                }
            }

            CheckInitialDealPlayable();
            CheckShowRequest();
        }

        /// <summary>
        /// Picks this level's dishes and their frozen faces in one go.
        ///
        /// The shuffle is applied to indices rather than to the sprite arrays, because the two
        /// arrays have to stay in step: type 4 must be the same dish whether it is drawn as food
        /// or as ice. Shuffling them separately - which is what shuffling sprites and then
        /// looking up the frozen one would amount to - hands a piece a frozen face belonging to
        /// some other dish, and it silently changes identity the moment it thaws.
        /// </summary>
        private void BuildLevelSprites()
        {
            // Pastikan jumlah yang diminta tidak lebih besar dari sumber
            int variation = _gameSetting.currentLevelData.TotalVariation;
            if (variation > _gameSetting.dimsumSprite.Length)
            {
                Debug.LogError("Jumlah elemen yang diminta lebih besar dari array sumber!");
                return;
            }

            // Early levels draw from the first `variation` dishes only, so they keep the dishes
            // they were tuned with. Later levels draw from every dish in the list.
            bool wholePool = _gameSetting.currentLevel + 1 >= _gameSetting.randomDishPoolFromLevel;
            int poolSize = wholePool ? _gameSetting.dimsumSprite.Length : variation;

            int[] order = Enumerable.Range(0, poolSize).OrderBy(x => Random.value).Take(variation).ToArray();

            Sprite[] faces = new Sprite[variation];
            Sprite[] frozenFaces = new Sprite[variation];
            Sprite[] frozenSource = _gameSetting.dimsumFrozenSprite;

            for (int i = 0; i < variation; i++)
            {
                int source = order[i];
                faces[i] = _gameSetting.dimsumSprite[source];

                // A gap here is expected, not an error: a few dishes have no frozen art, and
                // those simply never freeze. See GameSetting.CanFreeze.
                frozenFaces[i] = frozenSource != null && source < frozenSource.Length
                    ? frozenSource[source]
                    : null;
            }

            _gameSetting.currentDimsumSprites = faces;
            _gameSetting.currentFrozenDimsumSprites = frozenFaces;
        }

        /// <summary>
        /// One slot the dealer is allowed to modify: the basket deal it belongs to, which row of
        /// that deal, and which of the row's three positions. The deal is an array, so this is
        /// enough to write the flag back where it came from.
        /// </summary>
        private struct DealSlot
        {
            public readonly DimsumCombination[] Deal;
            public readonly int Row;
            public readonly int Slot;

            public DealSlot(DimsumCombination[] deal, int row, int slot)
            {
                Deal = deal;
                Row = row;
                Slot = slot;
            }
        }

        // Reused across levels rather than rebuilt: a board is a few hundred slots and this runs
        // on a scene load, where the frame budget is already tight.
        private readonly List<DealSlot> _frozenCandidates = new();
        private readonly List<DealSlot> _hiddenCandidates = new();

        /// <summary>
        /// Picks exactly the number of frozen and hidden dim sums this level asks for - see
        /// <see cref="LevelData.TotalFrozen"/> - and scatters them at random over the whole deal.
        ///
        /// It takes every basket's deal at once because the counts are per level. Picking a basket
        /// at a time could only ever divide the budget up in advance, which is not the same thing:
        /// it would stop a level from ever dealing three frozen pieces into one unlucky basket, and
        /// that is exactly the kind of board worth running into occasionally.
        ///
        /// Both picks are made fresh every time the level is loaded, so replaying a level ices and
        /// hides different pieces.
        ///
        /// Edits the arrays in place: they are about to be handed to the baskets, and it is the row
        /// that carries these flags down to the piece eventually dealt from it.
        /// </summary>
        private void ApplyBoardModifiers(List<DimsumCombination[]> deals)
        {
            LevelData level = _gameSetting.currentLevelData;
            int wantFrozen = level.TotalFrozen;
            int wantHidden = level.TotalHidden;

            // Whatever the level asset happened to carry is cleared either way, so a stale mask
            // saved into an asset cannot leak into a level that asks for none.
            foreach (var deal in deals)
            {
                for (int r = 0; r < deal.Length; r++)
                {
                    deal[r].frozenMask = 0;
                    deal[r].hiddenMask = 0;
                }
            }

            if (wantFrozen <= 0 && wantHidden <= 0) return;

            _frozenCandidates.Clear();
            _hiddenCandidates.Clear();

            foreach (var deal in deals)
            {
                for (int r = 0; r < deal.Length; r++)
                {
                    int[] types = deal[r].ToArray();
                    for (int s = 0; s < types.Length; s++)
                    {
                        if (types[s] == -1) continue;

                        // A dish nobody drew ice for can never be a frozen piece, so it must not
                        // take up a place in the draw either - it would silently cost the level
                        // one of the frozen pieces it asked for.
                        if (_gameSetting.CanFreeze(types[s]))
                        {
                            _frozenCandidates.Add(new DealSlot(deal, r, s));
                        }

                        // Row 0 is dealt onto the basket the instant the level loads, so it is
                        // never seen sitting on a plate - hiding it would hide it from nobody.
                        if (r > 0) _hiddenCandidates.Add(new DealSlot(deal, r, s));
                    }
                }
            }

            Shuffle(_frozenCandidates);
            Shuffle(_hiddenCandidates);

            int frozen = 0;
            for (int i = 0; i < _frozenCandidates.Count && frozen < wantFrozen; i++)
            {
                DealSlot pick = _frozenCandidates[i];
                DimsumCombination row = pick.Deal[pick.Row];

                // Never ice over a whole row - see Settings.MAX_FROZEN_PER_ROW. Checked here
                // rather than filtered out above because it depends on what the draw has already
                // done to this row, which is not known until the picks are being made.
                int allowed = Mathf.Min(Settings.MAX_FROZEN_PER_ROW, row.FilledCount() - 1);
                if (CountBits(row.frozenMask) >= allowed) continue;

                row.SetFrozen(pick.Slot, true);
                pick.Deal[pick.Row] = row;
                frozen++;
            }

            int hidden = 0;
            for (int i = 0; i < _hiddenCandidates.Count && hidden < wantHidden; i++)
            {
                DealSlot pick = _hiddenCandidates[i];
                DimsumCombination row = pick.Deal[pick.Row];

                // No cap here. A plate with all three dishes hidden is a mystery plate, not a
                // trap: hiding costs the player information, never a move.
                row.SetHidden(pick.Slot, true);
                pick.Deal[pick.Row] = row;
                hidden++;
            }

            // Worth saying out loud rather than quietly under-delivering. A level can ask for more
            // than its board can hold - too few rows, or too many dishes with no frozen art - and
            // the only other symptom is a level that feels easier than it was meant to.
            if (frozen < wantFrozen)
            {
                Debug.LogWarning($"[Level] asked for {wantFrozen} frozen dim sums but only {frozen} fit "
                                 + $"({_frozenCandidates.Count} slots could take one). Lower TotalFrozen "
                                 + "on this LevelData, or add frozen art for more dishes.");
            }

            if (hidden < wantHidden)
            {
                Debug.LogWarning($"[Level] asked for {wantHidden} hidden dim sums but only {hidden} fit "
                                 + $"({_hiddenCandidates.Count} slots sit on a plate). Lower TotalHidden "
                                 + "on this LevelData.");
            }
        }

        /// <summary>How many bits are set - i.e. how many slots of a row already carry a flag.</summary>
        private static int CountBits(int mask)
        {
            int total = 0;
            while (mask != 0)
            {
                mask &= mask - 1;
                total++;
            }
            return total;
        }

        /// <summary>Fisher-Yates, in place. The draw order is the whole of the random pick.</summary>
        private static void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
        
        private DimsumCombination[] ShuffleLevelData(DimsumCombination[] array)
        {
            for (int i = array.Length - 1; i > 0; i--)
            {
                int randomIndex = Random.Range(0, i + 1); // Unity's Random.Range is inclusive on min, exclusive on max
                (array[i], array[randomIndex]) = (array[randomIndex], array[i]);
            }

            return array;
        }
        
        private MDimSum[] shuffleDimSums(MDimSum[] array)
        {
            for (int i = array.Length - 1; i > 0; i--)
            {
                int randomIndex = Random.Range(0, i + 1); // Unity's Random.Range is inclusive on min, exclusive on max
                (array[i], array[randomIndex]) = (array[randomIndex], array[i]);
            }

            return array;
        }

        /// <summary>
        /// True while the board should answer touches. The board stays visible behind a popup, and
        /// nothing about a uGUI overlay stops Unity delivering OnMouseDown to a world collider — so
        /// every board input handler has to ask this first.
        ///
        /// It cannot simply be "gameStatus == play": the level sits in <c>pause</c> until the first
        /// drag, and it is that drag calling <see cref="DoStartTimer"/> that starts it. Which is
        /// also why an open popup has to block input rather than the status alone doing it —
        /// dragging through a popup would set the status back to play underneath it.
        ///
        /// <c>isTimerPause</c> is deliberately not consulted: the freeze power-up stops the clock
        /// while the player keeps sorting.
        /// </summary>
        public bool AcceptsBoardInput =>
            gameStatus != Settings.GAME_STATUS.win
            && gameStatus != Settings.GAME_STATUS.lose
            && !Popup.AnyOpen
            && !RewardedAdController.IsShowingAd;

        private bool hasStartGame = false;
        public void DoStartTimer()
        {
            if (!hasStartGame)
            {
                hasStartGame = true;
            }
            gameStatus = Settings.GAME_STATUS.play;
        }

        public void DoPauseTimer()
        {
            gameStatus = Settings.GAME_STATUS.pause;
        }

        private void StartShowCharacter()
        {
            RequestCharacter request = _requestCharacters[0];
            
            _soundController.PlayBikeBellSoundClips();

            MCharacter mCharacter = _characterSpawner.Create();
            mCharacter.SetRequest(PickRequestItems(request), new Vector2(-1f, 2.7f));
            _characterSpawns.Add(mCharacter);

            SetCharacterPosition();
            
            _requestCharacters.RemoveAt(0);
        }

        // Reused across requests rather than reallocated - a level spawns a character every few
        // seconds, and both of these are small and short-lived.
        private readonly List<MDimSum> _requestPicks = new();
        private readonly HashSet<int> _requestPickedTypes = new();

        /// <summary>
        /// Chooses what one character asks for. Never the same dim sum twice in a bubble: the
        /// request is a list of things to fetch, and asking for the same item twice reads as a
        /// display bug rather than a harder order.
        ///
        /// <c>getOnTopOnly</c> means "ask for something the player can hand over right now", and
        /// that is why it could not simply be taken N at a time: it is served by
        /// <see cref="GetDimsumReadyOnTop"/>, which reports the three pieces of a *single* matching
        /// type. Taking two from it returned that one type twice. It seeds the request instead -
        /// so the promise still holds for the first item - and the rest of the board, which
        /// <see cref="GetAvailableDimsums"/> already returns one-per-type, tops the order up.
        ///
        /// A request can come back shorter than asked for when the board does not hold enough
        /// distinct types; <c>MCharacter.SetRequest</c> only lights the icons it is given.
        /// </summary>
        private MDimSum[] PickRequestItems(RequestCharacter request)
        {
            _requestPicks.Clear();
            _requestPickedTypes.Clear();

            int wanted = Mathf.Max(0, request.totalRequestItems);

            if (request.getOnTopOnly)
            {
                AddDistinctTypes(shuffleDimSums(GetDimsumReadyOnTop()), wanted);
            }

            // Also the fallback when getOnTopOnly found no triple at all, which used to hand the
            // character an empty bubble.
            if (_requestPicks.Count < wanted)
            {
                AddDistinctTypes(shuffleDimSums(GetAvailableDimsums()), wanted);
            }

            return _requestPicks.ToArray();
        }

        /// <summary>Appends from <paramref name="source"/>, skipping types already asked for.</summary>
        private void AddDistinctTypes(MDimSum[] source, int limit)
        {
            if (source == null) return;

            foreach (var dimsum in source)
            {
                if (_requestPicks.Count >= limit) return;
                if (dimsum == null) continue;
                if (!_requestPickedTypes.Add(dimsum.dimsumType)) continue;
                _requestPicks.Add(dimsum);
            }
        }

        private void SetCharacterPosition()
        {
            float positionY = 2.7f;
            if (_characterSpawns.Count == 1)
            {
                _characterSpawns[0].SetMoveTo(new Vector2(-1f, positionY));
            }
            else if (_characterSpawns.Count > 1)
            {
                _characterSpawns[0].SetMoveTo(new Vector2(.5f, positionY));
                _characterSpawns[1].SetMoveTo(new Vector2(-2f, positionY));
            }
        }

        private float position_x = -1f;

        public void RemoveCharacter(MCharacter character)
        {
            _characterSpawns.Remove(character);
            _characterSpawner.Remove(character);

            SetCharacterPosition();
        }

        /// <summary>
        /// Called the moment three of a kind come together, wherever that happened. Everything
        /// that keys off "a match just cleared" hangs here: Locked baskets printed with that dish
        /// open, waiting customers tick their order off, and the ice melts.
        /// </summary>
        public void CheckClearDimsum(int dimsumType)
        {
            RecordMissionMatch(dimsumType);

            foreach (var basket in _gameBaskets)
            {
                basket.CheckUnlockDimsum(dimsumType);
            }

            foreach (var characterSpawn in _characterSpawns)
            {
                characterSpawn.CheckClearRequest(dimsumType);
            }

            ThawFrozenDimsums();
        }

        /// <summary>
        /// Melts every frozen piece on the board. Any match frees all of them, deliberately: the
        /// alternative - one match per frozen piece - turns a board that iced over badly into a
        /// slow grind with no way back, and the player cannot tell in advance which it will be.
        /// One rule, easy to learn in a level or two: get a match, get your pieces back.
        ///
        /// Pieces still down on the plates are untouched. Their ice is part of a row that has not
        /// been dealt yet, and it thaws when the board is thawed after they arrive - so a level
        /// keeps producing frozen pieces rather than being cleared of them once and for all.
        /// </summary>
        private void ThawFrozenDimsums()
        {
            if (_gameBaskets == null) return;

            int thawed = 0;
            foreach (var basket in _gameBaskets)
            {
                if (basket == null) continue;

                // Each piece starts its wiggle a beat after the last, so a board full of ice
                // breaks up as a ripple across the table rather than every piece twitching on the
                // same frame. The basket clamps each piece to the ceiling, or a heavily iced board
                // would still be shaking itself out long after the player has moved on.
                thawed += basket.ThawFrozenDimsums(
                    thawed * thawStaggerSeconds, thawStaggerSeconds, thawStaggerMaxDelay);
            }

            // One sound for the whole board, not one per piece: three pieces melting together
            // fired the same clip three times in a frame and it read as a glitch.
            if (thawed > 0) _soundController.PlayUnfreezeClip();
        }

        [Tooltip("Gap between one thawing piece starting its wiggle and the next, so a board of " +
                 "ice breaks up as a ripple instead of all at once.")]
        [SerializeField] private float thawStaggerSeconds = 0.05f;

        [Tooltip("Longest a thaw wiggle may be held back. Past this the ripple stops spreading " +
                 "and the remaining pieces go together.")]
        [SerializeField] private float thawStaggerMaxDelay = 0.4f;

        /// <summary>
        /// Pieces matched this level, per dish sprite, waiting to count toward the mission tab.
        /// Held here rather than written straight to the save so that only a won level counts:
        /// a level that is lost, quit or restarted takes its matches with it.
        /// </summary>
        private readonly Dictionary<string, int> _pendingMissionProgress = new();

        private void RecordMissionMatch(int dimsumType)
        {
            Sprite[] faces = _gameSetting.currentDimsumSprites;
            if (faces == null || dimsumType < 0 || dimsumType >= faces.Length || faces[dimsumType] == null) return;

            string id = faces[dimsumType].name;
            _pendingMissionProgress.TryGetValue(id, out int count);
            // One match is one triple cleared, so the mission moves by three pieces.
            _pendingMissionProgress[id] = count + 3;
        }

        /// <summary>
        /// What the won level added to the mission tab, per dish sprite. Kept after the commit so
        /// the collection panel after the win can show each bar moving up by this much.
        /// </summary>
        public IReadOnlyDictionary<string, int> LevelMissionGains => _levelMissionGains;
        private readonly Dictionary<string, int> _levelMissionGains = new();

        /// <summary>Stars the won level paid (0 when the level had already paid them), for the win screen.</summary>
        public int WinStars { get; private set; }

        /// <summary>Banks this level's matches into the mission tab, adds the win's stars and saves. Runs once, on the win.</summary>
        private void CommitMissionProgress()
        {
            _levelMissionGains.Clear();
            foreach (var pair in _pendingMissionProgress)
            {
                _gameSetting.AddMissionProgress(pair.Key, pair.Value);
                _levelMissionGains[pair.Key] = pair.Value;
            }
            _pendingMissionProgress.Clear();

            // The win's stars ride on the same save, so killing the app on the win screen
            // keeps them too.
            // Once per level: quitting on the win screen and replaying doesn't pay again.
            WinStars = _gameSetting.TryGrantWinStars() ? GameSetting.StarsPerWin : 0;
            _gameSetting.SaveData();
        }

        public void DoAddProgress(int progress)
        {
            _awardedTotal += progress;

            DOTween.To(() => _currentTotal, x => _currentTotal = x, _currentTotal + progress, .5f).OnComplete(OnFinishUpdateProgress);
        }

        private void OnFinishUpdateProgress()
        {
            CheckShowRequest();
            if (_currentTotal >= _totalGoal)
            {
                gameStatus = Settings.GAME_STATUS.win;

                // Recorded here rather than in ShowWin: the win is decided at this line, and
                // ShowWin yields for two tenths of a second before it does anything visible.
                GameAnalytics.LevelCompleted(_gameSetting.currentLevel, LevelDurationSeconds, _reviveCount);

                // Saved now, not when the win popup is dismissed: a player who kills the app on
                // the win screen still keeps what they collected.
                CommitMissionProgress();

                StartCoroutine(ShowWin());
            }
        }

        private void Update()
        {
#if UNITY_EDITOR
            HandleTestShortcuts();
#endif

            if (gameStatus == Settings.GAME_STATUS.play)
            {
                // Anything covering the game holds the countdown: an open popup (settings,
                // unlock basket, revive) or a rewarded video, which can run for well over
                // half a minute. isTimerPause stays the power-up's own freeze.
                if (!isTimerPause && !Popup.AnyOpen && !RewardedAdController.IsShowingAd)
                {
                    _timer -= Time.deltaTime;
                }
                
                if (_timer <= 0f)
                {
                    ShowOutOfTime();
                }
            }
        }

        private void CheckShowRequest()
        {
            if (_requestCharacters.Count > 0)
            {
                if (_currentTotal >= _requestCharacters[0].requestTimeShow)
                {
                    StartShowCharacter();
                }
            }
        }

        public GameObject popupWin;
        public GameObject popupLose;
        public GameObject popupRequestLose;
        public GameObject popupOutOfMove;

        [Tooltip("Shown when the player taps a closed basket: unlock with coins or a rewarded ad.")]
        public GameObject popupUnlockBasket;

        [Tooltip("Seconds added to the timer when a closed basket is unlocked, by coins or by ad.")]
        [SerializeField] private float basketUnlockTimeBonus = 20f;

        [Tooltip("Shown when the countdown reaches zero: revive by adding time, or give up.")]
        public GameObject popupOutOfTime;

        [Tooltip("Shown when a power-up is tapped with none left: buy one with coins or a rewarded ad.")]
        public GameObject popupBuyPowerup;

        [Tooltip("Seconds added to the timer by a revive. Matches the '+45s' printed on the popup art.")]
        [SerializeField] private float reviveTimeBonus = 45f;

        [Tooltip("How many reshuffles to try before admitting the board cannot be rescued.")]
        [SerializeField] private int maxReshuffleAttempts = 5;

        /// <summary>Which of the two failure conditions ended the level.</summary>
        public enum LoseReason
        {
            OutOfTime,
            OutOfMoves
        }

        // The enum's own ToString would work, but its names are free to change with the code and
        // the dashboard's saved segments are not. Mapping here pins the wire format.
        private static string ReasonOf(LoseReason reason) =>
            reason == LoseReason.OutOfTime ? GameAnalytics.ReasonOutOfTime : GameAnalytics.ReasonOutOfMoves;

        // Why the level is being lost, so cancelling the confirmation comes back to the popup the
        // player actually came from. The reason is recorded rather than the popup instance or its
        // prefab: a stuck board can reach the confirmation without any revive popup ever opening,
        // and a remembered prefab would then be a stale one from an earlier loss. Defaults to
        // out-of-moves because the out-of-time popup sells time, which never rescues a dead board.
        private LoseReason _loseReason = LoseReason.OutOfMoves;

        public bool isTimerPause = false;
        
        [SerializeField] Canvas m_canvas;
        private GameObject m_popup;

        public void CallGameLose()
        {
            gameStatus = Settings.GAME_STATUS.lose;
            
            _bgmController.StopMusic();

            m_popup = Instantiate(popupRequestLose, m_canvas.transform, false);
            m_popup.SetActive(true);
            m_popup.GetComponent<Popup>().Open();
        }
        

#if UNITY_EDITOR
        /// <summary>
        /// Editor-only shortcuts for exercising the two lose popups by hand. Out-of-moves is the
        /// one that needs them: it only fires once the closed-basket offer and every reshuffle
        /// have failed, so there is no practical way to reach it by playing normally.
        ///
        /// O = out of moves, T = out of time. Compiled out of player builds.
        /// </summary>
        private void HandleTestShortcuts()
        {
            bool wantOutOfMoves = Input.GetKeyDown(KeyCode.O);
            bool wantOutOfTime = Input.GetKeyDown(KeyCode.T);
            if (!wantOutOfMoves && !wantOutOfTime) return;

            // Report the refusal rather than swallowing the key. A popup already on screen is the
            // usual reason, and silence there is indistinguishable from the shortcut being broken.
            if (!AcceptsBoardInput)
            {
                Debug.LogWarning("[Game] TEST: key ignored — status=" + gameStatus
                                 + ", popupOpen=" + Popup.AnyOpen
                                 + ", showingAd=" + RewardedAdController.IsShowingAd
                                 + ". Close what is on screen and try again.");
                return;
            }

            if (wantOutOfMoves) TestForceOutOfMoves();
            else TestForceOutOfTime();
        }

        /// <summary>
        /// Also on the component's right-click menu, so it works when the Game view does not have
        /// keyboard focus — and on a device build, where the key shortcut does not exist.
        /// </summary>
        [ContextMenu("TEST/Force Out Of Moves")]
        private void TestForceOutOfMoves()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[Game] TEST: enter Play mode first.");
                return;
            }
            Debug.Log("[Game] TEST: forcing out of moves.");
            ShowOutOfMove();
        }

        [ContextMenu("TEST/Force Out Of Time")]
        private void TestForceOutOfTime()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[Game] TEST: enter Play mode first.");
                return;
            }
            Debug.Log("[Game] TEST: forcing out of time.");
            _timer = 0f;
            ShowOutOfTime();
        }
#endif

        // The countdown reached zero. The only way on is more time, so this popup sells time -
        // reshuffling the board would not help a player whose clock has run out.
        public void ShowOutOfTime()
        {
            _loseReason = LoseReason.OutOfTime;
            ShowRevivePopup();
        }

        // Last resort for a dead board: no basket left to unlock and no reshuffle found a
        // solvable arrangement. Offers a revive before the level is actually lost.
        public void ShowOutOfMove()
        {
            _loseReason = LoseReason.OutOfMoves;
            ShowRevivePopup();
        }

        // Opens the revive popup that matches the current reason. Also the way back in when the
        // player cancels the confirmation, which is why it reads _loseReason rather than taking
        // a prefab: the caller cancelling has no idea which popup started this.
        /// <param name="isNewOffer">
        /// False when the player is coming back from cancelling the give-up confirmation. The same
        /// popup reopens, but it is not a new offer — counting it would inflate the impressions the
        /// revive take rate is measured against.
        /// </param>
        private void ShowRevivePopup(bool isNewOffer = true)
        {
            gameStatus = Settings.GAME_STATUS.pause;

            GameObject prefab = _loseReason == LoseReason.OutOfTime ? popupOutOfTime : popupOutOfMove;

            // A scene that wired only one of the two (the tutorials) still gets an offer.
            if (prefab == null)
            {
                prefab = _loseReason == LoseReason.OutOfTime ? popupOutOfMove : popupOutOfTime;
            }

            if (prefab == null)
            {
                // Nothing assigned: skip straight to the confirmation rather than stranding
                // the player in a paused level with no popup.
                ShowLoseConfirm();
                return;
            }

            if (isNewOffer) GameAnalytics.ReviveOfferShown(_gameSetting.currentLevel, ReasonOf(_loseReason));

            m_popup = Instantiate(prefab, m_canvas.transform, false);
            m_popup.SetActive(true);
            m_popup.GetComponent<Popup>().Open();
        }

        /// <summary>
        /// Asks the player to confirm giving up. Nothing is spent yet — the life is only
        /// charged by <see cref="CommitLose"/> if they go through with it, and cancelling
        /// brings back the revive popup they came from.
        /// </summary>
        public void ShowLoseConfirm()
        {
            gameStatus = Settings.GAME_STATUS.pause;

            if (popupLose == null)
            {
                // No confirmation available: commit rather than leave the level stuck.
                CommitLose();
                return;
            }

            m_popup = Instantiate(popupLose, m_canvas.transform, false);
            m_popup.SetActive(true);
            m_popup.GetComponent<Popup>().Open();
        }

        /// <summary>
        /// Cancelled the confirmation — put the revive popup back. Out-of-time after a timeout,
        /// out-of-move after a dead board; there is always a reason, so this can never leave the
        /// player looking at a lost level with no popup on it.
        /// </summary>
        public void ReopenRevivePopup()
        {
            ShowRevivePopup(isNewOffer: false);
        }

        /// <summary>
        /// The player confirmed. This is where the level is actually lost: one life, then Home.
        /// </summary>
        public void CommitLose()
        {
            gameStatus = Settings.GAME_STATUS.lose;

            GameAnalytics.LevelFailed(
                _gameSetting.currentLevel, ReasonOf(_loseReason), LevelDurationSeconds, _reviveCount);

            // A running unlimited-lives window makes it free.
            if (!_lifeCharged) _gameSetting.TrySpendLife();
            _lifeCharged = true;

            _bgmController.StopMusic();
            _soundController.PlayFinishOverClip();
        }

        // Set once this level has cost its life, so no route out of it can charge a second one.
        private bool _lifeCharged;

        /// <summary>
        /// The player walked out of the level through an "you will lose 1 heart" popup - back to
        /// Home or a restart from settings, or QUIT after a customer gave up. That costs a life
        /// like losing does (tutorials included), unless the level was won or already charged in
        /// <see cref="CommitLose"/>.
        /// </summary>
        public void QuitLevel()
        {
            if (gameStatus == Settings.GAME_STATUS.win || _lifeCharged) return;
            _lifeCharged = true;
            gameStatus = Settings.GAME_STATUS.lose;

            GameAnalytics.LevelFailed(
                _gameSetting.currentLevel, GameAnalytics.ReasonQuit, LevelDurationSeconds, _reviveCount);

            // Free while an unlimited-lives window is running, same as CommitLose.
            _gameSetting.TrySpendLife();
        }

        // Shown when the player taps a Closed basket. Offers two ways to open it — coins or a
        // rewarded ad — and runs <paramref name="onUnlock"/> if the player takes either. The
        // countdown is held while the popup is up so deciding does not cost the player time.
        public void ShowUnlockBasketPopup(Action onUnlock, Action onDecline = null)
        {
            // Both routes out of the popup pay the same time bonus, so it is added here rather
            // than in each button handler - there is no way to unlock without going through this.
            void Unlock()
            {
                _timer += basketUnlockTimeBonus;
                onUnlock?.Invoke();
            }

            // No popup assigned: open the basket rather than swallow the tap, because a dead
            // basket is worse than a free one. This is a wiring mistake, not a mode - every play
            // scene has the prefab - so it says so instead of failing quietly. It used to be the
            // normal state of all seven tutorial scenes, which is why the offer never appeared
            // there and closed baskets opened for nothing.
            if (popupUnlockBasket == null)
            {
                Debug.LogWarning("[Game] popupUnlockBasket is not assigned on GameController in " +
                                 $"'{gameObject.scene.name}'; the basket was opened for free. " +
                                 "Assign Assets/Prefabs/UI Popups/Unlock-Basket-Popup.prefab.", this);
                Unlock();
                return;
            }

            Settings.GAME_STATUS previousStatus = gameStatus;
            gameStatus = Settings.GAME_STATUS.pause;

            m_popup = Instantiate(popupUnlockBasket, m_canvas.transform, false);
            m_popup.SetActive(true);

            var popup = m_popup.GetComponent<Popup>();
            var unlockPopup = m_popup.GetComponent<UnlockBasketPopup>();

            // Restoring on close rather than in each button handler covers every way out of the
            // popup, including the X and the cancel button. When the popup was opened because the
            // board is stuck, walking away is a decision, so the caller gets told instead.
            popup.onClose += () =>
            {
                if (onDecline != null && !unlockPopup.Unlocked)
                {
                    onDecline();
                    return;
                }
                gameStatus = previousStatus;
            };

            unlockPopup.Setup(Unlock);
            popup.Open();
        }

        /// <summary>
        /// Shown when a power-up is tapped with none left. Offers the same two routes as the
        /// basket unlock — coins or a rewarded ad — for the one power-up the player just reached
        /// for, rather than making them pick from a shelf they did not ask for.
        ///
        /// The countdown is held while the popup is up, so shopping does not cost the player the
        /// level. Buying does not fire the power-up: the popup closes, the button lights up with
        /// its new count, and the player spends it when they mean to.
        /// </summary>
        public void ShowBuyPowerupPopup(int slot)
        {
            // No popup assigned (the tutorial scenes) - stay silent rather than pausing the level
            // with nothing to show. The tutorials hand out their own power-ups.
            if (popupBuyPowerup == null || m_canvas == null) return;

            // Two taps on an empty power-up would otherwise stack a second popup on the first.
            if (Popup.AnyOpen) return;

            Settings.GAME_STATUS previousStatus = gameStatus;
            gameStatus = Settings.GAME_STATUS.pause;

            m_popup = Instantiate(popupBuyPowerup, m_canvas.transform, false);
            m_popup.SetActive(true);

            var popup = m_popup.GetComponent<Popup>();
            var buyPopup = m_popup.GetComponent<BuyPowerupPopup>();

            // Restoring on close rather than in each button handler covers every way out,
            // including the X and a purchase.
            if (popup != null) popup.onClose += () => { gameStatus = previousStatus; };

            if (buyPopup != null) buyPopup.Setup(slot);
            if (popup != null) popup.Open();
        }

        /// <summary>
        /// The player has paid for a revive - coins or a rewarded ad. What that buys depends on
        /// what went wrong, which is why this reads <see cref="_loseReason"/> rather than letting
        /// the popup decide: more time when the clock ran out, a reshuffled board when the board
        /// was stuck. Selling time to a player whose board has no moves left sells them nothing.
        ///
        /// Both revive popups share one script, so this is the single place that mapping lives.
        /// </summary>
        public void GrantRevive()
        {
            _reviveCount++;
            GameAnalytics.LevelRevived(_gameSetting.currentLevel, ReasonOf(_loseReason));

            if (_loseReason == LoseReason.OutOfMoves)
            {
                ReviveWithReshuffle();
                return;
            }

            ReviveWithTime();
        }

        /// <summary>
        /// Paid rescue for a stuck board: rearrange what is left until there is a move again. Play
        /// resumes at once; the reshuffle itself animates over the next couple of seconds.
        /// </summary>
        public void ReviveWithReshuffle()
        {
            isTimerPause = false;
            gameStatus = Settings.GAME_STATUS.play;

            if (_reshuffleRoutine == null)
            {
                _reshuffleRoutine = StartCoroutine(ReshuffleUntilPlayable(true));
            }
        }

        // Paid rescue for a timeout: more seconds on the clock.
        public void ReviveWithTime()
        {
            _timer += reviveTimeBonus;
            isTimerPause = false;
            gameStatus = Settings.GAME_STATUS.play;
        }

        private IEnumerator ShowWin()
        {
            _bgmController.StopMusic();
            _soundController.PlayFinishSuccessClip();

            yield return new WaitForSeconds(0.2f);
            
            m_popup = Instantiate(popupWin, m_canvas.transform, false);
            m_popup.SetActive(true);
            m_popup.GetComponent<Popup>().Open();
        }

        public void AddSuccessVFX(Vector2 position)
        {
            _soundController.PlaySuccessClip();   
            GameObject vfx = Instantiate(successVFXPrefab, position, Quaternion.identity);
        }

        /// <summary>
        /// True once the level is over, whether or not the animations have caught up. The win is
        /// only declared in <see cref="OnFinishUpdateProgress"/> when the progress tween lands, so
        /// for half a second after the winning match <c>gameStatus</c> still reads <c>play</c> -
        /// which is precisely when the board looks emptiest and the rescue would fire on it.
        /// </summary>
        private bool LevelDecided =>
            gameStatus == Settings.GAME_STATUS.win
            || gameStatus == Settings.GAME_STATUS.lose
            || (_totalGoal > 0 && _awardedTotal >= _totalGoal);

        /// <summary>Read-only view of <see cref="LevelDecided"/> for board observers such as the tutorial hand.</summary>
        public bool IsLevelDecided => LevelDecided;

        /// <summary>The baskets in play this level, for read-only observers such as the tutorial hand.</summary>
        public IReadOnlyList<MDropArea> GameBaskets => _gameBaskets;

        /// <summary>True while any basket is clearing or being rebuilt (e.g. by a reshuffle).</summary>
        public bool IsBoardBusy => BoardIsBusy();

        /// <summary>True when a waiting customer still wants <paramref name="dimsumType"/>.</summary>
        public bool IsRequestedByCustomer(int dimsumType)
        {
            foreach (var character in _characterSpawns)
            {
                if (character != null && character.WantsDimsum(dimsumType)) return true;
            }
            return false;
        }

        /// <summary>
        /// Nothing on the board and nothing left to deal. That is a finished level, not a stuck
        /// one: there is nothing for a rescue to rearrange, and reshuffling it hands every basket
        /// an empty deal.
        /// </summary>
        private bool BoardIsEmpty()
        {
            if (_gameBaskets == null) return true;

            foreach (var basket in _gameBaskets)
            {
                if (basket == null) continue;
                if (basket.TotalFilledDimsums() > 0) return false;
                if (basket.HasStillTrayLeft()) return false;
            }
            return true;
        }

        /// <summary>True while a basket is mid-rebuild or mid-clear, so the board is not final.</summary>
        private bool BoardIsBusy()
        {
            if (_gameBaskets == null) return false;

            foreach (var basket in _gameBaskets)
            {
                if (basket == null) continue;
                if (basket.IsRebuilding || basket.IsClearing) return true;
            }
            return false;
        }

        public void CheckIsGameNoMove()
        {
            if (LevelDecided || BoardIsEmpty()) return;
            if (HasAnyMove()) return;
            HandleNoMoves();
        }

        /// <summary>
        /// Asks for a stuck-board check once the board has settled. Everything in play should use
        /// this rather than <see cref="CheckIsGameNoMove"/> directly.
        ///
        /// The board cannot be judged at the moment a basket empties, because that is not a state
        /// the board is ever really in: <c>OnEndDrag</c> takes the piece out of its old basket and
        /// only puts it into the new one on the next line, so a check running in between sees a
        /// board with the dragged piece nowhere on it. On the move that finishes a level the rest
        /// of the board is already cleared, so the answer came back "no moves left" for a board one
        /// frame from winning - and the player got an unlock-basket offer or an automatic reshuffle
        /// dropped on top of their win.
        /// </summary>
        public void RequestNoMoveCheck()
        {
            if (LevelDecided) return;

            // Several baskets can empty on one move; they all want the same single check.
            if (_noMoveCheckRoutine == null)
            {
                _noMoveCheckRoutine = StartCoroutine(CheckNoMoveWhenSettled());
            }
        }

        private Coroutine _noMoveCheckRoutine;

        private IEnumerator CheckNoMoveWhenSettled()
        {
            // Let the drop that triggered this actually land.
            yield return null;

            // Then let any clear or rebuild animation finish. A basket mid-clear has already nulled
            // its slots, so judging the board through one reads it as emptier than it is.
            while (BoardIsBusy())
            {
                yield return null;
            }

            _noMoveCheckRoutine = null;
            CheckIsGameNoMove();
        }

        /// <summary>
        /// True while the player still has something to do.
        ///
        /// Sorting is the game, so the move that matters is emptying a basket: a basket only
        /// gives up the plate it is standing on - and deals the next one - once its last dim sum
        /// has been dragged off it. The question is therefore whether any basket that still has
        /// plates under it can be emptied into the space left elsewhere on the board. A match
        /// counts too, because completing one clears a basket the same way, but it is not
        /// required: a board with no match in it is still perfectly playable.
        ///
        /// Only Displayed baskets are space. A Closed basket has to be bought open and a Locked
        /// one opens by matching its printed dim sum; <c>CheckDropPosition</c> refuses a drop on
        /// either, and neither is ever dealt anything - so both used to read as three free slots
        /// apiece. Two closed baskets were enough to convince this that the board always had a
        /// move, and the stuck-board offer never appeared at all.
        /// </summary>
        private bool HasAnyMove()
        {
            if (_gameBaskets == null) return false;

            int freeSlots = 0;
            foreach (var basket in _gameBaskets)
            {
                if (!IsPlayableBasket(basket)) continue;
                freeSlots += 3 - basket.TotalFilledDimsums();
            }

            // Not one hole anywhere, so no piece can be put down anywhere: whatever the board
            // holds, nothing on it can move. Every test below assumes at least one free slot
            // exists to start a chain of moves off, so this guard is load-bearing, not a
            // shortcut.
            if (freeSlots <= 0) return false;

            foreach (var basket in _gameBaskets)
            {
                if (!IsPlayableBasket(basket)) continue;

                // Nothing under it means nothing to win by clearing it - emptying it just moves
                // the same pieces around.
                if (!basket.HasStillTrayLeft()) continue;

                // One frozen piece pins the whole basket: it cannot be emptied by hand at all
                // until a match somewhere else melts it, so it is not a move that is available
                // now. If a match is what frees it, the match is what this counts - below.
                if (basket.HasFrozenDimsum()) continue;

                // Its own holes are no help in emptying it, and the pieces coming off it can be
                // split across as many baskets as it takes. One basket happening to have exactly
                // the right number of holes was never the requirement.
                int filled = basket.TotalFilledDimsums();
                if (freeSlots - (3 - filled) >= filled) return true;
            }

            return HasReachableMatch();
        }

        /// <summary>
        /// A basket the player can actually drop into: open, and in use by this level.
        /// <see cref="SetUpBaskets"/> deactivates the spares a smaller level does not need without
        /// touching their open flag, so being Displayed is not on its own enough.
        /// </summary>
        private static bool IsPlayableBasket(MDropArea basket)
        {
            return basket != null
                   && basket.gameObject.activeInHierarchy
                   && basket.GetOpenBasket() == DisplayedBasket.Displayed;
        }

        /// <summary>
        /// True when three of one dim sum can still be brought together on a single basket.
        ///
        /// <see cref="HasReadyMatch"/> is not enough on its own. It answers "three of these exist
        /// somewhere", which is the right question for lighting the magnifier button but not for
        /// deciding whether the player can act: on a board with no hole left in it those three
        /// can never be gathered, and calling that a move strands the player with no offer.
        /// </summary>
        private bool HasReachableMatch()
        {
            for (int b = 0; b < _gameBaskets.Count; b++)
            {
                if (!IsPlayableBasket(_gameBaskets[b])) continue;

                MDimSum[] slots = _gameBaskets[b].mDimSums;
                for (int s = 0; s < slots.Length; s++)
                {
                    if (slots[s] == null) continue;
                    if (slots[s].dimsumType == -1) continue;
                    if (CanGatherThree(slots[s].dimsumType)) return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether three of <paramref name="dimsumType"/> can still be gathered onto one basket.
        ///
        /// Every basket is tried as the host rather than just the one holding the most, because
        /// frozen pieces break the tie-break that used to make that safe: the best host is now the
        /// one whose pieces can actually be shifted, which is not always the fullest.
        ///
        /// For a host that already holds some of the type, the question is two conditions deep:
        /// enough movable copies exist elsewhere to make up three, and the host can be opened up
        /// far enough to take them. Opening it up means evicting its other pieces, and an evicted
        /// piece can always go into the slot vacated by one arriving - so the eviction never needs
        /// free space of its own beyond the single hole the board is guaranteed to have by
        /// <see cref="HasAnyMove"/> before this is reached.
        ///
        /// Frozen pieces count where they sit and nowhere else: one already on the host helps the
        /// match along, one anywhere else cannot be brought over, and one on the host that is not
        /// part of the match can never be evicted to make room.
        /// </summary>
        private bool CanGatherThree(int dimsumType)
        {
            foreach (var host in _gameBaskets)
            {
                if (!IsPlayableBasket(host)) continue;

                int heldAtHost = 0;
                int evictable = 0;
                foreach (var dimsum in host.mDimSums)
                {
                    if (dimsum == null || dimsum.dimsumType == -1) continue;

                    if (dimsum.dimsumType == dimsumType) heldAtHost++;
                    else if (!dimsum.IsFrozen) evictable++;
                }

                int need = 3 - heldAtHost;

                // Three already together would have cleared themselves in CheckComplete, so this
                // only happens mid-animation. Either way there is plainly something happening.
                if (need <= 0) return true;

                int movableElsewhere = 0;
                foreach (var other in _gameBaskets)
                {
                    if (other == host || !IsPlayableBasket(other)) continue;

                    foreach (var dimsum in other.mDimSums)
                    {
                        if (dimsum != null && dimsum.dimsumType == dimsumType && !dimsum.IsFrozen)
                        {
                            movableElsewhere++;
                        }
                    }
                }

                if (movableElsewhere < need) continue;

                int freeAtHost = 3 - host.TotalFilledDimsums();
                if (evictable >= need - freeAtHost) return true;
            }

            return false;
        }

        /// <summary>
        /// True when a basket this level uses is still closed, so it can be bought open. Closed,
        /// not Locked: a Locked basket opens by matching the dim sum printed on it and is never
        /// sold, so it is not something the player can be offered here.
        /// </summary>
        private bool HasClosedBasketLeft()
        {
            foreach (var basket in _gameBaskets)
            {
                if (IsClosedBasket(basket)) return true;
            }
            return false;
        }

        private static bool IsClosedBasket(MDropArea basket)
        {
            return basket != null
                   && basket.gameObject.activeInHierarchy
                   && basket.GetOpenBasket() == DisplayedBasket.Closed;
        }

        /// <summary>
        /// The board is stuck mid-level. Two rescues, the player pays for both, and they are
        /// offered in order: a closed basket first, because space is what a stuck board is short
        /// of, then a reshuffle from the out-of-move popup. Either is bought with coins or a
        /// rewarded ad.
        ///
        /// Turning the basket down is not giving up - it is turning down one of two offers, so
        /// the other one follows. Only the out-of-move popup's own Leave button ends the level,
        /// which keeps every way of losing a stuck board on a single route.
        ///
        /// Nothing here reshuffles on its own. A free reshuffle undercuts both offers, and it also
        /// rearranged the board under the player with no explanation of why.
        /// </summary>
        private void HandleNoMoves()
        {
            if (HasClosedBasketLeft())
            {
                ShowUnlockBasketPopup(UnlockStuckBasket, ShowOutOfMove);
                return;
            }

            // No basket left to sell, so a reshuffle is the only thing that can rescue the board -
            // and it is sold, not given. Paying on this popup lands in GrantRevive, which routes an
            // out-of-moves revive to ReviveWithReshuffle.
            ShowOutOfMove();
        }

        /// <summary>
        /// The board the level was dealt has no move in it. The player has not touched anything
        /// yet, so this is the game correcting its own deal - not a rescue it can charge for, and
        /// not something to open "GAME OVER" over. Reshuffles quietly, and if even that cannot
        /// produce a move it leaves the board alone rather than ending a level nobody has played.
        /// </summary>
        private void CheckInitialDealPlayable()
        {
            if (LevelDecided || BoardIsEmpty()) return;
            if (HasAnyMove()) return;

            Debug.LogWarning("[Game] Initial deal has no move; reshuffling before play starts.");
            if (_reshuffleRoutine == null)
            {
                _reshuffleRoutine = StartCoroutine(ReshuffleUntilPlayable(false));
            }
        }

        private Coroutine _reshuffleRoutine;

        /// <summary>
        /// Reshuffles until the board has a move again, waiting for each attempt to actually land.
        ///
        /// <see cref="ReshuffleBoard"/> looks synchronous but is not: every basket rebuilds
        /// itself from a coroutine that only completes a couple of seconds later. Re-checking
        /// immediately therefore re-read the *old*, stuck board every time — which burnt all the
        /// attempts inside a single frame, stacked one pending rebuild per attempt onto every
        /// basket, and then showed out-of-moves even though a perfectly playable board was about
        /// to appear.
        ///
        /// <paramref name="loseIfImpossible"/> separates the two callers: a paid revive has to end
        /// the level if the board genuinely cannot be saved, while a bad opening deal must not.
        /// </summary>
        private IEnumerator ReshuffleUntilPlayable(bool loseIfImpossible)
        {
            for (int attempt = 0; attempt < maxReshuffleAttempts; attempt++)
            {
                // ReshuffleBoard, not PowerUpRefeshItems: this rescue is the game's own doing, so
                // it must not spend the player's refresh power-up - nor, once they have none left,
                // open the buy popup and shuffle nothing at all.
                ReshuffleBoard();

                // Let the rebuild coroutines start, then let them finish before judging the board.
                yield return null;
                while (BoardIsBusy())
                {
                    yield return null;
                }

                // The level can be won or lost while this is still running.
                if (LevelDecided)
                {
                    _reshuffleRoutine = null;
                    yield break;
                }

                if (HasAnyMove())
                {
                    // attempt is zero-based; report how many reshuffles it actually took.
                    GameAnalytics.BoardReshuffled(_gameSetting.currentLevel, attempt + 1, rescued: true);
                    _reshuffleRoutine = null;
                    yield break;
                }
            }

            _reshuffleRoutine = null;

            GameAnalytics.BoardReshuffled(_gameSetting.currentLevel, maxReshuffleAttempts, rescued: false);

            // Deliberately not ShowOutOfMove(): the player already paid for this reshuffle, and
            // re-opening the popup that sold it would charge them a second time for the same
            // rescue. Nothing can rearrange these pieces into a move, so the level really is over.
            if (loseIfImpossible)
            {
                Debug.LogWarning($"[Game] No move after {maxReshuffleAttempts} reshuffles; the board cannot be rescued.");
                ShowLoseConfirm();
                yield break;
            }

            Debug.LogWarning($"[Game] No move after {maxReshuffleAttempts} reshuffles on the opening deal; leaving the board as dealt.");
        }

        // Opens the first still-closed basket. Used when the unlock popup is reached because the
        // board is stuck rather than because the player tapped a particular basket. The test has
        // to be the one HasClosedBasketLeft uses, or the offer appears and opens nothing.
        private void UnlockStuckBasket()
        {
            foreach (var basket in _gameBaskets)
            {
                if (!IsClosedBasket(basket)) continue;

                _soundController.PlayBasketOpenClip();
                basket.SetOpen(DisplayedBasket.Displayed);
                return;
            }
        }

        /// <summary>
        /// A dim sum type to print on a Locked basket's unlock paper, preferring one the player can
        /// already match. The fallbacks are not decoration: the only caller runs from
        /// <c>MDropArea.SetOpen</c> while <see cref="CreateLevel"/> is still filling the baskets, so
        /// on the earlier baskets of a level there is genuinely no triple on the board yet, and
        /// indexing the empty result threw.
        /// </summary>
        public int GetDimsumTypeOnTop()
        {
            MDimSum[] onTopDimsums = GetDimsumReadyOnTop();
            if (onTopDimsums.Length > 0 && onTopDimsums[0] != null) return onTopDimsums[0].dimsumType;

            // No triple yet - any type already on the board is still a reachable target.
            MDimSum[] available = GetAvailableDimsums();
            if (available.Length > 0) return available[Random.Range(0, available.Length)].dimsumType;

            return Random.Range(0, Mathf.Max(1, _gameSetting.currentLevelData.TotalVariation));
        }

        private MDimSum[] GetAvailableDimsums()
        {
            Dictionary<int, MDimSum> availableDimsums = new Dictionary<int, MDimSum>();
            foreach (var basket in _gameBaskets)
            {
                MDimSum[] dimsumTypes = basket.GetAllDimsumTypeInsides();
                for (int i = 0; i < dimsumTypes.Length; i++)
                {
                    if (dimsumTypes[i].dimsumType != -1)
                    {
                        if (!availableDimsums.ContainsKey(dimsumTypes[i].dimsumType))
                        {
                            availableDimsums.Add(dimsumTypes[i].dimsumType, dimsumTypes[i]);
                        }
                    }
                }
            }

            return availableDimsums.Values.ToArray();
        }

        /// <summary>
        /// The three pieces a magnifier or a package should act on, or an empty array when the
        /// board has no triple. This one does allocate, but it only runs when a power-up actually
        /// fires - the caller keeps the array alive across an animation coroutine, so it cannot be
        /// handed a shared buffer.
        /// </summary>
        private MDimSum[] GetDimsumReadyOnTop()
        {
            int type = FindReadyMatchType();
            if (type < 0) return Array.Empty<MDimSum>();

            MDimSum[] targetDimsums = new MDimSum[3];
            int found = 0;
            for (int b = 0; b < _gameBaskets.Count && found < 3; b++)
            {
                MDimSum[] slots = _gameBaskets[b].mDimSums;
                for (int s = 0; s < slots.Length && found < 3; s++)
                {
                    if (slots[s] != null && slots[s].dimsumType == type) targetDimsums[found++] = slots[s];
                }
            }

            return targetDimsums;
        }

        private int[] leftOverBasketLength;

        /// <summary>
        /// Everything still held by the baskets that are about to be rebuilt, plus how much each
        /// one held, so the reshuffle can deal the same number back into it. Both are indexed
        /// against <paramref name="fromBaskets"/> - the caller's Skip/Take arithmetic depends on the
        /// two staying in step, which is why this takes the list rather than finding its own.
        /// </summary>
        private DimsumCombination[] GetLeftOverDimsumCombinations(List<MDropArea> fromBaskets)
        {
            leftOverBasketLength = new int[fromBaskets.Count];
            List<DimsumCombination> combinations = new List<DimsumCombination>();
            for (int i = 0; i < fromBaskets.Count; i++)
            {
                DimsumCombination[] leftDimsums = fromBaskets[i].GetLeftDimsums();
                combinations.AddRange(leftDimsums);
                leftOverBasketLength[i] = leftDimsums.Length;
            }

            return combinations.ToArray();
        }

        /// <summary>
        /// Slot numbers for the four power-ups, matching <c>GameSetting.totalPowerup1..4</c> and
        /// the order of the buttons in the top bar. Named because the mapping is not guessable
        /// from the numbers: the first button is the package, not the magnifier.
        /// </summary>
        public const int PowerupSlotSuckPackage = 1;
        public const int PowerupSlotMagnifier = 2;
        public const int PowerupSlotRefresh = 3;
        public const int PowerupSlotTimer = 4;

        /// <summary>
        /// True while the board holds three of the same dim sum, which is exactly what the
        /// magnifier and the package act on. Deliberately routed through the same
        /// <see cref="GetDimsumReadyOnTop"/> the power-ups themselves use: if the button is lit,
        /// pressing it does something. Any cheaper re-implementation could drift from it and put
        /// the player back to burning a power-up on nothing.
        ///
        /// The null check is load order, not paranoia: the top bar asks this from its own Start,
        /// which runs before the controller has built <c>_gameBaskets</c>. No board yet means no
        /// match yet, so the buttons start greyed and light up on the first poll after the
        /// baskets are filled.
        /// </summary>
        public bool HasReadyMatch => FindReadyMatchType() >= 0;

        /// <summary>
        /// The dim sum type with three or more of it on the board, or -1 when there is none.
        ///
        /// Allocation-free on purpose: the top bar polls this several times a second to decide
        /// whether two of the buttons light up, and the answer is usually "no". Building a
        /// dictionary of lists for that - which is what this used to do - handed the collector a
        /// few dozen dead objects a second on a phone. The board is at most a few dozen slots, so
        /// the plain nested scan costs less than the bookkeeping it replaces.
        ///
        /// <see cref="GetDimsumReadyOnTop"/> is built on this rather than the other way round, so
        /// the lit button and the power-up can never disagree about whether a match exists.
        /// </summary>
        private int FindReadyMatchType()
        {
            if (_gameBaskets == null) return -1;

            for (int b = 0; b < _gameBaskets.Count; b++)
            {
                MDimSum[] slots = _gameBaskets[b].mDimSums;
                for (int s = 0; s < slots.Length; s++)
                {
                    if (slots[s] == null) continue;
                    int type = slots[s].dimsumType;
                    if (type == -1) continue;
                    if (CountOnBoard(type) >= 3) return type;
                }
            }

            return -1;
        }

        private int CountOnBoard(int dimsumType)
        {
            int total = 0;
            for (int b = 0; b < _gameBaskets.Count; b++)
            {
                MDimSum[] slots = _gameBaskets[b].mDimSums;
                for (int s = 0; s < slots.Length; s++)
                {
                    if (slots[s] != null && slots[s].dimsumType == dimsumType) total++;
                }
            }
            return total;
        }

        /// <summary>
        /// True while a power-up effect is playing. Every effect switches
        /// <see cref="powerUpAnimationEffect"/> on when it starts and off again at the end of its
        /// routine, so the object's own activeness already is the answer - there is no second flag
        /// to keep in step with it, and no way for one to be left set if a routine is cut short by
        /// the level ending.
        ///
        /// The top bar greys every power-up button while this holds: the effects animate the same
        /// dim sum the next press would act on, and a second power-up fired into a board that is
        /// mid-rearrange lands on whatever the first one has not finished moving.
        /// </summary>
        public bool PowerupRunning => powerUpAnimationEffect != null
                                      && powerUpAnimationEffect.gameObject.activeInHierarchy;

        /// <summary>
        /// True in the Tutorial1..7 scenes - the names <see cref="Settings.GetNextLevelScene"/>
        /// routes the tutorial levels to.
        /// </summary>
        private bool IsTutorialScene => gameObject.scene.name.StartsWith("Tutorial", StringComparison.Ordinal);

        /// <summary>
        /// Spends one power-up, or opens the buy popup when the player has none. Every power-up
        /// button goes through here, so there is no route that fires an effect without paying
        /// for it. Returns false when the caller should stop.
        /// </summary>
        private bool TryUsePowerup(int slot)
        {
            // The top bar greys the row on its own poll, which leaves a fraction of a second in
            // which a second press still registers. Refused here rather than only in the UI, so
            // no route can spend a power-up into an effect that is still playing - and refused
            // before the empty check, so it cannot be mistaken for having run out.
            if (PowerupRunning) return false;

            // The tutorials are teaching the power-up, not selling it: the press is free there,
            // and the player's stock is left untouched rather than charged or sent to the shop.
            if (IsTutorialScene) return true;

            if (_gameSetting != null && _gameSetting.TrySpendPowerup(slot))
            {
                // The top bar picks the new count up on its own poll, so there is nothing to
                // notify here - see PlayTopBar.
                return true;
            }

            ShowBuyPowerupPopup(slot);
            return false;
        }

        //do power up magnifier
        public void PowerUpMagnifier()
        {
            // Gathered before spending, not after. The top bar greys both match-driven buttons
            // when the board holds no triple, but it re-checks on a poll rather than the instant
            // the board changes, so a press can still land in the gap after the last match went.
            // Charging there costs the player a power-up for a press the UI meant to refuse, and
            // hands the effect nothing to animate. See PowerUpSuckPackage.
            MDimSum[] targetDimsums = GetDimsumReadyOnTop();
            if (targetDimsums.Length == 0) return;

            if (!TryUsePowerup(PowerupSlotMagnifier)) return;

            _soundController.PlayPowerUpClip();
            powerUpAnimationEffect.DoAnimateMagnifier(targetDimsums);
        }

        //do power up reload
        public void PowerUpRefeshItems()
        {
            if (!TryUsePowerup(PowerupSlotRefresh)) return;

            _soundController.PlayPowerUpClip();
            ReshuffleBoard();
        }

        /// <summary>
        /// Rearranges what is left on the board into a fresh deal. The mechanic on its own, with no
        /// price attached - which is not the same as free to the player. Both routes in charge for
        /// it: the refresh power-up in <see cref="PowerUpRefeshItems"/>, and the out-of-move popup,
        /// which sells the rescue before <see cref="ReshuffleUntilPlayable"/> calls this.
        ///
        /// Keeping the mechanic apart from the price is the point. While the stuck-board rescue
        /// went through the power-up it spent the player's refresh without asking - and once they
        /// had none left, TryUsePowerup opened the buy popup instead, so the rescue shuffled
        /// nothing and burnt every attempt against an untouched board.
        /// </summary>
        private void ReshuffleBoard()
        {
            // Every step has to walk the same baskets. This used to gather from all of `baskets`,
            // reset `_gameBaskets`, then redistribute across all of `baskets` again - and a level
            // using fewer baskets than the scene holds leaves the spares deactivated without
            // clearing their Displayed flag, so that last loop called BackToBottom on an inactive
            // object and StartCoroutine threw. Gathering from baskets that are not rebuilt also
            // copied their pieces into the ones that are, while they kept their own.
            List<MDropArea> rebuilding = GetBasketsToRebuild();
            if (rebuilding.Count == 0) return;

            DimsumCombination[] targetDimsums = GetLeftOverDimsumCombinations(rebuilding);
            targetDimsums = ShuffleLevelData(targetDimsums);

            foreach (var basket in _gameBaskets)
            {
                if (basket != null) basket.DrawToTop();
            }

            int skipIndex = 0;
            for (int i = 0; i < rebuilding.Count; i++)
            {
                rebuilding[i].BackToBottom(targetDimsums.Skip(skipIndex).Take(leftOverBasketLength[i]).ToArray());
                skipIndex += leftOverBasketLength[i];
            }

            powerUpAnimationEffect.DoAnimateRefresh();
        }

        // Reused rather than rebuilt: a stuck board can ask for this five times in a row.
        private readonly List<MDropArea> _rebuildBaskets = new();

        /// <summary>
        /// The baskets a reshuffle may touch - open, and actually part of this level.
        /// <see cref="SetUpBaskets"/> deactivates the spares a smaller level does not need but never
        /// clears their open flag, so the active check is the part that keeps a leftover out.
        /// </summary>
        private List<MDropArea> GetBasketsToRebuild()
        {
            _rebuildBaskets.Clear();
            if (_gameBaskets == null) return _rebuildBaskets;

            foreach (var basket in _gameBaskets)
            {
                if (basket == null) continue;
                if (!basket.gameObject.activeInHierarchy) continue;
                if (basket.GetOpenBasket() != DisplayedBasket.Displayed) continue;
                _rebuildBaskets.Add(basket);
            }

            return _rebuildBaskets;
        }

        //do power up suck package
        public void PowerUpSuckPackage()
        {
            // Gathered before spending. A press landing in the poll gap after the board's last
            // triple went used to charge the player, then hand DoAnimateSuckPower an empty array -
            // which threw on positionDimsums[0] a second later, and because the throw skipped the
            // line that switches the effect object off, PowerupRunning stayed true and every
            // power-up button in the row was dead for the rest of the level.
            MDimSum[] targetDimsums = GetDimsumReadyOnTop();
            if (targetDimsums.Length == 0) return;

            if (!TryUsePowerup(PowerupSlotSuckPackage)) return;

            _soundController.PlayPowerUpClip();
            powerUpAnimationEffect.DoAnimateSuckPower(targetDimsums);
        }
        
        //do power up timer
        public void PowerUpTimerDown()
        {
            // Refused before charging, like the match-driven ones: the top bar greys this button
            // while the clock is frozen, and a second freeze bought now would end with the first.
            if (isTimerPause) return;

            if (!TryUsePowerup(PowerupSlotTimer)) return;

            _soundController.PlayPowerUpClip();

            isTimerPause = true;
            powerUpAnimationEffect.DoAnimateFreezeTimer();

            StartCoroutine(RestartTimerAgain());
        }

        private IEnumerator RestartTimerAgain()
        {
            yield return new WaitForSeconds(15f);
            isTimerPause = false;
        }
        
    }
}
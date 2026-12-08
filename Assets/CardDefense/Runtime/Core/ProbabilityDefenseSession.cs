using System;
using System.Collections.Generic;
using CardDefense.Cards;
using CardDefense.Combat;
using CardDefense.Enemies;
using CardDefense.Pooling;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Rules = CardDefense.Core.ProbabilityDefenseRules;

namespace CardDefense.Core
{
    public sealed partial class ProbabilityDefenseSession : MonoBehaviour
    {
        private const string SaveKey = "CardDefense.Probability.Run.v7";
        private const string PreviousSaveKey = "CardDefense.Probability.Run.v5";
        private const string LegacySaveKey = "CardDefense.ActiveRun.v1";
        private const string BestKey = "CardDefense.Probability.BestRound";
#if UNITY_EDITOR
        public void TickForTesting(float seconds) { if (!ended && !RewardPending) Tick(seconds); }
        public void ChooseRewardForTesting(CardSuit suit) => ChooseBossReward((int)suit);
        public int MissionWinsForTesting => missionWins;
        public int AliveForTesting => AliveCount();
        public bool TryStartMissionForTesting()
        {
            if (!CanStartMission) return false;
            StartMission();
            return true;
        }
        public int BossesKilledForTesting => bossesKilled;
        public float[] DamageBySuitForTesting => (float[])effectiveDamage.Clone();

        public static string EditorSaveKey;
#endif
        private string activeSaveKey;
        private readonly List<Piece> pieces = new List<Piece>(32);
        private readonly List<Enemy> enemies = new List<Enemy>(96);
        private readonly Queue<PrototypeVisual> piecePool = new Queue<PrototypeVisual>(32);
        private readonly List<Enemy> hits = new List<Enemy>(7);
        private readonly int[] levels = new int[4];
        private readonly float[] effectiveDamage = new float[4];
        private int bossesKilled, bestRound;
        private MonsterPool pool;
        private LoopPath path;
        private CardTower prefab;
        private CombatEffectSystem effects;
        private Camera boardCamera;
        private Action<Monster, bool, int> release;
        private int gold = Rules.StartingGold, round = 1, spawnIndex, kills, rewardProgress, nextId;
        private float roundTime, spawnTime, saveTimer, displayTimer, speed = 1f;
        private bool ended, ready;
        private Piece selected;
        private string notice;
        private int warningStage;
        private float nextVibration;
        private bool vibration = true;
        private bool sound = true;

        public int Gold => gold;
        public int Round => round;
        public int Kills => kills;
        public int PieceCount => pieces.Count;
        public int RewardProgress => rewardProgress;
        public bool Ended => ended;
        public int UpgradeLevel(CardSuit suit) => levels[(int)suit];

        private sealed class Piece
        {
            public int Id, Shots;
            public PokerHand Hand;
            public CardSuit Suit;
            public float AttackWait;
            public Vector2 Goal;
            public bool Moving;
            public PrototypeVisual Visual;
            public SpriteRenderer Actor;
            public PokerAttackerCatalog.Character Character;
            public PokerMonsterWalkCatalog.Walk Animation;
            public float AnimationTime;
            public bool Highlighted;
        }

        private sealed class Enemy
        {
            public Monster Monster;
            public CardSuit Suit;
            public EnemyKind Kind;
            public int VisualRound;
        }

        public void Configure(LoopPath loop, MonsterPool monsterPool, Monster monsterPrefab,
            CardTower towerPrefab, Transform uiRoot, Font font, GameBalanceConfig config)
        {
            path = loop;
            pool = monsterPool;
            prefab = towerPrefab;
            boardCamera = Camera.main;
            release = ReleaseEnemy;
            activeSaveKey = SaveKey;
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(EditorSaveKey)) activeSaveKey = EditorSaveKey;
#endif
            vibration = PlayerPrefs.GetInt("CardDefense.Settings.Vibration", 1) != 0;
            sound = PlayerPrefs.GetInt("CardDefense.Settings.Sfx", 1) != 0;
            pool.Configure(monsterPrefab, config.monsterPrewarmCount);
            for (int i = 0; i < 16; i++) piecePool.Enqueue(CreatePieceVisual());
            ConfigureBoard();
            effects = gameObject.AddComponent<CombatEffectSystem>();
            effects.Configure(32);
            effects.ConfigureAuthoredEffects(PokerAttackerCatalog.Load());
            effects.SetAudio(sound, PlayerPrefs.GetFloat("CardDefense.Settings.SfxVolume", .8f));
            ConfigureHud(uiRoot, font);
            Restore();
            ready = true;
            if (migratedSave)
            {
                Save();
                PlayerPrefs.SetInt(activeSaveKey + ".Migrated", 1);
                PlayerPrefs.Save();
            }
            UpdateRecord();
            if (RewardPending) Time.timeScale = 0f;
            UpdateHud();
        }

        private void Update()
        {
            if (!ready) return;
            FitCamera();
            if (!ended)
            {
                HandlePointer();
                if (!RewardPending) Tick(Time.deltaTime);
                UpdateAttackers(Mathf.Min(Time.deltaTime, Time.unscaledDeltaTime * 2f));
                saveTimer += Time.unscaledDeltaTime;
                if (saveTimer >= 5f) { saveTimer = 0f; Save(); }
            }
            displayTimer -= Time.unscaledDeltaTime;
            if (displayTimer <= 0f) { displayTimer = .15f; UpdateHud(); }
        }

        private void Tick(float dt)
        {
            for (int i = enemies.Count - 1; i >= 0; i--) enemies[i].Monster.Simulate(dt);
            roundTime += dt;
            if (Rules.HasBoss(round) && !bossCleared && roundTime > Rules.BossDeadline)
            {
                Finish("정규 보스 제한 시간 초과");
                return;
            }
            TickMission(dt);
            if (ended) return;
            spawnTime -= dt;
            int count = Rules.NormalCount(round) + (Rules.HasBoss(round) ? 1 : 0);
            if (spawnIndex < count && spawnTime <= 0f)
            {
                SpawnWaveEnemy(round, spawnIndex++);
                spawnTime += Rules.SpawnSeconds;
                if (CheckDefeat()) return;
            }
            foreach (Piece piece in pieces)
            {
                if (piece.Moving)
                {
                    AdvanceMove(piece, dt);
                    continue;
                }
                piece.AttackWait = Mathf.Max(0, piece.AttackWait - dt);
                if (piece.AttackWait > 0f) continue;
                Enemy target = PreferredEnemy(piece, null);
                if (target == null) continue;
                piece.AttackWait = AttackInterval(piece.Suit);
                piece.Shots = (piece.Shots + 1) % 4;
                Attack(piece, target);
                if (RewardPending) { Save(); return; }
            }
            if (roundTime >= Rules.RoundSeconds && spawnIndex == count &&
                (!Rules.HasBoss(round) || bossCleared))
            {
                AdvanceRound();
            }
        }

        private void SpawnWaveEnemy(int wave, int index)
        {
            bool boss = index == Rules.NormalCount(wave);
            Enemy enemy = SpawnEnemy(Rules.Health(wave, boss), Rules.SpawnSuit(wave, index),
                boss ? EnemyKind.RegularBoss : EnemyKind.Normal, wave);
            if (boss) regularBoss = enemy;
        }

        private Enemy SpawnEnemy(float health, CardSuit suit, EnemyKind kind, int visualRound = 0)
        {
            bool boss = kind != EnemyKind.Normal;
            Monster monster = pool.Get();
            monster.Spawn(path, boss ? MonsterArchetype.Boss : visualRound == 40 ? MonsterArchetype.Tank : MonsterArchetype.Normal,
                health, boss ? .9f : 1.6f, 0, release);
            return AddEnemy(monster, suit, kind, visualRound);
        }

        private Enemy AddEnemy(Monster monster, CardSuit suit, EnemyKind kind, int visualRound)
        {
            var visual = monster.GetComponent<PrototypeVisual>();
            if (visual != null) visual.SetPokerMonsterWalk(MonsterWalkKey(suit, kind, visualRound, monster.Archetype));
            Transform badgeObject = monster.transform.Find("ProbabilitySuit");
            TextMesh badge = badgeObject != null ? badgeObject.GetComponent<TextMesh>() :
                BoardLabel(monster.transform, "ProbabilitySuit", new Vector3(0, -.55f, -.2f), .22f, 20);
            badge.text = Symbols[(int)suit];
            badge.color = SuitColors[(int)suit];
            badge.gameObject.SetActive(true);
            var enemy = new Enemy { Monster = monster, Suit = suit, Kind = kind, VisualRound = visualRound };
            enemies.Add(enemy);
            return enemy;
        }

        private static string MonsterWalkKey(CardSuit suit, EnemyKind kind, int visualRound, MonsterArchetype archetype)
        {
            if (kind == EnemyKind.MissionBoss) return "Mission_Boss_Joker";
            if (kind == EnemyKind.RegularBoss)
            {
                switch (visualRound)
                {
                    case 20: return "Boss_020_Jack_Spades";
                    case 60: return "Boss_060_Queen_Diamonds";
                    case 80: return "Boss_080_King_Hearts";
                    case 100: return "Boss_100_Red_Spade_Chip";
                    case 120: return "Boss_120_Green_Club_Chip";
                    case 140: return "Boss_140_Black_Gold_Diamond_Chip";
                    case 160: return "Boss_160_Blue_King_Spades";
                    case 180: return "Boss_180_Crimson_Ace_Hearts";
                    default: return "Boss_200_Black_Gold_Ace_Spades";
                }
            }
            if (archetype == MonsterArchetype.Tank) return "Round_040_Purple_Chip";
            switch (suit)
            {
                case CardSuit.Diamond: return "Normal_Ace_Diamonds";
                case CardSuit.Heart: return "Normal_Ace_Hearts";
                case CardSuit.Club: return "Normal_Ace_Clubs";
                default: return "Normal_Ace_Spades";
            }
        }

        private void ReleaseEnemy(Monster monster, bool defeated, int ignoredReward)
        {
            int index = 0;
            while (index < enemies.Count && enemies[index].Monster != monster) index++;
            if (index == enemies.Count) return;
            enemies.RemoveAt(index);
            pool.Release(monster);
        }

        private int AliveCount()
        {
            int count = 0;
            foreach (Enemy enemy in enemies) if (enemy.Monster.IsAlive) count++;
            return count;
        }

        private PrototypeVisual CreatePieceVisual()
        {
            CardTower tower = Instantiate(prefab, transform);
            tower.enabled = false;
            tower.gameObject.SetActive(false);
            return tower.GetComponent<PrototypeVisual>();
        }

        public bool TrySummon()
        {
            if (ended || RewardPending || gold < Rules.SummonCost) return false;
            PokerHand hand = Rules.RollHand(UnityEngine.Random.Range(0, 100000));
            var suit = (CardSuit)UnityEngine.Random.Range(0, 4);
            gold -= Rules.SummonCost;
            AddPiece(SummonPoint, hand, suit);
            notice = Symbols[(int)suit] + " " + PokerHandInfo.KoreanName(hand) + " 소환";
            return true;
        }

#if UNITY_EDITOR
        public bool SummonForTesting(int x, int y, PokerHand hand, CardSuit suit)
        {
            if (ended || gold < Rules.SummonCost || !DestinationAllowed(Center(x, y))) return false;
            gold -= Rules.SummonCost;
            AddPiece(Center(x, y), hand, suit);
            return true;
        }

        public bool MoveForTesting(int x, int y, int targetX, int targetY) =>
            OrderMove(PickPiece(Center(x, y), null), Center(targetX, targetY));
        public Vector2 PiecePositionForTesting(int index) => pieces[index].Visual.transform.position;
        public Vector2 PieceGoalForTesting(int index) => pieces[index].Goal;
        public bool MoveGroupForTesting(Vector2 goal, params int[] indexes)
        {
            ClearSelection();
            foreach (int index in indexes) Select(pieces[index]);
            return OrderSelection(goal);
        }
        public void FundForTesting(int amount) => gold += amount;
#endif

        private Piece AddPiece(Vector2 position, PokerHand hand, CardSuit suit, int id = 0)
        {
            PrototypeVisual visual = piecePool.Count > 0 ? piecePool.Dequeue() : CreatePieceVisual();
            visual.transform.position = position;
            visual.gameObject.SetActive(true);
            visual.SetCard(new PlayingCard(suit, CardRank.Ace), hand, true, Symbols[(int)suit]);
            // Suit is carried by every hand. Replace the legacy rank and fusion captions.
            visual.transform.Find("CardLabel").GetComponent<TextMesh>().text = Symbols[(int)suit];
            visual.transform.Find("CardFusionLabel").GetComponent<TextMesh>().text = "";
            visual.SetSelected(false);
            if (id <= 0) id = ++nextId;
            nextId = Mathf.Max(nextId, id);
            var piece = new Piece { Id = id, Goal = position, Hand = hand, Suit = suit, Visual = visual };
            ConfigureAttacker(piece);
            pieces.Add(piece);
            return piece;
        }

        private void Sell()
        {
            if (ended || RewardPending || selected == null) return;
            selection.Remove(selected);
            pieces.Remove(selected);
            selected.Visual.gameObject.SetActive(false);
            piecePool.Enqueue(selected.Visual);
            selected = selection.Count == 0 ? null : selection[selection.Count - 1];
            gold += Rules.SaleGold;
            UpdateHud();
        }

        public bool TryUpgrade(CardSuit suit)
        {
            int index = (int)suit;
            if (ended || RewardPending || index < 0 || index >= levels.Length) return false;
            int cost = Rules.UpgradeCost(levels[index]);
            if (cost <= 0 || gold < cost) return false;
            gold -= cost;
            levels[index]++;
            return true;
        }

        private void Finish(string reason)
        {
            ended = true;
            ClearSelection();
            PlayerPrefs.DeleteKey(activeSaveKey);
            PlayerPrefs.Save();
            notice = "패배 · " + reason + "\n이번 R" + round + " / 개인 최고 R" + bestRound;
            Time.timeScale = 0f;
            UpdateHud();
        }

        private void Restart()
        {
            PlayerPrefs.DeleteKey(activeSaveKey);
            PlayerPrefs.Save();
            ready = false;
            Time.timeScale = 1f;
            SceneManager.LoadScene(gameObject.scene.name);
        }

        private void OnApplicationPause(bool paused) { if (paused) Save(); }
        private void OnApplicationFocus(bool focused) { if (!focused) Save(); }
        private void OnApplicationQuit() => Save();
    }
}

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
        private const string SaveKey = "CardDefense.Probability.Run.v5";
        private const string BestKey = "CardDefense.Probability.BestRound";
#if UNITY_EDITOR
        public void TickForTesting(float seconds) { if (!ended && !bossRewardPending) Tick(seconds); }
        public void ChooseRewardForTesting(CardSuit suit) => ChooseBossReward((int)suit);
        public int MissionWinsForTesting => missionWins;
        public int StoredRewardsForTesting => rewards.Count;
        public int AliveForTesting => AliveCount();
        public bool PlaceRewardForTesting(int x, int y)
        {
            if (ended || bossRewardPending || rewards.Count == 0 ||
                pieces.Count >= Rules.Capacity || !Rules.Fits(x, y, occupancy)) return false;
            BeginRewardPlacement();
            preview = new Vector2Int(x, y);
            Confirm();
            return true;
        }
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
        private readonly int[,] occupancy = new int[12, 12];
        private readonly List<Piece> pieces = new List<Piece>(Rules.Capacity);
        private readonly List<Enemy> enemies = new List<Enemy>(96);
        private readonly Queue<PrototypeVisual> piecePool = new Queue<PrototypeVisual>(Rules.Capacity);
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
        private bool ended, placement, ready;
        private Piece selected;
        private Vector2Int? preview;
        private Vector2 pointerStart;
        private Piece dragged;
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
            public int Id, X, Y, Shots;
            public PokerHand Hand;
            public CardSuit Suit;
            public float AttackWait, MoveWait;
            public PrototypeVisual Visual;
            public bool Highlighted;
        }

        private sealed class Enemy
        {
            public Monster Monster;
            public CardSuit Suit;
            public EnemyKind Kind;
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
            for (int i = 0; i < Rules.Capacity; i++) piecePool.Enqueue(CreatePieceVisual());
            ConfigureBoard();
            effects = gameObject.AddComponent<CombatEffectSystem>();
            effects.Configure(32);
            effects.SetAudio(sound, PlayerPrefs.GetFloat("CardDefense.Settings.SfxVolume", .8f));
            ConfigureHud(uiRoot, font);
            Restore();
            ready = true;
            UpdateRecord();
            if (bossRewardPending) Time.timeScale = 0f;
            UpdateHud();
        }

        private void Update()
        {
            if (!ready) return;
            FitCamera();
            if (!ended)
            {
                HandlePointer();
                if (!bossRewardPending) Tick(Time.deltaTime);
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
                piece.MoveWait = Mathf.Max(0, piece.MoveWait - dt);
                piece.AttackWait = Mathf.Max(0, piece.AttackWait - dt);
                if (piece.AttackWait > 0f) continue;
                Enemy target = PreferredEnemy(piece, null);
                if (target == null) continue;
                piece.AttackWait = Rules.AttackSeconds;
                piece.Shots = (piece.Shots + 1) % 4;
                Attack(piece, target);
                if (bossRewardPending) { Save(); return; }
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
                boss ? EnemyKind.RegularBoss : EnemyKind.Normal, wave == 40);
            if (boss) regularBoss = enemy;
        }

        private Enemy SpawnEnemy(float health, CardSuit suit, EnemyKind kind, bool elite = false)
        {
            bool boss = kind != EnemyKind.Normal;
            Monster monster = pool.Get();
            monster.Spawn(path, boss ? MonsterArchetype.Boss : elite ? MonsterArchetype.Tank : MonsterArchetype.Normal,
                health, boss ? .9f : 1.6f, 0, release);
            return AddEnemy(monster, suit, kind);
        }

        private Enemy AddEnemy(Monster monster, CardSuit suit, EnemyKind kind)
        {
            Transform badgeObject = monster.transform.Find("ProbabilitySuit");
            TextMesh badge = badgeObject != null ? badgeObject.GetComponent<TextMesh>() :
                BoardLabel(monster.transform, "ProbabilitySuit", new Vector3(0, -.55f, -.2f), .22f, 20);
            badge.text = Symbols[(int)suit];
            badge.color = SuitColors[(int)suit];
            badge.gameObject.SetActive(true);
            var enemy = new Enemy { Monster = monster, Suit = suit, Kind = kind };
            enemies.Add(enemy);
            return enemy;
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

        public bool TrySummon(int x, int y)
        {
            if (ended || bossRewardPending || gold < Rules.SummonCost || pieces.Count >= Rules.Capacity ||
                !Rules.Fits(x, y, occupancy)) return false;
            PokerHand hand = Rules.RollHand(UnityEngine.Random.Range(0, 100000));
            var suit = (CardSuit)UnityEngine.Random.Range(0, 4);
            gold -= Rules.SummonCost;
            selected = AddPiece(x, y, hand, suit);
            return true;
        }

#if UNITY_EDITOR
        public bool SummonForTesting(int x, int y, PokerHand hand, CardSuit suit)
        {
            if (ended || gold < Rules.SummonCost || pieces.Count >= Rules.Capacity ||
                !Rules.Fits(x, y, occupancy)) return false;
            gold -= Rules.SummonCost;
            AddPiece(x, y, hand, suit);
            return true;
        }

        public bool MoveForTesting(int x, int y, int targetX, int targetY) =>
            TryMove(PieceAt(x, y), targetX, targetY);
#endif

        private Piece AddPiece(int x, int y, PokerHand hand, CardSuit suit)
        {
            PrototypeVisual visual = piecePool.Dequeue();
            visual.transform.position = Center(x, y);
            visual.gameObject.SetActive(true);
            visual.SetCard(new PlayingCard(suit, CardRank.Ace), hand, true, Symbols[(int)suit]);
            // Suit is carried by every hand. Replace the legacy rank and fusion captions.
            visual.transform.Find("CardLabel").GetComponent<TextMesh>().text = Symbols[(int)suit];
            visual.transform.Find("CardFusionLabel").GetComponent<TextMesh>().text = "";
            visual.SetSelected(false);
            var piece = new Piece { Id = ++nextId, X = x, Y = y, Hand = hand, Suit = suit, Visual = visual };
            pieces.Add(piece);
            Occupy(piece, piece.Id);
            return piece;
        }

        private void Occupy(Piece piece, int id)
        {
            for (int dy = 0; dy < 2; dy++)
                for (int dx = 0; dx < 2; dx++)
                    occupancy[piece.X + dx, piece.Y + dy] = id;
        }

        private bool TryMove(Piece piece, int x, int y)
        {
            if (piece == null || piece.MoveWait > 0f || (piece.X == x && piece.Y == y) ||
                !Rules.Fits(x, y, occupancy, piece.Id)) return false;
            Occupy(piece, 0);
            piece.X = x;
            piece.Y = y;
            piece.MoveWait = 2f;
            Occupy(piece, piece.Id);
            piece.Visual.transform.position = Center(x, y);
            return true;
        }

        private void Sell()
        {
            if (ended || selected == null || placement || preview.HasValue) return;
            Occupy(selected, 0);
            pieces.Remove(selected);
            selected.Visual.gameObject.SetActive(false);
            piecePool.Enqueue(selected.Visual);
            selected = null;
            dragged = null;
            gold += Rules.SaleGold;
            UpdateHud();
        }

        public bool TryUpgrade(CardSuit suit)
        {
            int index = (int)suit;
            if (ended || bossRewardPending || index < 0 || index >= levels.Length) return false;
            int cost = Rules.UpgradeCost(levels[index]);
            if (cost <= 0 || gold < cost) return false;
            gold -= cost;
            levels[index]++;
            return true;
        }

        private void Finish(string reason)
        {
            ended = true;
            CancelPreview();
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

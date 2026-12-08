using System.Collections;
using CardDefense.Cards;
using CardDefense.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace CardDefense.Tests
{
    public sealed class ProbabilityDefenseTests
    {
        private const string Key = "CardDefense.Tests.Probability.Run.v5";

        [UnitySetUp]
        public IEnumerator Load()
        {
            Time.timeScale = 1f;
            ProbabilityDefenseSession.EditorSaveKey = Key;
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.DeleteKey(Key + ".BestRound");
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            Time.timeScale = 1f;
            var session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            if (session != null) Object.Destroy(session.gameObject);
            yield return null;
            PlayerPrefs.DeleteKey(Key);
            ProbabilityDefenseSession.EditorSaveKey = null;
        }

        [UnityTest]
        public IEnumerator AuthoredAttackEffectsAnimateAndReturnToThePool()
        {
            var effects = Object.FindObjectOfType<CardDefense.Combat.CombatEffectSystem>();
            var catalog = PokerAttackerCatalog.Load();
            Vector3 target = new Vector3(4, 2, 0);
            var instances = new SpriteRenderer[4];
            foreach (CardSuit suit in System.Enum.GetValues(typeof(CardSuit)))
            {
                var character = catalog.ForSuit(suit);
                Assert.IsNotNull(character.attackEffect);
                Assert.IsTrue(effects.PlayAuthoredAttack(suit, Vector3.zero, target));
                var instance = GameObject.Find(character.attackEffect.name + "(Clone)");
                Assert.IsNotNull(instance);
                var renderer = instance.GetComponent<SpriteRenderer>();
                instances[(int)suit] = renderer;
                Assert.AreEqual(character.effectTravelSeconds > 0f ? 0f : target.x, instance.transform.position.x, .001f);
            }
            var visible = new bool[4];
            float end = Time.time + .8f;
            while (Time.time < end)
            {
                yield return null;
                for (int i = 0; i < instances.Length; i++)
                    visible[i] |= instances[i].gameObject.activeSelf && instances[i].sprite != null;
            }
            CollectionAssert.AreEqual(new[] { true, true, true, true }, visible);
            yield return new WaitForSeconds(.1f);
            foreach (CardSuit suit in System.Enum.GetValues(typeof(CardSuit)))
                Assert.IsNull(GameObject.Find(catalog.ForSuit(suit).attackEffect.name + "(Clone)"));
        }

        [UnityTest]
        public IEnumerator AuthoredAttackersAnimateAndUseTheirOwnAttackSounds()
        {
            var catalog = PokerAttackerCatalog.Load();
            Assert.IsNotNull(catalog);
            Assert.IsNotNull(catalog.SpriteMaterial);
            foreach (CardSuit suit in System.Enum.GetValues(typeof(CardSuit)))
            {
                var actor = catalog.ForSuit(suit);
                Assert.IsNotNull(actor.sound);
                Assert.Greater(actor.sound.samples, 0);
                foreach (var clip in new[] { actor.move, actor.attack })
                {
                    Assert.Greater(clip.duration, 0f);
                    Assert.AreEqual(clip.frames.Length, clip.times.Length);
                    foreach (Sprite frame in clip.frames) Assert.IsNotNull(frame);
                    Assert.AreNotSame(clip.Sample(0f), clip.Sample(clip.times[1]));
                }
            }
            var session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            var effects = Object.FindObjectOfType<CardDefense.Combat.CombatEffectSystem>();
            effects.SetAudio(true, .5f);
            Assert.IsTrue(session.SummonForTesting(2, 10, PokerHand.High, CardSuit.Spade));
            var actorRenderer = GameObject.Find("AttackerSprite").GetComponent<SpriteRenderer>();
            StringAssert.StartsWith("CardThrower_Move_", actorRenderer.sprite.name);
            Assert.IsTrue(session.MoveForTesting(2, 10, 3, 10));
            float deadline = Time.realtimeSinceStartup + 5f;
            while (effects.LastPieceAttackSound == null && Time.realtimeSinceStartup < deadline)
            {
                session.TickForTesting(.1f);
                yield return null;
            }
            Assert.AreSame(catalog.ForSuit(CardSuit.Spade).sound, effects.LastPieceAttackSound);
            StringAssert.StartsWith("CardThrower_Attack_", actorRenderer.sprite.name);
            Assert.IsNotNull(GameObject.Find("CardThrower_AttackFX(Clone)"));
        }

        [UnityTest]
        public IEnumerator DesignerWalkPlaysOnSpawnedMonsterAndRestoresByKind()
        {
            var session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            var normal = Object.FindObjectOfType<CardDefense.Enemies.Monster>();
            Assert.IsNotNull(normal);
            var renderer = normal.GetComponent<SpriteRenderer>();
            Sprite first = renderer.sprite;
            StringAssert.StartsWith("Normal_Ace_", first.name);
            float expires = Time.realtimeSinceStartup + 2f;
            while (renderer.sprite == first && Time.realtimeSinceStartup < expires) yield return null;
            Assert.AreNotSame(first, renderer.sprite);
            session.Save();
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            normal = Object.FindObjectOfType<CardDefense.Enemies.Monster>();
            StringAssert.StartsWith("Normal_Ace_", normal.GetComponent<SpriteRenderer>().sprite.name);

            PlayerPrefs.SetString(Key, "{\"version\":5,\"round\":41,\"spawnTime\":0.75,\"levels\":[0,0,0,0],\"pieces\":[],\"enemies\":[" +
                "{\"kind\":0,\"visualRound\":40,\"monster\":{\"Archetype\":2,\"Health\":70,\"MaxHealth\":70,\"MoveSpeed\":1.6}}," +
                "{\"kind\":2,\"monster\":{\"Archetype\":4,\"Health\":100,\"MaxHealth\":100,\"MoveSpeed\":0.9}}]}");
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            var sprites = System.Array.ConvertAll(Object.FindObjectsOfType<CardDefense.Enemies.Monster>(),
                monster => monster.GetComponent<SpriteRenderer>().sprite.name);
            CollectionAssert.Contains(sprites, "Round_040_Purple_Chip");
            CollectionAssert.Contains(sprites, "Mission_Boss_Joker");
        }

        [UnityTest]
        public IEnumerator DefaultSceneMigratesSlotsAndRestoresMovement()
        {
            var session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            Assert.AreEqual(40, session.Gold);
            Assert.IsNull(GameObject.Find("MergeButton"));
            Assert.IsNotNull(GameObject.Find("SuitUpgrade0").GetComponent<Button>());
            PlayerPrefs.SetString(Key, "{\"version\":5,\"round\":2,\"gold\":20,\"levels\":[0,0,1,0],\"pieces\":[{\"x\":2,\"y\":2}],\"enemies\":[]}");
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            Vector2 original = session.PiecePositionForTesting(0);
            Assert.AreEqual(-3f, original.x);
            Assert.IsTrue(session.MoveForTesting(2, 2, 4, 2));
            session.TickForTesting(.25f);
            Vector2 position = session.PiecePositionForTesting(0);
            Assert.AreEqual(1f, position.x - original.x, .001f);
            Vector2 goal = session.PieceGoalForTesting(0);
            session.Save();
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            yield return null;
            session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            Assert.AreEqual(20, session.Gold);
            Assert.AreEqual(1, session.PieceCount);
            Assert.AreEqual(1, session.UpgradeLevel(CardSuit.Heart));
            Assert.Less(Vector2.Distance(goal, session.PieceGoalForTesting(0)), .001f);
            Assert.Less(Vector2.Distance(position, session.PiecePositionForTesting(0)), .6f);
        }

        [UnityTest]
        public IEnumerator UnlimitedSummonsAndSuitRallySupportThreeHundredPieces()
        {
            string crowd = string.Join(",", System.Linq.Enumerable.Repeat(
                "{\"kind\":0,\"monster\":{\"Health\":10000,\"MaxHealth\":10000,\"MoveSpeed\":1.6}}", 79));
            PlayerPrefs.SetString(Key, "{\"version\":7,\"round\":1,\"spawnIndex\":25,\"gold\":40," +
                "\"levels\":[0,0,0,0],\"enemies\":[" + crowd + "]}");
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            var session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            session.FundForTesting(2960);
            for (int i = 0; i < 2; i++) Assert.IsTrue(session.TrySummon());
            for (int i = 2; i < 300; i++)
                Assert.IsTrue(session.SummonForTesting(5, 9, PokerHand.High, (CardSuit)(i % 4)));
            Assert.AreEqual(300, session.PieceCount);
            var random = Random.state;
            Assert.IsFalse(session.TrySummon());
            Assert.AreEqual(random, Random.state);
            Vector2 original = session.PiecePositionForTesting(4);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            session.RallySuit(CardSuit.Spade);
            double rallyMs = timer.Elapsed.TotalMilliseconds;
            Assert.Greater(session.PieceGoalForTesting(4).y, 5.2f);
            Assert.AreEqual(session.PiecePositionForTesting(5), session.PieceGoalForTesting(5));
            Assert.AreEqual(original, session.PiecePositionForTesting(4));
            timer.Restart();
            for (int i = 0; i < 120; i++) session.TickForTesting(.05f);
            Assert.AreEqual(79, session.AliveForTesting);
            Assert.Greater(System.Linq.Enumerable.Sum(session.DamageBySuitForTesting), 0f);
            Vector2 established = session.PiecePositionForTesting(4);
            Assert.AreEqual(session.PieceGoalForTesting(4), established);
            session.RallySuit(CardSuit.Spade);
            Assert.AreEqual(established, session.PieceGoalForTesting(4));
            TestContext.WriteLine("300 pieces / 79 enemies. Rally ms=" + rallyMs +
                " 120 simulation steps ms=" + timer.Elapsed.TotalMilliseconds);
            Assert.IsFalse(session.MoveGroupForTesting(new Vector2(5, 6), 5, 6));
            Assert.IsTrue(session.MoveGroupForTesting(new Vector2(2.25f, 1.75f), 5, 6));
            Assert.AreEqual(new Vector2(2.25f, 1.75f), session.PieceGoalForTesting(5));
            Assert.AreEqual(session.PieceGoalForTesting(5), session.PieceGoalForTesting(6));
            yield return null;
        }

        [UnityTest]
        public IEnumerator FourMixedHighCardsEarnTwentyKillsByRoundThree()
        {
            yield return TestFourHighCards(true);
        }

        [UnityTest]
        public IEnumerator FourSameSuitHighCardsEarnTwentyKillsByRoundThree()
        {
            yield return TestFourHighCards(false);
        }

        private static IEnumerator TestFourHighCards(bool mixed)
        {
            var session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            Assert.IsTrue(session.SummonForTesting(2, 10, PokerHand.High, CardSuit.Spade));
            Assert.IsTrue(session.SummonForTesting(4, 10, PokerHand.High, mixed ? CardSuit.Diamond : CardSuit.Spade));
            Assert.IsTrue(session.SummonForTesting(6, 10, PokerHand.High, mixed ? CardSuit.Heart : CardSuit.Spade));
            Assert.IsTrue(session.SummonForTesting(8, 10, PokerHand.High, mixed ? CardSuit.Club : CardSuit.Spade));
            float previousCapture = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = .05f;
                Time.timeScale = 4f;
                while (session.Round < 4 && !session.Ended) yield return null;
                TestContext.WriteLine("Mixed=" + mixed + " kills=" + session.Kills + " gold=" + session.Gold);
                Assert.GreaterOrEqual(session.Kills, 20);
                Assert.AreEqual(session.Kills / 10 * 5, session.Gold);
                while (session.Round < 5 && !session.Ended) yield return null;
                Assert.AreEqual(5, session.Round);
            }
            finally { Time.captureDeltaTime = previousCapture; Time.timeScale = 1f; }
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator RoundFortyCarriesEnemiesAndBossTimeoutEndsRun()
        {
            PlayerPrefs.SetString(Key, "{\"version\":5,\"round\":40,\"roundTime\":23.9,\"spawnIndex\":24,\"levels\":[0,0,0,0],\"pieces\":[],\"enemies\":[]}");
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            var session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            session.TickForTesting(.2f);
            Assert.AreEqual(41, session.Round);
            var monster = Object.FindObjectOfType<CardDefense.Enemies.Monster>();
            Assert.AreEqual(ProbabilityDefenseRules.Health(40, false), monster.MaxHealth, .01f);
            Assert.AreEqual(41, PlayerPrefs.GetInt(Key + ".BestRound"));

            PlayerPrefs.SetString(Key, "{\"version\":5,\"round\":60,\"roundTime\":59.9,\"spawnIndex\":25,\"levels\":[0,0,0,0],\"pieces\":[],\"enemies\":[]}");
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            session.TickForTesting(.2f);
            Assert.IsTrue(session.Ended);
            Assert.AreEqual(60, PlayerPrefs.GetInt(Key + ".BestRound"));
        }

        [UnityTest]
        public IEnumerator PendingRewardSurvivesReloadAndAdvancesPastTwoHundredOnce()
        {
            PlayerPrefs.SetString(Key, "{\"version\":5,\"round\":199,\"roundTime\":23.9,\"spawnIndex\":25,\"levels\":[0,0,0,0],\"pieces\":[],\"enemies\":[]}");
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            var session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            session.TickForTesting(.2f);
            Assert.AreEqual(200, session.Round);
            PlayerPrefs.SetString(Key, "{\"version\":5,\"round\":200,\"roundTime\":34,\"spawnIndex\":26,\"bossCleared\":true,\"bossRewardPending\":true,\"levels\":[0,0,0,0],\"pieces\":[],\"enemies\":[]}");
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            Assert.AreEqual(0, Time.timeScale);
            GameObject.Find("RewardSuit2").GetComponent<Button>().onClick.Invoke();
            Assert.AreEqual(200, session.Round);
            Assert.AreEqual(1, session.PieceCount);
            Assert.AreEqual(0f, Time.timeScale);
            Assert.IsFalse(session.TrySummon());
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            Assert.AreEqual(1, session.PieceCount);
            Assert.IsNull(GameObject.Find("RewardSuit2"));
            GameObject.Find("AugmentOption3").GetComponent<Button>().onClick.Invoke();
            Assert.AreEqual(201, session.Round);
            session.ChooseRewardForTesting(CardSuit.Club);
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            Assert.AreEqual(201, Object.FindObjectOfType<ProbabilityDefenseSession>().Round);
            Assert.AreEqual(1, Object.FindObjectOfType<ProbabilityDefenseSession>().PieceCount);
            Assert.AreEqual(20, Object.FindObjectOfType<ProbabilityDefenseSession>().GoldRewardsForTesting);
        }

        [UnityTest]
        public IEnumerator AugmentSuitSelectionRestoresAndEnforcesCaps()
        {
            PlayerPrefs.SetString(Key, "{\"version\":8,\"round\":100,\"roundTime\":25,\"spawnIndex\":26," +
                "\"bossCleared\":true,\"augmentPending\":true,\"bonusGoldRewards\":13," +
                "\"speedAugments\":[5,4,5,5],\"damageAugments\":[5,5,5,5]," +
                "\"levels\":[0,0,0,0],\"pieces\":[],\"enemies\":[]}");
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            Assert.IsFalse(GameObject.Find("AugmentOption2").GetComponent<Button>().interactable);
            GameObject.Find("AugmentOption1").GetComponent<Button>().onClick.Invoke();
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            Assert.AreEqual(0f, Time.timeScale);
            Assert.IsNull(GameObject.Find("AugmentSuit0"));
            GameObject.Find("AugmentSuit1").GetComponent<Button>().onClick.Invoke();
            var session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            Assert.AreEqual(101, session.Round);
            Assert.AreEqual(.8f / 1.30f, session.AttackIntervalForTesting(CardSuit.Diamond), .0001f);
            Assert.AreEqual(13, session.GoldRewardsForTesting);
        }

        [UnityTest]
        public IEnumerator MissionAndRegularBossCoexistAndBothCountTowardLimit()
        {
            const string enemy = "{\"suit\":0,\"kind\":0,\"monster\":{\"Health\":22,\"MaxHealth\":22,\"MoveSpeed\":1.6}}";
            string crowd = string.Join(",", System.Linq.Enumerable.Repeat(enemy, 78));
            PlayerPrefs.SetString(Key, "{\"version\":5,\"round\":20,\"roundTime\":18.5,\"spawnTime\":0.25," +
                "\"spawnIndex\":25,\"missionCooldown\":0,\"levels\":[0,0,0,0],\"pieces\":[],\"enemies\":[" + crowd + "]}");
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            var session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            Assert.IsTrue(session.TryStartMissionForTesting());
            Assert.IsFalse(session.Ended);
            session.TickForTesting(.3f);
            Assert.IsTrue(session.Ended);
            Assert.AreEqual(2, System.Linq.Enumerable.Count(Object.FindObjectsOfType<CardDefense.Enemies.Monster>(),
                monster => monster.IsAlive && monster.Archetype == CardDefense.Enemies.MonsterArchetype.Boss));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator CompareAugmentPoliciesAcrossFixedSeeds()
        {
            int[,] spots = { {2,10}, {4,10}, {6,10}, {8,10}, {10,8}, {10,6}, {10,4}, {10,2},
                {8,0}, {6,0}, {4,0}, {2,0}, {0,2}, {0,4}, {0,6}, {0,8} };
            var originalRandom = Random.state;
            try
            {
                foreach (int seed in new[] { 201, 202, 203 })
                for (int strategy = 0; strategy < 3; strategy++)
                {
                    PlayerPrefs.DeleteKey(Key);
                    yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
                    var session = Object.FindObjectOfType<ProbabilityDefenseSession>();
                    Assert.AreEqual(1, session.Round);
                    Assert.AreEqual(0, session.PieceCount);
                    // The comparison advances only by its fixed simulation steps.
                    session.enabled = false;
                    var draws = new System.Random(seed);
                    var suits = new int[4];
                    int summoned = 0, frame = 0, summonSpent = 0, upgradeSpent = 0, peak = 0;
                    while (!session.Ended && session.Round < 201 && frame < 85000)
                    {
                        session.ChooseRewardForTesting(CardSuit.Spade);
                        int mainSuit = 0;
                        for (int i = 1; i < suits.Length; i++) if (suits[i] > suits[mainSuit]) mainSuit = i;
                        session.ChooseAugmentForTesting(strategy + 1, (CardSuit)mainSuit);
                        // Fixed steps call the production simulation. Yield periodically for the test runner.
                        if (frame % 10 == 0)
                        {
                            int suit = 0;
                            for (int i = 1; i < suits.Length; i++) if (suits[i] > suits[suit]) suit = i;
                            int before = session.Gold;
                            if (summoned >= 16)
                                for (int offset = 0; offset < 4; offset++)
                                    if (session.TryUpgrade((CardSuit)((suit + offset) % 4))) break;
                            upgradeSpent += before - session.Gold;
                            if (before == session.Gold && session.Gold >= 10)
                            {
                                int spot = summoned % spots.GetLength(0);
                                PokerHand hand = ProbabilityDefenseRules.RollHand(draws.Next(100000));
                                if (hand > PokerHand.FullHouse) hand = PokerHand.FullHouse;
                                var nextSuit = (CardSuit)draws.Next(4);
                                Assert.IsTrue(session.SummonForTesting(spots[spot,0], spots[spot,1], hand, nextSuit));
                                summonSpent += 10;
                                suits[(int)nextSuit]++;
                                summoned++;
                            }
                        }
                        session.TickForTesting(.1f);
                        peak = Mathf.Max(peak, session.AliveForTesting);
                        if (++frame % 200 == 0) yield return null;
                    }
                    float[] damage = session.DamageBySuitForTesting;
                    TestContext.WriteLine($"V08 seed={seed} augmentPolicy={strategy + 1} " +
                        $"round={session.Round} kills={session.Kills} bosses={session.BossesKilledForTesting} " +
                        $"ended={session.Ended} peak={peak} summonSpent={summonSpent} upgradeSpent={upgradeSpent} " +
                        $"gold={session.Gold} pieces={session.PieceCount} damage={string.Join("/", damage)}");
                }
            }
            finally { Random.state = originalRandom; }
        }

        [UnityTest]
        public IEnumerator FailedMissionEnragesBossAndQueuesFiveReinforcements()
        {
            PlayerPrefs.SetString(Key, "{\"version\":5,\"round\":1,\"roundTime\":2,\"spawnIndex\":25," +
                "\"missionTime\":0.1,\"missionRisk\":1,\"missionStarts\":1,\"levels\":[0,0,0,0],\"pieces\":[]," +
                "\"enemies\":[{\"kind\":2,\"suit\":0,\"monster\":{\"Archetype\":4,\"Health\":100,\"MaxHealth\":100,\"MoveSpeed\":0.9}}]}");
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            var session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            session.TickForTesting(.2f);
            for (int i = 0; i < 5; i++) session.TickForTesting(.75f);
            var active = Object.FindObjectsOfType<CardDefense.Enemies.Monster>();
            Assert.AreEqual(6, active.Length);
            var boss = System.Array.Find(active, item => item.Archetype == CardDefense.Enemies.MonsterArchetype.Boss);
            Assert.AreEqual(130f, boss.MaxHealth, .01f);
            Assert.AreEqual(1.08f, boss.CaptureSnapshot().MoveSpeed, .001f);
            Assert.AreEqual(0, session.MissionWinsForTesting);
            Assert.IsFalse(session.TryStartMissionForTesting());
        }
    }
}

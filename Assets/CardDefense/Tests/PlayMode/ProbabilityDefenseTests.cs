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
        public IEnumerator DefaultSceneUsesFixedPriceFootprintsAndV5Save()
        {
            var session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            Assert.AreEqual(40, session.Gold);
            Assert.IsNull(GameObject.Find("MergeButton"));
            Assert.IsNotNull(GameObject.Find("SuitUpgrade0").GetComponent<Button>());
            var random = Random.state;
            Assert.IsFalse(session.TrySummon(0, 0));
            Assert.AreEqual(random, Random.state);
            Assert.AreEqual(40, session.Gold);
            Assert.IsTrue(session.TrySummon(2, 2));
            Assert.IsFalse(session.TrySummon(3, 3));
            Assert.AreEqual(30, session.Gold);
            Assert.IsTrue(session.MoveForTesting(2, 2, 3, 2));
            Assert.IsFalse(session.MoveForTesting(3, 2, 4, 2));
            Assert.IsTrue(session.TryUpgrade(CardSuit.Heart));
            session.Save();
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            yield return null;
            session = Object.FindObjectOfType<ProbabilityDefenseSession>();
            Assert.AreEqual(20, session.Gold);
            Assert.AreEqual(1, session.PieceCount);
            Assert.AreEqual(1, session.UpgradeLevel(CardSuit.Heart));
            Assert.IsFalse(session.TrySummon(4, 3));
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
            Assert.AreEqual(201, session.Round);
            session.ChooseRewardForTesting(CardSuit.Club);
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype");
            Assert.AreEqual(201, Object.FindObjectOfType<ProbabilityDefenseSession>().Round);
            StringAssert.StartsWith("보관 1", GameObject.Find("ProbabilityStorage").GetComponentInChildren<Text>().text);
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
        public IEnumerator CompareMissionPoliciesAcrossFixedSeeds()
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
                    var draws = new System.Random(seed);
                    var suits = new int[4];
                    int summoned = 0, frame = 0, missions = 0, summonSpent = 0, upgradeSpent = 0, peak = 0;
                    while (!session.Ended && session.Round < 201 && frame < 85000)
                    {
                        session.ChooseRewardForTesting(CardSuit.Spade);
                        if (strategy > 0 && (strategy == 2 || missions < 2) &&
                            session.TryStartMissionForTesting()) missions++;
                        // Fixed steps call the production simulation. Yield periodically for the test runner.
                        if (frame % 10 == 0)
                        {
                            int suit = 0;
                            for (int i = 1; i < suits.Length; i++) if (suits[i] > suits[suit]) suit = i;
                            bool rewardAvailable = session.StoredRewardsForTesting > 0;
                            if (summoned < 16 && (rewardAvailable || (summoned < 15 && session.Gold >= 10)))
                            {
                                int x = spots[summoned,0], y = spots[summoned,1];
                                if (session.PlaceRewardForTesting(x, y)) suits[(int)CardSuit.Spade]++;
                                else
                                {
                                    PokerHand hand = ProbabilityDefenseRules.RollHand(draws.Next(100000));
                                    if (hand > PokerHand.FullHouse) hand = PokerHand.FullHouse;
                                    var nextSuit = (CardSuit)draws.Next(4);
                                    Assert.IsTrue(session.SummonForTesting(x, y, hand, nextSuit));
                                    summonSpent += 10;
                                    suits[(int)nextSuit]++;
                                }
                                summoned++;
                            }
                            else if (summoned >= 15)
                            {
                                int before = session.Gold;
                                for (int offset = 0; offset < 4; offset++)
                                    if (session.TryUpgrade((CardSuit)((suit + offset) % 4))) break;
                                upgradeSpent += before - session.Gold;
                            }
                        }
                        session.TickForTesting(.1f);
                        peak = Mathf.Max(peak, session.AliveForTesting);
                        if (++frame % 200 == 0) yield return null;
                    }
                    float[] damage = session.DamageBySuitForTesting;
                    TestContext.WriteLine($"V05 seed={seed} missionPolicy={strategy} starts={missions} wins={session.MissionWinsForTesting} " +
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

using CardDefense.Cards;
using NUnit.Framework;
using Rules = CardDefense.Core.ProbabilityDefenseRules;

namespace CardDefense.Tests
{
    public sealed class ProbabilityDefenseRulesTests
    {
        [Test]
        public void GoldAugmentConsumesOnlyEnhancedRewardPayments()
        {
            int progress = 9, payments = 1;
            Assert.AreEqual(12, Rules.CreditKills(ref progress, 12, ref payments));
            Assert.AreEqual(1, progress);
            Assert.AreEqual(0, payments);
            Assert.AreEqual(5, Rules.CreditKills(ref progress, 9, ref payments));
        }
        [Test]
        public void DesignerWalkCatalogMatchesAllAuthoredClipFrames()
        {
            string[] ids = UnityEditor.AssetDatabase.FindAssets("t:AnimationClip",
                new[] { "Assets/CardDefense/Art/PokerMonsters/Walk" });
            Assert.AreEqual(15, ids.Length);
            foreach (string id in ids)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(id);
                var clip = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.AnimationClip>(path);
                var walk = CardDefense.Core.PokerMonsterWalkCatalog.Find(clip.name.Replace("_Walk", ""));
                Assert.IsNotNull(walk, path);
                var bindings = UnityEditor.AnimationUtility.GetObjectReferenceCurveBindings(clip);
                Assert.AreEqual(1, bindings.Length);
                var keys = UnityEditor.AnimationUtility.GetObjectReferenceCurve(clip, bindings[0]);
                Assert.AreEqual(keys.Length, walk.frames.Length);
                for (int i = 0; i < keys.Length; i++)
                {
                    Assert.IsNotNull(walk.frames[i], path);
                    Assert.AreSame(keys[i].value, walk.frames[i]);
                    Assert.AreEqual(keys[i].time, walk.times[i], .0001f);
                }
            }
            Assert.IsNotNull(CardDefense.Core.PokerMonsterWalkCatalog.SpriteMaterial);
            StringAssert.Contains("Unlit", CardDefense.Core.PokerMonsterWalkCatalog.SpriteMaterial.shader.name);
        }

        [Test]
        public void EverySummonBucketMatchesTheDesign()
        {
            var counts = new int[10];
            for (int roll = 0; roll < 100000; roll++) counts[(int)Rules.RollHand(roll)]++;
            CollectionAssert.AreEqual(new[] { 42000, 28000, 16000, 8000, 4000, 1300, 478, 200, 20, 2 }, counts);
        }

        [Test]
        public void WaveDistributionsRotateAndAvoidAdjacentDuplicateSuits()
        {
            int total = 0;
            for (int round = 1; round <= 200; round++)
            {
                var counts = new int[4];
                int normalCount = Rules.NormalCount(round);
                total += normalCount;
                for (int index = 0; index < normalCount; index++)
                {
                    CardSuit suit = Rules.SpawnSuit(round, index);
                    counts[(int)suit]++;
                    if (index > 0) Assert.AreNotEqual(Rules.SpawnSuit(round, index - 1), suit);
                }
                for (int i = 0; i < 4; i++) Assert.AreEqual(Rules.SuitCount(round, (CardSuit)i), counts[i]);
                if (Rules.HasBoss(round))
                {
                    total++;
                    Assert.AreEqual(Rules.BossSuit(round), Rules.SpawnSuit(round, normalCount));
                }
            }
            Assert.AreEqual(5009, total);
        }

        [Test]
        public void LongRunHealthRewardsAndUpgradeBoundariesMatchDesign()
        {
            Assert.IsFalse(Rules.HasBoss(40));
            Assert.IsTrue(Rules.HasBoss(220));
            Assert.AreEqual(CardSuit.Diamond, Rules.BossSuit(60));
            Assert.AreEqual(CardSuit.Spade, Rules.BossSuit(200));
            Assert.AreEqual(78.56f, Rules.Health(40, false), .03f);
            Assert.AreEqual(148.25f, Rules.NormalHealth(200), .03f);
            Assert.Greater(Rules.NormalHealth(201), Rules.NormalHealth(200));
            Assert.AreEqual(10.5f, Rules.Health(220, true) / Rules.NormalHealth(220), .001f);
            Assert.AreEqual(43.75f, Rules.Damage(PokerHand.Flush, 12), .001f);
            Assert.AreEqual(205, Rules.UpgradeCost(11));
            Assert.AreEqual(0, Rules.UpgradeCost(12));
            Assert.AreEqual(PokerHand.FourOfAKind, Rules.RewardHand(200, true));
            Assert.AreEqual(15, Rules.MissionReinforcements(40));
            Assert.AreEqual(1.15f, Rules.MissionDamageMultiplier(10), .001f);
        }

        [Test]
        public void PlacementAllowsCrossingStripsAndRespectsAllFourCells()
        {
            var board = new int[12, 12];
            Assert.IsFalse(Rules.Fits(1, 1, board));
            Assert.IsFalse(Rules.Fits(11, 5, board));
            Assert.IsTrue(Rules.Fits(1, 5, board));
            board[2, 6] = 4;
            Assert.IsFalse(Rules.Fits(1, 5, board));
            Assert.IsTrue(Rules.Fits(1, 5, board, 4));
        }

        [Test]
        public void BonusBatchAndEachSecondaryMatchupUseExactDamage()
        {
            int remainder = 9;
            Assert.AreEqual(10, Rules.CreditKills(ref remainder, 12));
            Assert.AreEqual(1, remainder);
            float flush = Rules.Damage(PokerHand.Flush, 2);
            Assert.AreEqual(31.5f, flush * Rules.Matchup(CardSuit.Spade, CardSuit.Diamond), .001f);
            Assert.AreEqual(4.725f, flush * .45f * Rules.Matchup(CardSuit.Spade, CardSuit.Club), .001f);
            for (int i = 0; i < 4; i++)
            {
                var a = (CardSuit)i;
                Assert.AreEqual(1.5f, Rules.Matchup(a, (CardSuit)((i + 1) % 4)));
                Assert.AreEqual(.5f, Rules.Matchup(a, (CardSuit)((i + 3) % 4)));
            }
        }
    }
}

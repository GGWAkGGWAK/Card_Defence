using System.Collections;
using CardDefense.Combat;
using CardDefense.Cards;
using CardDefense.Core;
using CardDefense.Enemies;
using CardDefense.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace CardDefense.Tests
{
    public sealed class PrototypeSceneSmokeTests
    {
        [System.Serializable]
        private sealed class LiveBalanceRun
        {
            public string mergePolicy, configSnapshot, balanceVariant;
            public bool completedObservation;
            public int seed, finalRound, gold, activeMonsters, goldSpent;
            public bool defeated, reachedTimeLimit, wallTimeLimit;
            public RunStatisticsSnapshot statistics;
        }

        [UnityTest, Timeout(660000), Explicit("Long-running real combat pilot; run by exact test name")]
        public IEnumerator LiveCombatBalancePilotThreeSeeds()
        {
            float originalCapture = Time.captureDeltaTime;
            bool originalBackground = Application.runInBackground;
            int originalFrameRate = Application.targetFrameRate;
            var config = UnityEditor.AssetDatabase.LoadAssetAtPath<GameBalanceConfig>("Assets/CardDefense/Generated/GameBalanceConfig.asset");
            string policy = System.Environment.GetEnvironmentVariable("CARD_DEFENSE_PILOT_POLICY") ?? "best-dps";
            Assert.IsTrue(policy == "best-dps" || policy == "first-legal", "Unknown policy");
            bool firstLegal = policy == "first-legal";
            string variant = System.Environment.GetEnvironmentVariable("CARD_DEFENSE_PILOT_VARIANT") ?? "baseline";
            Assert.IsTrue(variant == "baseline" || variant == "midgame-108", "Unknown balance variant");
            string originalConfig = JsonUtility.ToJson(config);
            string directory = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,
                "../Docs/Balance/R35Comparison-20261017/" + variant + "/" + policy));
            int firstSeed = 101, lastSeed = 103;
            string requestedSeed = System.Environment.GetEnvironmentVariable("CARD_DEFENSE_PILOT_SEED");
            if (int.TryParse(requestedSeed, out int singleSeed)) firstSeed = lastSeed = singleSeed;
            System.IO.Directory.CreateDirectory(directory);
            PlayerProfileService.EditorSaveKeyOverride = "CardDefense.Tests.LivePilot.Profile";
            RunStatisticsService.EditorSuppressExport = true;
            try
            {
                // Transient experiment only. Never save the asset; restore even on assertion failure.
                if (variant == "midgame-108")
                {
                    config.healthAccelerationRound = 20;
                    config.lateHealthAccelerationPerRound = 1.08f;
                }
                for (int seed = firstSeed; seed <= lastSeed; seed++)
                {
                    Time.captureDeltaTime = 0f;
                    Time.timeScale = 1f;
                    RunSaveService.DeleteActiveRun();
                    PlayerPrefs.DeleteKey(PlayerProfileService.EditorSaveKeyOverride);
                    yield return SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
                    yield return null;
                    Time.captureDeltaTime = 1f / 60f;
                    Time.timeScale = 4f;
                    Application.runInBackground = true;
                    Application.targetFrameRate = 120;
                    var wallTimer = System.Diagnostics.Stopwatch.StartNew();
                    var waves = Object.FindObjectOfType<WaveDirector>();
                    var summon = Object.FindObjectOfType<CardSummonController>();
                    var economy = Object.FindObjectOfType<EconomyService>();
                    var progression = Object.FindObjectOfType<PokerProgressionService>();
                    var growth = Object.FindObjectOfType<GrowthChoiceController>();
                    var statistics = Object.FindObjectOfType<RunStatisticsService>();
                    var monsters = Object.FindObjectOfType<MonsterSystem>();
                    var draws = new System.Random(seed);
                    float nextAction = 0f;
                    int initialGold = economy.Gold;
                    // Normal production actions only: no injected gold, forced rounds or damage.
                    // Observe all of round 35, not just the third boss kill.
                    while (!waves.IsGameOver && waves.CurrentRound < 36 &&
                        statistics.ElapsedGameSeconds < 760f && wallTimer.Elapsed.TotalSeconds < 180)
                    {
                        if (growth.IsChoiceVisible) { growth.SelectAttack(); Time.timeScale = 4f; }
                        if (statistics.ElapsedGameSeconds >= nextAction)
                        {
                            nextAction = statistics.ElapsedGameSeconds + 0.5f;
                            var field = new System.Collections.Generic.List<CardTower>(Object.FindObjectsOfType<CardTower>());
                            field.RemoveAll(t => t.SlotIndex < 0 || !t.gameObject.activeInHierarchy);
                            field.Sort((a, b) => a.SlotIndex.CompareTo(b.SlotIndex));
                            if (field.Count == 12 && TryPilotMerge(config, summon, field, firstLegal)) { yield return null; continue; }
                            PokerHand upgrade = PokerHand.High;
                            float bestEfficiency = 0f;
                            for (int tier = 0; tier < 10; tier++)
                            {
                                var hand = (PokerHand)tier;
                                int cost = progression.GetUpgradeCost(hand);
                                if (cost > economy.Gold) continue;
                                float gain = 0f;
                                foreach (var tower in field) if (tower.Hand == hand) gain += tower.EstimatedDps * config.handUpgradeDamageStep;
                                if (gain / cost > bestEfficiency) { bestEfficiency = gain / cost; upgrade = hand; }
                            }
                            // Fill six towers first, then reserve roughly half actions for upgrades.
                            bool buy = field.Count < 12 && economy.Gold >= summon.CurrentSummonCost &&
                                (field.Count < 6 || bestEfficiency == 0f || statistics.CardsSummoned <= statistics.UpgradesPurchased * 2 + 6);
                            if (buy)
                            {
                                var randomBefore = Random.state;
                                Random.InitState(draws.Next());
                                summon.SummonFirstAvailable();
                                Random.state = randomBefore;
                            }
                            else if (bestEfficiency > 0f) progression.TryUpgrade(upgrade);
                        }
                        yield return null;
                    }
                    var row = new LiveBalanceRun { seed = seed, finalRound = waves.CurrentRound,
                        mergePolicy = policy, balanceVariant = variant, configSnapshot = JsonUtility.ToJson(config),
                        completedObservation = waves.CurrentRound >= 36,
                        gold = economy.Gold, activeMonsters = monsters.ActiveCount, defeated = waves.IsGameOver,
                        reachedTimeLimit = statistics.ElapsedGameSeconds >= 760f,
                        wallTimeLimit = wallTimer.Elapsed.TotalSeconds >= 180,
                        goldSpent = initialGold + statistics.GoldEarned - economy.Gold,
                        statistics = statistics.CaptureSnapshot() };
                    Assert.GreaterOrEqual(row.gold, 0);
                    Assert.GreaterOrEqual(row.goldSpent, 0);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(directory, "seed-" + seed + ".json"), JsonUtility.ToJson(row, true));
                    Debug.Log("LIVE_PILOT seed=" + seed + " round=" + row.finalRound + " defeated=" + row.defeated);
                }
            }
            finally
            {
                JsonUtility.FromJsonOverwrite(originalConfig, config);
                Time.captureDeltaTime = originalCapture;
                Application.runInBackground = originalBackground;
                Application.targetFrameRate = originalFrameRate;
                Time.timeScale = 1f;
                PlayerPrefs.DeleteKey("CardDefense.Tests.LivePilot.Profile");
                PlayerProfileService.EditorSaveKeyOverride = null;
                RunStatisticsService.EditorSuppressExport = false;
            }
        }

        [UnityTest]
        public IEnumerator RunSaveKeepsConfiguredKeyWhenTestOverrideChanges()
        {
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            yield return null;
            var save = Object.FindObjectOfType<RunSaveService>();
            string configuredKey = RunSaveService.EditorSaveKeyOverride;
            const string otherKey = "CardDefense.Tests.UnusedSaveKey";
            PlayerPrefs.DeleteKey(otherKey);
            try
            {
                RunSaveService.EditorSaveKeyOverride = otherKey;
                save.SaveNow();
                Assert.IsTrue(PlayerPrefs.HasKey(configuredKey));
                Assert.IsFalse(PlayerPrefs.HasKey(otherKey));
            }
            finally { RunSaveService.EditorSaveKeyOverride = configuredKey; PlayerPrefs.DeleteKey(otherKey); }
        }

        private static bool TryPilotMerge(GameBalanceConfig config, CardSummonController summon,
            System.Collections.Generic.List<CardTower> field, bool firstLegal = false)
        {
            var raw = field.FindAll(t => !t.IsFusionResult);
            var cards = new PlayingCard[5];
            CardTower[] best = null;
            float bestDps = -1f;
            for (int a = 0; a < raw.Count - 4; a++)
            for (int b = a + 1; b < raw.Count - 3; b++)
            for (int c = b + 1; c < raw.Count - 2; c++)
            for (int d = c + 1; d < raw.Count - 1; d++)
            for (int e = d + 1; e < raw.Count; e++)
            {
                cards[0] = raw[a].Card; cards[1] = raw[b].Card; cards[2] = raw[c].Card;
                cards[3] = raw[d].Card; cards[4] = raw[e].Card;
                if (!PokerMergeRules.CanMerge(cards)) continue;
                var hand = PokerHandEvaluator.Evaluate(cards);
                float damage = PokerFusionCombatCalculator.Calculate(config, cards, hand).BaseDamage;
                float dps = PokerCombatMath.EstimatedDps(config, damage, hand, 0);
                if (dps <= bestDps) continue;
                bestDps = dps; best = new[] { raw[a], raw[b], raw[c], raw[d], raw[e] };
                if (firstLegal) goto ApplyMerge;
            }
            ApplyMerge:
            if (best == null) return false;
            summon.CancelCurrentInteraction();
            foreach (var tower in best) summon.ToggleSelection(tower);
            if (!summon.CanMergeSelection) return false;
            summon.MergeSelected();
            return true;
        }

        [UnityTest]
        public IEnumerator MusicMuteVolumeAndPitchRemainCorrectAtEverySpeed()
        {
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            yield return null;
            var settings = Object.FindObjectOfType<GameSettingsService>();
            float previousSpeed = Time.timeScale;
            try
            {
                foreach (float speed in new[] { 0f, 1f, 2f, 4f })
                {
                    Time.timeScale = speed;
                    settings.SetBgmEnabled(false);
                    yield return null;
                    Assert.IsFalse(settings.IsBgmPlaying);
                    Assert.AreEqual(0f, settings.EffectiveBgmVolume, 0.001f);
                    settings.SetBgmVolume(0f);
                    settings.SetBgmEnabled(true);
                    yield return null;
                    Assert.AreEqual(0f, settings.EffectiveBgmVolume, 0.001f);
                    settings.SetBgmVolume(0.65f);
                    yield return new WaitForSecondsRealtime(0.1f);
                    Assert.IsTrue(settings.IsBgmPlaying);
                    Assert.Greater(settings.EffectiveBgmVolume, 0.45f);
                    foreach (var source in settings.GetComponents<AudioSource>())
                    {
                        if (!source.loop) continue;
                        Assert.AreEqual(1f, source.pitch, 0.001f);
                        Assert.AreEqual(0f, source.spatialBlend);
                        var samples = new float[source.clip.samples * source.clip.channels];
                        Assert.IsTrue(source.clip.GetData(samples, 0));
                        double energy = 0;
                        foreach (float sample in samples)
                        {
                            Assert.IsFalse(float.IsNaN(sample) || float.IsInfinity(sample));
                            energy += sample * sample;
                        }
                        Assert.Greater(System.Math.Sqrt(energy / samples.Length), 0.08);
                    }
                }
            }
            finally { Time.timeScale = previousSpeed; }
        }

        [UnityTest]
        public IEnumerator RestoredMultipleBossesKeepMusicUntilLastBossDies()
        {
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            yield return null;
            var waves = Object.FindObjectOfType<WaveDirector>();
            waves.enabled = false;
            var settings = Object.FindObjectOfType<GameSettingsService>();
            var snapshots = new System.Collections.Generic.List<MonsterSnapshot>();
            for (int i = 0; i < 2; i++) snapshots.Add(new MonsterSnapshot {
                Archetype = MonsterArchetype.Boss, Health = 1000f, MaxHealth = 1000f,
                MoveSpeed = 1f, Progress = i * 0.1f, Reward = 10 });
            waves.RestoreSnapshot(new WaveDirectorSnapshot { CurrentRound = 20, SecondsToNextRound = 20f }, snapshots);
            yield return null;
            Assert.IsTrue(settings.IsBossMusicActive);
            var bosses = new System.Collections.Generic.List<Monster>();
            foreach (var monster in Object.FindObjectsOfType<Monster>())
                if (monster.IsAlive && monster.Archetype == MonsterArchetype.Boss) bosses.Add(monster);
            Assert.AreEqual(2, bosses.Count);
            bosses[0].TakeDamage(10000f);
            yield return new WaitForSeconds(0.8f);
            Assert.IsTrue(settings.IsBossMusicActive);
            bosses[1].TakeDamage(10000f);
            yield return new WaitForSeconds(0.8f);
            Assert.IsFalse(settings.IsBossMusicActive);
        }

        [UnityTest]
        public IEnumerator GeneratedMusicClipsAreReleasedOnSceneReload()
        {
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            yield return null;
            var settings = Object.FindObjectOfType<GameSettingsService>();
            var clips = new System.Collections.Generic.List<AudioClip>();
            foreach (var source in settings.GetComponents<AudioSource>())
                if (source.clip != null) clips.Add(source.clip);
            Assert.AreEqual(2, clips.Count);
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            yield return null;
            yield return null;
            foreach (var clip in clips) Assert.IsTrue(clip == null, "Previous scene music clip leaked");
            Assert.IsTrue(Object.FindObjectOfType<GameSettingsService>().IsBgmPlaying);
        }

        [UnityTest]
        public IEnumerator ThreeBossDisplaysDoNotOverlapAtEdgesAndAfterPoolReuse()
        {
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            yield return null;
            var camera = Camera.main;
            float aspectBefore = camera.aspect;
            float speedBefore = Time.timeScale;
            var bars = new MonsterHealthBar[3];
            for (int i = 0; i < bars.Length; i++)
                bars[i] = new GameObject("QA_StackedBoss_" + i).AddComponent<MonsterHealthBar>();
            try
            {
                foreach (float aspect in new[] { 9f / 16f, 9f / 20f, 3f / 4f })
                foreach (float speed in new[] { 1f, 2f, 4f })
                {
                    camera.aspect = aspect;
                    Time.timeScale = speed;
                    yield return null;
                    foreach (var position in new[] { new Vector2(0, 0), new Vector2(1, 0),
                        new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 0.5f) })
                    {
                        for (int i = 0; i < bars.Length; i++)
                        {
                            bars[i].Hide();
                            bars[i].transform.position = camera.ViewportToWorldPoint(new Vector3(position.x, position.y, 10f));
                            bars[i].Show(MonsterArchetype.Boss);
                            bars[i].SetHealth(1f - i * 0.3f);
                        }
                        yield return null;
                        yield return null;
                        var rectangles = new Rect[bars.Length];
                        for (int i = 0; i < bars.Length; i++)
                        {
                            Assert.IsTrue(bars[i].IsBarVisible);
                            var renderers = bars[i].DisplayRoot.GetComponentsInChildren<Renderer>();
                            Bounds bounds = renderers[0].bounds;
                            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                            var min = camera.WorldToViewportPoint(bounds.min);
                            var max = camera.WorldToViewportPoint(bounds.max);
                            rectangles[i] = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                            Assert.GreaterOrEqual(min.x, 0.039f);
                            Assert.LessOrEqual(max.x, 0.961f);
                            Assert.GreaterOrEqual(min.y, 0.229f);
                            Assert.LessOrEqual(max.y, 0.761f);
                            for (int j = 0; j < i; j++)
                                Assert.IsFalse(rectangles[i].Overlaps(rectangles[j]), "Boss labels overlap");
                        }
                    }
                }
            }
            finally
            {
                camera.aspect = aspectBefore;
                Time.timeScale = speedBefore;
                foreach (var bar in bars) Object.Destroy(bar.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator BossDisplayStaysInsideCombatViewportAtAllEdges()
        {
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            yield return null;
            var camera = Camera.main;
            Assert.IsNotNull(camera);
            float originalAspect = camera.aspect;
            var owner = new GameObject("QA_BossEdgeDisplay");
            var bar = owner.AddComponent<MonsterHealthBar>();
            try
            {
                foreach (float aspect in new[] { 9f / 16f, 9f / 20f, 3f / 4f })
                {
                    camera.aspect = aspect;
                    // Let LoopPath update the camera framing before positioning the test boss.
                    yield return null;
                    foreach (var corner in new[] { new Vector2(0, 0), new Vector2(0, 1),
                        new Vector2(1, 0), new Vector2(1, 1) })
                    {
                        owner.transform.position = camera.ViewportToWorldPoint(new Vector3(corner.x, corner.y, 10f));
                        bar.Show(MonsterArchetype.Boss);
                        yield return null;
                        yield return null;
                        Assert.IsTrue(bar.IsBarVisible);
                        foreach (var renderer in bar.DisplayRoot.GetComponentsInChildren<Renderer>())
                        {
                            Vector3 min = camera.WorldToViewportPoint(renderer.bounds.min);
                            Vector3 max = camera.WorldToViewportPoint(renderer.bounds.max);
                            Assert.GreaterOrEqual(min.x, 0.039f, renderer.name);
                            Assert.LessOrEqual(max.x, 0.961f, renderer.name);
                            Assert.GreaterOrEqual(min.y, 0.229f, renderer.name);
                            Assert.LessOrEqual(max.y, 0.761f, renderer.name);
                        }
                    }
                }
            }
            finally { camera.aspect = originalAspect; Object.Destroy(owner); }
        }

        [UnityTest]
        public IEnumerator CardDetailsOpenCloseAndFrameStaysBehindSettingsControls()
        {
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            yield return null;
            var summon = Object.FindObjectOfType<CardSummonController>();
            summon.SummonForTesting(new PlayingCard(CardSuit.Heart, CardRank.Ace));
            GameObject.Find("SelectionText").GetComponent<Button>().onClick.Invoke();
            var detail = GameObject.Find("CardDetailPanel");
            Assert.IsNotNull(detail);
            Assert.IsNotEmpty(detail.transform.Find("CardDetailText").GetComponent<Text>().text);
            detail.transform.Find("CardDetailClose").GetComponent<Button>().onClick.Invoke();
            Assert.IsFalse(detail.activeSelf);
            foreach (var rect in Object.FindObjectsOfType<RectTransform>(true))
            {
                if (rect.name != "SettingsGuidePanel") continue;
                Assert.AreEqual(0, rect.Find("PremiumFrame").GetSiblingIndex());
                Assert.Greater(rect.Find("SettingsCloseButton").GetSiblingIndex(), 0);
            }
        }

        [UnityTest]
        public IEnumerator DenseHealthBarsSuppressHealthyAndOverlappingLabelsButKeepBoss()
        {
            var owners = new System.Collections.Generic.List<GameObject>();
            var bars = new System.Collections.Generic.List<MonsterHealthBar>();
            try
            {
                for (int i = 0; i < 30; i++)
                {
                    var owner = new GameObject("DenseBarPolicyTest");
                    owners.Add(owner);
                    var bar = owner.AddComponent<MonsterHealthBar>();
                    bars.Add(bar);
                    bar.Show(i == 29 ? MonsterArchetype.Boss : MonsterArchetype.Normal);
                }
                yield return new WaitForSecondsRealtime(0.2f);
                for (int i = 0; i < 29; i++) Assert.IsFalse(bars[i].IsBarVisible);
                Assert.IsTrue(bars[29].IsBarVisible);
                for (int i = 0; i < 29; i++) bars[i].SetHealth(0.5f);
                yield return new WaitForSecondsRealtime(0.2f);
                int shown = 0;
                for (int i = 0; i < 29; i++) if (bars[i].IsBarVisible) shown++;
                Assert.LessOrEqual(shown, 1);
                Assert.IsTrue(bars[29].IsBarVisible);
                for (int i = 1; i < 30; i++) owners[i].SetActive(false);
                yield return new WaitForSecondsRealtime(0.2f);
                Assert.IsTrue(bars[0].IsBarVisible);
            }
            finally { foreach (var owner in owners) Object.Destroy(owner); }
        }

        [UnityTest]
        public IEnumerator DenseCombatAtOneTwoAndFourSpeedMaintainsHealthBarsAndFeedback()
        {
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            yield return null;
            var waves = Object.FindObjectOfType<WaveDirector>();
            waves.enabled = false;
            foreach (var existing in Object.FindObjectsOfType<Monster>()) existing.ForceDespawn();
            var system = Object.FindObjectOfType<MonsterSystem>();
            var path = Object.FindObjectOfType<LoopPath>();
            var summon = Object.FindObjectOfType<CardSummonController>();
            for (int i = 0; i < summon.PlacementSlotCount; i++)
                summon.SummonForTesting(new PlayingCard((CardSuit)(i % 4), CardRank.Ace));
            var monsters = new System.Collections.Generic.List<Monster>();
            var testBalance = ScriptableObject.CreateInstance<GameBalanceConfig>();
            int count = testBalance.defeatMonsterLimit - 1;
            Object.Destroy(testBalance);
            for (int i = 0; i < count; i++)
            {
                var owner = new GameObject("QA_DenseMonster");
                owner.AddComponent<PrototypeVisual>();
                var monster = owner.AddComponent<Monster>();
                monster.Restore(path, new MonsterSnapshot { Archetype = (MonsterArchetype)(i % 5),
                    MaxHealth = 1000000f, Health = 1000000f, MoveSpeed = 2f,
                    Progress = i / (float)count }, (released, defeated, reward) => system.Unregister(released));
                system.Register(monster);
                monsters.Add(monster);
            }
            float originalSpeed = Time.timeScale;
            try
            {
                foreach (float speed in new[] { 1f, 2f, 4f })
                {
                    Time.timeScale = speed;
                    for (int warmup = 0; warmup < 30; warmup++) yield return null;
                    var frames = new float[120];
                    for (int frame = 0; frame < frames.Length; frame++)
                    {
                        yield return null;
                        frames[frame] = Time.unscaledDeltaTime * 1000f;
                    }
                    System.Array.Sort(frames);
                    Debug.Log("DENSE_QA_EDITOR_ONLY speed=" + speed + " monsters=" + count +
                        " median_ms=" + frames[60].ToString("F2") + " p95_ms=" + frames[114].ToString("F2"));
                    Assert.AreEqual(count, system.ActiveCount);
                    foreach (var monster in monsters)
                    {
                        Transform bar = monster.GetComponent<MonsterHealthBar>().DisplayRoot;
                        Assert.AreEqual(Vector3.one, bar.lossyScale);
                        Assert.IsTrue(bar.gameObject.activeSelf);
                        Assert.IsFalse(float.IsNaN(monster.transform.position.x));
                    }
                }
            }
            finally
            {
                Time.timeScale = originalSpeed;
                foreach (var monster in monsters)
                {
                    system.Unregister(monster);
                    Object.Destroy(monster.gameObject);
                }
            }
        }

        [UnityTest]
        public IEnumerator EveryFusionTierHasReadableBadgeAndReusableReveal()
        {
            var owner = new GameObject("FusionTierVisualTest");
            var visual = owner.AddComponent<PrototypeVisual>();
            var card = new PlayingCard(CardSuit.Spade, CardRank.Ace);
            foreach (PokerHand hand in System.Enum.GetValues(typeof(PokerHand)))
            {
                visual.SetCard(card, hand, true);
                Assert.AreEqual((int)hand + 1, visual.CardVisualTier);
                var rankRenderer = owner.transform.Find("CardLabel").GetComponent<MeshRenderer>();
                var handRenderer = owner.transform.Find("CardHandLabel").GetComponent<MeshRenderer>();
                Assert.LessOrEqual(rankRenderer.bounds.size.x, 0.55f * owner.transform.lossyScale.x + 0.005f);
                Assert.LessOrEqual(handRenderer.bounds.size.x, 0.57f * owner.transform.lossyScale.x + 0.005f);
                var frame = owner.transform.Find("CardTierFrame").GetComponent<LineRenderer>();
                Assert.IsTrue(frame.enabled);
                // LineRenderer stores gradient colors with 8-bit channel precision.
                Color expected = CombatEffectSystem.HandColor(hand);
                Assert.AreEqual(expected.r, frame.startColor.r, 1f / 255f);
                Assert.AreEqual(expected.g, frame.startColor.g, 1f / 255f);
                Assert.AreEqual(expected.b, frame.startColor.b, 1f / 255f);
                StringAssert.Contains(((int)hand + 1).ToString("00"),
                    owner.transform.Find("CardTierLabel").GetComponent<TextMesh>().text);
                visual.PlayFusionReveal();
                Assert.IsTrue(visual.IsFusionRevealPlaying);
            }
            int children = owner.transform.childCount;
            visual.PlayFusionReveal();
            Assert.AreEqual(children, owner.transform.childCount);
            yield return new WaitForSecondsRealtime(0.8f);
            Assert.IsFalse(visual.IsFusionRevealPlaying);
            visual.SetCard(card, PokerHand.High, false);
            Assert.AreEqual(0, visual.CardVisualTier);
            Assert.IsFalse(owner.transform.Find("CardTierFrame").GetComponent<LineRenderer>().enabled);
            Assert.IsFalse(owner.transform.Find("CardFusionRing").GetComponent<LineRenderer>().enabled);
            Assert.AreEqual(string.Empty, owner.transform.Find("CardTierLabel").GetComponent<TextMesh>().text);
            Object.Destroy(owner);
        }

        [UnityTest]
        public IEnumerator MonsterBarStaysStableAtFourSpeedAndCleansUpAcrossReuse()
        {
            float originalSpeed = Time.timeScale;
            var owner = new GameObject("MonsterBarIsolationTest");
            var visual = owner.AddComponent<PrototypeVisual>();
            var bar = owner.AddComponent<MonsterHealthBar>();
            Transform display = bar.DisplayRoot;
            try
            {
                Time.timeScale = 4f;
                foreach (MonsterArchetype style in System.Enum.GetValues(typeof(MonsterArchetype)))
                {
                    visual.SetMonsterStyle(style);
                    bar.Show(style);
                    Assert.AreEqual(Vector3.one, display.lossyScale);
                    Assert.IsNull(display.parent);
                    visual.SetMonsterMoveDirection(Vector2.left);
                    visual.FlashHit();
                    owner.transform.position = new Vector3(2f, 3f, 0f);
                    yield return null;
                    yield return null;
                    Assert.AreEqual(Vector3.one, display.lossyScale);
                    Assert.Less(Quaternion.Angle(Quaternion.identity, display.rotation), 0.01f);
                    Assert.AreEqual(owner.transform.position.x, display.position.x, 0.001f);
                    Assert.Greater(display.position.y, owner.transform.position.y);
                    owner.SetActive(false);
                    Assert.IsFalse(display.gameObject.activeSelf);
                    owner.SetActive(true);
                    visual.SetMonsterStyle(style);
                    bar.Show(style);
                    Assert.IsFalse(owner.GetComponent<SpriteRenderer>().flipX);
                    Assert.IsTrue(display.gameObject.activeSelf);
                    bar.Hide();
                    visual.PlayMonsterDeath();
                    Assert.IsFalse(display.gameObject.activeSelf);
                }
            }
            finally
            {
                Time.timeScale = originalSpeed;
                Object.Destroy(owner);
            }
            yield return null;
            yield return null;
            Assert.IsTrue(display == null, "Detached health bars must not leak after owner destruction.");
        }

        [UnityTest]
        public IEnumerator FusionCardShowsBothRanksKoreanHandAndCompletionWithoutTintingSelection()
        {
            var cards = new[] {
                new PlayingCard(CardSuit.Spade, CardRank.Seven),
                new PlayingCard(CardSuit.Heart, CardRank.Seven),
                new PlayingCard(CardSuit.Club, CardRank.Seven),
                new PlayingCard(CardSuit.Spade, CardRank.King),
                new PlayingCard(CardSuit.Heart, CardRank.King) };
            string ranks = PokerFusionCombatCalculator.BuildRankLabel(cards, PokerHand.FullHouse);
            Assert.AreEqual("7 / K", ranks);
            var saved = new CardTowerSnapshot { FusionRankLabel = ranks };
            Assert.AreEqual(ranks, JsonUtility.FromJson<CardTowerSnapshot>(JsonUtility.ToJson(saved)).FusionRankLabel);
            var cardObject = new GameObject("CardReadabilityTest");
            var visual = cardObject.AddComponent<PrototypeVisual>();
            visual.SetCard(cards[0], PokerHand.FullHouse, true, ranks);
            Assert.AreEqual(ranks, cardObject.transform.Find("CardLabel").GetComponent<TextMesh>().text);
            Assert.AreEqual("풀하우스", cardObject.transform.Find("CardHandLabel").GetComponent<TextMesh>().text);
            Assert.AreEqual("완성", cardObject.transform.Find("CardFusionLabel").GetComponent<TextMesh>().text);
            Color before = cardObject.GetComponent<SpriteRenderer>().color;
            visual.SetSelected(true);
            Assert.AreEqual(before, cardObject.GetComponent<SpriteRenderer>().color);
            Assert.IsTrue(cardObject.transform.Find("CardSelectionOutline").GetComponent<LineRenderer>().enabled);
            visual.SetCard(cards[0], PokerHand.High, false);
            Assert.IsFalse(cardObject.transform.Find("CardSelectionOutline").GetComponent<LineRenderer>().enabled);
            Assert.AreEqual("기본", cardObject.transform.Find("CardFusionLabel").GetComponent<TextMesh>().text);
            Object.Destroy(cardObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RegularThirdBossUsesTheReportedHealthInGame()
        {
            yield return SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            yield return null;
            var waves = Object.FindObjectOfType<WaveDirector>();
            var config = Resources.FindObjectsOfTypeAll<GameBalanceConfig>()[0];
            var snapshot = new WaveDirectorSnapshot { CurrentRound = 30, SecondsToNextRound = 20f };
            snapshot.PendingBatches.Add(new WaveSpawnBatchSnapshot {
                Round = 30, Remaining = 1, SpawnedCount = 0, TotalCount = 1 });
            waves.RestoreSnapshot(snapshot, null);
            yield return new WaitForSeconds(0.1f);
            Monster boss = null;
            foreach (var monster in Object.FindObjectsOfType<Monster>())
                if (monster.IsAlive && monster.Archetype == MonsterArchetype.Boss) boss = monster;
            Assert.IsNotNull(boss);
            Assert.AreEqual(AdjustedRoundBalanceCalculator.Calculate(config, 30).BossHealth,
                boss.MaxHealth, 0.1f);
        }

        [UnitySetUp]
        public IEnumerator UseIsolatedRunSave()
        {
            GameComposition.EditorUseLegacyRules = true;
            PlayerProfileService.EditorSaveKeyOverride = "CardDefense.Tests.Profile";
            PlayerPrefs.DeleteKey(PlayerProfileService.EditorSaveKeyOverride);
            RunSaveService.EditorSaveKeyOverride = "CardDefense.Tests.ActiveRun";
            RunSaveService.DeleteActiveRun();
            StartupMenuController.BypassForTests = true;
            TutorialController.EditorCompletionKeyOverride = "CardDefense.Tests.Tutorial";
            TutorialController.DeleteCompletion();
            TutorialController.BypassForTests = true;
            GameSettingsService.EditorSettingsPrefixOverride = "CardDefense.Tests.Settings.";
            GameSettingsService.DeleteSettings();
            PerformanceManager.EditorKeyOverride = "CardDefense.Tests.Performance";
            PerformanceManager.DeleteSetting();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator ClearIsolatedRunSave()
        {
            GameComposition.EditorUseLegacyRules = false;
            PlayerPrefs.DeleteKey("CardDefense.Tests.Profile");
            PlayerProfileService.EditorSaveKeyOverride = null;
            RunSaveService.DeleteActiveRun();
            RunSaveService.EditorSaveKeyOverride = null;
            StartupMenuController.BypassForTests = false;
            TutorialController.DeleteCompletion();
            TutorialController.EditorCompletionKeyOverride = null;
            TutorialController.BypassForTests = false;
            GameSettingsService.DeleteSettings();
            GameSettingsService.EditorSettingsPrefixOverride = null;
            PerformanceManager.DeleteSetting();
            PerformanceManager.EditorKeyOverride = null;
            Time.timeScale = 1f;
            yield return null;
        }

        [UnityTest]
        public IEnumerator PrototypeSceneStartsCoreSystems()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            Assert.IsNotNull(Object.FindObjectOfType<GameComposition>());
            Assert.IsNotNull(Object.FindObjectOfType<WaveDirector>());
            Assert.IsNotNull(Object.FindObjectOfType<MonsterSystem>());
            Assert.IsNotNull(Object.FindObjectOfType<CardSummonController>());
            Assert.IsNotNull(Object.FindObjectOfType<PokerProgressionService>());
            Assert.IsNotNull(Object.FindObjectOfType<CombatEffectSystem>());
            Assert.IsNotNull(Object.FindObjectOfType<TowerRangeIndicator>());
            Assert.IsNotNull(GameObject.Find("ThreatText"));
            Assert.IsNotNull(Object.FindObjectOfType<RunModifierService>());
            Assert.IsNotNull(Object.FindObjectOfType<RunStatisticsService>());
            Assert.IsNotNull(Object.FindObjectOfType<PlayerProfileService>());
            Assert.IsNotNull(Object.FindObjectOfType<GrowthChoiceController>());
            Assert.IsNotNull(Object.FindObjectOfType<StartupMenuController>());
            Assert.IsNotNull(Object.FindObjectOfType<TutorialController>());
            Assert.IsNotNull(Object.FindObjectOfType<GameSettingsService>());
            Assert.IsNotNull(Object.FindObjectOfType<SettingsGuideController>());
            Assert.IsNotNull(Object.FindObjectOfType<PresentationEffectController>());
            Assert.IsNotNull(Object.FindObjectOfType<UiThemeController>());
            Assert.IsNotNull(Object.FindObjectOfType<PerformanceManager>());
            BossQuestController bossQuest = Object.FindObjectOfType<BossQuestController>();
            Assert.IsNotNull(bossQuest);
            Assert.GreaterOrEqual(bossQuest.CurrentRiskTier, 1);
            Assert.Greater(bossQuest.CurrentRewardGold, 0);
            Assert.IsNotNull(GameObject.Find("BossQuestTimeFill"));
            Assert.IsNotNull(GameObject.Find("SummonButton").GetComponent<Outline>());
            Assert.IsNotNull(GameObject.Find("CasinoArenaBackground"));
            Assert.IsNotNull(Object.FindObjectOfType<AudioListener>());
            Assert.IsNotNull(VisualAssetLibrary.GetUiFrameSprite());
            GameSettingsService audioSettings = Object.FindObjectOfType<GameSettingsService>();
            Assert.IsTrue(audioSettings.BgmEnabled);
            Assert.IsTrue(audioSettings.IsBgmPlaying);
            Assert.GreaterOrEqual(audioSettings.BgmClipDuration, 15.9f);
            Assert.Greater(audioSettings.BgmSignalRms, 0.08f,
                "The background theme must be clearly audible, not only technically playing.");
            Assert.Greater(audioSettings.EffectiveBgmVolume, 0.45f);
            Material monsterMaterial = VisualAssetLibrary.GetMonsterMaterial();
            Assert.IsNotNull(monsterMaterial);
            Assert.GreaterOrEqual(monsterMaterial.GetFloat("_Tolerance"), 0.2f);

            CombatEffectSystem effects = Object.FindObjectOfType<CombatEffectSystem>();
            effects.PlayBeam(Vector3.zero, Vector3.one, true, PokerHand.Flush);
            Assert.AreEqual(PokerHand.Flush, effects.LastPlayedHand);
            Assert.AreEqual(CardSuit.Spade, effects.LastPlayedSuit);
            Assert.Greater(effects.ActiveProjectileCount, 0);
            Assert.Greater(effects.ActiveImpactCount, 0);

            WaveDirector waves = Object.FindObjectOfType<WaveDirector>();
            Assert.GreaterOrEqual(waves.CurrentRound, 1);
            Monster activeMonster = Object.FindObjectOfType<Monster>();
            Assert.IsNotNull(activeMonster);
            Assert.Greater(activeMonster.MaxHealth, 0f);
            Assert.IsNotNull(activeMonster.GetComponent<MonsterHealthBar>());
            StringAssert.StartsWith("Monster_", activeMonster.GetComponent<SpriteRenderer>().sprite.name);
        }

        [UnityTest]
        public IEnumerator CombatFeedbackUsesSuitProjectilesAndPooledGoldText()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            CombatEffectSystem effects = Object.FindObjectOfType<CombatEffectSystem>();
            Assert.IsNotNull(effects);
            effects.PlayProjectile(Vector3.zero, Vector3.right * 2f, false,
                PokerHand.FullHouse, CardSuit.Heart);
            Assert.AreEqual(PokerHand.FullHouse, effects.LastPlayedHand);
            Assert.AreEqual(CardSuit.Heart, effects.LastPlayedSuit);
            Assert.Greater(effects.ActiveProjectileCount, 0);
            Assert.Greater(effects.LastProjectileColor.r, effects.LastProjectileColor.g);

            effects.PlayGoldReward(Vector3.zero, 37);
            Assert.AreEqual(37, effects.LastRewardGold);
            Assert.Greater(effects.ActiveRewardTextCount, 0);
            Assert.IsNotNull(GameObject.Find("CardProjectile_00"));
            Assert.IsNotNull(GameObject.Find("RewardText_00"));

            yield return new WaitForSeconds(0.95f);
            Assert.AreEqual(0, effects.ActiveProjectileCount);
            Assert.AreEqual(0, effects.ActiveRewardTextCount);
        }

        [UnityTest]
        public IEnumerator MonsterArchetypesUseDistinctAuraLabelsAndBossHealthStyle()
        {
            GameObject testObject = new GameObject("MonsterVisualStyleTest");
            testObject.AddComponent<SpriteRenderer>();
            PrototypeVisual visual = testObject.AddComponent<PrototypeVisual>();
            MonsterHealthBar healthBar = testObject.AddComponent<MonsterHealthBar>();

            visual.SetMonsterStyle(MonsterArchetype.Fast);
            healthBar.Show(MonsterArchetype.Fast);
            Color fastAccent = visual.MonsterAccentColor;
            Assert.IsTrue(visual.HasMonsterAura);
            Assert.AreEqual("신속", healthBar.DisplayName);
            Assert.IsFalse(healthBar.IsBossStyle);

            visual.SetMonsterStyle(MonsterArchetype.Tank);
            healthBar.Show(MonsterArchetype.Tank);
            Assert.AreNotEqual(fastAccent, visual.MonsterAccentColor);
            Assert.AreEqual("중장", healthBar.DisplayName);

            visual.SetMonsterStyle(MonsterArchetype.Boss);
            healthBar.Show(MonsterArchetype.Boss);
            Assert.IsTrue(healthBar.IsBossStyle);
            Assert.AreEqual("운명의 수호자", healthBar.DisplayName);
            healthBar.SetHealth(0.2f);
            Assert.AreEqual(0.2f, healthBar.DisplayedNormalizedHealth, 0.001f);
            Assert.Greater(healthBar.CurrentBarColor.r, healthBar.CurrentBarColor.g);
            Assert.IsNotNull(testObject.transform.Find("MonsterAura"));
            Assert.IsNotNull(healthBar.DisplayRoot.Find("TypeName"));

            Object.Destroy(testObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MonstersAnimateSpawnMovementHitAndDeathBeforeReturningToPool()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            Monster monster = Object.FindObjectOfType<Monster>();
            MonsterSystem monsterSystem = Object.FindObjectOfType<MonsterSystem>();
            Assert.IsNotNull(monster);
            PrototypeVisual visual = monster.GetComponent<PrototypeVisual>();
            Assert.IsNotNull(visual);
            Assert.IsTrue(visual.IsSpawnAnimating);

            Vector3 initialScale = monster.transform.localScale;
            yield return new WaitForSeconds(0.08f);
            Assert.AreNotEqual(initialScale, monster.transform.localScale);

            int activeBeforeKill = monsterSystem.ActiveCount;
            monster.TakeDamage(monster.MaxHealth * 2f);
            Assert.IsFalse(monster.IsAlive);
            Assert.IsTrue(monster.IsDying);
            Assert.IsTrue(visual.IsDeathAnimating);
            Assert.IsTrue(monster.gameObject.activeSelf, "Death animation must remain visible before pooling.");
            Assert.AreEqual(activeBeforeKill - 1, monsterSystem.ActiveCount);

            yield return new WaitForSeconds(0.65f);
            Assert.IsFalse(monster.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator PerformanceModeCyclesAndPersistsFrameTargets()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            PerformanceManager performance = Object.FindObjectOfType<PerformanceManager>();
            Assert.AreEqual(DevicePerformanceMode.Balanced, performance.Mode);
            Assert.AreEqual(60, performance.TargetFrameRate);
            performance.CycleMode();
            Assert.AreEqual(DevicePerformanceMode.HighRefresh, performance.Mode);
            Assert.AreEqual(120, Application.targetFrameRate);
            performance.CycleMode();
            Assert.AreEqual(DevicePerformanceMode.BatterySaver, performance.Mode);
            Assert.AreEqual(30, Application.targetFrameRate);

            load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;
            performance = Object.FindObjectOfType<PerformanceManager>();
            Assert.AreEqual(DevicePerformanceMode.BatterySaver, performance.Mode);
            Assert.AreEqual(30, performance.TargetFrameRate);
        }

        [UnityTest]
        public IEnumerator SettingsPauseAndRestoreSelectedGameSpeed()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            PrototypeHud hud = Object.FindObjectOfType<PrototypeHud>();
            SettingsGuideController settingsUi = Object.FindObjectOfType<SettingsGuideController>();
            hud.ToggleSpeed();
            hud.ToggleSpeed();
            Assert.AreEqual(4f, Time.timeScale);

            settingsUi.Open();
            Assert.IsTrue(settingsUi.IsVisible);
            Assert.AreEqual(0f, Time.timeScale);
            settingsUi.Close();
            Assert.IsFalse(settingsUi.IsVisible);
            Assert.AreEqual(4f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator SettingsTogglesPersistAndGuidePagesOpen()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            GameSettingsService settings = Object.FindObjectOfType<GameSettingsService>();
            SettingsGuideController settingsUi = Object.FindObjectOfType<SettingsGuideController>();
            settingsUi.Open();
            settingsUi.ToggleBgm();
            settingsUi.ToggleSfx();
            settingsUi.ToggleVibration();
            settings.SetBgmVolume(0.35f);
            settings.SetSfxVolume(0.55f);
            Assert.IsFalse(settings.BgmEnabled);
            Assert.IsFalse(settings.SfxEnabled);
            Assert.IsFalse(settings.VibrationEnabled);
            Assert.AreEqual(0.35f, settings.BgmVolume, 0.001f);
            Assert.AreEqual(0.55f, settings.SfxVolume, 0.001f);
            Assert.IsNotNull(GameObject.Find("BgmVolume").GetComponent<Slider>());
            Assert.IsNotNull(GameObject.Find("SfxVolume").GetComponent<Slider>());
            RectTransform fill = GameObject.Find("BgmVolume").transform.Find("FillArea/Fill")
                .GetComponent<RectTransform>();
            Assert.AreEqual(0f, fill.anchorMin.y, 0.001f);
            Assert.AreEqual(1f, fill.anchorMax.y, 0.001f);
            Assert.AreEqual(0f, fill.offsetMin.y, 0.001f);
            Assert.AreEqual(0f, fill.offsetMax.y, 0.001f);
            settingsUi.ShowPokerHands();
            Assert.AreEqual(GuidePage.PokerHands, settingsUi.CurrentPage);
            settingsUi.ShowRules();
            Assert.AreEqual(GuidePage.Rules, settingsUi.CurrentPage);

            load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;
            settings = Object.FindObjectOfType<GameSettingsService>();
            Assert.IsFalse(settings.BgmEnabled);
            Assert.IsFalse(settings.SfxEnabled);
            Assert.IsFalse(settings.VibrationEnabled);
            Assert.AreEqual(0.35f, settings.BgmVolume, 0.001f);
            Assert.AreEqual(0.55f, settings.SfxVolume, 0.001f);
        }

        [UnityTest]
        public IEnumerator FirstRunTutorialWaitsForStartupAndCanBeSkipped()
        {
            StartupMenuController.BypassForTests = false;
            TutorialController.BypassForTests = false;
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            StartupMenuController menu = Object.FindObjectOfType<StartupMenuController>();
            TutorialController tutorial = Object.FindObjectOfType<TutorialController>();
            Assert.IsTrue(menu.IsVisible);
            Assert.IsFalse(tutorial.IsVisible);

            menu.StartNewGame();
            yield return null;
            Assert.IsTrue(tutorial.IsVisible);
            Assert.AreEqual(TutorialStep.Summon, tutorial.CurrentStep);

            tutorial.SkipTutorial();
            Assert.IsFalse(tutorial.IsVisible);
            Assert.AreEqual(TutorialStep.Complete, tutorial.CurrentStep);
        }

        [UnityTest]
        public IEnumerator TutorialAdvancesFromSummonThroughSpeedUsingRealActions()
        {
            TutorialController.BypassForTests = false;
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            TutorialController tutorial = Object.FindObjectOfType<TutorialController>();
            CardSummonController summon = Object.FindObjectOfType<CardSummonController>();
            EconomyService economy = Object.FindObjectOfType<EconomyService>();
            PrototypeHud hud = Object.FindObjectOfType<PrototypeHud>();
            Assert.AreEqual(TutorialStep.Summon, tutorial.CurrentStep);

            summon.BeginSummonPlacement();
            yield return null;
            Assert.AreEqual(TutorialStep.Placement, tutorial.CurrentStep);
            summon.SummonFirstAvailable();
            Assert.AreEqual(TutorialStep.Selection, tutorial.CurrentStep);

            CardTower first = Object.FindObjectOfType<CardTower>();
            int added = 0;
            for (int rank = (int)CardRank.Two; rank <= (int)CardRank.Ace && added < 4; rank++)
            {
                PlayingCard candidate = new PlayingCard(CardSuit.Spade, (CardRank)rank);
                if (candidate.Suit == first.Card.Suit && candidate.Rank == first.Card.Rank) continue;
                summon.SummonForTesting(candidate);
                added++;
            }
            CardTower[] active = Object.FindObjectsOfType<CardTower>();
            Assert.AreEqual(5, active.Length);
            for (int i = 0; i < active.Length; i++) summon.ToggleSelection(active[i]);
            Assert.AreEqual(TutorialStep.Merge, tutorial.CurrentStep);

            economy.AddGold(1000);
            summon.MergeSelected();
            Assert.AreEqual(TutorialStep.Upgrade, tutorial.CurrentStep);
            summon.UpgradeSelectedHand();
            Assert.AreEqual(TutorialStep.Speed, tutorial.CurrentStep);
            hud.ToggleSpeed();
            Assert.AreEqual(TutorialStep.Complete, tutorial.CurrentStep);
            Assert.IsFalse(tutorial.IsVisible);
        }

        [UnityTest]
        public IEnumerator StartupMenuShowsNewGameWhenNoSaveExists()
        {
            StartupMenuController.BypassForTests = false;
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            StartupMenuController menu = Object.FindObjectOfType<StartupMenuController>();
            Assert.IsNotNull(menu);
            Assert.IsTrue(menu.IsVisible);
            Assert.IsFalse(menu.CanContinue);
            Assert.AreEqual(0f, Time.timeScale);

            menu.StartNewGame();
            yield return null;
            Assert.IsFalse(menu.IsVisible);
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator StartupMenuOffersContinueForSavedRun()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;
            EconomyService economy = Object.FindObjectOfType<EconomyService>();
            economy.AddGold(432);
            int expectedGold = economy.Gold;
            Object.FindObjectOfType<RunSaveService>().SaveNow();

            StartupMenuController.BypassForTests = false;
            load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            StartupMenuController menu = Object.FindObjectOfType<StartupMenuController>();
            Assert.IsTrue(menu.IsVisible);
            Assert.IsTrue(menu.CanContinue);
            Assert.AreEqual(0f, Time.timeScale);
            Assert.AreEqual(expectedGold, Object.FindObjectOfType<EconomyService>().Gold);

            menu.ContinueGame();
            Assert.IsFalse(menu.IsVisible);
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator BossMilestoneOffersOneRunGrowthChoice()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            GrowthChoiceController growth = Object.FindObjectOfType<GrowthChoiceController>();
            RunModifierService modifiers = Object.FindObjectOfType<RunModifierService>();
            Assert.IsFalse(growth.IsChoiceVisible);
            growth.OfferForTesting(10);
            Assert.IsTrue(growth.IsChoiceVisible);
            growth.SelectAttack();

            Assert.IsFalse(growth.IsChoiceVisible);
            Assert.AreEqual(1.15f, modifiers.DamageMultiplier, 0.001f);
            Assert.AreEqual(1, modifiers.ChoiceCount);
        }

        [UnityTest]
        public IEnumerator ActiveRunRestoresGoldTowerMonstersWaveAndGrowthAfterSceneReload()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            EconomyService economy = Object.FindObjectOfType<EconomyService>();
            CardSummonController summon = Object.FindObjectOfType<CardSummonController>();
            RunModifierService modifiers = Object.FindObjectOfType<RunModifierService>();
            RunSaveService save = Object.FindObjectOfType<RunSaveService>();
            WaveDirector waves = Object.FindObjectOfType<WaveDirector>();
            MonsterSystem monsters = Object.FindObjectOfType<MonsterSystem>();
            economy.AddGold(321);
            summon.SummonForTesting(new PlayingCard(CardSuit.Heart, CardRank.Ace));
            modifiers.Apply(RunGrowthChoice.AttackPower);
            int expectedGold = economy.Gold;
            int expectedRound = waves.CurrentRound;
            int expectedMonsters = monsters.ActiveCount;
            save.SaveNow();

            load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            save = Object.FindObjectOfType<RunSaveService>();
            economy = Object.FindObjectOfType<EconomyService>();
            modifiers = Object.FindObjectOfType<RunModifierService>();
            waves = Object.FindObjectOfType<WaveDirector>();
            monsters = Object.FindObjectOfType<MonsterSystem>();
            CardTower restoredTower = Object.FindObjectOfType<CardTower>();
            Assert.IsTrue(save.WasRestored);
            Assert.AreEqual(expectedGold, economy.Gold);
            Assert.AreEqual(expectedRound, waves.CurrentRound);
            Assert.AreEqual(expectedMonsters, monsters.ActiveCount);
            Assert.AreEqual(1.15f, modifiers.DamageMultiplier, 0.001f);
            Assert.IsNotNull(restoredTower);
            Assert.AreEqual(CardRank.Ace, restoredTower.Card.Rank);
        }

        [UnityTest]
        public IEnumerator SelectedTowerShowsCombatStatsAndRange()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            CardSummonController summon = Object.FindObjectOfType<CardSummonController>();
            summon.SummonForTesting(new PlayingCard(CardSuit.Heart, CardRank.Ace));
            CardTower tower = Object.FindObjectOfType<CardTower>();
            StringAssert.Contains("PlayingCard", tower.GetComponent<SpriteRenderer>().sprite.name);
            Transform cardLabel = tower.transform.Find("CardLabel");
            Assert.IsNotNull(cardLabel, "A summoned card must create a visible rank and suit label.");
            TextMesh cardText = cardLabel.GetComponent<TextMesh>();
            Assert.IsNotNull(cardText);
            StringAssert.Contains("A", cardText.text);
            StringAssert.Contains("♥", cardText.text);
            Assert.Greater(cardLabel.GetComponent<MeshRenderer>().sortingOrder,
                tower.GetComponent<SpriteRenderer>().sortingOrder,
                "The card face must not cover the rank and suit label.");
            Transform handLabel = tower.transform.Find("CardHandLabel");
            Assert.IsNotNull(handLabel, "The poker grade must have its own readable footer.");
            StringAssert.Contains("하이", handLabel.GetComponent<TextMesh>().text);
            Assert.Greater(handLabel.GetComponent<MeshRenderer>().sortingOrder,
                tower.GetComponent<SpriteRenderer>().sortingOrder);
            summon.ToggleSelection(tower);
            yield return null;

            Assert.AreSame(tower, summon.FocusedTower);
            Assert.Greater(tower.CurrentDamage, 0f);
            Assert.Greater(tower.EstimatedDps, 0f);
            StringAssert.Contains("DPS", summon.GetFocusedCombatSummary());
            LineRenderer rangeLine = Object.FindObjectOfType<TowerRangeIndicator>().GetComponent<LineRenderer>();
            Assert.IsTrue(rangeLine.enabled);
        }

        [UnityTest]
        public IEnumerator FiveSelectedCardsMergeIntoOneTower()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            EconomyService economy = Object.FindObjectOfType<EconomyService>();
            CardSummonController summon = Object.FindObjectOfType<CardSummonController>();
            CardTowerSystem towerSystem = Object.FindObjectOfType<CardTowerSystem>();
            economy.AddGold(1000);
            summon.SummonForTesting(new PlayingCard(CardSuit.Spade, CardRank.Ten));
            summon.SummonForTesting(new PlayingCard(CardSuit.Spade, CardRank.Jack));
            summon.SummonForTesting(new PlayingCard(CardSuit.Spade, CardRank.Queen));
            summon.SummonForTesting(new PlayingCard(CardSuit.Spade, CardRank.King));
            summon.SummonForTesting(new PlayingCard(CardSuit.Spade, CardRank.Ace));

            CardTower[] activeTowers = Object.FindObjectsOfType<CardTower>();
            Assert.AreEqual(5, activeTowers.Length);
            for (int i = 0; i < activeTowers.Length; i++) summon.ToggleSelection(activeTowers[i]);
            Assert.AreEqual(5, summon.SelectedCount);

            summon.MergeSelected();
            yield return null;

            PresentationEffectController presentation = Object.FindObjectOfType<PresentationEffectController>();
            Assert.IsTrue(presentation.IsPlaying);
            Assert.AreEqual(PokerHand.RoyalStraightFlush, presentation.LastFusionHand);
            Assert.AreEqual("FUSION_LEGENDARY", presentation.LastPresentation);
            Assert.AreEqual(12, presentation.LastFusionBurstCount);
            Assert.AreEqual(2, Object.FindObjectOfType<GameSettingsService>().LastMergeSoundTier);
            Assert.IsTrue(GameObject.Find("FusionTierBurst").activeSelf);

            Assert.AreEqual(1, towerSystem.ActiveCount);
            Assert.AreEqual(0, summon.SelectedCount);
            CardTower mergedTower = Object.FindObjectOfType<CardTower>();
            Assert.IsTrue(mergedTower.IsFusionResult);
            Assert.AreEqual(CardRank.Ace, mergedTower.Card.Rank,
                "Royal straight flush must display its actual primary rank.");
            summon.ToggleSelection(mergedTower);
            Assert.AreEqual(0, summon.SelectedCount, "Fusion results must never enter merge selection.");
            Assert.IsTrue(summon.CanUpgradeSelection);
            summon.MergeSelected();
            Assert.AreEqual(1, towerSystem.ActiveCount, "A completed hand cannot be merged again.");

            int goldBeforeSale = economy.Gold;
            int sellValue = summon.GetFocusedSellValue();
            summon.SellFocusedTower();
            Assert.AreEqual(0, towerSystem.ActiveCount, "Selling must recover the occupied slot.");
            Assert.AreEqual(goldBeforeSale + sellValue, economy.Gold);
            Assert.IsFalse(summon.CanSellSelection);
        }

        [UnityTest]
        public IEnumerator ExactDuplicateCardsCannotBeConsumedByMerge()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            CardSummonController summon = Object.FindObjectOfType<CardSummonController>();
            CardTowerSystem towerSystem = Object.FindObjectOfType<CardTowerSystem>();
            summon.SummonForTesting(new PlayingCard(CardSuit.Spade, CardRank.Ace));
            summon.SummonForTesting(new PlayingCard(CardSuit.Spade, CardRank.Ace));
            summon.SummonForTesting(new PlayingCard(CardSuit.Heart, CardRank.Three));
            summon.SummonForTesting(new PlayingCard(CardSuit.Club, CardRank.Four));
            summon.SummonForTesting(new PlayingCard(CardSuit.Diamond, CardRank.Five));
            CardTower[] activeTowers = Object.FindObjectsOfType<CardTower>();
            for (int i = 0; i < activeTowers.Length; i++) summon.ToggleSelection(activeTowers[i]);

            Assert.AreEqual(5, summon.SelectedCount);
            Assert.IsFalse(summon.CanMergeSelection);
            StringAssert.Contains("동일 카드 중복", GameObject.Find("SelectionText").GetComponent<Text>().text);
            summon.MergeSelected();
            yield return null;

            Assert.AreEqual(5, towerSystem.ActiveCount);
            Assert.AreEqual(5, summon.SelectedCount);
        }

        [UnityTest]
        public IEnumerator SevenPairDisplaysSevenInsteadOfAceKicker()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            CardSummonController summon = Object.FindObjectOfType<CardSummonController>();
            summon.SummonForTesting(new PlayingCard(CardSuit.Spade, CardRank.Seven));
            summon.SummonForTesting(new PlayingCard(CardSuit.Heart, CardRank.Seven));
            summon.SummonForTesting(new PlayingCard(CardSuit.Diamond, CardRank.Ace));
            summon.SummonForTesting(new PlayingCard(CardSuit.Club, CardRank.King));
            summon.SummonForTesting(new PlayingCard(CardSuit.Club, CardRank.Three));
            CardTower[] activeTowers = Object.FindObjectsOfType<CardTower>();
            for (int i = 0; i < activeTowers.Length; i++) summon.ToggleSelection(activeTowers[i]);
            Assert.AreEqual("합성 가능 · 원페어", GameObject.Find("SelectionText").GetComponent<Text>().text);
            Assert.AreEqual(5, activeTowers.Length);
            summon.MergeSelected();
            yield return null;

            CardTower merged = Object.FindObjectOfType<CardTower>();
            Assert.AreEqual(PokerHand.OnePair, merged.Hand);
            Assert.AreEqual(CardRank.Seven, merged.Card.Rank);
            StringAssert.StartsWith("7", merged.transform.Find("CardLabel").GetComponent<TextMesh>().text);
            StringAssert.Contains("원페어",
                merged.transform.Find("CardHandLabel").GetComponent<TextMesh>().text);
        }

        [UnityTest]
        public IEnumerator SummonButtonEntersPlacementModeWithoutSpendingGold()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            EconomyService economy = Object.FindObjectOfType<EconomyService>();
            CardSummonController summon = Object.FindObjectOfType<CardSummonController>();
            int goldBefore = economy.Gold;
            summon.BeginSummonPlacement();

            Assert.IsTrue(summon.IsPlacementPending);
            Assert.AreEqual(goldBefore, economy.Gold);
        }

        [UnityTest]
        public IEnumerator TowersCanMoveToEmptySlotsAndSwapPositions()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            CardSummonController summon = Object.FindObjectOfType<CardSummonController>();
            summon.SummonForTesting(new PlayingCard(CardSuit.Heart, CardRank.Two));
            summon.SummonForTesting(new PlayingCard(CardSuit.Club, CardRank.King));
            CardTower[] towers = Object.FindObjectsOfType<CardTower>();
            CardTower two = towers[0].Card.Rank == CardRank.Two ? towers[0] : towers[1];
            CardTower king = towers[0].Card.Rank == CardRank.King ? towers[0] : towers[1];

            Assert.IsTrue(summon.MoveTowerToSlot(two, 2));
            Assert.AreEqual(2, two.SlotIndex);
            Assert.AreEqual(1, king.SlotIndex);

            Assert.IsTrue(summon.MoveTowerToSlot(two, 1));
            Assert.AreEqual(1, two.SlotIndex);
            Assert.AreEqual(2, king.SlotIndex);
        }

        [UnityTest]
        public IEnumerator SpeedControlCyclesOneTwoFourOne()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            PrototypeHud hud = Object.FindObjectOfType<PrototypeHud>();
            hud.ToggleSpeed();
            Assert.AreEqual(2f, Time.timeScale);
            hud.ToggleSpeed();
            Assert.AreEqual(4f, Time.timeScale);
            hud.ToggleSpeed();
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator InstantAttackFeedbackMatchesImmediateDamageAndRendersAboveMonsters()
        {
            GameObject testObject = new GameObject("DeferredCombatFeedbackTest");
            CombatEffectSystem effects = testObject.AddComponent<CombatEffectSystem>();
            effects.Configure(8);
            effects.PlayAttackFeedback(Vector3.zero, Vector3.right * 2f, 123f, false,
                PokerHand.OnePair, CardSuit.Diamond);
            GameObject damageText = testObject.transform.Find("DamageText_00").gameObject;

            Assert.AreEqual(0, effects.ActiveProjectileCount);
            Assert.Greater(effects.ActiveImpactCount, 0);
            Assert.IsTrue(damageText.activeSelf);
            Assert.AreEqual("123", damageText.GetComponent<TextMesh>().text);
            var beam = testObject.transform.Find("AttackBeam_00").GetComponent<LineRenderer>();
            var impact = testObject.transform.Find("HitBurst_00").GetComponent<SpriteRenderer>();
            Assert.IsTrue(beam.enabled);
            Assert.Greater(beam.sortingOrder, 900);
            Assert.Greater(impact.sortingOrder, beam.sortingOrder);
            Assert.Greater(damageText.GetComponent<MeshRenderer>().sortingOrder, impact.sortingOrder);
            yield return new WaitForSeconds(0.6f);
            Assert.IsFalse(damageText.activeSelf);
            Assert.AreEqual(0, effects.ActiveImpactCount);
            Object.Destroy(testObject);
        }

        [UnityTest]
        public IEnumerator LethalChallengeBossHitCannotBecomeTimeoutFailureDuringDeathAnimation()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            WaveDirector waves = Object.FindObjectOfType<WaveDirector>();
            Assert.IsTrue(waves.TrySpawnChallengeBoss());
            Monster boss = null;
            foreach (Monster candidate in Object.FindObjectsOfType<Monster>())
                if (candidate.IsAlive && candidate.Archetype == MonsterArchetype.Boss) boss = candidate;
            Assert.IsNotNull(boss);
            boss.TakeDamage(boss.MaxHealth * 2f);
            Assert.IsTrue(waves.IsChallengeBossDefeatPending);
            yield return new WaitForSeconds(0.65f);
            Assert.IsFalse(waves.IsChallengeBossDefeatPending);
            Assert.IsFalse(waves.HasActiveChallengeBoss);
        }

        [UnityTest]
        public IEnumerator BossAppearanceCrossfadesMusicAndDefeatRestoresBattleTheme()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            WaveDirector waves = Object.FindObjectOfType<WaveDirector>();
            GameSettingsService settings = Object.FindObjectOfType<GameSettingsService>();
            Assert.IsFalse(settings.IsBossMusicActive);
            Assert.IsTrue(waves.TrySpawnChallengeBoss());
            yield return new WaitForSecondsRealtime(0.25f);
            Assert.IsTrue(settings.IsBossMusicActive);
            Assert.Greater(settings.BossMusicBlend, 0.05f);

            Monster boss = null;
            foreach (Monster candidate in Object.FindObjectsOfType<Monster>())
                if (candidate.IsAlive && candidate.Archetype == MonsterArchetype.Boss) boss = candidate;
            Assert.IsNotNull(boss);
            boss.TakeDamage(boss.MaxHealth * 2f);
            yield return new WaitForSecondsRealtime(0.75f);
            Assert.IsFalse(settings.IsBossMusicActive);
            float blendAfterDefeat = settings.BossMusicBlend;
            yield return new WaitForSecondsRealtime(0.25f);
            Assert.Less(settings.BossMusicBlend, blendAfterDefeat);
            Assert.IsTrue(settings.IsBgmPlaying);
        }

        [UnityTest]
        public IEnumerator PlacementHighlightsAndMobileBackCancellationAreAvailable()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            CardSummonController summon = Object.FindObjectOfType<CardSummonController>();
            MobileBackController mobileBack = Object.FindObjectOfType<MobileBackController>();
            Assert.IsNotNull(mobileBack);
            summon.BeginSummonPlacement();
            int highlighted = 0;
            foreach (PrototypeVisual visual in Object.FindObjectsOfType<PrototypeVisual>())
                if (visual.IsPlacementSlot && visual.IsPlacementHighlighted) highlighted++;
            Assert.Greater(highlighted, 0);

            mobileBack.HandleBackPressed();
            Assert.IsFalse(summon.IsPlacementPending);
            foreach (PrototypeVisual visual in Object.FindObjectsOfType<PrototypeVisual>())
                if (visual.IsPlacementSlot) Assert.IsFalse(visual.IsPlacementHighlighted);
        }

        [UnityTest]
        public IEnumerator CommonAndroidViewportsKeepRouteSlotsTowersAndBackgroundInsideSafeLayout()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            Camera camera = Camera.main;
            LoopPath loop = Object.FindObjectOfType<LoopPath>();
            CardSummonController summon = Object.FindObjectOfType<CardSummonController>();
            summon.SummonForTesting(new PlayingCard(CardSuit.Spade, CardRank.Ace));
            CardTower tower = Object.FindObjectOfType<CardTower>();
            float[] aspects = { 9f / 16f, 9f / 19.5f, 9f / 20f, 3f / 4f, 16f / 9f };
            float maximumOrthographicSize = camera.orthographicSize;
            for (int profile = 0; profile < aspects.Length; profile++)
            {
                camera.aspect = aspects[profile];
                loop.EnableViewportSafety(camera, 1.05f, 0.9f);
                maximumOrthographicSize = Mathf.Max(maximumOrthographicSize, camera.orthographicSize);
                float cameraHalfWidth = camera.orthographicSize * camera.aspect;
                for (int i = 0; i < 64; i++)
                {
                    Vector3 point = loop.GetPosition(i / 64f);
                    Assert.LessOrEqual(Mathf.Abs(point.x) + 1.05f, cameraHalfWidth + 0.001f,
                        "Route escaped viewport for aspect " + aspects[profile]);
                }

                float routeRight = loop.GetPosition(0f).x;
                float outerSlotRight = float.MinValue;
                for (int i = 0; i < summon.PlacementSlotCount; i++)
                    outerSlotRight = Mathf.Max(outerSlotRight, summon.GetPlacementSlotPosition(i).x);
                Assert.GreaterOrEqual(routeRight - outerSlotRight, 1.28f,
                    "Boss route overlaps the outer card column for aspect " + aspects[profile]);
                Assert.AreEqual(summon.GetPlacementSlotPosition(tower.SlotIndex).x,
                    tower.transform.position.x, 0.001f, "Placed tower did not follow viewport relayout.");

                SpriteRenderer background = GameObject.Find("CasinoArenaBackground").GetComponent<SpriteRenderer>();
                Assert.GreaterOrEqual(background.bounds.extents.x, cameraHalfWidth - 0.001f);
                Assert.GreaterOrEqual(background.bounds.extents.y, camera.orthographicSize - 0.001f);
            }
            Assert.Greater(maximumOrthographicSize, 8.8f,
                "Very tall Android screens should use camera expansion instead of over-compressing cards.");
        }

        [UnityTest]
        public IEnumerator GameOverShowsDetailedResultAndExportsBalanceLog()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("CardDefensePrototype", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            WaveDirector waves = Object.FindObjectOfType<WaveDirector>();
            RunStatisticsService statistics = Object.FindObjectOfType<RunStatisticsService>();
            RunResultController result = Object.FindObjectOfType<RunResultController>();
            Assert.IsNotNull(result);
            Assert.IsFalse(result.IsVisible);

            waves.ForceRoundForTesting(10);
            waves.ForceRoundForTesting(20);
            waves.ForceRoundForTesting(30);
            Assert.AreEqual(3, statistics.Checkpoints.Count);
            waves.ForceGameOverForTesting();
            yield return null;

            Assert.IsTrue(result.IsVisible);
            StringAssert.Contains("패배 원인", result.SummaryText);
            StringAssert.Contains("R30", result.CheckpointText);
            Assert.IsFalse(string.IsNullOrEmpty(statistics.LastExportPath));
            Assert.IsTrue(System.IO.File.Exists(statistics.LastExportPath));
            string json = System.IO.File.ReadAllText(statistics.LastExportPath);
            StringAssert.Contains("\"FinalState\"", json);
            StringAssert.Contains("\"Round\": 30", json);
            System.IO.File.Delete(statistics.LastExportPath);
        }
    }
}

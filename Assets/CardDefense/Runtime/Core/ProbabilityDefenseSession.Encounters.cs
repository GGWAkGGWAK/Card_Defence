using CardDefense.Cards;
using UnityEngine;
using Rules = CardDefense.Core.ProbabilityDefenseRules;

namespace CardDefense.Core
{
    public sealed partial class ProbabilityDefenseSession
    {
        private enum EnemyKind { Normal, RegularBoss, MissionBoss }

        [System.Serializable]
        private struct RewardPiece
        {
            public PokerHand hand;
            public CardSuit suit;
        }

        private Enemy regularBoss, missionBoss;
        private bool bossCleared, bossRewardPending;
        private int missionWins, missionStarts, missionRisk;
        private float missionTime = -1f, missionCooldown = 25f;
        private int reinforcements, reinforcementIndex, reinforcementRound;
        private float reinforcementTimer;

        private void UpdateRecord()
        {
            string key = activeSaveKey == SaveKey ? BestKey : activeSaveKey + ".BestRound";
            bestRound = Mathf.Max(bestRound, PlayerPrefs.GetInt(key, 0));
            if (round <= bestRound) return;
            bestRound = round;
            PlayerPrefs.SetInt(key, bestRound);
            PlayerPrefs.Save();
        }

        private bool CheckDefeat()
        {
            if (AliveCount() < Rules.DefeatLimit) return false;
            Finish("생존 몬스터 80마리");
            return true;
        }

        private void CreditDefeat(Enemy enemy)
        {
            kills++;
            int credit = Rules.CreditKills(ref rewardProgress, 1, ref bonusGoldRewards);
            gold += credit;
            if (credit > 0) effects.PlayGoldReward(enemy.Monster.transform.position, credit);
            if (enemy == regularBoss)
            {
                regularBoss = null;
                bossCleared = bossRewardPending = true;
                bossesKilled++;
                ClearSelection();
                helpPanel.SetActive(false);
                Time.timeScale = 0f;
            }
            else if (enemy == missionBoss)
            {
                missionBoss = null;
                if (missionTime >= 0f)
                {
                    missionWins++;
                    gold += Rules.MissionGold(missionRisk);
                    missionCooldown = 75f;
                    missionTime = -1f;
                    notice = "특수 임무 성공";
                }
            }
        }

        private void ChooseBossReward(int suit)
        {
            if (!bossRewardPending || ended || suit < -1 || suit > 3) return;
            bool random = suit < 0;
            PokerHand hand = Rules.RewardHand(round, random && Random.Range(0, 5) == 0);
            AddPiece(SummonPoint, hand, (CardSuit)(random ? Random.Range(0, 4) : suit));
            bossRewardPending = false;
            if (round >= 100)
            {
                augmentPending = true;
                Save();
                UpdateHud();
                return;
            }
            CompleteBossRewards();
        }

        private void CompleteBossRewards()
        {
            if (roundTime >= Rules.RoundSeconds) AdvanceRound();
            Save();
            Time.timeScale = speed;
            notice = "정규 보스 보상 · 소환 지점에 합류";
            UpdateHud();
        }

        private void AdvanceRound()
        {
            round++;
            roundTime = spawnTime = 0f;
            spawnIndex = 0;
            bossCleared = false;
            UpdateRecord();
        }

        private bool CanStartMission => !ended && !RewardPending && missionCooldown <= 0f && missionBoss == null;

        private void StartMission()
        {
            if (!CanStartMission) return;
            missionRisk = Rules.MissionRisk(round, missionWins);
            var suit = (CardSuit)(missionStarts++ % 4);
            missionTime = 25f;
            missionBoss = SpawnEnemy(Rules.NormalHealth(round) * Rules.MissionHealthMultiplier(missionRisk),
                suit, EnemyKind.MissionBoss);
            notice = "운명의 수호자 등장";
            if (!CheckDefeat()) Save();
            UpdateHud();
        }

        private void TickMission(float dt)
        {
            missionCooldown = Mathf.Max(0f, missionCooldown - dt);
            if (missionBoss != null && missionTime >= 0f)
            {
                missionTime -= dt;
                if (missionTime < 0f && missionBoss != null)
                {
                    missionTime = -1f;
                    missionCooldown = 75f;
                    missionBoss.Monster.Enrage(.30f, .20f);
                    reinforcements = Rules.MissionReinforcements(missionRisk);
                    reinforcementIndex = 0;
                    reinforcementRound = round;
                    reinforcementTimer = 0f;
                    notice = "특수 임무 실패 · 보스 격노 및 증원";
                }
            }
            if (reinforcements <= 0) return;
            reinforcementTimer -= dt;
            if (reinforcementTimer > 0f) return;
            SpawnEnemy(Rules.Health(reinforcementRound, false),
                Rules.SpawnSuit(reinforcementRound, reinforcementIndex++), EnemyKind.Normal, reinforcementRound);
            reinforcements--;
            reinforcementTimer += Rules.SpawnSeconds;
            CheckDefeat();
        }
    }
}

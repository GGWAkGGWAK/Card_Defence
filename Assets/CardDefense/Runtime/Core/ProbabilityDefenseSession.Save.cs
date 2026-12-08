using System;
using System.Collections.Generic;
using CardDefense.Cards;
using CardDefense.Enemies;
using UnityEngine;
using Rules = CardDefense.Core.ProbabilityDefenseRules;

namespace CardDefense.Core
{
    public sealed partial class ProbabilityDefenseSession
    {
        [Serializable]
        private sealed class Snapshot
        {
            public int version = 5;
            public int gold, round, spawnIndex, kills, rewardProgress;
            public float roundTime, spawnTime;
            public int[] levels;
            public int bossesKilled, missionWins, missionStarts, missionRisk;
            public int reinforcements, reinforcementIndex, reinforcementRound;
            public float missionTime = -1f;
            public float missionCooldown = 25f;
            public float reinforcementTimer;
            public bool bossCleared, bossRewardPending;
            public List<RewardPiece> rewards;
            public float[] effectiveDamage;
            public List<SavedPiece> pieces = new List<SavedPiece>();
            public List<SavedEnemy> enemies = new List<SavedEnemy>();
        }

        [Serializable]
        private struct SavedPiece
        {
            public int x, y, shots;
            public float attackWait, moveWait;
            public PokerHand hand;
            public CardSuit suit;
        }

        [Serializable]
        private struct SavedEnemy
        {
            public MonsterSnapshot monster;
            public CardSuit suit;
            public EnemyKind kind;
        }

        public void Save()
        {
            if (!ready || ended) return;
            var snapshot = new Snapshot { gold = gold, round = round, spawnIndex = spawnIndex,
                kills = kills, rewardProgress = rewardProgress, roundTime = roundTime, spawnTime = spawnTime,
                levels = levels, bossesKilled = bossesKilled, effectiveDamage = effectiveDamage,
                bossCleared = bossCleared, bossRewardPending = bossRewardPending, rewards = rewards,
                missionWins = missionWins, missionStarts = missionStarts, missionRisk = missionRisk,
                missionTime = missionTime, missionCooldown = missionCooldown,
                reinforcements = reinforcements, reinforcementIndex = reinforcementIndex,
                reinforcementRound = reinforcementRound, reinforcementTimer = reinforcementTimer };
            foreach (Piece piece in pieces)
                snapshot.pieces.Add(new SavedPiece { x = piece.X, y = piece.Y, hand = piece.Hand,
                    suit = piece.Suit, shots = piece.Shots, attackWait = piece.AttackWait, moveWait = piece.MoveWait });
            foreach (Enemy enemy in enemies)
            {
                if (enemy.Monster.IsAlive)
                    snapshot.enemies.Add(new SavedEnemy { monster = enemy.Monster.CaptureSnapshot(),
                        suit = enemy.Suit, kind = enemy.Kind });
            }
            PlayerPrefs.SetString(activeSaveKey, JsonUtility.ToJson(snapshot));
            PlayerPrefs.Save();
        }

        private void Restore()
        {
            if (!PlayerPrefs.HasKey(activeSaveKey)) return;
            Snapshot snapshot;
            try { snapshot = JsonUtility.FromJson<Snapshot>(PlayerPrefs.GetString(activeSaveKey)); }
            catch (ArgumentException) { return; }
            if (snapshot == null || snapshot.version != 5 || snapshot.round < 1 ||
                snapshot.pieces == null || snapshot.enemies == null ||
                snapshot.levels?.Length != 4) return;

            round = snapshot.round;
            roundTime = Mathf.Clamp(snapshot.roundTime, 0, Rules.HasBoss(round) ? Rules.BossDeadline : Rules.RoundSeconds);
            spawnTime = Mathf.Clamp(snapshot.spawnTime, -Rules.RoundSeconds, Rules.SpawnSeconds);
            spawnIndex = Mathf.Clamp(snapshot.spawnIndex, 0, Rules.NormalCount(round) + (Rules.HasBoss(round) ? 1 : 0));
            gold = Mathf.Max(0, snapshot.gold);
            kills = Mathf.Max(0, snapshot.kills);
            rewardProgress = Mathf.Clamp(snapshot.rewardProgress, 0, 9);
            for (int i = 0; i < levels.Length; i++) levels[i] = Mathf.Clamp(snapshot.levels[i], 0, Rules.MaxUpgrade);
            bossesKilled = snapshot.bossesKilled;
            bossCleared = snapshot.bossCleared;
            bossRewardPending = snapshot.bossRewardPending;
            if (snapshot.rewards != null)
                foreach (RewardPiece reward in snapshot.rewards)
                    if ((uint)reward.hand < 10 && (uint)reward.suit < 4) rewards.Add(reward);
            missionWins = snapshot.missionWins;
            missionStarts = snapshot.missionStarts;
            missionRisk = snapshot.missionRisk;
            missionTime = snapshot.missionTime;
            missionCooldown = snapshot.missionCooldown;
            reinforcements = Mathf.Clamp(snapshot.reinforcements, 0, 15);
            reinforcementIndex = Mathf.Clamp(snapshot.reinforcementIndex, 0, 15 - reinforcements);
            reinforcementRound = Mathf.Max(1, snapshot.reinforcementRound);
            reinforcementTimer = snapshot.reinforcementTimer;
            if (snapshot.effectiveDamage?.Length == 4) Array.Copy(snapshot.effectiveDamage, effectiveDamage, 4);
            foreach (SavedPiece saved in snapshot.pieces)
            {
                if (pieces.Count >= Rules.Capacity) break;
                if ((uint)saved.hand >= 10 || (uint)saved.suit >= 4 || !Rules.Fits(saved.x, saved.y, occupancy)) continue;
                Piece piece = AddPiece(saved.x, saved.y, saved.hand, saved.suit);
                piece.Shots = Mathf.Clamp(saved.shots, 0, 3);
                piece.AttackWait = Mathf.Clamp(saved.attackWait, 0, Rules.AttackSeconds);
                piece.MoveWait = Mathf.Clamp(saved.moveWait, 0, 2);
            }
            foreach (SavedEnemy saved in snapshot.enemies)
            {
                if (enemies.Count >= Rules.DefeatLimit) break;
                if ((uint)saved.suit >= 4 || (uint)saved.kind > 2 ||
                    (saved.kind == EnemyKind.RegularBoss && (!Rules.HasBoss(round) || regularBoss != null)) ||
                    (saved.kind == EnemyKind.MissionBoss && missionBoss != null)) continue;
                Monster monster = pool.Get();
                monster.Restore(path, saved.monster, release);
                Enemy enemy = AddEnemy(monster, saved.suit, saved.kind);
                if (saved.kind == EnemyKind.RegularBoss) regularBoss = enemy;
                if (saved.kind == EnemyKind.MissionBoss) missionBoss = enemy;
            }
            notice = "v0.5 전투 이어하기";
        }
    }
}

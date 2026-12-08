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
            public int version = 8;
            public int gold, round, spawnIndex, kills, rewardProgress;
            public float roundTime, spawnTime;
            public int[] levels;
            public int bossesKilled, missionWins, missionStarts, missionRisk;
            public int reinforcements, reinforcementIndex, reinforcementRound;
            public float missionTime = -1f;
            public float missionCooldown = 25f;
            public float reinforcementTimer;
            public bool bossCleared, bossRewardPending;
            public bool augmentPending;
            public int augmentChoice, bonusGoldRewards;
            public int[] speedAugments, damageAugments;
            public List<RewardPiece> rewards;
            public float[] effectiveDamage;
            public List<SavedPiece> pieces = new List<SavedPiece>();
            public List<SavedEnemy> enemies = new List<SavedEnemy>();
        }

        [Serializable]
        private struct SavedPiece
        {
            public int x, y, id, shots;
            public float attackWait;
            public Vector2 position, goal;
            public bool moving;
            public PokerHand hand;
            public CardSuit suit;
        }

        [Serializable]
        private struct SavedEnemy
        {
            public MonsterSnapshot monster;
            public CardSuit suit;
            public EnemyKind kind;
            public int visualRound;
        }

        public void Save()
        {
            if (!ready || ended) return;
            var snapshot = new Snapshot { gold = gold, round = round, spawnIndex = spawnIndex,
                kills = kills, rewardProgress = rewardProgress, roundTime = roundTime, spawnTime = spawnTime,
                levels = levels, bossesKilled = bossesKilled, effectiveDamage = effectiveDamage,
                bossCleared = bossCleared, bossRewardPending = bossRewardPending,
                augmentPending = augmentPending, augmentChoice = augmentChoice, bonusGoldRewards = bonusGoldRewards,
                speedAugments = speedAugments, damageAugments = damageAugments,
                missionWins = missionWins, missionStarts = missionStarts, missionRisk = missionRisk,
                missionTime = missionTime, missionCooldown = missionCooldown,
                reinforcements = reinforcements, reinforcementIndex = reinforcementIndex,
                reinforcementRound = reinforcementRound, reinforcementTimer = reinforcementTimer };
            foreach (Piece piece in pieces)
                snapshot.pieces.Add(new SavedPiece { id = piece.Id, position = piece.Visual.transform.position,
                    goal = piece.Goal, moving = piece.Moving, hand = piece.Hand,
                    suit = piece.Suit, shots = piece.Shots, attackWait = piece.AttackWait });
            foreach (Enemy enemy in enemies)
            {
                if (enemy.Monster.IsAlive)
                    snapshot.enemies.Add(new SavedEnemy { monster = enemy.Monster.CaptureSnapshot(),
                        suit = enemy.Suit, kind = enemy.Kind, visualRound = enemy.VisualRound });
            }
            PlayerPrefs.SetString(activeSaveKey, JsonUtility.ToJson(snapshot));
            PlayerPrefs.Save();
        }

        private void Restore()
        {
            string source = activeSaveKey;
            if (!PlayerPrefs.HasKey(source) && source == SaveKey && PlayerPrefs.GetInt(source + ".Migrated", 0) == 0)
                source = PlayerPrefs.HasKey(PreviousSaveKey) ? PreviousSaveKey : LegacySaveKey;
            if (!PlayerPrefs.HasKey(source)) return;
            if (source == LegacySaveKey)
            {
                RestoreLegacySlots();
                return;
            }
            Snapshot snapshot;
            try { snapshot = JsonUtility.FromJson<Snapshot>(PlayerPrefs.GetString(source)); }
            catch (ArgumentException) { return; }
            if (snapshot == null || (snapshot.version != 5 && snapshot.version != 7 && snapshot.version != 8) || snapshot.round < 1 ||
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
            augmentPending = !bossRewardPending && snapshot.augmentPending && bossCleared && round >= 100 && Rules.HasBoss(round);
            bonusGoldRewards = Mathf.Max(0, snapshot.bonusGoldRewards);
            for (int i = 0; i < 4; i++)
            {
                if (snapshot.speedAugments?.Length == 4) speedAugments[i] = Mathf.Clamp(snapshot.speedAugments[i], 0, AugmentCap);
                if (snapshot.damageAugments?.Length == 4) damageAugments[i] = Mathf.Clamp(snapshot.damageAugments[i], 0, AugmentCap);
            }
            if (augmentPending && (snapshot.augmentChoice == 1 && HasAugmentTarget(speedAugments) ||
                snapshot.augmentChoice == 2 && HasAugmentTarget(damageAugments))) augmentChoice = snapshot.augmentChoice;
            if (snapshot.rewards != null)
                foreach (RewardPiece reward in snapshot.rewards)
                    if ((uint)reward.hand < 10 && (uint)reward.suit < 4) AddPiece(SummonPoint, reward.hand, reward.suit);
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
                Vector2 position = snapshot.version == 5 ? (Vector2)Center(saved.x, saved.y) : saved.position;
                if ((uint)saved.hand >= 10 || (uint)saved.suit >= 4 || !DestinationAllowed(position)) continue;
                Piece piece = AddPiece(position, saved.hand, saved.suit, saved.id);
                piece.Shots = Mathf.Clamp(saved.shots, 0, 3);
                piece.AttackWait = Mathf.Clamp(saved.attackWait, 0, Rules.AttackSeconds);
                if (snapshot.version >= 7 && saved.moving) OrderMove(piece, saved.goal);
            }
            foreach (SavedEnemy saved in snapshot.enemies)
            {
                if (enemies.Count >= Rules.DefeatLimit) break;
                if ((uint)saved.suit >= 4 || (uint)saved.kind > 2 ||
                    (saved.kind == EnemyKind.RegularBoss && (!Rules.HasBoss(round) || regularBoss != null)) ||
                    (saved.kind == EnemyKind.MissionBoss && missionBoss != null)) continue;
                Monster monster = pool.Get();
                monster.Restore(path, saved.monster, release);
                Enemy enemy = AddEnemy(monster, saved.suit, saved.kind,
                    saved.visualRound > 0 ? saved.visualRound : round);
                if (saved.kind == EnemyKind.RegularBoss) regularBoss = enemy;
                if (saved.kind == EnemyKind.MissionBoss) missionBoss = enemy;
            }
            migratedSave = snapshot.version == 5 || source != activeSaveKey;
            notice = "v0.8 전투 이어하기";
        }

        private bool migratedSave;

        private void RestoreLegacySlots()
        {
            RunSaveData legacy;
            try { legacy = JsonUtility.FromJson<RunSaveData>(PlayerPrefs.GetString(LegacySaveKey)); }
            catch (ArgumentException) { return; }
            if (legacy == null || legacy.Version != 1 || legacy.Towers == null || legacy.Wave == null) return;
            foreach (CardTowerSnapshot tower in legacy.Towers)
            {
                int slot = tower.SlotIndex;
                if ((uint)slot >= 12 || (uint)tower.Hand >= 10 || (uint)tower.Card.Suit >= 4) continue;
                AddPiece(new Vector2(-2.1f + 1.4f * (slot % 4), -2.4f + 2.4f * (slot / 4)),
                    tower.Hand, tower.Card.Suit);
            }
            gold = Mathf.Max(0, legacy.Gold);
            migratedSave = true;
            notice = "이전 슬롯의 기물을 옮겨 1라운드에서 시작";
        }
    }
}

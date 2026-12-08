using CardDefense.Cards;

namespace CardDefense.Core
{
    public static class ProbabilityDefenseRules
    {
        public const int BoardSize = 12;
        public const int Capacity = 16;
        public const int SummonCost = 10;
        public const int SaleGold = 2;
        public const int StartingGold = 40;
        public const int DefeatLimit = 80;
        public const int MaxUpgrade = 12;
        public const float RoundSeconds = 24f;
        public const float SpawnSeconds = 0.75f;
        public const float BossDeadline = 60f;
        public const float AttackSeconds = 0.8f;
        private static readonly int[] thresholds = { 42000, 70000, 86000, 94000, 98000, 99300, 99778, 99978, 99998, 100000 };
        private static readonly float[] damage = { 4, 5, 6.5f, 8.5f, 11, 14, 17, 23, 29, 36 };
        private static readonly float[] range = { 3, 3.25f, 3.5f, 3.75f, 4, 4.3f, 4.6f, 4.9f, 5.3f, 5.7f };
        private static readonly float[] growth = { .15f, .17f, .19f, .21f, .23f, .25f, .28f, .31f, .35f, .40f };
        private static readonly int[] costs = { 10, 15, 20, 30, 40, 55, 70, 90, 115, 140, 170, 205 };

        public static PokerHand RollHand(int roll)
        {
            if (roll < 0 || roll >= 100000) throw new System.ArgumentOutOfRangeException(nameof(roll));
            for (int i = 0; i < thresholds.Length; i++)
                if (roll < thresholds[i]) return (PokerHand)i;
            throw new System.InvalidOperationException();
        }

        public static float Damage(PokerHand hand, int level) =>
            damage[(int)hand] * (1f + (System.Math.Min(level, 5) + .5f * System.Math.Max(0, level - 5)) * growth[(int)hand]);
        public static float Range(PokerHand hand) => range[(int)hand];
        public static int UpgradeCost(int level) => level >= 0 && level < costs.Length ? costs[level] : 0;
        public static float Matchup(CardSuit attacker, CardSuit defender)
        {
            int offset = ((int)defender - (int)attacker + 4) % 4;
            return offset == 1 ? 1.5f : offset == 3 ? .5f : 1f;
        }

        public static bool CellAllowed(int x, int y)
        {
            if (x < 0 || y < 0 || x >= BoardSize || y >= BoardSize) return false;
            return !((x < 2 || x >= 10) && (y < 2 || y >= 10));
        }

        public static bool Fits(int x, int y, int[,] occupancy, int ownId = 0)
        {
            for (int dy = 0; dy < 2; dy++)
                for (int dx = 0; dx < 2; dx++)
                {
                    int cellX = x + dx, cellY = y + dy;
                    if (!CellAllowed(cellX, cellY)) return false;
                    int occupant = occupancy[cellX, cellY];
                    if (occupant != 0 && occupant != ownId) return false;
                }
            return true;
        }

        public static int NormalCount(int round) => 25;
        public static bool HasBoss(int round) => round >= 20 && round != 40 && round % 20 == 0;
        public static CardSuit BossSuit(int round) => (CardSuit)((round / 20 - (round > 40 ? 2 : 1)) % 4);
        public static float NormalHealth(int round)
        {
            double health = 22d * System.Math.Pow(1.035, System.Math.Min(round - 1, 19)) *
                System.Math.Pow(1.018, System.Math.Clamp(round - 20, 0, 20)) *
                System.Math.Pow(1.007, System.Math.Clamp(round - 40, 0, 40)) *
                System.Math.Pow(1.006, System.Math.Clamp(round - 80, 0, 40)) *
                System.Math.Pow(1.005, System.Math.Clamp(round - 120, 0, 40)) *
                System.Math.Pow(1.0045, System.Math.Max(0, round - 160));
            return (float)System.Math.Min(health, float.MaxValue / 1024d);
        }
        public static float Health(int round, bool boss) => NormalHealth(round) *
            (boss ? System.Math.Min(10.5f, 6f + .5f * (round / 20 - 1)) : round == 40 ? 1.3f : 1f);

        public static int SuitCount(int round, CardSuit suit)
        {
            return (int)suit == (round - 1) % 4 ? 7 : 6;
        }

        public static CardSuit SpawnSuit(int round, int index)
        {
            if (index == NormalCount(round) && HasBoss(round)) return BossSuit(round);
            if (index < 0 || index >= NormalCount(round)) throw new System.ArgumentOutOfRangeException(nameof(index));
            int group = index / 4;
            int offset = index % 4;
            int stride = (group + round) % 2 == 0 ? 1 : 3;
            return (CardSuit)(((round - 1) % 4 + offset * stride) % 4);
        }

        public static PokerHand RewardHand(int round, bool higher) =>
            (PokerHand)((round == 20 ? (int)PokerHand.Straight : round == 60 ? (int)PokerHand.Flush :
                (int)PokerHand.FullHouse) + (higher ? 1 : 0));
        public static int MissionRisk(int round, int wins) => 1 + (round - 1) / 10 + wins;
        public static int MissionGold(int risk) => 5 * System.Math.Min(4, 1 + (risk - 1) / 8);
        public static int MissionReinforcements(int risk) => System.Math.Min(15, 5 + (risk - 1) / 2);
        public static float MissionHealthMultiplier(int risk) => 6f * (1f + .08f * (risk - 1));
        public static float MissionDamageMultiplier(int wins) => 1f + .03f * System.Math.Min(5, wins);

        public static int CreditKills(ref int remainder, int kills)
        {
            int total = remainder + kills;
            remainder = total % 10;
            return total / 10 * 5;
        }

        public static int CreditKills(ref int remainder, int kills, ref int bonusRewards)
        {
            int baseGold = CreditKills(ref remainder, kills);
            int enhanced = System.Math.Min(baseGold / 5, bonusRewards);
            bonusRewards -= enhanced;
            return baseGold + enhanced * 2;
        }
    }
}

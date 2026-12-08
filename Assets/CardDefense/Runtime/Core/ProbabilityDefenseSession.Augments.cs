using CardDefense.Cards;
using UnityEngine;
using UnityEngine.UI;
using Rules = CardDefense.Core.ProbabilityDefenseRules;

namespace CardDefense.Core
{
    public sealed partial class ProbabilityDefenseSession
    {
        private const int AugmentCap = 5;
        private readonly int[] speedAugments = new int[4];
        private readonly int[] damageAugments = new int[4];
        private int bonusGoldRewards;
        private bool augmentPending;
        private int augmentChoice;
        private bool RewardPending => bossRewardPending || augmentPending;

        private GameObject augmentPanel;
        private Text augmentTitle, augmentSummary;
        private readonly Button[] augmentOptions = new Button[3];
        private readonly Button[] augmentSuits = new Button[4];
        private Button augmentBack;

#if UNITY_EDITOR
        public void ChooseAugmentForTesting(int choice, CardSuit suit)
        {
            PickAugment(choice);
            PickAugmentSuit((int)suit);
            if (augmentPending && augmentChoice != 0)
                for (int i = 0; i < 4 && augmentPending; i++) PickAugmentSuit(i);
            if (augmentPending) PickAugment(3);
        }
        public float AttackIntervalForTesting(CardSuit suit) => AttackInterval(suit);
        public int GoldRewardsForTesting => bonusGoldRewards;
#endif

        private float AttackInterval(CardSuit suit) =>
            Rules.AttackSeconds / (1f + .06f * speedAugments[(int)suit]);

        private float PieceDamage(Piece piece) => Rules.Damage(piece.Hand, levels[(int)piece.Suit]) *
            Rules.MissionDamageMultiplier(missionWins) * (1f + .08f * damageAugments[(int)piece.Suit]);

        private static bool HasAugmentTarget(int[] levels)
        {
            foreach (int level in levels) if (level < AugmentCap) return true;
            return false;
        }

        private void PickAugment(int choice)
        {
            if (!augmentPending || ended || augmentChoice != 0) return;
            if (choice == 3)
            {
                bonusGoldRewards += 20;
                CompleteAugment();
                return;
            }
            if (choice == 1 && HasAugmentTarget(speedAugments) ||
                choice == 2 && HasAugmentTarget(damageAugments))
            {
                augmentChoice = choice;
                Save();
                UpdateHud();
            }
        }

        private void PickAugmentSuit(int suit)
        {
            if (!augmentPending || ended || augmentChoice == 0 || (uint)suit >= 4) return;
            int[] levels = augmentChoice == 1 ? speedAugments : damageAugments;
            if (levels[suit] >= AugmentCap) return;
            levels[suit]++;
            CompleteAugment();
        }

        private void CompleteAugment()
        {
            augmentPending = false;
            augmentChoice = 0;
            CompleteBossRewards();
        }

        private void ConfigureAugmentHud(Transform root)
        {
            augmentSummary = Label(root, "AugmentSummary", .55f, .765f, .97f, .805f, 24);
            augmentPanel = new GameObject("ProbabilityAugment", typeof(RectTransform), typeof(Image));
            augmentPanel.transform.SetParent(root, false);
            Place(augmentPanel.GetComponent<RectTransform>(), 0, 0, 1, 1);
            augmentPanel.GetComponent<Image>().color = new Color(.025f, .08f, .12f, .98f);
            Transform panel = augmentPanel.transform;
            augmentTitle = Label(panel, "AugmentTitle", .06f, .65f, .94f, .81f, 42);
            string[] names = { "공격속도 +6%", "공격력 +8%", "처치 보상 +2G × 20회" };
            for (int i = 0; i < 3; i++)
            {
                int choice = i + 1;
                float y = .52f - i * .11f;
                augmentOptions[i] = ButtonAt(panel, "AugmentOption" + choice, names[i],
                    .09f, y, .91f, y + .085f, () => PickAugment(choice), out _);
            }
            for (int i = 0; i < 4; i++)
            {
                int suit = i;
                float x = .07f + i * .22f;
                augmentSuits[i] = ButtonAt(panel, "AugmentSuit" + i, Symbols[i],
                    x, .46f, x + .19f, .55f, () => PickAugmentSuit(suit), out Text label);
                label.color = SuitColors[i];
            }
            augmentBack = ButtonAt(panel, "AugmentBack", "다른 증강체 선택", .20f, .31f, .80f, .39f,
                () => { augmentChoice = 0; Save(); UpdateHud(); }, out _);
            augmentPanel.SetActive(false);
        }

        private void RefreshAugmentHud()
        {
            augmentSummary.text = $"증강 속도/피해  ♠{speedAugments[0] * 6}/{damageAugments[0] * 8} " +
                $"♦{speedAugments[1] * 6}/{damageAugments[1] * 8} ♥{speedAugments[2] * 6}/{damageAugments[2] * 8} " +
                $"♣{speedAugments[3] * 6}/{damageAugments[3] * 8}%  +2G {bonusGoldRewards}회";
            augmentPanel.SetActive(!ended && augmentPending);
            if (!augmentPending) return;
            bool choosingSuit = augmentChoice != 0;
            augmentTitle.text = !choosingSuit ? "증강체 1개 선택" :
                (augmentChoice == 1 ? "공격속도 +6%" : "공격력 +8%") + "\n적용할 문양 선택";
            foreach (Button option in augmentOptions) option.gameObject.SetActive(!choosingSuit);
            augmentOptions[0].interactable = HasAugmentTarget(speedAugments);
            augmentOptions[1].interactable = HasAugmentTarget(damageAugments);
            int[] levels = augmentChoice == 1 ? speedAugments : damageAugments;
            for (int i = 0; i < 4; i++)
                augmentSuits[i].gameObject.SetActive(choosingSuit && levels[i] < AugmentCap);
            augmentBack.gameObject.SetActive(choosingSuit);
        }
    }
}

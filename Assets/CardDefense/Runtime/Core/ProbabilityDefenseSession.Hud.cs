using System.Text;
using CardDefense.Cards;
using CardDefense.Combat;
using UnityEngine;
using UnityEngine.UI;
using Rules = CardDefense.Core.ProbabilityDefenseRules;

namespace CardDefense.Core
{
    public sealed partial class ProbabilityDefenseSession
    {
        private readonly Button[] upgradeButtons = new Button[4];
        private readonly Text[] upgradeLabels = new Text[4];
        private Text statusText, waveText, noticeText, speedText;
        private Button summonButton, confirmButton, cancelButton, sellButton, restartButton;
        private Button missionButton, storageButton;
        private Text missionLabel, storageLabel, rewardTitle, rewardRandom;
        private GameObject rewardPanel;
        private GameObject helpPanel;
        private Font hudFont;
        private AudioSource bgm;
        private AudioClip theme;
        private bool music;
        private static readonly Color Panel = new Color(.04f, .13f, .17f, .97f);

        private void ConfigureHud(Transform root, Font font)
        {
            hudFont = font;
            for (int i = 0; i < root.childCount; i++) root.GetChild(i).gameObject.SetActive(false);
            statusText = Label(root, "ProbabilityStatus", .035f, .95f, .965f, .997f, 34);
            waveText = Label(root, "ProbabilityWaves", .035f, .865f, .965f, .945f, 29);
            noticeText = Label(root, "ProbabilityNotice", .03f, .184f, .97f, .238f, 28);
            for (int i = 0; i < 4; i++)
            {
                int suit = i;
                float x = .02f + i * .24f;
                upgradeButtons[i] = ButtonAt(root, "SuitUpgrade" + i, "", x, .10f, x + .23f, .179f,
                    () => { if (TryUpgrade((CardSuit)suit)) notice = Symbols[suit] + " 강화 완료"; UpdateHud(); },
                    out Text label);
                upgradeLabels[i] = label;
                label.color = SuitColors[i];
            }
            summonButton = ButtonAt(root, "ProbabilitySummon", "소환 10G", .02f, .027f, .25f, .092f, BeginSummon, out _);
            confirmButton = ButtonAt(root, "ProbabilityConfirm", "확정", .26f, .027f, .49f, .092f, Confirm, out _);
            cancelButton = ButtonAt(root, "ProbabilityCancel", "취소", .50f, .027f, .73f, .092f,
                () => { CancelPreview(); notice = ""; UpdateHud(); }, out _);
            sellButton = ButtonAt(root, "ProbabilitySell", "판매 +2G", .74f, .027f, .98f, .092f, Sell, out _);
            ButtonAt(root, "ProbabilitySpeed", "×1", .76f, .807f, .865f, .855f, ChangeSpeed, out speedText);
            ButtonAt(root, "ProbabilityHelp", "설정", .875f, .807f, .985f, .855f, OpenHelp, out _);
            restartButton = ButtonAt(root, "ProbabilityRestart", "새 게임", .30f, .245f, .70f, .302f, Restart, out _);
            missionButton = ButtonAt(root, "ProbabilityMission", "", .02f, .77f, .53f, .855f, StartMission, out missionLabel);
            storageButton = ButtonAt(root, "ProbabilityStorage", "", .54f, .807f, .75f, .855f, BeginRewardPlacement, out storageLabel);

            helpPanel = new GameObject("ProbabilityHelpPanel", typeof(RectTransform), typeof(Image));
            helpPanel.transform.SetParent(root, false);
            Place(helpPanel.GetComponent<RectTransform>(), .065f, .25f, .935f, .80f);
            helpPanel.GetComponent<Image>().color = Panel;
            Transform help = helpPanel.transform;
            Label(help, "HelpTitle", .04f, .87f, .96f, .98f, 40).text = "확률 소환과 문양 상성";
            Label(help, "HelpBody", .05f, .48f, .95f, .86f, 31).text =
                "빈 2×2 자리 선택 → 확정 → 10G 소환\n드래그 또는 기물·빈 위치 선택으로 재배치\n♠ → ♦ → ♥ → ♣ → ♠ 방향으로 피해 1.5배\n반대 방향 0.5배, 그 외 1배\n10처치마다 +5G · 80마리 누적 시 패배\n정규 보스는 40을 제외한 20의 배수 라운드";
            ButtonAt(help, "ProbabilityVibration", vibration ? "진동 켜짐" : "진동 꺼짐",
                .06f, .21f, .33f, .33f, ToggleVibration, out Text vibrationLabel);
            vibrationText = vibrationLabel;
            ButtonAt(help, "ProbabilitySound", sound ? "효과음 켜짐" : "효과음 꺼짐",
                .365f, .21f, .635f, .33f, ToggleSound, out Text soundLabel);
            soundText = soundLabel;
            music = PlayerPrefs.GetInt("CardDefense.Settings.Bgm", 1) != 0;
            ButtonAt(help, "ProbabilityMusic", music ? "배경음 켜짐" : "배경음 꺼짐",
                .67f, .21f, .94f, .33f, ToggleMusic, out Text musicLabel);
            musicText = musicLabel;
            AddVolume(help, "배경음", "CardDefense.Settings.BgmVolume", .65f, .405f, value => bgm.volume = .82f * value);
            AddVolume(help, "효과음", "CardDefense.Settings.SfxVolume", .8f, .345f, value => effects.SetAudio(sound, value));
            ButtonAt(help, "ProbabilityClose", "닫기", .24f, .04f, .76f, .17f, CloseHelp, out _);
            helpPanel.SetActive(false);
            rewardPanel = new GameObject("ProbabilityBossReward", typeof(RectTransform), typeof(Image));
            rewardPanel.transform.SetParent(root, false);
            Place(rewardPanel.GetComponent<RectTransform>(), 0, 0, 1, 1);
            rewardPanel.GetComponent<Image>().color = new Color(.025f, .08f, .12f, .96f);
            rewardTitle = Label(rewardPanel.transform, "RewardTitle", .03f, .60f, .97f, .78f, 42);
            for (int i = 0; i < 4; i++)
            {
                int suit = i;
                float x = .07f + i * .22f;
                ButtonAt(rewardPanel.transform, "RewardSuit" + i, Symbols[i], x, .48f, x + .19f, .57f,
                    () => ChooseBossReward(suit), out Text label);
                label.color = SuitColors[i];
            }
            ButtonAt(rewardPanel.transform, "RewardRandom", "", .08f, .33f, .92f, .45f,
                () => ChooseBossReward(-1), out rewardRandom);
            rewardPanel.SetActive(false);

            bgm = gameObject.AddComponent<AudioSource>();
            bgm.loop = true;
            bgm.spatialBlend = 0f;
            bgm.ignoreListenerPause = true;
            theme = GameSettingsService.CreateDefenseTheme(out _, false);
            bgm.clip = theme;
            ApplyMusic();
        }

        private void AddVolume(Transform root, string title, string key, float fallback,
            float y, System.Action<float> apply)
        {
            Label(root, title, .05f, y, .28f, y + .05f, 24).text = title;
            var item = new GameObject(title + "Volume", typeof(RectTransform), typeof(Image), typeof(Slider));
            item.transform.SetParent(root, false);
            Place(item.GetComponent<RectTransform>(), .30f, y, .93f, y + .05f);
            item.GetComponent<Image>().color = new Color(.12f, .24f, .30f, 1f);
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(item.transform, false);
            Place(fill.GetComponent<RectTransform>(), 0, .24f, 1, .76f);
            fill.GetComponent<Image>().color = new Color(.24f, .78f, .74f, 1f);
            fill.GetComponent<Image>().raycastTarget = false;
            Slider slider = item.GetComponent<Slider>();
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.value = Mathf.Clamp01(PlayerPrefs.GetFloat(key, fallback));
            slider.onValueChanged.AddListener(value => { PlayerPrefs.SetFloat(key, value); apply(value); });
        }

        private Text vibrationText, soundText, musicText;

        private void ChangeSpeed()
        {
            if (ended || bossRewardPending) return;
            speed = speed == 1f ? 2f : speed == 2f ? 4f : 1f;
            Time.timeScale = speed;
            speedText.text = "×" + speed.ToString("0");
        }

        private void OpenHelp()
        {
            CancelPreview();
            helpPanel.SetActive(true);
            UpdateHud();
        }

        private void CloseHelp() => helpPanel.SetActive(false);

        private void ToggleVibration()
        {
            vibration = !vibration;
            vibrationText.text = vibration ? "진동 켜짐" : "진동 꺼짐";
            PlayerPrefs.SetInt("CardDefense.Settings.Vibration", vibration ? 1 : 0);
            PlayerPrefs.Save();
        }

        private void ToggleSound()
        {
            sound = !sound;
            soundText.text = sound ? "효과음 켜짐" : "효과음 꺼짐";
            effects.SetAudio(sound, PlayerPrefs.GetFloat("CardDefense.Settings.SfxVolume", .8f));
            PlayerPrefs.SetInt("CardDefense.Settings.Sfx", sound ? 1 : 0);
            PlayerPrefs.Save();
        }

        private void ToggleMusic()
        {
            music = !music;
            musicText.text = music ? "배경음 켜짐" : "배경음 꺼짐";
            ApplyMusic();
            PlayerPrefs.SetInt("CardDefense.Settings.Bgm", music ? 1 : 0);
            PlayerPrefs.Save();
        }

        private void ApplyMusic()
        {
            bgm.volume = .82f * Mathf.Clamp01(PlayerPrefs.GetFloat("CardDefense.Settings.BgmVolume", .65f));
            if (music && !bgm.isPlaying) bgm.Play();
            if (!music && bgm.isPlaying) bgm.Stop();
        }

        private void UpdateHud()
        {
            int count = AliveCount();
            int stage = CombatThreatEvaluator.MonsterCountWarningStage(count, Rules.DefeatLimit);
            statusText.color = stage == 2 ? new Color(1f, .4f, .35f) :
                stage == 1 ? new Color(1f, .83f, .33f) : Color.white;
            if (stage > warningStage && vibration && !ended && Time.unscaledTime >= nextVibration)
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                Handheld.Vibrate();
#endif
                nextVibration = Time.unscaledTime + 3f;
            }
            warningStage = stage;
            statusText.text = gold + "G   R" + round + "   최고 " + bestRound + "   적 " + count + "/80";
            string timer = Rules.HasBoss(round) && !bossCleared
                ? "보스 " + Mathf.CeilToInt(Mathf.Max(0, Rules.BossDeadline - roundTime)) + "초"
                : "다음 " + Mathf.CeilToInt(Mathf.Max(0, Rules.RoundSeconds - roundTime)) + "초";
            if (regularBoss != null) timer += " HP " + Mathf.CeilToInt(regularBoss.Monster.Health);
            waveText.text = "현재 " + Distribution(round) + "     " + timer + "\n" +
                "다음 " + Distribution(round + 1) +
                "     보상 " + rewardProgress + "/10";
            int risk = Rules.MissionRisk(round, missionWins);
            missionLabel.text = missionBoss != null
                ? "임무 " + Symbols[(int)missionBoss.Suit] + " HP " + Mathf.CeilToInt(missionBoss.Monster.Health) +
                  (missionTime >= 0f ? " · " + Mathf.CeilToInt(missionTime) + "초" : " · 격노")
                : "보스 도전 " + Symbols[missionStarts % 4] + " 위험 " + risk +
                  "\n체력 ×" + Rules.MissionHealthMultiplier(risk).ToString("0.##") +
                  " · 25초 · +" + Rules.MissionGold(risk) + "G" +
                  (missionCooldown > 0f ? " · 대기 " + Mathf.CeilToInt(missionCooldown) + "초" : "");
            missionButton.interactable = CanStartMission;
            storageLabel.text = "보관 " + rewards.Count + (rewards.Count == 0 ? "" : " " + Symbols[(int)rewards[0].suit]);
            storageButton.interactable = !ended && rewards.Count > 0 && pieces.Count < Rules.Capacity;
            rewardPanel.SetActive(bossRewardPending && !ended);
            if (bossRewardPending)
            {
                string hand = PokerHandInfo.KoreanName(Rules.RewardHand(round, false));
                rewardTitle.text = "정규 보스 처치\n" + hand + "의 문양을 고르세요";
                rewardRandom.text = "무작위 문양\n" + hand + " 80% / " +
                    PokerHandInfo.KoreanName(Rules.RewardHand(round, true)) + " 20%";
            }
            noticeText.text = ended ? notice : preview.HasValue && !PreviewValid() ? "× 배치할 수 없는 위치" :
                !string.IsNullOrEmpty(notice) ? notice : "소환하거나 기물을 선택하세요";
            if (!ended && selected != null && !placement && !preview.HasValue)
                noticeText.text = Symbols[(int)selected.Suit] + " " + PokerHandInfo.KoreanName(selected.Hand) +
                    "  피해 " + Rules.Damage(selected.Hand, levels[(int)selected.Suit]).ToString("0.##") +
                    "  사거리 " + Rules.Range(selected.Hand).ToString("0.##") +
                    (selected.MoveWait > 0 ? "  이동 " + selected.MoveWait.ToString("0.0") + "초" : "");
            for (int i = 0; i < 4; i++)
            {
                int cost = Rules.UpgradeCost(levels[i]);
                upgradeLabels[i].text = Symbols[i] + " Lv." + levels[i] + "\n" + (cost > 0 ? cost + "G" : "최대");
                upgradeButtons[i].interactable = !ended && cost > 0 && gold >= cost;
            }
            summonButton.interactable = !ended && gold >= Rules.SummonCost && pieces.Count < Rules.Capacity;
            confirmButton.interactable = PreviewValid();
            cancelButton.interactable = !ended && (placement || preview.HasValue);
            sellButton.interactable = !ended && selected != null && !placement && !preview.HasValue;
            restartButton.gameObject.SetActive(ended);
            RefreshBoard();
        }

        private static string Distribution(int wave)
        {
            var text = new StringBuilder();
            for (int i = 0; i < 4; i++)
            {
                if (i > 0) text.Append("  ");
                text.Append(Symbols[i]).Append(Rules.SuitCount(wave, (CardSuit)i));
            }
            if (Rules.HasBoss(wave)) text.Append(" +").Append(Symbols[(int)Rules.BossSuit(wave)]).Append("보스");
            return text.ToString();
        }

        private Text Label(Transform root, string name, float x, float y, float right, float top, int size)
        {
            var item = new GameObject(name, typeof(RectTransform), typeof(Text));
            item.transform.SetParent(root, false);
            Place(item.GetComponent<RectTransform>(), x, y, right, top);
            var text = item.GetComponent<Text>();
            text.font = hudFont;
            text.fontSize = size;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 14;
            text.resizeTextMaxSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        private Button ButtonAt(Transform root, string name, string caption,
            float x, float y, float right, float top, UnityEngine.Events.UnityAction action, out Text label)
        {
            var item = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            item.transform.SetParent(root, false);
            Place(item.GetComponent<RectTransform>(), x, y, right, top);
            item.GetComponent<Image>().color = Panel;
            Button button = item.GetComponent<Button>();
            button.onClick.AddListener(action);
            label = Label(item.transform, "Label", .025f, .035f, .975f, .965f, 35);
            label.text = caption;
            return button;
        }

        private static void Place(RectTransform rect, float x, float y, float right, float top)
        {
            rect.anchorMin = new Vector2(x, y);
            rect.anchorMax = new Vector2(right, top);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}

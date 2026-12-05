using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.SceneManagement;
using KillingMahjong.Core;

namespace KillingMahjong.UI
{
    public enum VictoryType
    {
        NormalVictory,
        NormalDefeat,
        SpecialVictory,
        SpecialDefeat
    }

    [System.Serializable]
    public class VictoryConfig
    {
        public VictoryType victoryType;
        public Sprite image;
        [TextArea] public string text;
        [Tooltip("クリックで進める本文。未設定の場合は従来の text を1ページとして使う。")]
        [TextArea] public string[] dialoguePages;
        [Tooltip("本文終了後に表示する結果見出し（例：DEAD END）。")]
        public string resultTitle;
        [Tooltip("エンディング番号と名前（例：No.4：激烈借金地獄）。")]
        public string endingName;
    }

    public class VictoryUI : MonoBehaviour
    {
        public const int UnknownScore = int.MinValue;

        // 既存シーンの参照を維持。表示は共通の EndingSequenceUI が担当する。
        [SerializeField] private Image backgroundImage;
        [SerializeField] private TextMeshProUGUI dialogueText;
        [SerializeField] private Button titleButton;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private VictoryConfig[] configs;
        [Tooltip("勝利用の演出案。未設定の間は、対応する敗北演出の内容を仮に使用する。")]
        [SerializeField] private VictoryConfig[] victoryEndingConfigs;

        private bool resultRecorded;
        private EndingSequenceUI victorySequence;
        private EndingSequenceUI defeatSequence;

        private void Awake()
        {
            if (canvasGroup == null) return;
            canvasGroup.alpha = 0;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        public void PlayAnimation(VictoryType type)
        {
            PlayAnimation(type, UnknownScore, UnknownScore);
        }

        public void PlayAnimation(VictoryType type, int localScore, int enemyScore, bool playJingle = true)
        {
            // special_victory_won に続いて game_end が届いてもEDを再開しない。
            if (resultRecorded) return;
            gameObject.SetActive(true);
            if (!resultRecorded)
            {
                resultRecorded = true;
                PlayerStatsManager.RecordMatchResult(
                    type == VictoryType.NormalVictory || type == VictoryType.SpecialVictory,
                    type == VictoryType.SpecialVictory);
            }

            bool won = type == VictoryType.NormalVictory || type == VictoryType.SpecialVictory;
            // 決着のジングル（2026-10-19）
            // 本編では決着の幕（ResultCurtainUI）が開くときに先に鳴らすので、ここでは鳴らさない（2026-12-05）
            if (playJingle && KillingMahjong.Managers.AudioManager.Instance != null)
                KillingMahjong.Managers.AudioManager.Instance.PlayMatchEndJingle(won);

            if (won)
                PlayVictoryEnding(type);
            else
                PlayDefeatEnding(type);
        }

        private void PlayVictoryEnding(VictoryType type)
        {
            var selected = FindConfig(victoryEndingConfigs, type);
            if (selected == null)
            {
                // 勝利案ができるまでは演出内容だけ借用し、勝利の記録・経路は維持する。
                var placeholderType = type == VictoryType.NormalVictory
                    ? VictoryType.NormalDefeat : VictoryType.SpecialDefeat;
                selected = FindConfig(configs, placeholderType) ?? FindConfig(configs, type);
            }
            if (defeatSequence != null) defeatSequence.gameObject.SetActive(false);
            ShowSequence(ref victorySequence, "VictoryEndingSequence", selected);
        }

        private void PlayDefeatEnding(VictoryType type)
        {
            if (victorySequence != null) victorySequence.gameObject.SetActive(false);
            ShowSequence(ref defeatSequence, "DefeatEndingSequence", FindConfig(configs, type));
        }

        private static VictoryConfig FindConfig(VictoryConfig[] source, VictoryType type)
        {
            if (source != null)
                foreach (var config in source)
                    if (config != null && config.victoryType == type) return config;
            return null;
        }

        private void ShowSequence(ref EndingSequenceUI sequence, string name, VictoryConfig selected)
        {
            if (sequence == null)
            {
                var root = new GameObject(name, typeof(RectTransform));
                // 独立した全画面 Canvas。旧結果パネルの矩形や透明度を引き継がない。
                sequence = root.AddComponent<EndingSequenceUI>();
            }
            sequence.Show(selected, dialogueText != null ? dialogueText.font : null, OnTitleButtonClicked, fadeFromBlack: true);
        }

        /// <summary>エンディングの黒い幕が下りきった（その下の対局の物を片づけてよい）。まだ出していなければ true。</summary>
        public bool IsEndingCurtainClosed
        {
            get
            {
                var s = victorySequence != null && victorySequence.gameObject.activeSelf ? victorySequence : defeatSequence;
                return s == null || !s.gameObject.activeSelf || s.IsCurtainClosed;
            }
        }

        private void OnDestroy()
        {
            if (victorySequence != null) Destroy(victorySequence.gameObject);
            if (defeatSequence != null) Destroy(defeatSequence.gameObject);
        }

        private void OnTitleButtonClicked()
        {
            Time.timeScale = 1f;
            // EDのあとはメインメニューへ（2026-12-03 ユーザー指示。以前はデバッグ部屋へ戻していた）
            SceneManager.LoadScene(TutorialNavigation.MainMenuSceneName);
        }
    }
}

using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using KillingMahjong.EngineData;
using KillingMahjong.Managers;

namespace KillingMahjong.UI
{
    // 決着（勝敗判定・結果画面）まわり。GameUIManager から分離（partial）。
    // クラス・namespace・[SerializeField] は変えていないのでシーン参照には影響しない。
    public partial class GameUIManager
    {
        // --- 戦況グラフ用HP履歴 ---
        private List<int> playerHpHistory = new List<int>();
        private List<int> enemyHpHistory = new List<int>();

        public void RecordHpHistory(int localHp, int enemyHp)
        {
            // 同じHPが連続する場合はスキップする（変化があった時のみ記録）
            if (playerHpHistory.Count > 0 && enemyHpHistory.Count > 0)
            {
                if (playerHpHistory[playerHpHistory.Count - 1] == localHp &&
                    enemyHpHistory[enemyHpHistory.Count - 1] == enemyHp)
                {
                    return;
                }
            }
            playerHpHistory.Add(localHp);
            enemyHpHistory.Add(enemyHp);
        }

        // 履歴のどの点がロンだったか。戦況グラフでその点に「ロン!」を出す（流局の点には付けない）
        private readonly List<Effects.MatchMomentumUI.RonMark> ronHistoryMarks = new List<Effects.MatchMomentumUI.RonMark>();

        /// <summary>
        /// ロンの清算を履歴に記録する。清算前の HP と清算後の HP を順に積み、後ろの点をロンの点とする。
        /// フェイズ切り替えの記録が先に清算後の HP を積んでいることがあるので、
        /// そのときは積み直さずにその点へ印を付ける。
        /// </summary>
        public void RecordRonHistory(bool isLocalWin, string rank, int prevLocalHp, int prevEnemyHp, int newLocalHp, int newEnemyHp)
        {
            int last = playerHpHistory.Count - 1;
            bool alreadyRecorded = last >= 0 && playerHpHistory[last] == newLocalHp && enemyHpHistory[last] == newEnemyHp;
            if (!alreadyRecorded)
            {
                RecordHpHistory(prevLocalHp, prevEnemyHp);
                RecordHpHistory(newLocalHp, newEnemyHp);
            }
            int index = playerHpHistory.Count - 1;
            if (index < 1) return;
            foreach (var mark in ronHistoryMarks) if (mark.Index == index) return;
            ronHistoryMarks.Add(new Effects.MatchMomentumUI.RonMark { Index = index, IsLocalWin = isLocalWin, Rank = rank });
        }

        /// <summary>直近の game_end。勝敗を決めるときに決着理由を見るため保持する。</summary>
        private GameEndInfo lastGameEndInfo;

        private void HandleGameEnded(GameEndInfo info)
        {
            if (info == null) return;
            IsGameOver = true;
            lastGameEndInfo = info;

            var board = BoardStateManager.Instance;

            // final_scores に自分（相手）の ID が無かった場合、スコアは 0 のまま届く。
            // **その 0 をそのまま勝敗に使うと、勝った側にも敗北画面が出る。**
            // 最後に status で届いた HP の方がまだ実態に近いので、そちらで補う。
            int localScore = info.LocalScoreFound ? info.LocalScore : (board != null ? board.LocalPlayerHp : 0);
            int enemyScore = info.EnemyScoreFound ? info.EnemyScore : (board != null ? board.EnemyPlayerHp : 0);

            LocalFinalScore = localScore;
            EnemyFinalScore = enemyScore;

            // 決着時の最終HPも記録しておく
            RecordHpHistory(localScore, enemyScore);
            ShowGameResult();
        }

        /// <summary>
        /// 自分が勝ったのかを決める。**サーバーは勝者 ID を送ってこない**ので、
        /// 決着理由（`victory_method`）と手元の値から組み立てるしかない（2026-08-23）。
        ///
        /// 以前は `LocalFinalScore > 0 && EnemyFinalScore <= 0` だった。
        /// **HP は 0 でクランプされ、しかも決着の大半は「最低賭け金を払えない」（HP は 0 より上）**
        /// なので、この条件はほぼ成立せず、**勝者の画面にも「敗北」が出ていた**。
        /// 起票済みの A-9（`winner_id` を送ってほしい）が入れば、ここは読み替えるだけで済む。
        /// </summary>
        private bool DetermineLocalWin()
        {
            var board = BoardStateManager.Instance;
            string method = lastGameEndInfo != null ? lastGameEndInfo.VictoryMethod : "";

            // 累計30000到達の決着だけは、HP を見ても勝者が分からない（勝者の HP が低いこともある）。
            if (method == "cumulative_earned_points" && board != null)
            {
                bool localReached = board.LocalCumulativeEarnedPoints >= BoardStateManager.CumulativeVictoryPoints;
                bool enemyReached = board.EnemyCumulativeEarnedPoints >= BoardStateManager.CumulativeVictoryPoints;

                if (localReached != enemyReached) return localReached;

                // 最後の status が届く前に game_end が来ると、どちらも未到達に見える。
                // その場合でも直前の局で稼いだ側の方が多いはずなので、大小で決める
                if (board.LocalCumulativeEarnedPoints != board.EnemyCumulativeEarnedPoints)
                {
                    return board.LocalCumulativeEarnedPoints > board.EnemyCumulativeEarnedPoints;
                }
            }

            // 次の賭け金を払えずに終わったときは、**払えなかった側が負け**（サーバーの判定）。
            // HP の多い方が払えないこともある（流局で自分の賭け金だけ大きく積み上がった）ので、
            // HP の大小で決めると**負けた側に「勝利」が出る**（2026-10-17 の調査で発覚）。
            // 両方とも払えなかったときの勝者はまだ決まっていないので、下の HP 比較に任せる
            if (lastGameEndInfo != null && lastGameEndInfo.BetUnpayableKnown &&
                lastGameEndInfo.LocalBetUnpayable != lastGameEndInfo.EnemyBetUnpayable)
            {
                return lastGameEndInfo.EnemyBetUnpayable;
            }

            // hp_zero / max_rounds / unknown は、**残った血が多い方が勝ち**
            if (LocalFinalScore != EnemyFinalScore) return LocalFinalScore > EnemyFinalScore;

            // HP が同点。累計獲得で割る
            if (board != null && board.LocalCumulativeEarnedPoints != board.EnemyCumulativeEarnedPoints)
            {
                return board.LocalCumulativeEarnedPoints > board.EnemyCumulativeEarnedPoints;
            }

            // 完全に同点。**引き分けの結果画面が無い**ので敗北として出す（実戦ではまず起きない）
            Debug.LogWarning($"[GameUIManager] 勝敗を決められませんでした（HP {LocalFinalScore} 対 {EnemyFinalScore} / 決着理由 '{method}'）。敗北として表示します");
            return false;
        }

        private bool gameResultShown = false;
        private bool gameResultRequested;
        private int gameResultGeneration;
        private Coroutine gameResultRoutine;

        public void ShowGameResult()
        {
            // 受信とOKを同じ入口へ集め、同じフレームの局終了通知を受けてから判定する。
            gameResultRequested = true;
        }

        private void TryStartGameResult()
        {
            if (!gameResultRequested || gameResultShown || !IsGameOver || IsTutorialMode) return;
            if (PhaseController != null && PhaseController.IsWaitingForRoundEndConfirmation()) return;
            // 保留処理とは独立して、実際の演出ロックと暗転の解除を待つ。
            if (IsTransitioning || (PhaseTransitionUI != null && PhaseTransitionUI.IsDarkenTransitioning)) return;
            gameResultShown = true;
            if (PlayerInfoUI != null) PlayerInfoUI.StopTurnTimer();
            if (DialogueUI != null) DialogueUI.HideNextRoundButton();
            gameResultRoutine = StartCoroutine(ShowGameResultRoutine(gameResultGeneration));
        }

        internal void ResetGameResultState()
        {
            gameResultGeneration++;
            if (gameResultRoutine != null) StopCoroutine(gameResultRoutine);
            gameResultRoutine = null;
            gameResultRequested = gameResultShown = IsGameOver = false;
            lastGameEndInfo = null;
            LocalFinalScore = EnemyFinalScore = 0;
            playerHpHistory.Clear();
            enemyHpHistory.Clear();
            ronHistoryMarks.Clear();
        }

        private System.Collections.IEnumerator ShowGameResultRoutine(int generation)
        {
            // 決着したら瀕死ビネットを消す（結果画面より手前に描画されるため）
            if (playerInfoUI != null) playerInfoUI.StopHeartbeatEffect();

            // 決着の幕（2026-12-05、プランナーの案）: 「終局」→ 幕が閉じる →「結果はっぴょー」→ 幕が開いて振り返りの紙と全身の女の子。
            // 決着のジングルは幕が開くときに鳴らす
            bool verdictWon = DetermineLocalWin();
            var resultCurtain = KillingMahjong.UI.Effects.ResultCurtainUI.Create();
            yield return resultCurtain.Close();
            bool verdictPlayed = true;

            // 戦況グラフの表示（履歴が2件以上あれば表示）
            if (matchMomentumUI != null && playerHpHistory.Count >= 2)
            {
                // 振り返りの紙 → ワンクリックでエンディングへ（2026-11-30 ユーザー「いったんグラフが現れてから、
                // ワンクリックしたら次にENDING画面が移るようにして」）。紙は閉じても消さず、
                // その上にエンディングの黒い幕を下ろし、幕が下りきってから紙を片づける（卓が一瞬見える間を作らない）。
                matchMomentumUI.ShowMomentum(playerHpHistory, enemyHpHistory, ronHistoryMarks, holdAfterDismiss: true);
                yield return resultCurtain.Open(verdictWon, matchMomentumUI);
                yield return new WaitUntil(() => matchMomentumUI == null || matchMomentumUI.IsDismissed || !matchMomentumUI.IsShowing);
            }
            else
            {
                yield return resultCurtain.Open(verdictWon, null);
            }

            if (generation != gameResultGeneration)
            {
                if (matchMomentumUI != null) matchMomentumUI.Release();
                if (resultCurtain != null) resultCurtain.Release();
                yield break;
            }
            bool isWin = DetermineLocalWin();
            Debug.Log($"[GameUIManager] 決着: {(isWin ? "勝ち" : "負け")} / HP 自分 {LocalFinalScore} 相手 {EnemyFinalScore} / 理由 '{(lastGameEndInfo != null ? lastGameEndInfo.VictoryMethod : "")}'");

            if (victoryUI != null)
            {
                victoryUI.PlayAnimation(
                    isWin ? VictoryType.NormalVictory : VictoryType.NormalDefeat,
                    LocalFinalScore, EnemyFinalScore, playJingle: !verdictPlayed);
                yield return null; // 幕が出てから測る
                float limit = Time.unscaledTime + 3f;
                while (!victoryUI.IsEndingCurtainClosed && Time.unscaledTime < limit) yield return null;
            }
            if (matchMomentumUI != null) matchMomentumUI.Release();
            if (resultCurtain != null) resultCurtain.Release();
        }
    }
}

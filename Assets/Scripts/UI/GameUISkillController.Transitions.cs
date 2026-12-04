using UnityEngine;
using System.Collections.Generic;
using KillingMahjong.EngineData;
using KillingMahjong.Managers;
using KillingMahjong.Network;
using UnityEngine.UI;
using TMPro;
using KillingMahjong.Common;

namespace KillingMahjong.UI
{
    // スキルの応答待ち・演出・ロック解放。入力と選択UIは元のpartialに残す。
    public partial class GameUISkillController
    {
        private TransitionLockSet.Lease pendingMulligan;

        // 再生中の役強化・強襲の演出。途中で打ち切るときに片付けるために持つ
        private Effects.BoostHandSkillEffect _boostEffect;
        private Effects.AssaultSkillEffect _assaultEffect;
        private readonly HashSet<TransitionLockSet.Lease> skillTransitions = new HashSet<TransitionLockSet.Lease>();

        public void CancelPendingSkillRequest()
        {
            if (pendingMulligan == null) return;
            pendingMulligan?.Dispose();
            pendingMulligan = null;
            _lastMulliganOutSlotRt = null;
            _lastMulliganOutTileId = _lastMulliganTargetIndex = -1;
        }

        internal void CancelActiveTransitions()
        {
            _pendingEnemyBatch = null;
            // 子の演出は別のMonoBehaviour上で進む場合もある。入力ロックより先に表示を片付ける。
            if (uiManager != null)
            {
                if (uiManager.PhaseTransitionUI != null) uiManager.PhaseTransitionUI.CancelSkillPresentations();
                if (uiManager.VisualController != null) uiManager.VisualController.CancelSkillPresentations();
            }
            _mulliganSwapAnimator?.CancelPresentation();
            // 役強化・強襲の演出は自前の入れ物で動いている。コルーチンを止めるだけだと画面に残る
            if (_boostEffect != null) _boostEffect.Dispose();
            if (uiManager != null && uiManager.YakuListUI != null) uiManager.YakuListUI.ReleaseLocalBoostChip();
            if (_assaultEffect != null) _assaultEffect.Dispose();
            _boostEffect = null;
            _assaultEffect = null;
            StopAllCoroutines();
            // 順番待ちが待っているスキルの演出（RunQueuedSkill）を、ここで終わらせる。
            // コルーチンを止めると「終わった」が届かないので、世代で知らせる
            _skillRunGeneration++;
            foreach (var lease in skillTransitions) lease.Dispose();
            skillTransitions.Clear();

            CancelPendingSkillRequest();
            CancelSkillSelection();
        }

        private void OnDisable() { CancelActiveTransitions(); }

        /// <summary><see cref="CancelActiveTransitions"/> のたびに進む。進んだら、流していたスキルの演出は打ち切り。</summary>
        private int _skillRunGeneration;

        /// <summary>
        /// スキルが使われた（自分のも相手のも）。**演出は順番待ちへ入れる**（2026-10-11）。
        ///
        /// それまでは届いた瞬間に始めていたので、前のスキルの演出や、配牌・対局開始などの演出が
        /// 流れている最中だと重なっていた。順番待ち（<see cref="Effects.EffectQueue"/>）が、
        /// 前の演出が終わるのを待ってから流す。スキルの演出は途中で切らない。
        ///
        /// チュートリアルは台本が1つずつ順に進めるので、今までどおりその場で始める
        /// （台本側がロックを持ったまま呼ぶことがあり、待たせると進行が止まる）。
        /// </summary>
        public void HandleSkillCasted(SkillCastedData data)
        {
            if (data == null) return;
            uiManager?.DialogueUI?.AddSkillToLog(data.skillType, data.player_id == SkillLocalPlayerId);
            if (uiManager != null && uiManager.IsTutorialMode)
            {
                StartCoroutine(HandleSkillCastedRoutine(data));
                return;
            }

            if (data.skillType == "boost_hand")
            {
                // status の問い合わせと演出の順番待ちより先に、強化状況を控える。
                var boosts = CurrentBoosts(data.player_id == SkillLocalPlayerId);
                data.BoostsBeforeCast = boosts != null
                    ? new Dictionary<string, int>(boosts) : new Dictionary<string, int>();
            }

            var queue = Effects.EffectQueue.Instance;
            if (queue == null)
            {
                StartCoroutine(HandleSkillCastedRoutine(data));
                return;
            }
            var network = NetworkMessageHandler.Instance;
            if (network != null && data.player_id != network.LocalPlayerId)
                EnqueueEnemySkill(queue, data);
            else
                queue.Enqueue("skill:" + data.skillType, () => RunQueuedSkill(data));
        }

        /// <summary>
        /// 順番が来たスキルの演出を流して、終わるまで待つ。
        /// **演出そのものは、このコントローラのコルーチンで動かす。** 中止（CancelActiveTransitions の
        /// StopAllCoroutines）が今までどおり効くようにするため。止められると「終わった」が届かないので、
        /// 世代が進んだら打ち切られたと見て返る。
        /// </summary>
        private System.Collections.IEnumerator RunQueuedSkill(SkillCastedData data)
        {
            if (this == null || !isActiveAndEnabled) yield break;

            int generation = _skillRunGeneration;
            bool done = false;
            StartCoroutine(RunThenFlag(HandleSkillCastedRoutine(data), () => done = true));
            while (!done && this != null && isActiveAndEnabled && generation == _skillRunGeneration)
            {
                yield return null;
            }
        }

        private static System.Collections.IEnumerator RunThenFlag(System.Collections.IEnumerator inner, System.Action onDone)
        {
            try { yield return inner; }
            finally { onDone(); }
        }

        public System.Collections.IEnumerator PlayTutorialSkillRoutine(SkillCastedData data, bool skipCutin = false)
        {
            if (uiManager == null || !uiManager.IsTutorialMode) yield break;
            // 1回の牌交換を複数の牌の演出に分けても、使用ログは1行にする。
            if (data != null && !skipCutin)
                uiManager.DialogueUI?.AddSkillToLog(data.skillType, data.player_id == SkillLocalPlayerId);
            yield return HandleSkillCastedRoutine(data, skipCutin);
        }

        private static Dictionary<string, int> CurrentBoosts(bool local)
        {
            var board = BoardStateManager.Instance;
            return local ? board?.LocalBoostHandBonus : board?.EnemyBoostHandBonus;
        }

        private static string FindBoostIncrease(Dictionary<string, int> before, Dictionary<string, int> after)
        {
            if (after == null) return null;
            foreach (var entry in after)
            {
                before.TryGetValue(entry.Key, out int prior);
                if (entry.Value > prior) return entry.Key;
            }
            return null;
        }

        private string SkillLocalPlayerId => NetworkMessageHandler.Instance != null
            ? NetworkMessageHandler.Instance.LocalPlayerId : "tutorial-local";

        private System.Collections.IEnumerator HandleSkillCastedRoutine(SkillCastedData data, bool skipCutin = false)
        {
            if (data == null) yield break;
            var ownedLock = uiManager.BeginTransition("skill:" + data.skillType);
            skillTransitions.Add(ownedLock);
            // 演出のロックを取得してから、同じマリガン要求の待ちを解除する。
            if (data.skillType == "mulligan" && data.player_id == SkillLocalPlayerId)
            {
                pendingMulligan?.Dispose();
                pendingMulligan = null;
            }
            bool finished = false;
            _ownMulliganCastSeenAt = data.skillType == "mulligan"
                && data.player_id == SkillLocalPlayerId ? Time.unscaledTime : _ownMulliganCastSeenAt;
            try { yield return HandleSkillEffectsRoutine(data, ownedLock, skipCutin); finished = ownedLock.IsActive; }
            finally { skillTransitions.Remove(ownedLock); ownedLock.Dispose(); }
            if (finished) uiManager.RefreshBoardAfterTransition();
        }

        private System.Collections.IEnumerator HandleSkillEffectsRoutine(SkillCastedData data, TransitionLockSet.Lease ownedLock, bool skipCutin = false)
        {

            // 発動の合図として一瞬だけ光らせる。カットインが出る前に置くこと
            // **白フラッシュは止めた（2026-08-20 の演出削減バッチ1）。**
            // ロンと同じ理由で、直後に出るカットインの黒幕(α0.5)に埋もれて効いていない。
            // Effects.ScreenFlash.Play();

            // 能力麻雀の核であるスキル発動が完全に無音だったため、種類別の音を鳴らす
            var audioMgr = Managers.AudioManager.Instance;
            if (!skipCutin && audioMgr != null) audioMgr.PlaySkillSE(data.skillType);

            // **発動の手応えは揺れで出す（2026-09-13）。**
            // 上のフラッシュを止めたとき、合図が音だけになっていた。
            // 音は切ってあることがある（`AudioManager.AudioEnabled`）ので、
            // 無音でも「何かが起きた」と分かる合図が要る。
            // ロンより弱くする。能力は局に何度も飛ぶので、同じ強さだと疲れる。
            // カットイン側が着弾を担当する。連打の終了後に同じ揺れを再生しない。
            if (!skipCutin && uiManager.PhaseTransitionUI == null) Effects.ScreenQuake.Play(12f, 0.22f);

            string localPlayerId = SkillLocalPlayerId;
            bool isLocalPlayer = (data.player_id == localPlayerId);
            string skillName = SkillNames.GetDisplayName(data.skillType);

            // **強襲の「1局1回」を覚えておく（2026-08-26）。**
            // サーバーが受け付けた（skill_casted が返った）ときだけ立てる。
            // 送信時に立てると、別の理由で弾かれたときに撃っていないのに使用済みになる。
            // 倒すのは局頭の BoardStateManager.ClearAllBoardData()。
            if (isLocalPlayer && data.skillType == SkillNames.Assault)
            {
                Managers.BoardStateManager.Instance?.MarkLocalAssaultUsed();
            }

            string subText = null;

            // 役強化で強まった役の名前。発動後の演出でも出すので、外に出しておく
            string boostedYakuName = data.yaku_name;

            if (data.skillType == "boost_hand" && !uiManager.IsTutorialMode)
            {
                float until = Time.unscaledTime + 2f;
                while (string.IsNullOrEmpty(boostedYakuName) && data.BoostsBeforeCast != null)
                {
                    boostedYakuName = FindBoostIncrease(data.BoostsBeforeCast, CurrentBoosts(isLocalPlayer));
                    if (!string.IsNullOrEmpty(boostedYakuName) || Time.unscaledTime >= until) break;
                    yield return null;
                    if (!ownedLock.IsActive) yield break;
                }
                if (!string.IsNullOrEmpty(boostedYakuName))
                {
                    // 自分の役名は後続の札で示す。相手側はカットインで知らせる。
                    if (!isLocalPlayer) subText = $"<color=yellow>{YakuExamples.DisplayName(boostedYakuName)}</color>";

                    // 右上の一覧は返事が届いた時点でもう新しい値になっている。演出の最後に役名が
                    // そこへ飛んでいくので、届くまでその枠だけ伏せておく（戻すのは演出。上限つき）
                    if (isLocalPlayer && uiManager.YakuListUI != null)
                    {
                        uiManager.YakuListUI.HoldLocalBoostChip(boostedYakuName);
                    }
                }
            }

            // --- プレ解析：透視スキルの場合の newlyExposed の抽出 ---
            // サーバーからのstatus上書き前に最新の追加分を計算する
            List<int> newlyExposed = new List<int>();
            if (data.skillType == "perspective" && isLocalPlayer)
            {
                if (data.exposedHandIndexes != null && data.exposedHandIndexes.Count > 0)
                {
                    List<int> targetIndexes = data.exposedHandIndexes;
                    if (data.exposedHandIndexesByPlayer != null)
                    {
                        foreach (var kvp in data.exposedHandIndexesByPlayer)
                        {
                            if (kvp.Key != localPlayerId)
                            {
                                targetIndexes = kvp.Value;
                                break;
                            }
                        }
                    }

                    foreach (int val in targetIndexes)
                    {
                        int wallIdx = val;
                        if (wallIdx >= 0 && wallIdx < 34)
                        {
                            if (!Managers.BoardStateManager.Instance.ExposedEnemyHandWallIndexes.Contains(wallIdx))
                            {
                                newlyExposed.Add(wallIdx);
                                Managers.BoardStateManager.Instance.ExposedEnemyHandWallIndexes.Add(wallIdx);
                            }
                        }
                    }
                }
            }
            // 1. 以前の大迫力カットイン演出（血飛沫＋立ち絵＋巨大テキスト）を再生する
            if (!skipCutin && uiManager.PhaseTransitionUI != null)
            {
                CharacterData cData = isLocalPlayer ? uiManager.PlayerInfoUI.CurrentCharacterData : uiManager.EnemyInfoUI.CurrentCharacterData;
                yield return uiManager.PhaseTransitionUI.PlaySkillCutinAnimationRoutine(skillName, isLocalPlayer, cData, 2.0f, null, subText);
                if (!ownedLock.IsActive) yield break;
            }
            else if (!skipCutin && uiManager.DialogueUI != null)
            {
                string castMessage = isLocalPlayer ? $"【あなた】がアビリティを発動！\n「{skillName}」" : $"【相手】がアビリティを発動！\n「{skillName}」";
                uiManager.DialogueUI.ShowText(castMessage);
                yield return new WaitForSeconds(2.0f);
                if (!ownedLock.IsActive) yield break;
            }

            // 2. HP（コスト）の支払い演出
            //
            // **血はサーバーが正。** skill_casted の health（支払い後の値）をそのまま使う。
            // health は発動した側の値なので、相手が撃ったときは相手側に入れる。
            //
            // 0 のときは「サーバーが返していない」とみなし、従来どおり自前で引く。
            // 古いサーバーに繋いだときに血が 0 へ飛ぶのを防ぐため。
            {
                var board = Managers.BoardStateManager.Instance;
                int localHp = board.LocalServerHp;
                int enemyHp = board.EnemyServerHp;

                // 払った血の量は「支払い前」を控えないと出せない。
                // 反応（Skill_HighCostPaid / Skill_NearDeathByCost）の判定に使う
                int hpBeforeCast = isLocalPlayer ? board.LocalPlayerHp : board.EnemyPlayerHp;

                // **引き算はしない。** サーバーが払ったあとの血を送ってくる。
                // 以前は health が無いときに `血 − cost` で自前計算していたが、
                // クライアントが辻褄を合わせるとサーバー側の誤りが画面に出なくなる。
                // 届かないときは動かさず、警告だけ出して次の status に任せる
                if (data.health > 0 || uiManager.IsTutorialMode && data.health == 0)
                {
                    if (isLocalPlayer) localHp = data.health;
                    else enemyHp = data.health;
                }
                else
                {
                    Debug.LogWarning($"[Skill] skill_casted に health が入っていません（{data.skillType}）。" +
                                     "血はここでは動かさず、status の同期に任せます");
                }

                board.UpdateHp(localHp, enemyHp);

                if (isLocalPlayer)
                {
                    if (uiManager.PlayerInfoUI != null) uiManager.PlayerInfoUI.SetHP(board.LocalPlayerHp);
                }
                else
                {
                    if (uiManager.EnemyInfoUI != null) uiManager.EnemyInfoUI.SetHP(board.EnemyPlayerHp);
                }

                // スキルへの反応。カットインと血の演出が終わってから喋らせたいので、
                // ここ（血を反映したあと）で積む。実際に出るのは下の待機のあと
                var reaction = Managers.ReactionController.Instance;
                if (reaction != null)
                {
                    int hpAfterCast = isLocalPlayer ? board.LocalPlayerHp : board.EnemyPlayerHp;
                    int costPaid = Mathf.Max(0, hpBeforeCast - hpAfterCast);
                    reaction.HandleSkillCast(data.skillType, isLocalPlayer, costPaid, hpAfterCast);
                }
            }

            // 単発はHPの変化を短く見せて固有演出へ。連打は各件の空待ちを挟まない。
            if (!skipCutin) yield return new WaitForSeconds(0.2f);
            if (!ownedLock.IsActive) yield break;

            // --- 以降、実際のアビリティ効果（透視以外も含む）を実行 ---

            if (data.skillType == "perspective")
            {
                if (isLocalPlayer)
                {
                    // 新しく透視できた牌が0枚でも、発動したことを青い演出で伝える。
                    // 公開する牌が無ければ、共通演出は牌を返す処理だけを省く。
                    if (uiManager.VisualController != null)
                    {
                        // 演出を見せるため、アニメーション完了を待つ
                        // チュートリアルは明滅を待たずに先輩のセリフへ進む（本編は今までどおり待つ）
                        yield return StartCoroutine(uiManager.VisualController.PlayPerspectiveAnimation(newlyExposed, uiManager.IsTutorialMode));
                        if (!ownedLock.IsActive) yield break;

                    }
                }
                else
                {
                    // 敵プレイヤーの透視の場合は、ローカルプレイヤーの手牌が透視される
                    List<int> targetIndexes = data.exposedHandIndexes;
                    if (data.exposedHandIndexesByPlayer != null && data.exposedHandIndexesByPlayer.ContainsKey(localPlayerId))
                    {
                        targetIndexes = data.exposedHandIndexesByPlayer[localPlayerId];
                    }

                    if (targetIndexes != null)
                    {
                        foreach (int val in targetIndexes)
                        {
                            int wallIdx = val; // Python sends wall indices

                            if (wallIdx >= 0 && wallIdx < 34)
                            {
                                Managers.BoardStateManager.Instance.ExposedLocalHandWallIndexes.Add(wallIdx);
                            }
                        }
                    }

                }
            }
            else if (data.skillType == "boost_hand")
            {
                // **発動後の演出（2026-10-09）。** それまではカットインが出て血が減るだけだった。
                // 自分が使ったときだけ（相手のときはカットインのまま。ユーザーの判断）
                if (isLocalPlayer && uiManager.PlayerInfoUI != null)
                {
                    _boostEffect = Effects.BoostHandSkillEffect.Create();
                    if (_boostEffect != null)
                    {
                        if (uiManager.IsTutorialMode)
                        {
                            var cutin = uiManager.PhaseTransitionUI;
                            yield return _boostEffect.Play(boostedYakuName, uiManager.YakuListUI,
                                cutin != null ? cutin.PlayerCutinSprite : null);
                        }
                        else
                            yield return _boostEffect.PlayAfterCutin(boostedYakuName, uiManager.YakuListUI);
                        _boostEffect = null;
                        if (!ownedLock.IsActive) yield break;
                    }
                }
            }
            else if (data.skillType == SkillNames.Assault)
            {
                // 強襲カットイン直後の3本爪斬撃＆爪痕刻印演出（2026-12-03 刷新）。
                // 自分が撃ったときは相手の血袋を、相手が撃ったときは自分のHPメーターを直接切り裂き、局の終わりまで爪痕を残す。
                if (isLocalPlayer && uiManager.EnemyInfoUI != null)
                {
                    var enemyInfo = uiManager.EnemyInfoUI;
                    var playerAnchor = uiManager.PlayerInfoUI != null ? uiManager.PlayerInfoUI.HpGaugeAnchor : null;
                    _assaultEffect = Effects.AssaultSkillEffect.Create();
                    if (_assaultEffect != null)
                    {
                        var assaultCutin = uiManager.PhaseTransitionUI;
                        yield return _assaultEffect.Play(enemyInfo.HpGaugeAnchor, playerAnchor,
                            () => { if (enemyInfo != null) enemyInfo.PlayBounceAnimation(0.4f); },
                            assaultCutin != null ? assaultCutin.PlayerCutinSprite : null,
                            attachToLeft: false);
                        _assaultEffect = null;
                        if (!ownedLock.IsActive) yield break;
                    }
                    else
                    {
                        Effects.AssaultMarkUI.Show(enemyInfo.HpGaugeAnchor, attachToLeft: false);
                    }
                }
                else if (!isLocalPlayer && uiManager.PlayerInfoUI != null)
                {
                    var playerInfo = uiManager.PlayerInfoUI;
                    var enemyAnchor = uiManager.EnemyInfoUI != null ? uiManager.EnemyInfoUI.HpGaugeAnchor : null;
                    _assaultEffect = Effects.AssaultSkillEffect.Create();
                    if (_assaultEffect != null)
                    {
                        yield return _assaultEffect.Play(playerInfo.HpGaugeAnchor, enemyAnchor,
                            () =>
                            {
                                if (playerInfo != null)
                                {
                                    playerInfo.PlayBounceAnimation(0.4f);
                                    HpDamageGlitch.Play(-3000, playerInfo.MaxHp);
                                }
                            },
                            null,
                            attachToLeft: true);
                        _assaultEffect = null;
                        if (!ownedLock.IsActive) yield break;
                    }
                    else
                    {
                        Effects.AssaultMarkUI.Show(playerInfo.HpGaugeAnchor, attachToLeft: true);
                    }
                }
            }
            else if (data.skillType == "mulligan")
            {
                if (isLocalPlayer)
                {
                    uiManager.ClearSelection();

                    if (data.mulliganResult != null)
                    {
                        int oldTileId = data.mulliganResult.oldTile;
                        int newTileId = data.mulliganResult.newTile;
                        int targetHandIndex = data.mulliganResult.targetHandIndex;

                        var stateMgr = Managers.BoardStateManager.Instance;

                        // 同じ牌IDが複数あるときに別の牌が巻き添えになる不具合を追うための診断。
                        // 状態更新は Remove/IndexOf に頼っており、いずれも「最初の1枚」しか見ない。
                        Debug.Log($"[Mulligan] old={oldTileId} new={newTileId} serverIndex={targetHandIndex}"
                            + $" clickedWallIndex={_lastMulliganTargetIndex}"
                            + $" / oldTileの枚数: hand={CountOf(stateMgr.CurrentHandTiles, oldTileId)}"
                            + $" wall={CountOf(stateMgr.CurrentWallTiles, oldTileId)}"
                            + $" originalWall={CountOf(stateMgr.OriginalWallTiles, oldTileId)}");
                        Debug.Log($"[Mulligan] BEFORE wall = {Join(stateMgr.CurrentWallTiles)}");
                        Debug.Log($"[Mulligan] BEFORE orig = {Join(stateMgr.OriginalWallTiles)}");

                        // サーバーが交換した「位置」を正として山を同期する。
                        // 同じ牌IDは山に複数あるので、牌IDで探すと別の牌を書き換えてしまう。
                        // ここを怠ると OriginalWallTiles がサーバーとズレ、
                        // 位置で牌を特定する処理（TileInteraction.WallIndex）が次の交換で誤動作する。
                        // 交換した位置が手牌に入っていれば、手牌の側もそこで持ち替わる（値では探さない）
                        bool syncedByIndex = stateMgr.ReplaceWallTileAt(targetHandIndex, newTileId);
                        if (!syncedByIndex)
                        {
                            // index が使えない場合だけ、従来どおり牌IDで辻褄を合わせる
                            int wallIdx = stateMgr.CurrentWallTiles.IndexOf(oldTileId);
                            if (wallIdx >= 0) stateMgr.CurrentWallTiles[wallIdx] = newTileId;
                            else if (stateMgr.CurrentHandTiles.Remove(oldTileId))
                            {
                                stateMgr.CurrentHandTiles.Add(newTileId);
                                stateMgr.SortTileIds(stateMgr.CurrentHandTiles);
                            }
                        }

                        Debug.Log($"[Mulligan] AFTER  wall = {Join(stateMgr.CurrentWallTiles)}");
                        Debug.Log($"[Mulligan] AFTER  orig = {Join(stateMgr.OriginalWallTiles)}");

                        // アニメーション用のスロットを取得（直前の操作時の記録があればそれを使う、無ければデフォルト）
                        RectTransform targetSlot = _lastMulliganOutSlotRt;
                        if (targetSlot == null && uiManager.WallUI != null)
                        {
                            // 紹介では手牌に入っていない山牌を交換する。牌IDではなく山の位置で探す。
                            foreach (var slot in uiManager.WallUI.GetWallSlots())
                            {
                                var tile = slot != null ? slot.GetComponent<TileInteraction>() : null;
                                if (tile != null && tile.WallIndex == targetHandIndex)
                                {
                                    targetSlot = slot;
                                    break;
                                }
                            }
                        }
                        if (targetSlot == null && uiManager.HandUI != null)
                        {
                            targetSlot = uiManager.HandUI.GetTileSlotRectTransform(oldTileId);
                        }

                        if (_mulliganSwapAnimator != null)
                        {
                            yield return _mulliganSwapAnimator.PlayRoutine(oldTileId, newTileId, targetSlot);
                            if (!ownedLock.IsActive) yield break;
                        }
                    }
                    // mulliganResult が無いのは、新しい牌交換（2026-10-11）では普通のこと。
                    // 入れ替えと演出は、残す3枚を選んだあとの mulligan_selected で行う（MulliganChoice.cs）

                    _lastMulliganOutTileId = -1;
                    _lastMulliganTargetIndex = -1;

                    // ロック解除・最後の再構築は外側のスキル処理が一度だけ担当する。
                }
                else
                {
                    if (data.mulliganResult != null)
                    {
                        int oldTileId = data.mulliganResult.oldTile;
                        int newTileId = data.mulliganResult.newTile;

                        var stateMgr = Managers.BoardStateManager.Instance;
                        if (stateMgr.CurrentEnemyHandTiles.Contains(oldTileId))
                        {
                            stateMgr.CurrentEnemyHandTiles.Remove(oldTileId);
                            stateMgr.CurrentEnemyHandTiles.Add(newTileId);
                            stateMgr.SortTileIds(stateMgr.CurrentEnemyHandTiles);

                            int wallIdx = stateMgr.CurrentEnemyWallTiles.IndexOf(newTileId);
                            if (wallIdx >= 0)
                            {
                                stateMgr.CurrentEnemyWallTiles[wallIdx] = oldTileId;
                            }
                        }
                        else if (stateMgr.CurrentEnemyWallTiles.Contains(oldTileId))
                        {
                            int wallIdx = stateMgr.CurrentEnemyWallTiles.IndexOf(oldTileId);
                            if (wallIdx >= 0)
                            {
                                stateMgr.CurrentEnemyWallTiles.RemoveAt(wallIdx);
                                stateMgr.CurrentEnemyWallTiles.Add(newTileId);
                                stateMgr.SortTileIds(stateMgr.CurrentEnemyWallTiles);
                            }
                        }
                    }


                }
            }


        }
    }
}

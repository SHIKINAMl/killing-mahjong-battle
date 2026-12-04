using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using KillingMahjong.Common;
using KillingMahjong.Managers;

namespace KillingMahjong.UI.Effects
{
    /// <summary>
    /// 強襲カットイン直後の攻撃演出（2026-12-04 に爪痕を単純にした）。
    ///
    /// **ユーザーの指示（2026-12-04）:** 爪痕が「ちょっとAIくさい」。ほかの絵に合わせて単純に。
    /// グラデーションを使うなら Aseprite で描き、コードで描いたグラデーションは使わない。
    /// そこで、コードで計算して描いていた飾り（照準のかぎ括弧・十字の光・破線の輪・交差する斬撃・
    /// 12粒の血しぶき・ちらつく消え方）をやめ、Aseprite で描いた3本爪の6コマ（<see cref="AssaultClawSprites"/>）を出すだけにした。
    ///
    /// 流れ: ①暗転して血袋だけ残す → ②心音1拍の溜め → ③爪が走る → ④当たって白く光り、赤 → 細って消える。
    ///       当たった瞬間に血袋へ小さい爪痕が残る（<see cref="AssaultMarkUI"/>） → ⑤白く光って暗転が消える
    /// </summary>
    public class AssaultSkillEffect : MonoBehaviour
    {
        private static readonly Color DimColor = new Color(0.07f, 0f, 0.015f, 0.85f);

        /// <summary>爪の絵のコマ送り。2026-12-04「爪の速度が遅く感じた」で12→24コマ/秒にし、絵も4→6コマに増やした。</summary>
        private const float ClawFps = 24f;
        /// <summary>128x128 の絵を等倍で出す（800x600 基準）。</summary>
        private const float ClawSize = AssaultClawSprites.FrameSize * 1f;

        private const float DimSeconds = 0.20f;      // ① 暗転＆BGMこもり
        private const float WindUpSeconds = 0.26f;   // ② 心音1拍の溜め

        private struct CopiedLayer
        {
            public Image Image;
            public Color BaseColor;
        }

        private SkillTranceAudio _trance;
        private SkillEffectStage _stage;

        public static AssaultSkillEffect Create()
        {
            if (!Application.isPlaying) return null;
            var go = new GameObject("AssaultSkillEffect");
            return go.AddComponent<AssaultSkillEffect>();
        }

        public void Dispose()
        {
            if (this == null || gameObject == null) return;
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_trance != null && !_trance.IsReleased) _trance.Dispose();
            _trance = null;
        }

        public IEnumerator Play(RectTransform targetHpAnchor, RectTransform casterHpAnchor, Action onHit,
            Sprite demonPowered = null, bool attachToLeft = false)
        {
            // BGMを深くこもらせ、「ずーーーん」の集中音を鳴らし始める
            _trance = SkillTranceAudio.Begin(DimSeconds);

            _stage = new SkillEffectStage("AssaultSlashStage", UISortingOrders.SkillEffectContent, transform);
            Image dim = _stage.AddDim("Dim", Color.clear);

            // 暗転の上に、自分と相手の血袋・HPメーター一式を浮かせる
            List<CopiedLayer> casterCopies = CopyMeterGroup(_stage, casterHpAnchor, "CasterHp");
            List<CopiedLayer> targetCopies = CopyMeterGroup(_stage, targetHpAnchor, "TargetHp");

            Rect rawRect = _stage.LocalVisibleRectOf(targetHpAnchor);
            Vector2 center = rawRect.width < 8f || rawRect.height < 8f
                ? (attachToLeft ? new Vector2(310f, -110f) : new Vector2(-180f, 110f))
                : SkillEffectStage.Snap(new Vector2(rawRect.center.x, rawRect.yMin + Mathf.Min(rawRect.height, 138f) * 0.5f));

            // 爪は右上から左下へ。相手が左にいるときは左右を返す
            Sprite[] frames = AssaultClawSprites.SlashFrames;
            Image claw = _stage.AddSprite("Claw", null, center, new Vector2(ClawSize, ClawSize));
            claw.enabled = false;
            if (attachToLeft) claw.rectTransform.localScale = new Vector3(-1f, 1f, 1f);

            var audio = AudioManager.Instance;

            // ---- ① カットイン直後の再暗転（4段階） ----
            for (float t = 0f; t < DimSeconds; t += Time.deltaTime)
            {
                float raw = Mathf.Clamp01(t / DimSeconds);
                float stepped = Mathf.Ceil(raw * 4f) / 4f;
                SetStage(dim, casterCopies, targetCopies, stepped);
                yield return null;
            }
            SetStage(dim, casterCopies, targetCopies, 1f);

            // ---- ② 心音1拍の溜め ----
            if (audio != null) audio.PlayHeartbeat(HeartbeatStrength.Strong, HeartbeatSpacing.Compact);
            yield return new WaitForSeconds(WindUpSeconds);

            // ---- ③ 爪が走る ----
            if (audio != null) audio.PlayAssaultSE();
            ScreenQuake.Play(8f, 0.10f);
            ShowFrame(claw, frames, 0);
            yield return new WaitForSeconds(1f / ClawFps);
            ShowFrame(claw, frames, 1);
            yield return new WaitForSeconds(1f / ClawFps);

            // ---- ④ 当たる（白く光る → 赤 → 細る → 消えかけ）。血袋に爪痕が残る ----
            ShowFrame(claw, frames, 2);
            if (onHit != null) onHit();
            ScreenQuake.Play(15f, 0.22f);
            if (audio != null) audio.PlayStingerPitched("se_hit", 0.82f, AudioManager.PitchJitter.None);
            AssaultMarkUI.Show(targetHpAnchor, attachToLeft);
            yield return new WaitForSeconds(2f / ClawFps);
            ShowFrame(claw, frames, 3);
            yield return new WaitForSeconds(3f / ClawFps);
            ShowFrame(claw, frames, 4);
            yield return new WaitForSeconds(2f / ClawFps);
            ShowFrame(claw, frames, 5);
            yield return new WaitForSeconds(2f / ClawFps);
            claw.enabled = false;
            yield return new WaitForSeconds(1f / ClawFps);

            // ---- ⑤ 全画面白フラッシュ → 暗転解除＆心音3拍とともにBGM復帰 ----
            Action clear = () =>
            {
                if (this == null) return;
                SetStage(dim, casterCopies, targetCopies, 0f);
                if (claw != null) claw.enabled = false;
            };
            if (_trance != null)
            {
                var trance = _trance;
                _trance = null;
                trance.ReleaseDetached(clear);
            }
            else
            {
                ScreenFlash.Play();
            }
            yield return new WaitForSeconds(0.12f);
            clear();

            Dispose();
        }

        private static void ShowFrame(Image image, Sprite[] frames, int index)
        {
            if (image == null) return;
            if (frames == null || index < 0 || index >= frames.Length || frames[index] == null)
            {
                image.enabled = false;
                return;
            }
            image.sprite = frames[index];
            image.enabled = true;
        }

        private static List<CopiedLayer> CopyMeterGroup(SkillEffectStage stage, RectTransform gaugeAnchor, string prefix)
        {
            var list = new List<CopiedLayer>();
            if (stage == null || gaugeAnchor == null) return list;

            RectTransform root = gaugeAnchor;
            if (gaugeAnchor.parent is RectTransform parentRt && parentRt.GetComponent<Image>() != null)
            {
                root = parentRt;
            }

            Rect fullRect = stage.LocalRectOf(gaugeAnchor);
            Rect visRect = stage.LocalVisibleRectOf(gaugeAnchor);
            Transform container = stage.Rect;
            if (visRect.height > 8f && fullRect.height > visRect.height * 2.2f)
            {
                var maskGo = new GameObject(prefix + "_Mask", typeof(RectTransform), typeof(RectMask2D));
                maskGo.transform.SetParent(stage.Rect, false);
                var maskRt = (RectTransform)maskGo.transform;
                maskRt.anchorMin = maskRt.anchorMax = new Vector2(0.5f, 0.5f);
                maskRt.pivot = new Vector2(0.5f, 0.5f);
                Rect clip = Rect.MinMaxRect(visRect.xMin - 24f, visRect.yMin - 18f, visRect.xMax + 24f, visRect.yMax + 14f);
                maskRt.anchoredPosition = clip.center;
                maskRt.sizeDelta = clip.size;
                container = maskRt;
            }

            var images = root.GetComponentsInChildren<Image>(false);
            for (int i = 0; i < images.Length; i++)
            {
                var src = images[i];
                if (src == null || !src.enabled || src.sprite == null) continue;
                var copy = stage.AddCopyOf(prefix + "_" + i, src.rectTransform);
                if (copy != null)
                {
                    if (container != stage.Rect) copy.transform.SetParent(container, true);
                    Color baseCol = copy.color;
                    copy.color = new Color(baseCol.r, baseCol.g, baseCol.b, 0f);
                    list.Add(new CopiedLayer { Image = copy, BaseColor = baseCol });
                }
            }
            return list;
        }

        private static void SetStage(Image dim, List<CopiedLayer> casterCopies, List<CopiedLayer> targetCopies, float strength)
        {
            if (dim != null)
            {
                Color c = DimColor;
                c.a *= strength;
                dim.color = c;
            }
            ApplyCopiesAlpha(casterCopies, strength);
            ApplyCopiesAlpha(targetCopies, strength);
        }

        private static void ApplyCopiesAlpha(List<CopiedLayer> copies, float strength)
        {
            if (copies == null) return;
            for (int i = 0; i < copies.Count; i++)
            {
                var item = copies[i];
                if (item.Image == null) continue;
                Color c = item.BaseColor;
                c.a *= strength;
                item.Image.color = c;
            }
        }
    }
}

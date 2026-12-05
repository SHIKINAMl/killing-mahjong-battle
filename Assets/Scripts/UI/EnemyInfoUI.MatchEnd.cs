using System.Collections;
using UnityEngine;

namespace KillingMahjong.UI
{
    public partial class EnemyInfoUI
    {
        /// <summary>
        /// 試合の決着での女の子の反応（2026-12-05）。今ある表情とポーズだけを使う（新しい絵は描かない）。
        /// 女の子が負けた: 困り顔になって、震えながら沈み、色が抜ける（力尽きる）。
        /// 女の子が勝った: ピースのポーズとキレ笑顔で、2回跳ねる（高笑い）。
        /// 決着のあとはエンディングへ進むので、元の姿には戻さない。
        /// </summary>
        public IEnumerator PlayMatchEndReaction(bool girlWon)
        {
            CancelDiscardAttention();
            if (reactionCoroutine != null) { StopCoroutine(reactionCoroutine); reactionCoroutine = null; }
            if (bounceCoroutine != null) { StopCoroutine(bounceCoroutine); bounceCoroutine = null; }
            SlimeBounceAnimator.Set(characterRenderer, false);
            suppressBlink = true;
            if (characterRenderer == null) yield break;

            var body = characterRenderer.transform;
            Transform face = faceRenderer != null && faceRenderer.transform != body && !faceRenderer.transform.IsChildOf(body)
                ? faceRenderer.transform : null;
            Vector3 bodyStart = body.localPosition;
            Vector3 faceStart = face != null ? face.localPosition : Vector3.zero;
            float unit = characterRenderer.bounds.size.y; // 立ち絵の高さを1として動かす

            void Offset(Vector3 d)
            {
                body.localPosition = bodyStart + d;
                if (face != null) face.localPosition = faceStart + d;
            }

            if (girlWon)
            {
                SetBodyPose("ピース");
                SetFaceExpression("キレ笑顔");
                for (int hop = 0; hop < 2; hop++)
                {
                    const float HopSeconds = 0.26f;
                    for (float t = 0f; t < HopSeconds; t += Time.unscaledDeltaTime)
                    {
                        float k = t / HopSeconds;
                        Offset(new Vector3(0f, unit * 0.035f * 4f * k * (1f - k), 0f));
                        yield return null;
                    }
                    Offset(Vector3.zero);
                }
                yield return Wait(0.25f);
            }
            else
            {
                SetFaceExpression("困り顔");
                yield return Wait(0.2f);
                const float SinkSeconds = 0.9f;
                Color bodyColor = characterRenderer.color;
                Color faceColor = faceRenderer != null ? faceRenderer.color : Color.white;
                var drained = new Color(0.55f, 0.5f, 0.58f, 1f);
                for (float t = 0f; t < SinkSeconds; t += Time.unscaledDeltaTime)
                {
                    float k = t / SinkSeconds;
                    float shake = (1f - k) * unit * 0.006f * Mathf.Sign(Mathf.Sin(t * 70f));
                    Offset(new Vector3(shake, -unit * 0.06f * k * k, 0f));
                    characterRenderer.color = Color.Lerp(bodyColor, bodyColor * drained, k);
                    if (faceRenderer != null) faceRenderer.color = Color.Lerp(faceColor, faceColor * drained, k);
                    yield return null;
                }
                Offset(new Vector3(0f, -unit * 0.06f, 0f));
            }
        }

        private static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) yield return null;
        }
    }
}

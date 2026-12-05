using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace KillingMahjong.UI.Effects
{
    /// <summary>
    /// 試合の決着の一瞬（2026-12-05）。
    ///
    /// 最後の精算のあと、振り返りの紙より前に「勝利」「敗北」を判で押すように出す。
    /// 流れ: 一拍止める → 画面を暗くする → 字を大きい所から叩きつける（ここで決着のジングル）→ 少し見せる → 消える。
    /// 字は Aseprite で描いたドット絵（km-bridge/art_src/match_verdict/make_verdict.lua。字の形はゲームの PixelMplus12 Bold）。
    /// クリックすると見せる時間を飛ばす。
    /// </summary>
    public class MatchVerdictUI : MonoBehaviour
    {
        /// <summary>振り返りの紙（92）より上。</summary>
        public const int SortingOrder = 96;

        private const float HitStopSeconds = 0.35f;
        private const float DarkenSeconds = 0.25f;
        private const float DarkAlpha = 0.72f;
        private const float SlamSeconds = 0.12f;
        private const float SlamFromScale = 2.4f;
        private const float ShakeSeconds = 0.22f;
        private const float HoldSeconds = 1.5f;
        private const float FadeSeconds = 0.3f;
        /// <summary>ドット1つを画面の何ピクセルにするか（参照解像度 800x600 で）。</summary>
        private const int PixelScale = 7;

        private Image dark;
        private RectTransform stamp;
        private CanvasGroup group;

        /// <summary>決着の一瞬を流す。終わるまで待てる。親は null で独立した Canvas になる。</summary>
        public static IEnumerator Play(bool won, Transform parent = null, bool playJingle = true)
        {
            var ui = Create(won, parent);
            try { yield return ui.Run(won, playJingle); }
            finally { if (ui != null) Destroy(ui.gameObject); }
        }

        private static MatchVerdictUI Create(bool won, Transform parent)
        {
            var go = new GameObject("MatchVerdict", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            if (parent != null) go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = SortingOrder;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(800, 600);
            scaler.matchWidthOrHeight = 0.5f;

            var ui = go.AddComponent<MatchVerdictUI>();
            ui.group = go.GetComponent<CanvasGroup>();

            var darkGo = new GameObject("Dark", typeof(RectTransform), typeof(Image));
            darkGo.transform.SetParent(go.transform, false);
            var darkRt = (RectTransform)darkGo.transform;
            darkRt.anchorMin = Vector2.zero; darkRt.anchorMax = Vector2.one;
            darkRt.offsetMin = darkRt.offsetMax = Vector2.zero;
            ui.dark = darkGo.GetComponent<Image>();
            ui.dark.color = new Color(0f, 0f, 0f, 0f);
            ui.dark.raycastTarget = true; // 演出中に後ろの卓を押させない

            var sprite = Resources.Load<Sprite>(won ? "UI/MatchVerdict/verdict_win" : "UI/MatchVerdict/verdict_lose");
            var stampGo = new GameObject(won ? "Win" : "Lose", typeof(RectTransform), typeof(Image));
            stampGo.transform.SetParent(go.transform, false);
            ui.stamp = (RectTransform)stampGo.transform;
            var img = stampGo.GetComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            if (sprite != null)
                ui.stamp.sizeDelta = new Vector2(sprite.rect.width, sprite.rect.height) * PixelScale;
            ui.stamp.anchoredPosition = new Vector2(0f, 30f);
            ui.stamp.localScale = Vector3.zero;
            return ui;
        }

        private IEnumerator Run(bool won, bool playJingle)
        {
            // 一拍止める（最後の精算の余韻）
            yield return Wait(HitStopSeconds);

            // 暗くする
            for (float t = 0f; t < DarkenSeconds; t += Time.unscaledDeltaTime)
            {
                dark.color = new Color(0f, 0f, 0f, DarkAlpha * (t / DarkenSeconds));
                yield return null;
            }
            dark.color = new Color(0f, 0f, 0f, DarkAlpha);

            // 叩きつける
            if (playJingle && KillingMahjong.Managers.AudioManager.Instance != null)
                KillingMahjong.Managers.AudioManager.Instance.PlayMatchEndJingle(won);
            for (float t = 0f; t < SlamSeconds; t += Time.unscaledDeltaTime)
            {
                float k = t / SlamSeconds;
                stamp.localScale = Vector3.one * Mathf.Lerp(SlamFromScale, 1f, k * k);
                yield return null;
            }
            stamp.localScale = Vector3.one;

            // 押した手応えの揺れ（ドットに合わせて整数ピクセルで動かす）
            Vector2 home = stamp.anchoredPosition;
            for (float t = 0f; t < ShakeSeconds; t += Time.unscaledDeltaTime)
            {
                float amp = PixelScale * (1f - t / ShakeSeconds);
                stamp.anchoredPosition = home + new Vector2(Mathf.Round(Random.Range(-amp, amp)), Mathf.Round(Random.Range(-amp, amp)));
                yield return null;
            }
            stamp.anchoredPosition = home;

            // 少し見せる（クリックで飛ばせる）
            for (float t = 0f; t < HoldSeconds; t += Time.unscaledDeltaTime)
            {
                if (t > 0.3f && UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame) break;
                yield return null;
            }

            // 消える
            for (float t = 0f; t < FadeSeconds; t += Time.unscaledDeltaTime)
            {
                group.alpha = 1f - t / FadeSeconds;
                yield return null;
            }
            group.alpha = 0f;
        }

        private static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) yield return null;
        }
    }
}

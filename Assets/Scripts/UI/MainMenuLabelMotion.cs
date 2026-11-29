using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KillingMahjong.UI
{
    /// <summary>
    /// メインメニューの部屋の字（さまよえるだれかと・よび出した友達と・ギャラリー・やめる）の動き
    /// （2026-11-28 プランナーの mainmyuanimeI.gif / mainmyuanimeIpick.gif）。
    ///
    /// - 選んでいないとき: 0.1 秒ごとに 1 ドットずつ、4 ドット上がってまた下りる（1 周 2.5 秒）
    /// - 選んだとき（マウスを乗せたとき）: 揺れを止め、字が左へ 3 → 4 ドットずれ、
    ///   下線が左から伸びる（0.12 秒ずつの 2 コマ）。外れたら揺れに戻る
    ///
    /// 字と下線の部品はシーン（Room/Labels の下）に置いてある。ここは動かすだけ。
    /// 1 ドットは絵（400x300）の 1 画素で、画面（800x600）では 2。
    /// </summary>
    public class MainMenuLabelMotion : MonoBehaviour
    {
        [Serializable]
        public class Entry
        {
            [Tooltip("動かす字")] public RectTransform label;
            [Tooltip("この字を選んだことにするボタン（部屋の透明なボタン）")] public Button button;
            [Tooltip("下線の上の段（長い）")] public RectTransform lineTop;
            [Tooltip("下線の下の段（両端が 3 ドット短い）")] public RectTransform lineBottom;
            [Tooltip("揺れの始まりのずれ（秒）。4 つが同時に動かないように")] public float phase;

            [NonSerialized] public Vector2 home;
            [NonSerialized] public float topWidth, bottomWidth, bottomInset;
            [NonSerialized] public float selectedAt = -1f;
            [NonSerialized] public bool pointerInside;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        /// <summary>絵の 1 ドットが画面で何単位か。</summary>
        private const float Dot = 2f;

        /// <summary>選んでいないときの上がり幅（ドット）。プランナーの gif の 25 コマそのまま（0.1 秒ずつ）。</summary>
        private static readonly int[] IdleRise = { 0, 0, 0, 1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4, 4, 3, 3, 3, 2, 2, 2, 1, 1, 1 };
        private const float IdleFrameSeconds = 0.1f;

        /// <summary>選んだときの 1 コマ（gif は 0.12 秒ずつ）。</summary>
        private const float PickFrameSeconds = 0.12f;
        /// <summary>選んだときに字を左へずらす量（ドット）。1 コマ目・2 コマ目。</summary>
        private const int PickShift1 = 3, PickShift2 = 4;
        /// <summary>1 コマ目の下線の長さ（ドット。上の段。左から）。</summary>
        private const int PickLine1 = 22;

        private void Awake()
        {
            foreach (var e in entries)
            {
                if (e == null || e.label == null) continue;
                e.home = e.label.anchoredPosition;
                if (e.lineTop != null) e.topWidth = e.lineTop.sizeDelta.x;
                if (e.lineBottom != null)
                {
                    e.bottomWidth = e.lineBottom.sizeDelta.x;
                    e.bottomInset = e.lineTop != null
                        ? (e.lineBottom.anchoredPosition.x - e.lineTop.anchoredPosition.x)
                        : 0f;
                }
                if (e.button != null)
                {
                    var hover = e.button.GetComponent<MainMenuLabelHover>();
                    if (hover == null) hover = e.button.gameObject.AddComponent<MainMenuLabelHover>();
                    var entry = e;
                    hover.Changed = inside => entry.pointerInside = inside;
                }
                SetLine(e, 0f);
            }
        }

        private void OnDisable()
        {
            foreach (var e in entries)
            {
                if (e == null || e.label == null) continue;
                e.label.anchoredPosition = e.home;
                e.pointerInside = false;
                e.selectedAt = -1f;
                SetLine(e, 0f);
            }
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            foreach (var e in entries)
            {
                if (e == null || e.label == null) continue;
                bool selected = e.pointerInside && e.button != null && e.button.IsInteractable();
                if (selected)
                {
                    if (e.selectedAt < 0f) e.selectedAt = now;
                    int frame = Mathf.FloorToInt((now - e.selectedAt) / PickFrameSeconds);
                    int shift = frame <= 0 ? 0 : frame == 1 ? PickShift1 : PickShift2;
                    e.label.anchoredPosition = e.home + new Vector2(-shift * Dot, 0f);
                    SetLine(e, frame <= 0 ? 0f : frame == 1 ? PickLine1 * Dot : float.MaxValue);
                }
                else
                {
                    e.selectedAt = -1f;
                    int i = Mathf.FloorToInt((now + e.phase) / IdleFrameSeconds) % IdleRise.Length;
                    e.label.anchoredPosition = e.home + new Vector2(0f, IdleRise[i] * Dot);
                    SetLine(e, 0f);
                }
            }
        }

        /// <summary>下線を左から <paramref name="length"/>（画面の単位。上の段の長さ）まで見せる。0 で消す。</summary>
        private static void SetLine(Entry e, float length)
        {
            if (e.lineTop != null)
            {
                float w = Mathf.Min(length, e.topWidth);
                e.lineTop.gameObject.SetActive(w > 0f);
                e.lineTop.sizeDelta = new Vector2(w, e.lineTop.sizeDelta.y);
            }
            if (e.lineBottom != null)
            {
                float w = Mathf.Min(length - e.bottomInset, e.bottomWidth);
                e.lineBottom.gameObject.SetActive(w > 0f);
                e.lineBottom.sizeDelta = new Vector2(Mathf.Max(0f, w), e.lineBottom.sizeDelta.y);
            }
        }
    }
}

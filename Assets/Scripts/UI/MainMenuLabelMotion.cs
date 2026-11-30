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
    /// - 選んでいないとき: 4 ドット上がってまた下りる（1 周 2.5 秒。上で 0.3 秒止まる）
    /// - 選んだとき（マウスを乗せたとき）: 揺れを止め、字が左へ 4 ドットずれ、下線が左から伸びる。外れたら揺れに戻る
    ///
    /// 2026-11-30 ユーザー「少しカクカクしすぎなので、もう少しなめらかに」:
    /// gif どおりに 1 ドットずつ段で動かしていたのを、同じ幅・同じ周期のまま、なめらかに動かす。
    /// 選んだとき・外れたときの動きも、段で切り替えず追いつくように動かす。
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
            [NonSerialized] public bool pointerInside;
            [NonSerialized] public float shift, rise, line;
            [NonSerialized] public bool wasSelected;
        }

        /// <summary>
        /// 選んだとき、下線が伸びるのに合わせて鳴らすペンの音（2026-11-30 ユーザー「横棒が出る演出とともに、
        /// ペンでさささっと書く効果音」）。素材は Freesound の CC0（km-bridge/効果音/menu_se_make.py）。
        /// </summary>
        private const string PenSound = "se_menu_pen";

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        /// <summary>絵の 1 ドットが画面で何単位か。</summary>
        private const float Dot = 2f;

        /// <summary>選んでいないときの揺れ（プランナーの gif の幅と周期）。</summary>
        private const float IdleRiseDots = 4f;
        private const float IdlePeriod = 2.5f;
        /// <summary>1 周の中の区切り（秒）: 上がり始め・上に着く・下り始め。下り終わりは周期の終わり。</summary>
        private const float IdleUpStart = 0.2f, IdleUpEnd = 1.2f, IdleDownStart = 1.5f;

        /// <summary>選んだときに字を左へずらす量（ドット）。</summary>
        private const float PickShiftDots = 4f;
        /// <summary>目標へ追いつく速さ（1 秒あたり。大きいほど速い）。字のずれ・下線。</summary>
        private const float FollowRate = 18f, LineRate = 14f;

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
                e.wasSelected = false;
                e.shift = e.rise = e.line = 0f;
                SetLine(e, 0f);
            }
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float follow = 1f - Mathf.Exp(-FollowRate * dt), lineFollow = 1f - Mathf.Exp(-LineRate * dt);
            foreach (var e in entries)
            {
                if (e == null || e.label == null) continue;
                bool selected = e.pointerInside && e.button != null && e.button.IsInteractable();
                if (selected && !e.wasSelected)
                {
                    // 字から字へ素早くなぞったときに重ならないよう、0.08 秒以内の2回目は鳴らさない
                    var audio = KillingMahjong.Managers.AudioManager.Instance;
                    if (audio != null) audio.PlayStinger(PenSound, KillingMahjong.Managers.AudioManager.PitchJitter.VerySmall, 0.08f);
                }
                e.wasSelected = selected;
                float targetShift = selected ? PickShiftDots * Dot : 0f;
                float targetRise = selected ? 0f : IdleRise(now + e.phase) * Dot;
                float targetLine = selected ? e.topWidth : 0f;
                e.shift = Mathf.Lerp(e.shift, targetShift, follow);
                // 揺れはそれ自体がなめらかなので、選んでいないときはそのまま追う（遅れると幅が縮む）
                e.rise = selected || Mathf.Abs(e.rise - targetRise) > Dot * 0.5f ? Mathf.Lerp(e.rise, targetRise, follow) : targetRise;
                e.line = Mathf.Lerp(e.line, targetLine, lineFollow);
                if (!selected && e.line < 1f) e.line = 0f;
                e.label.anchoredPosition = e.home + new Vector2(-e.shift, e.rise);
                SetLine(e, e.line);
            }
        }

        /// <summary>選んでいないときの上がり幅（ドット）。上り下りはゆっくり始まりゆっくり止まる。</summary>
        private static float IdleRise(float time)
        {
            float t = Mathf.Repeat(time, IdlePeriod);
            if (t < IdleUpStart) return 0f;
            if (t < IdleUpEnd) return IdleRiseDots * Mathf.SmoothStep(0f, 1f, (t - IdleUpStart) / (IdleUpEnd - IdleUpStart));
            if (t < IdleDownStart) return IdleRiseDots;
            return IdleRiseDots * (1f - Mathf.SmoothStep(0f, 1f, (t - IdleDownStart) / (IdlePeriod - IdleDownStart)));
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

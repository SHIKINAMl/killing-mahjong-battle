using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using TMPro;

namespace KillingMahjong.UI
{
    public class TimerUI : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private Image backgroundImage;
        [SerializeField] private TextMeshProUGUI timeText;

        private float timeLimit;
        private float currentTime;
        private bool isRunning;

        private Coroutine flashCoroutine;
        private Color originalTextColor = Color.black; // デフォルトの色
        private bool isInitialized = false;

        /// <summary>数えている最中か。上のゲージのろうそく（ScoreGaugeUI）が火を灯すかどうかに使う。</summary>
        public bool IsRunning => isRunning;
        /// <summary>残り時間の割合（1=始まったばかり、0=時間切れ）。ろうの長さに使う。</summary>
        public float Remaining01 => timeLimit > 0f ? Mathf.Clamp01(currentTime / timeLimit) : 0f;
        /// <summary>今回の制限時間（秒）。</summary>
        public float TimeLimit => timeLimit;

        private void Awake()
        {
            Initialize();
        }

        public void Initialize()
        {
            if (isInitialized) return;
            isInitialized = true;
            
            // 動的生成は廃止し、インスペクターからセットする仕様に変更
            if (timeText == null)
            {
                timeText = GetComponentInChildren<TextMeshProUGUI>();
            }
            
            if (timeText != null)
            {
                originalTextColor = timeText.color;
                timeText.text = "";   // 動いていない間は空
            }

            // **消さない（2026-08-14）。** 懐中時計の絵は新しいスマホ（HPUI0heart）に
            // 描き込まれていて常に見えている。数字だけをその文字盤に載せる作りにしたので、
            // ここで GameObject を消すと文字盤が空のまま数字が出なくなる。
            // 動いていない間は文字を空にして、絵だけ見せる。
        }

        /// <summary>
        /// 数字の出し先を差し替える（2026-09-01）。
        ///
        /// 元はスマホの懐中時計の文字盤に出していたが、HPの絵を描き直したときに
        /// 時計が無くなり、**数字だけがHPの下に浮いて残っていた**。
        /// 上のゲージに作った枠（`ScoreGaugeUI.TimerText`）へ向け直す。
        ///
        /// **元の出し先は空にしてから移る。** 残しておくと古い数字がその場に焼き付く。
        /// </summary>
        public void BindText(TextMeshProUGUI target)
        {
            if (target == null || target == timeText) return;

            Initialize();
            if (timeText != null) timeText.text = "";

            timeText = target;
            originalTextColor = target.color;
            target.text = isRunning ? Mathf.CeilToInt(currentTime).ToString() : "";
        }

        public void SetSize(float size)
        {
            RectTransform rt = GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.sizeDelta = new Vector2(size, size);
            }
        }

        public void StartTimer(float duration)
        {
            timeLimit = duration;
            currentTime = duration;
            isRunning = true;
            
            if (flashCoroutine != null)
            {
                StopCoroutine(flashCoroutine);
                flashCoroutine = null;
            }
            
            // 色をリセット（画像に色が設定されている前提）
            if (timeText != null) 
            {
                timeText.color = originalTextColor;
                timeText.text = Mathf.CeilToInt(currentTime).ToString();
            }

            gameObject.SetActive(true);
        }

        public void StopTimer()
        {
            isRunning = false;
            if (flashCoroutine != null)
            {
                StopCoroutine(flashCoroutine);
                flashCoroutine = null;
            }

            // 絵は出したまま、数字だけ消す。止まった数字が残っていると
            // 「まだ時間がある」と読めてしまう
            if (timeText != null)
            {
                timeText.color = originalTextColor;
                timeText.text = "";
            }
        }

        private void Update()
        {
            if (!isRunning) return;

            if (currentTime > 0)
            {
                currentTime -= Time.deltaTime;
                
                if (timeText != null)
                {
                    timeText.text = Mathf.CeilToInt(currentTime).ToString();
                }

                if (currentTime <= 0)
                {
                    currentTime = 0;
                    isRunning = false;
                    if (timeText != null) timeText.text = "0";
                    
                    // タイムアウト時の点滅を開始
                    flashCoroutine = StartCoroutine(FlashRoutine());
                }
            }
        }

        private IEnumerator FlashRoutine()
        {
            bool isRed = false;
            while (true)
            {
                if (isRed)
                {
                    if (timeText != null) timeText.color = originalTextColor;
                }
                else
                {
                    if (timeText != null) timeText.color = Color.red; // 赤色
                }
                isRed = !isRed;
                yield return new WaitForSeconds(0.2f);
            }
        }
    }
}

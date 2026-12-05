using UnityEngine;
using TMPro;
using KillingMahjong.Common;

namespace KillingMahjong.UI
{
    public partial class PlayerInfoUI
    {
        private void OnEnable()
        {
            if (blinkCoroutine == null)
            {
                blinkCoroutine = StartCoroutine(BlinkRoutine());
            }
        }

        private void OnDisable()
        {
            if (blinkCoroutine != null)
            {
                StopCoroutine(blinkCoroutine);
                blinkCoroutine = null;
            }
        }

        private void LateUpdate()
        {
            // アニメーター等で強制的に戻されてしまうのを防ぐため、ズーム中は毎フレーム最後に上書きする
            if (isZoomedIn)
            {
                var myCanvas = GetComponent<Canvas>();
                if (myCanvas != null && myCanvas.sortingOrder != UISortingOrders.InfoPanelHighlight)
                {
                    myCanvas.sortingOrder = UISortingOrders.InfoPanelHighlight;
                }
            }
        }

        private System.Collections.IEnumerator BlinkRoutine()
        {
            while (true)
            {
                if (characterData == null || !characterData.enableBlink || faceRenderer == null)
                {
                    yield return new WaitForSeconds(1.0f);
                    continue;
                }

                float waitTime = Random.Range(characterData.blinkIntervalMin, characterData.blinkIntervalMax);
                yield return new WaitForSeconds(waitTime);

                if (faceRenderer.sprite != normalFaceSprite)
                    continue;

                Sprite fullBlink = characterData.faceSprites?.Find(x => x.id == characterData.blinkFaceId)?.sprite;

                if (fullBlink != null)
                {
                    if (faceRenderer.sprite == normalFaceSprite)
                    {
                        faceRenderer.sprite = fullBlink;
                        yield return new WaitForSeconds(0.12f);
                    }

                    if (faceRenderer.sprite == fullBlink)
                    {
                        faceRenderer.sprite = normalFaceSprite;
                    }
                }
            }
        }

        private void Awake()
        {
            if (characterData != null)
            {
                ApplyCharacterData(characterData);
            }
            else if (characterRenderer != null)
            {
                normalSprite = characterRenderer.sprite;
                if (faceRenderer != null) normalFaceSprite = faceRenderer.sprite;
            }

            InitializeOriginalTransform();

            // 体力表示の重なり直し（血を袋の奥へ／黒い横線3本を出さない）。
            // 中身は PlayerInfoUI.MeterLayering.cs。戻すときはこの1行を外す。
            FixHpMeterLayering();

            // **血を光らせる（2026-09-29 のユーザー指示）。重なり直しの後に呼ぶこと。**
            // 先に呼ぶと、FixHpMeterLayering が袋を血より後ろの兄弟として作り直すときに
            // 並びが変わって、光が袋の下へ潜る。
            Effects.BloodGlowUI.Attach(hpFillImage);
        }

        private void ApplyCharacterData(CharacterData data)
        {
            if (data == null) return;

            characterData = data;
            CharacterVisualUtil.ResolveDefaultSprites(data, ref normalSprite, ref discardSprite, ref normalFaceSprite);

            CharacterVisualUtil.ApplyIfPresent(characterRenderer, normalSprite);
            CharacterVisualUtil.ApplyIfPresent(faceRenderer, normalFaceSprite);
        }

        private void InitializeOriginalTransform()
        {
            if (isInitialized) return;

            if (characterRenderer != null)
            {
                originalPosition = characterRenderer.transform.localPosition;
            }

            Transform targetObj = zoomTarget != null ? zoomTarget : transform;
            originalLocalPos = targetObj.localPosition;
            originalScale = targetObj.localScale;

            // UI要素が前面に出て牌のクリック判定を吸い取るのを防ぐため、当たり判定を無効化する
            // ただし、ボタンとして機能すべき要素（自身や親にButtonコンポーネントを持つ）は除外する
            var graphics = GetComponentsInChildren<UnityEngine.UI.Graphic>(true);
            foreach (var g in graphics)
            {
                if (g.GetComponentInParent<UnityEngine.UI.Button>(true) != null)
                {
                    continue;
                }
                g.raycastTarget = false;
            }

            isInitialized = true;
        }

        private void Start()
        {
            InitializeOriginalTransform();

            // **ここで先に作っておく。** ダメージを受けてから作ったのでは、
            // 混ぜるための「過去の画面」が1枚も溜まっていない。
            // 作った時点から保存が始まるので、最初の一撃から効く
            HpDamageGlitch.Ensure();
        }

        /// <summary>タイマーを上のゲージへ移し終えたか。移せるまで毎回試す。</summary>
        private bool _timerMovedToGauge;

        /// <summary>
        /// チュートリアル中か。**見つけた `GameUIManager` は覚えておく。**
        /// </summary>
        private GameUIManager _uiManagerForTutorial;

        private bool IsTutorialNow()
        {
            if (_uiManagerForTutorial == null)
                _uiManagerForTutorial = FindFirstObjectByType<GameUIManager>(FindObjectsInactive.Include);
            return _uiManagerForTutorial != null && _uiManagerForTutorial.IsTutorialMode;
        }

        public void StartTurnTimer(float duration)
        {
            if (timerUI == null) return;

            // **チュートリアル中はタイマーを出さない**（2026-09-12 の指示）。
            // 台本を読ませる場なので、秒数に追われると読む前に押してしまう。
            // 始める入口は4箇所あるので、**呼ばれる側で1回だけ弾く。**
            // `StopTimer` は数字を空にするだけなので、絵の位置はそのまま。
            if (IsTutorialNow())
            {
                timerUI.StopTimer();
                return;
            }

            // **タイマーの数字はゲージ（ScoreGaugeUI）のろうそくに出す**（2026-09-01。2026-12-05 から右下の卓の上のろうそく）。
            // 元はスマホの懐中時計の文字盤に出していたが、HPの絵を描き直したときに
            // 時計が無くなり、数字だけがHPの下に浮いて残っていた。
            //
            // **オブジェクトごと動かすのではなく、書き込み先だけを差し替える。**
            // 動かす方式は親（HPPanel）の拡大演出に巻き込まれて安定しなかった。
            //
            // ゲージは `GameUIManager` が実行時に作るのでシーンには居ない。
            // ここへ来た時点でまだ無いこともあるため、**見つかった最初の機会に繋ぐ**。
            if (!_timerMovedToGauge)
            {
                var gauge = FindFirstObjectByType<ScoreGaugeUI>(FindObjectsInactive.Include);
                if (gauge != null && gauge.TimerText != null)
                {
                    timerUI.BindText(gauge.TimerText);
                    gauge.BindTimer(timerUI);
                    _timerMovedToGauge = true;
                }
            }

            timerUI.StartTimer(duration);
        }

        public void StopTurnTimer()
        {
            if (timerUI != null)
            {
                timerUI.StopTimer();
            }
        }
    }
}

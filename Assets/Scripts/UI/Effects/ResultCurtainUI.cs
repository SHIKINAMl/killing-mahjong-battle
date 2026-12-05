using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace KillingMahjong.UI.Effects
{
    /// <summary>
    /// 試合の決着の幕（2026-12-05）。プランナーの案（2026-12-01 Discord「振り返りの紙」スレッド、ENDanime.aseprite）どおり:
    /// 「終局」が出る → 赤い幕が左右から閉じる → 幕に「結果はっぴょー」→ 幕が開いて、振り返りの紙と全身の女の子。
    /// 女の子は線が和了の点に届くたびに跳ね、女の子の和了なら喜び顔、あなたの和了ならコミカル顔（アホ顔）になる。
    /// 幕・「終局」・「結果はっぴょー」の絵はプランナーの Aseprite から書き出したもの（km-bridge/art_src/result_curtain）。
    /// 幕の絵は 400x300 の画面1枚分なので、参照解像度 800x600 の全面にそのまま2倍で貼る。
    /// </summary>
    public class ResultCurtainUI : MonoBehaviour
    {
        /// <summary>振り返りの紙（92）より上。女の子は紙の上・幕の下。</summary>
        public const int CurtainOrder = 96;
        public const int GirlOrder = 95;

        private const string Dir = "UI/ResultCurtain/";
        private const float FrameSeconds = 0.1f;   // プランナーのアニメと同じ 1コマ 0.1秒
        private const float Px = 2f;               // 絵の1ドット = 参照解像度の2
        /// <summary>開いたあと、幕を左右へ寄せる量（絵のドット）。開いた絵のままだと紙の端にかかる。</summary>
        private const float OpenShiftDots = 76f;
        /// <summary>閉じ始める前、幕を画面の外から入れる量（絵のドット）。</summary>
        private const float OffscreenDots = 120f;

        private RectTransform curtainLeft, curtainRight, shukyoku, happyo, girl;
        /// <summary>上の飾り幕・看板（板＋字）・開いた幕を留めるタッセル（2026-12-05「もう少しリッチに」で足した）。</summary>
        private RectTransform valance, sign, board, tieLeft, tieRight;
        private Image curtainLeftImage, curtainRightImage, girlBody, girlFace;
        private Sprite[] lefts, rights;
        private Canvas girlCanvas;
        private Coroutine hop;
        private Vector2 girlHome;
        private MatchMomentumUI watching;
        private System.Action stampedHandler;

        public static ResultCurtainUI Create()
        {
            var go = new GameObject("ResultCurtain", typeof(RectTransform));
            var ui = go.AddComponent<ResultCurtainUI>();
            ui.Build();
            return ui;
        }

        private static Canvas NewCanvas(string name, Transform parent, int order)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = order;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(800, 600);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        private static Image NewImage(string name, Transform parent, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false; // クリックは後ろの紙が受ける
            return img;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        /// <summary>400x300 の絵の座標（左上原点・ドット）に、中心から置く。</summary>
        private static void PlaceArt(RectTransform rt, Sprite sprite, float x, float y)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = sprite != null ? new Vector2(sprite.rect.width, sprite.rect.height) * Px : Vector2.zero;
            rt.anchoredPosition = new Vector2((x - 200f) * Px, (150f - y) * Px);
        }

        private void Build()
        {
            lefts = new Sprite[4]; rights = new Sprite[4];
            for (int i = 0; i < 4; i++)
            {
                lefts[i] = Resources.Load<Sprite>(Dir + "curtain_left_" + (i + 1));
                rights[i] = Resources.Load<Sprite>(Dir + "curtain_right_" + (i + 1));
            }

            // 女の子（紙の上・幕の下）
            girlCanvas = NewCanvas("Girl", transform, GirlOrder);
            girlBody = NewImage("Body", girlCanvas.transform, Resources.Load<Sprite>("女の子/通常時身体"));
            girl = girlBody.rectTransform;
            girl.anchorMin = girl.anchorMax = new Vector2(0.5f, 0.5f);
            girl.sizeDelta = new Vector2(520f, 520f);
            girlHome = new Vector2(268f, -205f);
            girl.anchoredPosition = girlHome;
            girlFace = NewImage("Face", girl, Resources.Load<Sprite>("女の子/通常顔"));
            Stretch(girlFace.rectTransform);
            girlCanvas.gameObject.SetActive(false);

            // 幕と字
            var curtainCanvas = NewCanvas("Curtain", transform, CurtainOrder);
            var shukyokuSprite = Resources.Load<Sprite>(Dir + "result_shukyoku");
            var shukyokuImage = NewImage("Shukyoku", curtainCanvas.transform, shukyokuSprite);
            shukyoku = shukyokuImage.rectTransform;
            PlaceArt(shukyoku, shukyokuSprite, 160f, 126f);
            shukyoku.gameObject.SetActive(false);

            curtainLeftImage = NewImage("CurtainLeft", curtainCanvas.transform, lefts[0]);
            curtainLeft = curtainLeftImage.rectTransform; Stretch(curtainLeft);
            curtainRightImage = NewImage("CurtainRight", curtainCanvas.transform, rights[0]);
            curtainRight = curtainRightImage.rectTransform; Stretch(curtainRight);
            SetCurtainShift(OffscreenDots);

            // 開いた幕を留める金のタッセル（開いたときだけ）
            var tieSprite = Resources.Load<Sprite>(Dir + "curtain_tieback");
            tieLeft = NewImage("TieLeft", curtainCanvas.transform, tieSprite).rectTransform;
            // 開いた幕の内側の端（絵の x=105 / 290 を OpenShiftDots だけ外へ寄せた所）に巻き付ける
            float tieW = tieSprite != null ? tieSprite.rect.width : 0f;
            PlaceArt(tieLeft, tieSprite, 105f - OpenShiftDots + 2f - tieW, 160f);
            tieRight = NewImage("TieRight", curtainCanvas.transform, tieSprite).rectTransform;
            PlaceArt(tieRight, tieSprite, 290f + OpenShiftDots - 2f, 160f);
            tieRight.pivot = new Vector2(0.5f, 1f);
            tieRight.anchoredPosition += new Vector2(tieRight.sizeDelta.x * 0.5f, 0f);
            tieRight.localScale = new Vector3(-1f, 1f, 1f);
            tieLeft.gameObject.SetActive(false);
            tieRight.gameObject.SetActive(false);

            // 上の飾り幕（波の縁＋金の縁）。幕と一緒に上から下りてきて、開いたあとも残る
            var valanceSprite = Resources.Load<Sprite>(Dir + "curtain_valance");
            valance = NewImage("Valance", curtainCanvas.transform, valanceSprite).rectTransform;
            valance.anchorMin = new Vector2(0f, 1f); valance.anchorMax = new Vector2(1f, 1f);
            valance.pivot = new Vector2(0.5f, 1f);
            valance.sizeDelta = new Vector2(0f, (valanceSprite != null ? valanceSprite.rect.height : 40f) * Px);
            valance.anchoredPosition = new Vector2(0f, valance.sizeDelta.y);

            // 看板: 板（開いてから出す）と「結果はっぴょー」の字。字の中心が画面の中心（絵の 200,150）
            sign = new GameObject("Sign", typeof(RectTransform)).GetComponent<RectTransform>();
            sign.SetParent(curtainCanvas.transform, false);
            sign.anchorMin = sign.anchorMax = new Vector2(0.5f, 0.5f);
            sign.sizeDelta = Vector2.zero;
            sign.anchoredPosition = Vector2.zero;
            var boardSprite = Resources.Load<Sprite>(Dir + "result_board");
            board = NewImage("Board", sign, boardSprite).rectTransform;
            board.anchorMin = board.anchorMax = new Vector2(0.5f, 0.5f);
            board.sizeDelta = boardSprite != null ? new Vector2(boardSprite.rect.width, boardSprite.rect.height) * Px : Vector2.zero;
            board.gameObject.SetActive(false);
            var happyoSprite = Resources.Load<Sprite>(Dir + "result_happyo");
            happyo = NewImage("Happyo", sign, happyoSprite).rectTransform;
            happyo.anchorMin = happyo.anchorMax = new Vector2(0.5f, 0.5f);
            happyo.sizeDelta = happyoSprite != null ? new Vector2(happyoSprite.rect.width, happyoSprite.rect.height) * Px : Vector2.zero;
            happyo.gameObject.SetActive(false);
        }

        /// <summary>幕を左右へ dots だけ外へずらす（0 で絵のままの位置）。</summary>
        private void SetCurtainShift(float dots)
        {
            curtainLeft.offsetMin = new Vector2(-dots * Px, 0f); curtainLeft.offsetMax = new Vector2(-dots * Px, 0f);
            curtainRight.offsetMin = new Vector2(dots * Px, 0f); curtainRight.offsetMax = new Vector2(dots * Px, 0f);
        }

        private void SetCurtainFrame(int index)
        {
            curtainLeftImage.sprite = lefts[index];
            curtainRightImage.sprite = rights[index];
        }

        private static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) yield return null;
        }

        private static IEnumerator Pop(RectTransform rt, float from)
        {
            const float Seconds = 0.1f;
            for (float t = 0f; t < Seconds; t += Time.unscaledDeltaTime)
            {
                rt.localScale = Vector3.one * Mathf.Lerp(from, 1f, t / Seconds);
                yield return null;
            }
            rt.localScale = Vector3.one;
        }

        /// <summary>「終局」→ 幕が閉じる →「結果はっぴょー」。</summary>
        public IEnumerator Close()
        {
            var audio = KillingMahjong.Managers.AudioManager.Instance;
            shukyoku.gameObject.SetActive(true);
            audio?.PlayImpactSE();
            yield return Pop(shukyoku, 1.6f);
            yield return Wait(0.7f);

            // 画面の外から、閉じ始めの絵の位置まで滑らせる
            const float SlideSeconds = 0.15f;
            float valanceUp = valance.sizeDelta.y;
            for (float t = 0f; t < SlideSeconds; t += Time.unscaledDeltaTime)
            {
                float k = t / SlideSeconds;
                SetCurtainShift(Mathf.Lerp(OffscreenDots, 0f, k));
                valance.anchoredPosition = new Vector2(0f, Mathf.Round(Mathf.Lerp(valanceUp, 0f, k) / Px) * Px);
                yield return null;
            }
            SetCurtainShift(0f);
            valance.anchoredPosition = Vector2.zero;
            for (int i = 1; i < 4; i++)
            {
                yield return Wait(FrameSeconds);
                SetCurtainFrame(i);
                if (i == 2) shukyoku.gameObject.SetActive(false);
            }
            yield return Wait(FrameSeconds * 2f);

            happyo.gameObject.SetActive(true);
            audio?.PlayImpactSE();
            yield return Pop(happyo, 1.4f);
            yield return Wait(0.9f);
        }

        /// <summary>
        /// 幕を開ける。「結果はっぴょー」は上へ上がって看板になり、女の子が出る。
        /// 紙（momentum）を渡すと、線が和了の点に届くたびに女の子が跳ねる。
        /// </summary>
        public IEnumerator Open(bool localWon, MatchMomentumUI momentum)
        {
            KillingMahjong.Managers.AudioManager.Instance?.PlayMatchEndJingle(localWon);
            if (momentum != null)
            {
                watching = momentum;
                momentum.RonReached += OnRonReached;
                stampedHandler = () => ShowFinalFace(localWon);
                momentum.HeadlineStamped += stampedHandler;
            }
            girlCanvas.gameObject.SetActive(true);

            // 字は上へ上がって、飾り幕に掛かった看板になる（板はここで出す）
            Vector2 signFrom = sign.anchoredPosition;
            Vector2 signTo = new Vector2(0f, (150f - SignCenterY) * Px);
            board.gameObject.SetActive(true);
            for (int i = 2; i >= 0; i--)
            {
                SetCurtainFrame(i);
                float k = (3 - i) / 3f;
                sign.anchoredPosition = Vector2.Lerp(signFrom, signTo, k);
                sign.localScale = Vector3.one * Mathf.Lerp(1f, SignScale, k);
                yield return Wait(FrameSeconds);
            }
            const float TieSeconds = 0.2f;
            for (float t = 0f; t < TieSeconds; t += Time.unscaledDeltaTime)
            {
                SetCurtainShift(Mathf.Lerp(0f, OpenShiftDots, t / TieSeconds));
                yield return null;
            }
            SetCurtainShift(OpenShiftDots);
            tieLeft.gameObject.SetActive(true);
            tieRight.gameObject.SetActive(true);
            StartCoroutine(Pop(tieLeft, 1.4f));
            StartCoroutine(PopMirrored(tieRight, 1.4f));
        }

        /// <summary>開いたあとの看板の大きさと高さ（絵のドット。飾り幕に掛かり、紙の見出しにかからない所）。</summary>
        private const float SignScale = 0.55f;
        private const float SignCenterY = 22f;

        private static IEnumerator PopMirrored(RectTransform rt, float from)
        {
            const float Seconds = 0.1f;
            for (float t = 0f; t < Seconds; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.Lerp(from, 1f, t / Seconds);
                rt.localScale = new Vector3(-k, k, 1f);
                yield return null;
            }
            rt.localScale = new Vector3(-1f, 1f, 1f);
        }

        private void OnRonReached(bool localWin)
        {
            // 女の子の和了 → 喜び顔、あなたの和了 → コミカル顔（アホ顔）
            girlFace.sprite = Resources.Load<Sprite>(localWin ? "女の子/コミカル" : "女の子/喜び");
            if (hop != null) StopCoroutine(hop);
            hop = StartCoroutine(Hop());
        }

        private void ShowFinalFace(bool localWon)
        {
            if (localWon)
            {
                girlBody.sprite = Resources.Load<Sprite>("女の子/通常時身体");
                girlFace.sprite = Resources.Load<Sprite>("女の子/コミカル");
            }
            else
            {
                girlBody.sprite = Resources.Load<Sprite>("女の子/ピース身体");
                girlFace.sprite = Resources.Load<Sprite>("女の子/喜び");
            }
            if (hop != null) StopCoroutine(hop);
            hop = StartCoroutine(Hop());
        }

        private IEnumerator Hop()
        {
            const float Seconds = 0.28f;
            const float Height = 26f;
            for (float t = 0f; t < Seconds; t += Time.unscaledDeltaTime)
            {
                float k = t / Seconds;
                girl.anchoredPosition = girlHome + new Vector2(0f, Mathf.Round(Height * 4f * k * (1f - k) / Px) * Px);
                yield return null;
            }
            girl.anchoredPosition = girlHome;
            hop = null;
        }

        public void Release()
        {
            if (watching != null)
            {
                watching.RonReached -= OnRonReached;
                if (stampedHandler != null) watching.HeadlineStamped -= stampedHandler;
            }
            Destroy(gameObject);
        }
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace KillingMahjong.UI
{
    /// <summary>
    /// 獲得ポイントのゲージ。画面を横切る1本の帯で、中央の王冠が勝利ライン。
    ///
    /// 左半分が相手、右半分が自分。それぞれ外側の端から中央へ向かって伸び、
    /// 王冠まで届いたら勝ち（＝目標値に到達）。
    /// 局ごとの獲得額（liquidation の winner_gain）を積み上げて表示する。
    ///
    /// **勝敗の判定はここでは行わない。** 判定はサーバーの担当で、
    /// ここは受け取った額を積んで見せるだけ。
    /// サーバーが獲得での決着に対応するまでは、表示のみが先行する状態になる。
    ///
    /// 見た目は Aseprite で描いた絵（Resources/UI/ScoreGauge/、元は km-bridge/art_src/score_gauge/make_gauge.lua）。
    /// 2026-12-05 に、黒い帯と王冠（コードで組んだ四角）を「血の入るガラス管2本と真ん中の金の杯」に描き直した
    /// （ユーザー「見た目がUIっぽい。王冠も。このゲームの雰囲気になった絵にして」）。
    /// 手番の残り時間は、杯の下のろうそく（ろうが短くなる）で見せる。
    /// </summary>
    public class ScoreGaugeUI : MonoBehaviour
    {
        [Header("ルール")]
        [Tooltip("この値に到達したら勝ち。サーバー側の判定と必ず揃えること")]
        [SerializeField] private int targetScore = 30000;

        [Header("配置")]
        [Tooltip("帯の全幅(px)。左右あわせた長さ")]
        [SerializeField] private float barWidth = 400f;   // 絵 200px の2倍
        [Tooltip("帯の高さ(px)")]
        [SerializeField] private float barHeight = 48f;   // 絵 24px の2倍
        [Tooltip("画面上端からの距離(px)")]
        [SerializeField] private float topMargin = 6f;
        [Tooltip("管の下に出す獲得点の数字の高さ(px)。賭け金の枠はこの下に置く")]
        [SerializeField] private float scoreLabelHeight = 26f;
        [Header("賭け金のフィールド")]
        [Tooltip("賭け金を出す枠の幅(px)")]
        [SerializeField] private float stakeFieldWidth = 72f;
        [Tooltip("賭け金を出す枠の高さ(px)")]
        [SerializeField] private float stakeFieldHeight = 26f;
        [Tooltip("帯の下端から枠までの隙間(px)")]
        [SerializeField] private float stakeGap = 2f;
        [Tooltip("杯の中心から、賭け金のしずくまでの距離(px)")]
        [SerializeField] private float stakeInset = 30f;

        [Header("吸収演出")]
        [Tooltip("賭け金がゲージへ吸い込まれるまでの秒数")]
        [SerializeField] private float absorbDuration = 0.45f;

        // 色は「デスゲームの卓」に馴染む暗さに落としてある。
        // 彩度の高い青赤（70,140,255 / 230,60,55）だと格闘ゲームの体力バーのように健全で、
        // 背景の暗い室内から浮いていた。左右の判別は色より数字に添えた「自分／相手」が担う。
        [Header("色")]
        [Tooltip("自分（右）")]
        [SerializeField] private Color selfColor = new Color32(46, 86, 150, 255);
        [Tooltip("相手（左）")]
        [SerializeField] private Color enemyColor = new Color32(150, 32, 30, 255);
        [SerializeField] private Color backColor = new Color(0.06f, 0.06f, 0.08f, 0.85f);

        [Tooltip("この秒数以下になったら数字を赤くし、1秒ごとに跳ねさせる")]
        [SerializeField] private int timerUrgentSeconds = 3;
        [Tooltip("残り時間の数字の倍率。字の絵は 9x12 ドットなので、整数にすると潰れない")]
        [SerializeField] private int timerDigitScale = 4;
        [Tooltip("残り時間の数字の置き場所。画面下端の中央からのずらし(px)。手牌の右端の上、ろうそくのすぐ左")]
        [SerializeField] private Vector2 timerNumberOffsetFromBottom = new Vector2(236f, 120f);
        [Tooltip("残り時間のろうそくの置き場所。画面右下からのずらし(px)。自分の血袋のすぐ左、卓の上")]
        [SerializeField] private Vector2 timerOffsetFromBottomRight = new Vector2(-87f, 92f);
        [Tooltip("ろうそくの炎が揺れる間隔(秒)")]
        [SerializeField] private float flameFlickerInterval = 0.14f;

        private RectTransform _selfFill, _enemyFill;
        private Image _selfFillImg, _enemyFillImg;
        /// <summary>どちらかが目標に届いたとき、杯の口を満たす血。</summary>
        private Image _cupPool;
        private Image _candleWax, _candleFlame;
        private Sprite _flame1, _flame2;
        private TimerUI _timer;
        private GameObject _timerNumber;
        private RectTransform _timerDigits;
        private Image[] _digitImages;
        private Sprite[] _digitWhite, _digitRed;
        private string _shownDigits;
        private bool _shownUrgent;
        private float _flameClock;
        private bool _flameAlt;
        /// <summary>帯そのもの。</summary>
        private RectTransform _bar;
        private RectTransform _timerField;
        private TextMeshProUGUI _timerText;
        private TextMeshProUGUI _selfText, _enemyText;
        private TextMeshProUGUI _selfStake, _enemyStake;
        private RectTransform _selfStakeField, _enemyStakeField;
        private int _selfScore, _enemyScore;
        private int _selfStakeValue, _enemyStakeValue;
        private Coroutine _selfAnim, _enemyAnim, _absorbAnim;
        private bool _built;

        /// <summary>絵1ドットが画面で何pxか（絵は幅200）。</summary>
        private float Px => barWidth / 200f;

        private static Sprite Art(string name) => Resources.Load<Sprite>("UI/ScoreGauge/" + name);

        public int SelfScore => _selfScore;
        public int EnemyScore => _enemyScore;

        /// <summary>
        /// チュートリアルの誘導先。ゲージの生成前でも既存の組み立てを通してから返すため、
        /// シーン側に専用の目印を置かずに済む。
        /// </summary>
        public RectTransform GuideTargetRect
        {
            get
            {
                EnsureBuilt();
                return _bar;
            }
        }

        private void Awake()
        {
            EnsureBuilt();
            Refresh(true);
        }

        /// <summary>
        /// 中身を作る。Awake はエディタ停止中には呼ばれないので、
        /// 公開メソッド側からも通して確実に組み上がるようにしている。
        /// </summary>
        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;
            Build();
        }

        private void Build()
        {
            var canvasGo = new GameObject("ScoreGaugeCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // 盤面の情報表示なので「場の血」と同じ段。演出の黒帯より奥に居るべきもの
            canvas.sortingOrder = KillingMahjong.Common.UISortingOrders.BetPot;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(800, 600);
            scaler.matchWidthOrHeight = 0f;

            // 帯の土台。画面上端の中央に置く
            var barGo = new GameObject("Bar", typeof(RectTransform));
            var bar = barGo.GetComponent<RectTransform>();
            bar.SetParent(canvasGo.transform, false);
            bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 1f);
            bar.pivot = new Vector2(0.5f, 1f);
            bar.sizeDelta = new Vector2(barWidth, barHeight);
            bar.anchoredPosition = new Vector2(0f, -topMargin);

            // 管2本と杯の絵。帯の黒い下地と縁取りはやめた（UIっぽさの元だった）
            var frame = barGo.AddComponent<Image>();
            frame.sprite = Art("score_gauge_frame");
            frame.raycastTarget = false;

            // 右＝自分、左＝相手。どちらも外側の口金から杯へ向かって血が溜まる
            BuildHalf(bar, true,  out _selfFill,  out _selfFillImg,  out _selfText);
            BuildHalf(bar, false, out _enemyFill, out _enemyFillImg, out _enemyText);

            // 杯は血の上に重ねる（管の中身が杯の脚の後ろへ潜る）
            BuildCup(bar);

            // 賭け金は獲得点の数字のさらに下。決着でここからゲージへ吸い込まれる
            BuildStake(bar, true,  selfColor,  out _selfStakeField,  out _selfStake);
            BuildStake(bar, false, enemyColor, out _enemyStakeField, out _enemyStake);

            // 残り時間は右下、自分の血袋の左の卓に立てたろうそく（2026-12-05 に杯の下から移した）
            BuildTimer(canvasGo.GetComponent<RectTransform>());

            _bar = bar;
        }

        /// <summary>
        /// 残り時間のろうそく。**画面右下、自分の血袋のすぐ左の卓の上**に立てる（2026-12-05）。
        /// 最初は杯の真下に置いたが、女の子の頭にかかるうえ、自分の番にしか動かない時計なので、
        /// 自分の血袋と手牌の近く（目線の近く）へ移した。緑の卓の上なので封蝋の数字が一番目立つ。
        ///
        /// 2026-09-01 からは赤い縁の四角に数字を出していたが、UIっぽいと言われ（2026-12-05）、
        /// 皿に立ったろうそくにした。手番の間は火が灯り、残り時間に合わせてろうが短くなる。
        /// 数字は横に小さく残す（ろうの長さだけでは何秒か読めないため）。
        /// 時間を数えているのは `TimerUI`。ここは `BindTimer` で受け取った値を絵にするだけ。
        /// </summary>
        private void BuildTimer(RectTransform root)
        {
            float px = Px;
            var go = new GameObject("TimerField", typeof(RectTransform));
            var field = go.GetComponent<RectTransform>();
            field.SetParent(root, false);
            field.anchorMin = field.anchorMax = new Vector2(1f, 0f);
            field.pivot = new Vector2(1f, 0f);
            // ろうそくだけ。数字は卓の真ん中に別に出す（下の BuildTimerNumber）
            float candleW = 18f * px;
            float candleX = 9f * px;   // ろうそくの中心
            field.sizeDelta = new Vector2(candleW, 30f * px);
            field.anchoredPosition = timerOffsetFromBottomRight;

            // 皿（18x8）
            var dish = MakeImage("Dish", field, Art("timer_candle_dish"));
            dish.rectTransform.anchorMin = dish.rectTransform.anchorMax = Vector2.zero;
            dish.rectTransform.pivot = new Vector2(0.5f, 0f);
            dish.rectTransform.sizeDelta = new Vector2(18f * px, 8f * px);
            dish.rectTransform.anchoredPosition = new Vector2(candleX, 0f);

            // ろう（8x16）。下から上へ縮む
            _candleWax = MakeImage("Wax", field, Art("timer_candle_wax"));
            var wrt = _candleWax.rectTransform;
            wrt.anchorMin = wrt.anchorMax = Vector2.zero;
            wrt.pivot = new Vector2(0.5f, 0f);
            wrt.sizeDelta = new Vector2(8f * px, 16f * px);
            wrt.anchoredPosition = new Vector2(candleX, 4f * px);
            _candleWax.type = Image.Type.Filled;
            _candleWax.fillMethod = Image.FillMethod.Vertical;
            _candleWax.fillOrigin = (int)Image.OriginVertical.Bottom;
            _candleWax.fillAmount = 1f;
            // 皿の上に描き直す（皿の縁がろうの根元に被らないように順番を入れ替え）
            dish.transform.SetAsLastSibling();

            // 炎（7x9、2コマで揺らす）。ろうの頭に付いて下がっていく
            _flame1 = Art("timer_candle_flame1");
            _flame2 = Art("timer_candle_flame2");
            _candleFlame = MakeImage("Flame", field, _flame1);
            var frt = _candleFlame.rectTransform;
            frt.anchorMin = frt.anchorMax = Vector2.zero;
            frt.pivot = new Vector2(0.5f, 0f);
            frt.sizeDelta = new Vector2(7f * px, 9f * px);
            _candleFlame.gameObject.SetActive(false);

            BuildTimerNumber(root);

            _timerField = field;
            UpdateCandle();
        }

        /// <summary>
        /// 残り時間の数字。**数字が読めることが一番大事**（2026-12-05 ユーザー）なので、
        /// 雀魂の見せ方を参考に、**手牌の右端の上**（ツモ牌の上あたり、ろうそくのすぐ左）に大きく出す。
        /// 最初は卓の真ん中に置いたが、雀魂は右端だと指摘された（2026-12-05、画面写真つき）。
        ///
        /// 字は **Aseprite で描いたドットの数字**（9x12、白と赤の2組）を並べて出す。
        /// TMP の字に縁や影を付けると、ドットの字では中が細ったり崩れたりして読みにくかった。
        /// `TimerUI` が書き込む先の TMP は残すが描かない（enabled=false）。その文字を見て絵の数字を並べる。
        /// 手番でない間は何も出ない。
        /// </summary>
        private void BuildTimerNumber(RectTransform root)
        {
            var go = new GameObject("TurnTimerNumber", typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(root, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(9f * timerDigitScale * 2f, 12f * timerDigitScale);
            rt.anchoredPosition = timerNumberOffsetFromBottom;
            _timerNumber = go;
            _timerDigits = rt;

            _digitWhite = new Sprite[10];
            _digitRed = new Sprite[10];
            for (int i = 0; i < 10; i++)
            {
                _digitWhite[i] = Art("timer_digit_" + i);
                _digitRed[i] = Art("timer_digit_red_" + i);
            }
            // 秒は最大2桁
            _digitImages = new Image[2];
            for (int i = 0; i < 2; i++)
            {
                var img = MakeImage("Digit" + i, rt, null);
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                img.rectTransform.sizeDelta = new Vector2(9f * timerDigitScale, 12f * timerDigitScale);
                img.gameObject.SetActive(false);
                _digitImages[i] = img;
            }

            // TimerUI が書き込む先。描かずに文字だけ受け取る
            var textGo = new GameObject("Value", typeof(RectTransform));
            textGo.transform.SetParent(rt, false);
            _timerText = textGo.AddComponent<TextMeshProUGUI>();
            _timerText.text = "";
            _timerText.raycastTarget = false;
            _timerText.enabled = false;
        }

        /// <summary>TimerUI が書いた文字を、絵の数字に並べ直す。</summary>
        private void RefreshTimerDigits(bool urgent)
        {
            if (_digitImages == null || _timerText == null) return;
            string t = _timerText.text ?? "";
            // 時間切れの「0」も赤（TimerUI が点滅させる場面）
            bool red = urgent || (t == "0");
            if (t == _shownDigits && red == _shownUrgent) return;
            _shownDigits = t;
            _shownUrgent = red;

            int n = 0;
            foreach (char c in t) if (c >= '0' && c <= '9') n++;
            n = Mathf.Min(n, _digitImages.Length);
            // 縁の1ドットぶん重ねて詰める
            float w = (9f - 1f) * timerDigitScale;
            float x0 = -w * (n - 1) * 0.5f;
            int k = 0;
            foreach (char c in t)
            {
                if (c < '0' || c > '9' || k >= n) continue;
                var img = _digitImages[k];
                img.sprite = (red ? _digitRed : _digitWhite)[c - '0'];
                img.rectTransform.anchoredPosition = new Vector2(x0 + w * k, 0f);
                img.gameObject.SetActive(true);
                k++;
            }
            for (int i = k; i < _digitImages.Length; i++) _digitImages[i].gameObject.SetActive(false);
        }

        private static Image MakeImage(string name, Transform parent, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>
        /// 残り時間を数える `TimerUI` をつなぐ。ろうの長さと炎はこれを見て毎フレーム描く。
        /// </summary>
        public void BindTimer(TimerUI timer)
        {
            EnsureBuilt();
            _timer = timer;
            UpdateCandle();
        }

        private void Update()
        {
            if (_candleWax == null) return;
            UpdateCandle();
            if (_candleFlame != null && _candleFlame.gameObject.activeSelf)
            {
                _flameClock += Time.unscaledDeltaTime;
                if (_flameClock >= flameFlickerInterval)
                {
                    _flameClock = 0f;
                    _flameAlt = !_flameAlt;
                    _candleFlame.sprite = _flameAlt ? _flame2 : _flame1;
                }
            }
        }

        /// <summary>手番の間だけ火を灯し、残りに合わせてろうを縮める。止まっている間は火の消えた長いろうそく。</summary>
        private void UpdateCandle()
        {
            if (_candleWax == null) return;
            bool running = _timer != null && _timer.IsRunning;
            // 最後まで燃え尽きると皿だけになって何の絵か分からないので、根元は少し残す
            float wax = running ? Mathf.Lerp(0.2f, 1f, _timer.Remaining01) : 1f;
            _candleWax.fillAmount = wax;
            if (_candleFlame == null) { RefreshTimerDigits(false); return; }
            if (_candleFlame.gameObject.activeSelf != running) _candleFlame.gameObject.SetActive(running);
            float px = Px;
            // 炎の芯（下2ドット）がろうの頭に刺さる位置
            _candleFlame.rectTransform.anchoredPosition = new Vector2(9f * px, (4f + 16f * wax - 3f) * px);

            // 残りわずかは赤くして、秒が変わるたびに跳ねる（読み落とさないように）
            bool urgent = false;
            float sc = 1f;
            if (running)
            {
                float remain = _timer.Remaining01 * _timer.TimeLimit;
                int sec = Mathf.CeilToInt(remain);
                urgent = sec <= timerUrgentSeconds;
                float k = urgent ? 1f - (sec - remain) : 0f;          // 秒が変わった直後が 1
                sc = 1f + 0.25f * k * k;
            }
            if (_timerDigits != null) _timerDigits.localScale = new Vector3(sc, sc, 1f);
            RefreshTimerDigits(urgent);
        }

        /// <summary>
        /// タイマーの枠ごと出し入れする。**チュートリアルでは出さない**（2026-09-12 の指示）。
        ///
        /// 数字を空にするだけでは**枠が空のまま残る**（王冠の下に赤い箱が居座る）。
        /// あそこは台本を読ませる場で秒数に追われる必要が無いので、枠ごと消す。
        /// </summary>
        public void SetTimerVisible(bool visible)
        {
            EnsureBuilt();
            if (_timerField != null) _timerField.gameObject.SetActive(visible);
            if (_timerNumber != null) _timerNumber.SetActive(visible);
        }

        /// <summary>
        /// タイマーの数字を書き込む先。`TimerUI` がここへ出す。
        /// ゲージがまだ組まれていなければ組んでから返す。
        /// </summary>
        public TextMeshProUGUI TimerText
        {
            get { EnsureBuilt(); return _timerText; }
        }

        /// <summary>
        /// 今その人が賭けている額。管の下、杯の寄りに「血のしずく＋数字」で出す（2026-12-05 に四角い枠と「自分／相手」の字をやめた。
        /// プランナーのルール「UIっぽくしない・字を最小限」）。持ち主は、しずくの色（自分＝青・相手＝赤）と左右で分かる。
        /// 決着したら数字だけがゲージへ吸い込まれるので、数字は field の中央（anchoredPosition 0）に置いておく。
        /// </summary>
        private void BuildStake(RectTransform bar, bool isRight, Color tint,
                                out RectTransform field, out TextMeshProUGUI label)
        {
            float px = Px;
            var go = new GameObject(isRight ? "SelfStakeField" : "EnemyStakeField", typeof(RectTransform));
            field = go.GetComponent<RectTransform>();
            field.SetParent(bar, false);
            field.anchorMin = field.anchorMax = new Vector2(0.5f, 0f);
            field.pivot = new Vector2(isRight ? 0f : 1f, 1f);
            field.sizeDelta = new Vector2(stakeFieldWidth, stakeFieldHeight);
            field.anchoredPosition = new Vector2(isRight ? stakeInset : -stakeInset, 2f * px - stakeGap);

            // しずく（杯の側に置き、数字はその外側）
            var dropGo = new GameObject("Drop", typeof(RectTransform), typeof(Image));
            var drt = (RectTransform)dropGo.transform;
            drt.SetParent(field, false);
            drt.anchorMin = drt.anchorMax = new Vector2(isRight ? 0f : 1f, 0.5f);
            drt.pivot = new Vector2(isRight ? 0f : 1f, 0.5f);
            drt.sizeDelta = new Vector2(9f, 12f) * px;
            drt.anchoredPosition = Vector2.zero;
            var drop = dropGo.GetComponent<Image>();
            drop.sprite = Art(isRight ? "score_drop_self" : "score_drop_enemy");
            drop.raycastTarget = false;

            var textGo = new GameObject("Value", typeof(RectTransform));
            var trt = textGo.GetComponent<RectTransform>();
            trt.SetParent(field, false);
            trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0.5f);
            trt.pivot = new Vector2(0.5f, 0.5f);
            trt.sizeDelta = new Vector2(stakeFieldWidth - 9f * px, stakeFieldHeight);
            trt.anchoredPosition = Vector2.zero;

            label = textGo.AddComponent<TextMeshProUGUI>();
            label.text = "0";
            label.color = Color.white;
            label.alignment = isRight ? TextAlignmentOptions.Right : TextAlignmentOptions.Left;
            label.margin = isRight ? new Vector4(9f * px, 0f, 0f, 0f) : new Vector4(0f, 0f, 9f * px, 0f);
            label.raycastTarget = false;
            label.enableAutoSizing = false;
            label.fontSize = 18f;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.fontMaterial.EnableKeyword("OUTLINE_ON");
            label.outlineColor = Color.black;
            label.outlineWidth = 0.25f;
        }

        /// <summary>
        /// 片側の管の中身（血）と、管の下の獲得点の数字。
        /// 血は外側の口金から杯へ向かって溜まる（Image の Filled で長さを変える）。
        /// </summary>
        private void BuildHalf(RectTransform bar, bool isRight,
                               out RectTransform fill, out Image fillImg, out TextMeshProUGUI label)
        {
            float px = Px;
            // 管の中は、絵の x=9..94（相手）／105..190（自分）、y=8..15
            var fillGo = new GameObject(isRight ? "SelfBlood" : "EnemyBlood", typeof(RectTransform));
            fill = fillGo.GetComponent<RectTransform>();
            fill.SetParent(bar, false);
            fill.anchorMin = fill.anchorMax = new Vector2(0f, 1f);
            fill.pivot = new Vector2(0f, 1f);
            fill.sizeDelta = new Vector2(86f * px, 8f * px);
            fill.anchoredPosition = new Vector2((isRight ? 105f : 9f) * px, -8f * px);

            fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = Art(isRight ? "score_fill_self" : "score_fill_enemy");
            fillImg.raycastTarget = false;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = isRight ? (int)Image.OriginHorizontal.Right : (int)Image.OriginHorizontal.Left;
            fillImg.fillAmount = 0f;

            // 数字は管の下、外側の口金寄せ。持ち主の字（自分／相手）は出さず、色と左右で分ける
            var textGo = new GameObject(isRight ? "SelfValue" : "EnemyValue", typeof(RectTransform));
            var trt = textGo.GetComponent<RectTransform>();
            trt.SetParent(bar, false);
            trt.anchorMin = trt.anchorMax = new Vector2(isRight ? 1f : 0f, 0f);
            trt.pivot = new Vector2(isRight ? 1f : 0f, 1f);
            trt.sizeDelta = new Vector2(120f, scoreLabelHeight);
            trt.anchoredPosition = new Vector2((isRight ? -3f : 3f) * px, 2f * px);

            label = textGo.AddComponent<TextMeshProUGUI>();
            label.text = "0";
            label.color = isRight ? new Color32(150, 196, 255, 255) : new Color32(255, 118, 112, 255);
            label.alignment = isRight ? TextAlignmentOptions.Right : TextAlignmentOptions.Left;
            label.raycastTarget = false;
            label.enableAutoSizing = false;
            label.fontSize = 22f;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.fontMaterial.EnableKeyword("OUTLINE_ON");
            label.outlineColor = Color.black;
            label.outlineWidth = 0.28f;
        }

        /// <summary>
        /// 真ん中の金の杯。ここが勝利ライン（目標値）。2026-12-05 に王冠から差し替えた。
        /// 血の上に重ねて描く。どちらかが届いたら、その色の血で杯の口が満ちる。
        /// </summary>
        private void BuildCup(RectTransform bar)
        {
            float px = Px;
            var cup = MakeImage("Cup", bar, Art("score_gauge_cup"));
            var rt = cup.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(24f * px, 24f * px);
            rt.anchoredPosition = new Vector2(88f * px, 0f);

            // 杯の口（絵の x=93..106、y=2..3）
            _cupPool = MakeImage("CupBlood", rt, Art("score_cup_self"));
            var prt = _cupPool.rectTransform;
            prt.anchorMin = prt.anchorMax = new Vector2(0f, 1f);
            prt.pivot = new Vector2(0f, 1f);
            prt.sizeDelta = new Vector2(14f * px, 2f * px);
            prt.anchoredPosition = new Vector2(5f * px, -2f * px);
            _cupPool.gameObject.SetActive(false);
        }

        /// <summary>局の決着で得た額を積む。</summary>
        public void AddScore(bool isSelf, int gain)
        {
            EnsureBuilt();
            if (gain <= 0) return;
            if (isSelf) _selfScore += gain;
            else _enemyScore += gain;
            Refresh(false);
        }

        /// <summary>
        /// 累計獲得をサーバーの値で置き直す。
        ///
        /// **勝利条件（30000到達）を判定しているのはサーバー**なので、
        /// ゲージが指す数字もサーバーの `cumulative_earned_points` に合わせる。
        /// クライアントが `winner_gain` を足し込むと、取りこぼしや二重加算で
        /// 静かにズレ、「ゲージは届いていないのに対局が終わる」ことが起きる。
        ///
        /// 強襲を撃った局は `winner_gain` が 0 なので、上がってもここは増えない。
        /// それがサーバーの扱いどおり（撃つほど30000勝利から遠ざかる）。
        /// </summary>
        public void SetScoresFromServer(int selfTotal, int enemyTotal)
        {
            EnsureBuilt();
            if (selfTotal < 0 || enemyTotal < 0) return;
            if (_selfScore == selfTotal && _enemyScore == enemyTotal) return;

            _selfScore = selfTotal;
            _enemyScore = enemyTotal;
            Refresh(false);
        }

        /// <summary>対局のやり直しなどで積み上げを捨てる。賭け金の表示も戻す。</summary>
        public void ResetScores()
        {
            EnsureBuilt();
            if (_absorbAnim != null) { StopCoroutine(_absorbAnim); _absorbAnim = null; }
            RestoreStakeLabels();
            _selfScore = 0;
            _enemyScore = 0;
            _selfStakeValue = 0;
            _enemyStakeValue = 0;
            RefreshStakes();
            Refresh(true);
        }

        /// <summary>吸収演出の最中か。</summary>
        public bool IsAbsorbing => _absorbAnim != null;

        /// <summary>今この局で賭けている額を設定し直す。</summary>
        public void SetStakes(int player, int enemy)
        {
            EnsureBuilt();
            // 吸収中に 0 を書き込まれると、飛んでいる途中の数字が消えてしまう。
            // 演出の終わりに自分で 0 にするので、その間は外からの書き込みを無視する。
            if (IsAbsorbing) return;
            _selfStakeValue = Mathf.Max(0, player);
            _enemyStakeValue = Mathf.Max(0, enemy);
            RefreshStakes();
        }

        /// <summary>
        /// 賭け金が確定したときに呼ぶ。既に積まれている分へ積み増す。
        /// 流局では決着しないので次の局へ持ち越され、そこでも同額が賭けられる。
        /// </summary>
        public void AddStakes(int player, int enemy)
        {
            SetStakes(_selfStakeValue + player, _enemyStakeValue + enemy);
        }

        private void RefreshStakes()
        {
            // 賭けていないとき（0）は、しずくごと隠す（字を最小限に。2026-12-05）
            if (_selfStake != null) _selfStake.text = _selfStakeValue.ToString();
            if (_enemyStake != null) _enemyStake.text = _enemyStakeValue.ToString();
            if (_selfStakeField != null) _selfStakeField.gameObject.SetActive(_selfStakeValue > 0);
            if (_enemyStakeField != null) _enemyStakeField.gameObject.SetActive(_enemyStakeValue > 0);
        }

        /// <summary>
        /// 決着したときに呼ぶ。場に出ている賭け金が勝者のゲージへ吸い込まれ、
        /// 吸い終わってからゲージが伸びる。
        /// gain は liquidation の winner_gain（勝者が実際に受け取る額）。
        ///
        /// **ここで足す値は演出用の一時的なもので、正ではない。**
        /// 累計の正は `SetScoresFromServer`（`status` の `cumulative_earned_points`）。
        /// あちらは「足す」ではなく「置き直す」ので、こちらが先に足していても
        /// 二重加算にはならず、次の同期で必ずサーバーの値へ揃う。
        /// **強襲を撃った局は winner_gain が 0 なので、ここも 0 のまま増えない。**
        /// </summary>
        public void AbsorbStakesIntoGauge(bool winnerIsSelf, int gain)
        {
            EnsureBuilt();

            bool nothingToAbsorb = _selfStakeValue <= 0 && _enemyStakeValue <= 0;
            if (nothingToAbsorb || !Application.isPlaying || !isActiveAndEnabled)
            {
                _selfStakeValue = 0;
                _enemyStakeValue = 0;
                RefreshStakes();
                AddScore(winnerIsSelf, gain);
                return;
            }

            if (_absorbAnim != null) StopCoroutine(_absorbAnim);
            _absorbAnim = StartCoroutine(AbsorbRoutine(winnerIsSelf, gain));
        }

        private IEnumerator AbsorbRoutine(bool winnerIsSelf, int gain)
        {
            // 吸い込み先は勝者側の管の真ん中。TransformPoint(0) だとピボット＝外端に
            // 飛んでしまうので、rect の中心を使って管の内側へ入れる
            var winnerHalf = winnerIsSelf ? _selfFill : _enemyFill;
            Vector3 targetWorld = winnerHalf.TransformPoint(winnerHalf.rect.center);

            // **枠は動かさない。** 中の数字だけが枠から飛び出してゲージへ吸い込まれる
            var labels = new[] { _selfStake, _enemyStake };
            var deltas = new Vector2[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                var lbl = labels[i];
                if (lbl == null || !lbl.gameObject.activeInHierarchy) continue;
                var rt = lbl.rectTransform;
                // 狙う点を数字の親（枠）の座標系へ移し、いま居る場所との差を出す
                Vector3 local = rt.parent.InverseTransformPoint(targetWorld);
                deltas[i] = new Vector2(local.x, local.y) - (Vector2)rt.localPosition;
            }

            float t = 0f;
            while (t < absorbDuration)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(PresentationTiming.Sample(t) / absorbDuration);
                float e = p * p; // 吸い寄せられるので終わりにかけて加速させる
                for (int i = 0; i < labels.Length; i++)
                {
                    var lbl = labels[i];
                    if (lbl == null || !lbl.gameObject.activeInHierarchy) continue;
                    var rt = lbl.rectTransform;
                    rt.anchoredPosition = Vector2.Lerp(Vector2.zero, deltas[i], e);
                    float s = Mathf.Lerp(1f, 0.4f, e);
                    rt.localScale = new Vector3(s, s, 1f);
                    lbl.alpha = 1f - e;
                }
                yield return null;
            }

            _selfStakeValue = 0;
            _enemyStakeValue = 0;
            RefreshStakes();
            RestoreStakeLabels();

            AddScore(winnerIsSelf, gain);
            _absorbAnim = null;
        }

        /// <summary>吸い込みで飛ばした数字を枠の中央へ戻す。枠自体は動かしていない。</summary>
        private void RestoreStakeLabels()
        {
            RestoreOne(_selfStake);
            RestoreOne(_enemyStake);
        }

        private static void RestoreOne(TextMeshProUGUI label)
        {
            if (label == null) return;
            label.rectTransform.anchoredPosition = Vector2.zero;
            label.rectTransform.localScale = Vector3.one;
            label.alpha = 1f;
        }

        private void Refresh(bool immediate)
        {
            SetGauge(ref _selfAnim, _selfFillImg, _selfText, _selfScore, immediate);
            SetGauge(ref _enemyAnim, _enemyFillImg, _enemyText, _enemyScore, immediate);
            RefreshCup();
        }

        /// <summary>届いた側の色で杯の口を満たす。両方届いていれば自分の色。</summary>
        private void RefreshCup()
        {
            if (_cupPool == null || targetScore <= 0) return;
            bool self = _selfScore >= targetScore, enemy = _enemyScore >= targetScore;
            _cupPool.gameObject.SetActive(self || enemy);
            if (self || enemy) _cupPool.sprite = Art(self ? "score_cup_self" : "score_cup_enemy");
        }

        private void SetGauge(ref Coroutine anim, Image fill, TextMeshProUGUI label, int score, bool immediate)
        {
            if (fill == null) return;
            if (label != null)
            {
                label.text = score.ToString("N0");
                DrawScoreDigits(label, label == _selfText);
            }

            float target = targetScore > 0 ? Mathf.Clamp01(score / (float)targetScore) : 0f;

            // 再生中でなければコルーチンが回らないので、その場で反映する
            if (immediate || !Application.isPlaying || !isActiveAndEnabled)
            {
                fill.fillAmount = target;
                return;
            }
            if (anim != null) StopCoroutine(anim);
            anim = StartCoroutine(GrowRoutine(fill, target));
        }

        /// <summary>獲得点の数字の倍率（字の絵は 9x12 ドット）。</summary>
        private const int ScoreDigitScale = 2;
        private readonly System.Collections.Generic.List<Image> _selfDigitImgs = new System.Collections.Generic.List<Image>();
        private readonly System.Collections.Generic.List<Image> _enemyDigitImgs = new System.Collections.Generic.List<Image>();

        /// <summary>
        /// 獲得点の数字を、Aseprite で描いたドットの数字で並べる（2026-12-05。フォントに縁を付けると細って灰色に見えた）。
        /// 自分は青（score_digit_self_）、相手は赤（timer_digit_red_）。字は label の中に、外側の端へ寄せて並べる。
        /// label（TextMeshPro）は値の置き場として残し、描画は切る。
        /// </summary>
        private void DrawScoreDigits(TextMeshProUGUI label, bool isRight)
        {
            label.enabled = false;
            var imgs = isRight ? _selfDigitImgs : _enemyDigitImgs;
            string t = label.text ?? "";
            float s = ScoreDigitScale;
            // 字ごとの幅（縁の1ドットぶん重ねて詰める）
            float Width(char c) => (c == ',' ? 4f - 1f : 9f - 1f) * s;
            float total = 0f;
            foreach (char c in t) total += Width(c);
            float x = isRight ? -total : 0f; // 右側は右端に、左側は左端にそろえる
            int k = 0;
            foreach (char c in t)
            {
                Sprite sprite = null;
                if (c >= '0' && c <= '9') sprite = Art((isRight ? "score_digit_self_" : "timer_digit_red_") + c);
                else if (c == ',') sprite = Art(isRight ? "score_comma_self" : "score_comma_enemy");
                if (sprite == null) continue;
                if (k >= imgs.Count)
                {
                    var go = new GameObject("Digit", typeof(RectTransform), typeof(Image));
                    var rt0 = (RectTransform)go.transform;
                    rt0.SetParent(label.rectTransform, false);
                    rt0.anchorMin = rt0.anchorMax = new Vector2(isRight ? 1f : 0f, 1f);
                    rt0.pivot = new Vector2(0f, 1f);
                    var im = go.GetComponent<Image>();
                    im.raycastTarget = false;
                    imgs.Add(im);
                }
                var img = imgs[k++];
                img.sprite = sprite;
                img.rectTransform.sizeDelta = new Vector2(sprite.rect.width, sprite.rect.height) * s;
                img.rectTransform.anchoredPosition = new Vector2(x, 0f);
                img.gameObject.SetActive(true);
                x += Width(c);
            }
            for (int i = k; i < imgs.Count; i++) imgs[i].gameObject.SetActive(false);
        }

        private IEnumerator GrowRoutine(Image fill, float target)
        {
            float from = fill.fillAmount;
            float t = 0f;
            const float dur = 0.6f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(PresentationTiming.Sample(t) / dur);
                p = 1f - Mathf.Pow(1f - p, 3f); // 勢いよく溜まって着地で緩める
                fill.fillAmount = Mathf.Lerp(from, target, p);
                yield return null;
            }
            fill.fillAmount = target;
        }

        public void SetVisible(bool v)
        {
            EnsureBuilt();
            for (int i = 0; i < transform.childCount; i++)
                transform.GetChild(i).gameObject.SetActive(v);
        }
    }
}

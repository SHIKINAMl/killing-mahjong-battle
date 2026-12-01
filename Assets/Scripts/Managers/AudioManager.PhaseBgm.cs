using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using KillingMahjong.EngineData;

namespace KillingMahjong.Managers
{
    /// <summary>
    /// フェイズごとのBGM差し替え（2026-09-11）。
    ///
    /// **ドラム層（AudioManager.Drums.cs）の役割をこちらが引き継ぐ。**
    /// あちらは「曲が2本しか無いのでドラムだけ差し替える」ための仕組みだった。
    /// いまは曲がフェイズぶん揃っているので、曲そのものを差し替える。
    /// ドラムは各曲に最初から入っているため、`drumSource` を同時に鳴らすと打楽器が二重になる。
    /// `UsePhaseBgm` が true のあいだ `SetPhaseDrum` は何もしない（Drums.cs 側で見ている）。
    ///
    /// **差し替えても曲は頭から鳴り直さない。**
    /// `Resources/Bgm/` の曲はすべて 135.10 BPM・8小節・14.212 秒でそろえて作ってあり、
    /// 根音の進行も同じ系列にしてある。だから差し替えるとき再生位置（timeSamples）を
    /// そのまま引き継げば、**小節の途中から次の曲の同じ位置へ移る**。
    /// 聞こえ方は「曲が変わった」ではなく「場の温度が変わった」になる。
    /// 曲を足すときも、この 3 つ（テンポ・長さ・調）を必ずそろえること。
    /// </summary>
    public partial class AudioManager
    {
        /// <summary>フェイズBGMを使うか。false にすると従来のドラム層方式に戻る。</summary>
        [Header("Phase BGM")]
        [Tooltip("フェイズごとに曲を差し替える。切るとドラム層方式（旧）に戻る")]
        public bool UsePhaseBgm = true;

        /// <summary>
        /// フェイズごとの曲名。`Resources/Bgm/` から読む。
        /// **空文字は「場のBGM（濃度で選ぶ）を使う」という意味**で、鳴らさないという意味ではない。
        /// </summary>
        private static readonly Dictionary<RoundStatus, string> PhaseBgmNames = new Dictionary<RoundStatus, string>
        {
            { RoundStatus.None,          "bgm_field_1" },
            { RoundStatus.Dealing,       "bgm_prepare" },
            { RoundStatus.HandSelection, "bgm_prepare" },
            { RoundStatus.Betting,       "bgm_betting" },
            // 先行・後攻が決まる一瞬。根音が一切動かない曲を当てて、止まった感じを出す
            { RoundStatus.TurnDecision,  "bgm_tension" },
            { RoundStatus.Discard,       "" },
            { RoundStatus.Liquidation,   "bgm_ron" },
            { RoundStatus.Agari,         "bgm_ron" },
            { RoundStatus.Ron,           "bgm_ron" },
            { RoundStatus.Draw,          "bgm_draw" },
            { RoundStatus.Result,        "bgm_result" },
        };

        /// <summary>
        /// 打牌フェイズの濃さ。1=序盤の余裕 … 4=崖っぷち。
        /// 4本とも根音の並びが同じなので、途中で上げ下げしても和音は跳ねない。
        /// </summary>
        private int bgmIntensity = 2;

        private const int MinIntensity = 1;
        private const int MaxIntensity = 4;

        /// <summary>
        /// 曲ごとのテンポと拍子（2026-09-11）。
        ///
        /// **かつては全曲 135.10 BPM の決め打ちだった。** 曲がどれも同じに聞こえるという
        /// 指摘を受けてテンポ・調・旋法・音色・リズムを曲ごとに変えたので、
        /// 拍の位置は曲ごとに引かないと合わない。
        /// 曲を差し替えたら、ここも必ず更新すること。
        /// </summary>
        private struct Tempo
        {
            public float Bpm;
            public int BeatsPerBar;
            public Tempo(float bpm, int beats) { Bpm = bpm; BeatsPerBar = beats; }
        }

        private static readonly Dictionary<string, Tempo> Tempos = new Dictionary<string, Tempo>
        {
            { "bgm_title",        new Tempo(76f,  4) },
            // 部屋の待機画面・メインメニューの曲（2026-11-30 にゆったり・静か版へ更新）。
            // 四分音符=92 BPM・6/8拍子（大きな拍は付点四分=61.333 BPM の2拍子）・30小節・約58.70秒・サンプル0始まり。
            { "bgm_room",         new Tempo(92f * 2f / 3f, 2) },
            { "bgm_match_wait",        new Tempo(92f * 2f / 3f, 2) },
            // 対戦相手待ち画面の曲（2026-12-01 更新：REAPERで開いていた 2,3,5,6 トラック構成をそのままMP3書き出し）。
            // 四分音符=108 BPM・6/8拍子（付点四分=72 BPM の2拍子）・30小節・50.000秒。
            { "bgm_match_wait_reaper", new Tempo(108f * 2f / 3f, 2) },
            { "bgm_tutorial",     new Tempo(104f, 4) },
            { "bgm_prepare",      new Tempo(92f,  4) },
            { "bgm_draw",         new Tempo(72f,  4) },
            { "bgm_lose",         new Tempo(60f,  4) },
            { "bgm_field_1",      new Tempo(118f, 4) },
            { "bgm_field_2",      new Tempo(118f, 4) },
            { "bgm_field_3",      new Tempo(118f, 4) },
            { "bgm_field_4",      new Tempo(118f, 4) },
            { "bgm_betting",      new Tempo(128f, 4) },
            { "bgm_tension",      new Tempo(144f, 4) },
            // **compose.py で作り直した（2026-09-16）。** 実測ではなく設計値で
            // 135.00 ちょうど・1拍目がサンプル0。以前は実測の 132 だった。
            { "bgm_discard",      new Tempo(135f, 4) },
            { "bgm_discard_hot",  new Tempo(160f, 4) },
            { "bgm_ron",          new Tempo(88f,  4) },
            { "bgm_result",       new Tempo(96f,  3) },   // ワルツ
            { "bgm_win",          new Tempo(132f, 4) },

            // **チュートリアルの曲。** ここに載っていないと拍の時計が動かず、
            // 揺れ（`FloatingAnimator`）も音に合わせられない。
            // `tut_lesson` は 2026-10-16 に作り直した（ピアノ・ドラムは SoundFont、
            // ベースは `km-docs/tools/compose.py` の合成音。音の位置は全部拍ちょうど）。
            // **135.00 ちょうど・1拍目がサンプル0・24小節**。実測ではなく設計値。
            { "tut_lesson",       new Tempo(135f, 4) },
            // チュートリアルの対局のあいだに流す曲（2026-10-23 ユーザー採用、弦を控えめにした v2）。
            // **144 BPM・4拍子・24小節・40 秒**。設計値。`tut_lesson` とはテンポが違うので重ねない
            { "tut_lesson_battle", new Tempo(144f, 4) },

            // プランナー採用の2曲（2026-09-26）。**AudioManager.PairBgm.cs がここから拍を引く。**
            // 2本は同じ素材から書き出した同尺・同テンポ・同調で、それが重ねられる条件。
            // 実測 136.000 BPM / 4拍子 / 80小節ちょうど / 141.1765 秒。
            { "bgm_phase_normal", new Tempo(136f, 4) },
            { "bgm_phase_turn",   new Tempo(136f, 4) },

            // 層のステム。**ここに無いと拍が引けず、音ハメが効かない。**
            // 4本とも同じ編曲を分けたものなので当然おなじテンポ。
            { "field_base",       new Tempo(118f, 4) },
            { "field_melody",     new Tempo(118f, 4) },
            { "field_drums",      new Tempo(118f, 4) },
            { "field_sparkle",    new Tempo(118f, 4) },

            // **第3案（2026-10-08）。** 既存の曲とは別の `p3_` 名で引く。全曲4拍子。
            // 値は受け取った音源一式の一覧表（manifest）のもの。
            // 濃度1〜4 と betting / draw / win などは同テンポ・同尺で、
            // それが「再生位置を保ったまま入れ替えられる」条件（AudioManager.Proposal3.cs）。
            { "p3_bgm_field_1",      new Tempo(124f, 4) },
            { "p3_bgm_field_2",      new Tempo(124f, 4) },
            { "p3_bgm_field_3",      new Tempo(124f, 4) },
            { "p3_bgm_field_4",      new Tempo(124f, 4) },
            { "p3_bgm_phase_normal", new Tempo(124f, 4) },
            { "p3_bgm_phase_turn",   new Tempo(124f, 4) },
            { "p3_bgm_betting",      new Tempo(124f, 4) },
            { "p3_bgm_discard",      new Tempo(124f, 4) },
            { "p3_bgm_ron",          new Tempo(124f, 4) },
            { "p3_bgm_draw",         new Tempo(124f, 4) },
            { "p3_bgm_win",          new Tempo(124f, 4) },
            { "p3_bgm_prepare",      new Tempo(105f, 4) },
            { "p3_bgm_result",       new Tempo(105f, 4) },
            { "p3_bgm_tension",      new Tempo(132f, 4) },
            { "p3_bgm_discard_hot",  new Tempo(132f, 4) },
            { "p3_bgm_lose",         new Tempo(92f,  4) },

            // **第4案（2026-10-08）。** `p4_` 名で引く。**全曲 136BPM・4拍子・64小節・同じ長さ。**
            // だから第4案の中では、どの曲へ移るときも再生位置を保てる（AudioManager.Proposal4.cs）。
            // 流局は土台とモチーフの2本に分けて鳴らすので、その2本も載せる。
            { "p4_bgm_field_1",      new Tempo(136f, 4) },
            { "p4_bgm_field_2",      new Tempo(136f, 4) },
            { "p4_bgm_field_3",      new Tempo(136f, 4) },
            { "p4_bgm_field_4",      new Tempo(136f, 4) },
            { "p4_bgm_phase_normal", new Tempo(136f, 4) },
            { "p4_bgm_phase_turn",   new Tempo(136f, 4) },
            { "p4_bgm_prepare",      new Tempo(136f, 4) },
            { "p4_bgm_betting",      new Tempo(136f, 4) },
            { "p4_bgm_tension",      new Tempo(136f, 4) },
            { "p4_bgm_discard",      new Tempo(136f, 4) },
            { "p4_bgm_discard_hot",  new Tempo(136f, 4) },
            { "p4_bgm_ron",          new Tempo(136f, 4) },
            { "p4_bgm_draw",         new Tempo(136f, 4) },
            { "p4_bgm_draw_base",    new Tempo(136f, 4) },
            { "p4_bgm_draw_motif",   new Tempo(136f, 4) },
            { "p4_bgm_result",       new Tempo(136f, 4) },
            { "p4_bgm_win",          new Tempo(136f, 4) },
            { "p4_bgm_lose",         new Tempo(136f, 4) },

            // **夜卓の灯火（2026-10-09）。** `rt_` 名で引く。**全曲 136BPM・4拍子・82小節・同じ長さ。**
            // 第4案（64小節）とは長さが違う。位置を保つのは濃度1〜4どうしだけ（AudioManager.Proposal4.cs）。
            { "rt_bgm_field_1",      new Tempo(136f, 4) },
            { "rt_bgm_field_2",      new Tempo(136f, 4) },
            { "rt_bgm_field_3",      new Tempo(136f, 4) },
            { "rt_bgm_field_4",      new Tempo(136f, 4) },
            { "rt_bgm_phase_normal", new Tempo(136f, 4) },
            { "rt_bgm_phase_turn",   new Tempo(136f, 4) },
            { "rt_bgm_prepare",      new Tempo(136f, 4) },
            { "rt_bgm_betting",      new Tempo(136f, 4) },
            { "rt_bgm_tension",      new Tempo(136f, 4) },
            { "rt_bgm_discard",      new Tempo(136f, 4) },
            { "rt_bgm_discard_hot",  new Tempo(136f, 4) },
            { "rt_bgm_ron",          new Tempo(136f, 4) },
            { "rt_bgm_draw",         new Tempo(136f, 4) },
            { "rt_bgm_draw_base",    new Tempo(136f, 4) },
            { "rt_bgm_draw_motif",   new Tempo(136f, 4) },
            { "rt_bgm_result",       new Tempo(136f, 4) },
            { "rt_bgm_win",          new Tempo(136f, 4) },
            { "rt_bgm_lose",         new Tempo(136f, 4) },
            // 対局濃度1〜4と同じ時間軸の、ドラム・ベースだけの版（2026-10-11 の場面別リメイクで届いた）。
            // 掛け金の演出から打牌へつなぐための物。**まだ鳴らす所は作っていない**（音源だけ入れてある）
            { "rt_bgm_field_1_drums_bass_sync", new Tempo(136f, 4) },
            { "rt_bgm_field_2_drums_bass_sync", new Tempo(136f, 4) },
            { "rt_bgm_field_3_drums_bass_sync", new Tempo(136f, 4) },
            { "rt_bgm_field_4_drums_bass_sync", new Tempo(136f, 4) },
        };

        /// <summary>拍の情報が無い曲のときの既定。すぐ切り替える方に倒す。</summary>
        private static readonly Tempo UnknownTempo = new Tempo(0f, 4);

        /// <summary>差し替えの前後で音量を落とす時間。クリックノイズを避けるためだけの短さ。</summary>
        private const float SwapDipSeconds = 0.05f;

        private readonly Dictionary<string, AudioClip> phaseBgmClips = new Dictionary<string, AudioClip>();
        private string currentPhaseBgmName;
        private RoundStatus currentBgmPhase = RoundStatus.None;
        private Coroutine bgmSwapCoroutine;

        /// <summary>差し替えの音量ディップ中か。ApplyVolumes に上書きさせないために見せている。</summary>
        public bool IsSwappingPhaseBgm { get { return bgmSwapCoroutine != null; } }

        private AudioClip GetPhaseBgmClip(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            AudioClip cached;
            if (phaseBgmClips.TryGetValue(name, out cached)) return cached;

            var clip = Resources.Load<AudioClip>("Bgm/" + name);
            phaseBgmClips[name] = clip;
            if (clip == null) Debug.LogWarning("[AudioManager] BGMが見つかりません: Resources/Bgm/" + name);
            return clip;
        }

        /// <summary>
        /// 対局のあいだ通して流す1曲の名前（「賭けの合図 I / II」を選んでいるとき）。そうでなければ null。
        /// 設定から <see cref="ApplyMatchBgmSet"/> が入れる。層も2曲方式も使わず、1本の音源で鳴らす。
        /// **この曲の拍は拍の表（Tempos）に入れていない。** 測った値はある（AudioManager.Drums.cs の
        /// BeatGrids。135.10 / 134.25 BPM）が、1拍目が曲の頭から 0.283 / 0.152 秒ずれていて、
        /// 「1拍目はサンプル0」を前提にした拍の計算（TryGetBeatPosition）に乗らない。
        /// 選んでいるあいだ、曲の拍に合わせる動きは拍を取れないときの動きになる。
        /// </summary>
        private string _fixedMatchBgm;

        /// <summary>いまのフェイズと濃度から、鳴らすべき曲名を決める。</summary>
        private string ResolveBgmName(RoundStatus status)
        {
            string name;
            if (!PhaseBgmNames.TryGetValue(status, out name)) name = "";
            if (!string.IsNullOrEmpty(name)) return name;

            // 空文字は「場のBGM」。濃度で 4 段から選ぶ
            int tier = Mathf.Clamp(bgmIntensity, MinIntensity, MaxIntensity);
            return "bgm_field_" + tier;
        }

        /// <summary>
        /// フェイズに合わせてBGMを差し替える。**次の小節頭まで待つ。**
        /// 拍の途中で入れ替えるとリズムの位置がずれて気持ち悪くなる。
        /// </summary>
        public void SetPhaseBgm(RoundStatus status)
        {
            if (!CanPlay) return;
            if (!UsePhaseBgm) return;

            if (status != RoundStatus.Result) _resultBgmOverride = null;
            currentBgmPhase = status;
            ApplyPhaseBgm();
        }

        /// <summary>
        /// 打牌フェイズの濃さを変える。局が進むほど、体力が減るほど上げる想定。
        /// **フェイズをまたがなくても効く**ので、対局中に呼んでよい。
        /// </summary>
        public void SetBgmIntensity(int tier)
        {
            int clamped = Mathf.Clamp(tier, MinIntensity, MaxIntensity);
            if (clamped == bgmIntensity) return;

            bgmIntensity = clamped;

            // 層で鳴らしているときは**曲を差し替えない。** 層の音量だけを動かす。
            // 差し替えは、どれだけ丁寧に繋いでも「曲が変わった」と気づかれる。
            if (AreLayersRunning) { ApplyLayerMix(clamped, instant: false); return; }

            if (UsePhaseBgm) ApplyPhaseBgm();
        }

        public int BgmIntensity { get { return bgmIntensity; } }

        /// <summary>
        /// いまのフェイズと濃度を読み直して曲を当てる。
        /// **引数を取らないのは Drums.cs と同じ理由**で、保留から遅れて流れてきたときに
        /// 古い行き先へ切り替わらないようにするため。
        /// </summary>
        private void ApplyPhaseBgm()
        {
            // **第3案が絡むあいだは、監督（AudioManager.Proposal3.cs）に任せる（2026-10-08）。**
            // 第3案を選んでいるときだけでなく、第3案から既存案へ戻る途中もここで止める。
            // 下へ流すと、第3案が鳴っている上に既存案が重なって二重に鳴る。
            if (Proposal3Owns)
            {
                NotifyProposal3();
                return;
            }
            ApplyLegacyPhaseBgm();
        }

        /// <summary>
        /// 既存案（2曲方式・層・1本もの）でいまのフェイズの曲を当てる。
        /// 第3案の監督が既存案へ戻すときにも、ここを直接呼ぶ。
        /// </summary>
        private void ApplyLegacyPhaseBgm()
        {
            // **採用した2曲が担当するフェイズは、こちらより先に2曲方式へ渡す（2026-09-26）。**
            // 2曲は最初から同時に鳴っていて、フェイズが変わっても止めない。
            // 曲を差し替えるこの下の処理へ落とすと、せっかく重ねた2本が止まってしまう。
            if (UsePairBgm && PairHandles(currentBgmPhase))
            {
                bool hot = PairIsTurnPhase[currentBgmPhase];
                if (!IsPairBgmRunning) StartPairBgm(hot);
                else ApplyPairMix(hot, instant: false);
                return;
            }
            // 2曲の担当外のフェイズ（流局・結果など）へ出たら畳む
            if (IsPairBgmRunning) StopPairBgm();

            // 「賭けの合図」を選んでいるあいだは、どのフェイズでもその1曲（_fixedMatchBgm）
            string want = _fixedMatchBgm ?? ResolveBgmName(currentBgmPhase);

            // **場のBGMは層で鳴らす。** 濃さが変わっても曲は変わらないので、
            // ここでは「場に入ったか / 場から出たか」だけを見る。
            if (UseBgmLayers)
            {
                bool isField = want != null && want.StartsWith("bgm_field_");
                if (isField)
                {
                    if (!AreLayersRunning) StartLayeredBgm(bgmIntensity);
                    else ApplyLayerMix(bgmIntensity, instant: false);
                    return;
                }
                if (AreLayersRunning) StopLayeredBgm();   // 場を離れたら層を畳む
            }

            if (want == currentPhaseBgmName) return;

            var clip = GetPhaseBgmClip(want);
            if (clip == null) return;   // 見つからないときは今の曲を鳴らし続ける

            currentPhaseBgmName = want;

            if (bgmSwapCoroutine != null) StopCoroutine(bgmSwapCoroutine);
            bgmSwapCoroutine = StartCoroutine(SwapBgmAtNextBar(clip));
        }

        private IEnumerator SwapBgmAtNextBar(AudioClip clip)
        {
            if (bgmSource == null) yield break;

            // まだ何も鳴っていないなら待たずに始める
            if (bgmSource.clip == null || !bgmSource.isPlaying)
            {
                bgmSource.clip = clip;
                bgmSource.loop = true;
                bgmSource.timeSamples = 0;
                bgmSource.Play();
                bgmSwapCoroutine = null;
                yield break;
            }

            float wait = SecondsToNextPhaseBgmBar();
            if (wait > SwapDipSeconds) yield return new WaitForSeconds(wait - SwapDipSeconds);

            float full = BgmMaster;

            // 落とす
            float t = 0f;
            while (t < SwapDipSeconds)
            {
                t += Time.deltaTime;
                bgmSource.volume = Mathf.Lerp(full, 0f, t / SwapDipSeconds);
                yield return null;
            }

            // **再生位置を引き継げるのは、テンポも長さも同じ曲どうしのときだけ。**
            //
            // 場のBGM(bgm_field_1〜4)は同テンポ・同長・同じ和音進行で作ってあるので、
            // 位置を引き継ぐと「曲が変わった」ではなく「場の温度が変わった」に聞こえる。
            // 一方、テンポの違う曲へ位置ごと飛ぶと拍の途中に着地して破綻する。
            // そういう相手には頭から入れる。
            var oldClip = bgmSource.clip;
            bool sameFamily = oldClip != null
                              && oldClip.samples == clip.samples
                              && SameTempo(oldClip.name, clip.name);
            int pos = bgmSource.timeSamples;

            bgmSource.clip = clip;
            bgmSource.loop = true;
            bgmSource.timeSamples = (sameFamily && clip.samples > 0) ? (pos % clip.samples) : 0;
            bgmSource.Play();

            // 戻す
            t = 0f;
            while (t < SwapDipSeconds)
            {
                t += Time.deltaTime;
                // 戻り先は毎回読み直す。落としているあいだに、スキルの「沈み」で音量の倍率が動くことがある
                bgmSource.volume = Mathf.Lerp(0f, BgmMaster, t / SwapDipSeconds);
                yield return null;
            }
            bgmSource.volume = BgmMaster;

            bgmSwapCoroutine = null;
        }

        private static Tempo TempoOf(string clipName)
        {
            Tempo t;
            return Tempos.TryGetValue(clipName, out t) ? t : UnknownTempo;
        }

        private static bool SameTempo(string a, string b)
        {
            Tempo ta = TempoOf(a), tb = TempoOf(b);
            if (ta.Bpm <= 0f || tb.Bpm <= 0f) return false;
            return Mathf.Approximately(ta.Bpm, tb.Bpm) && ta.BeatsPerBar == tb.BeatsPerBar;
        }

        /// <summary>
        /// 次の小節頭までの秒数。曲は 1 拍目がサンプル 0 から始まるように作ってあるので、
        /// Drums.cs の `SecondsToNextBar` と違って先頭のずれを引く必要がない。
        ///
        /// **テンポは今鳴っている曲から引く。** 決め打ちにすると、
        /// テンポの違う曲を鳴らしているときに小節頭を取り違える。
        /// </summary>
        private float SecondsToNextPhaseBgmBar()
        {
            if (bgmSource == null || bgmSource.clip == null || !bgmSource.isPlaying) return 0f;

            Tempo t = TempoOf(bgmSource.clip.name);
            if (t.Bpm <= 0f) return 0f;   // 知らない曲は待たずに切り替える

            float bar = 60f / t.Bpm * t.BeatsPerBar;
            float intoBar = bgmSource.time % bar;
            return bar - intoBar;
        }

        /// <summary>
        /// 対局のBGMを開始する。`PlayBGM(battleBgm)` の置き換え。
        /// フェイズは呼び出し側が続けて `SetPhaseBgm` で伝えてくる。
        /// </summary>
        public void StartPhaseBgm(RoundStatus status = RoundStatus.None)
        {
            if (!CanPlay) return;
            if (!UsePhaseBgm)
            {
                PlayBGM(battleBgm);
                return;
            }

            currentBgmPhase = status;
            currentPhaseBgmName = null;   // 同じ曲でも鳴らし直せるようにする
            _resultBgmOverride = null;
            ApplyPhaseBgm();
        }

        /// <summary>
        /// タイトル画面の曲。**追加曲の「夏の空」**（2026-10-04 のユーザー指示）。
        ///
        /// 2026-09-19 からは「真夜中のアーケード」(`bgm_ex_midnight`) だった。
        /// それも元の `bgm_title` も、コレクションで聴ける。
        /// ループ用の曲ではないので、終わりの約2秒でフェードしてから頭に戻る。
        /// </summary>
        public const string TitleBgmName = "bgm_ex_summer";

        /// <summary>タイトル・メニュー用。対局のBGMとは別系統。</summary>
        public void PlayTitleBgm()
        {
            PlayMenuBgm(TitleBgmName);
        }

        /// <summary>
        /// 部屋の待機画面およびメインメニューシーンの曲（2026-11-30 に 92 BPM・ゆったり静か版へ更新）。
        /// 6/8拍子・30小節（約58.70秒・シームレスループ）。以前の `bgm_ex_lofi` はコレクションの「未使用」に残してある。
        /// </summary>
        public const string RoomBgmName = "bgm_room";

        public void PlayRoomBgm()
        {
            PlayMenuBgm(RoomBgmName);
        }

        /// <summary>
        /// 対戦相手を待っている画面（「Waiting for Opponent / あいことば待機」）の曲（2026-12-01 更新）。
        /// REAPER上で 1(Keys)・4(Vibes) のFXをオフにし、2・3・5・6 トラックのみにしたプロジェクト状態を
        /// そのままMP3書き出ししたもの（108 BPM・6/8拍子・30小節・50.000秒）。
        /// </summary>
        public const string MatchWaitingBgmName = "bgm_match_wait_reaper";

        public void PlayMatchWaitingBgm()
        {
            PlayMenuBgm(MatchWaitingBgmName);
        }

        /// <summary>タイトル・部屋など、対局の外で流す曲。すでに同じ曲が流れていれば頭に戻さない。</summary>
        private void PlayMenuBgm(string name)
        {
            if (!CanPlay) return;
            if (!UsePhaseBgm)
            {
                PlayBGM(defaultBgm);
                return;
            }

            var clip = GetPhaseBgmClip(name);
            if (clip == null) { PlayBGM(defaultBgm); return; }

            // 対局の外の曲を鳴らすので、対局用の層・2曲・第3/4案・ドラムをすべて畳み、こもりフィルターも外す
            StopLayeredBgm();
            StopPairBgm();
            StopProposal3();
            if (drumSource != null && drumSource.isPlaying) drumSource.Stop();
            SetBgmDeepMuffle(false, 0f);
            SetBgmFilter(false, 0f);

            if (bgmSource.isPlaying && bgmSource.clip == clip) return;

            currentPhaseBgmName = name;
            currentBgmPhase = RoundStatus.None;
            if (bgmSwapCoroutine != null) { StopCoroutine(bgmSwapCoroutine); bgmSwapCoroutine = null; }

            // bgm_room <-> bgm_match_wait のように同テンポ・同サンプル数の派生曲どうしなら、
            // 頭に戻さず同じ小節位置のままシームレスにパートを抜き差しする
            var oldClip = bgmSource.isPlaying ? bgmSource.clip : null;
            bool syncPosition = oldClip != null
                                && oldClip.samples == clip.samples
                                && SameTempo(oldClip.name, clip.name);
            int nextSamples = (syncPosition && clip.samples > 0) ? (bgmSource.timeSamples % clip.samples) : 0;

            bgmSource.clip = clip;
            bgmSource.loop = true;
            bgmSource.timeSamples = nextSamples;
            bgmSource.volume = BgmMaster;
            bgmSource.Play();
        }

        // --- スティンガー（一発物） ---
        //
        // `Resources/Stingers/` に置いてある。BGMと同じ 135.10 BPM・同じ調で作ってあるので、
        // 鳴っているBGMの上に重ねても濁らない。
        //
        // **SE と同じ AudioSource に載せる。** 音量スライダーは SE 側に従う。
        // BGM 側に載せるとフェイズBGMの差し替えで途中から消える。

        private readonly Dictionary<string, AudioClip> stingerClips = new Dictionary<string, AudioClip>();

        /// <summary>スティンガーの音量。SE に対する相対値。</summary>
        [Tooltip("暗転などで鳴る一発物の音量。SEに対する相対値")]
        [Range(0f, 2f)] public float stingerVolume = 1.0f;

        public void PlayStinger(string name)
        {
            if (!CanPlay) return;
            if (string.IsNullOrEmpty(name) || seSource == null) return;

            AudioClip clip;
            if (!stingerClips.TryGetValue(name, out clip))
            {
                clip = Resources.Load<AudioClip>("Stingers/" + name);
                stingerClips[name] = clip;
                if (clip == null) Debug.LogWarning("[AudioManager] スティンガーが見つかりません: Resources/Stingers/" + name);
            }
            if (clip == null) return;

            // PlayOneShot なので重ねて鳴らせる。暗転の落ちと着地が近接しても切れない。
            seSource.PlayOneShot(clip, seVolume * masterVolume * stingerVolume);
        }

        /// <summary>結果画面のBGMを勝敗で分ける。`SetPhaseBgm(Result)` より後に呼ぶこと。</summary>
        public void SetResultBgm(bool isLocalWin)
        {
            if (!CanPlay) return;
            if (!UsePhaseBgm) return;

            // 第3案へ切り替えたときも同じ場面の曲を選べるよう、勝敗を覚えておく
            _resultBgmOverride = isLocalWin ? "bgm_win" : "bgm_lose";

            if (Proposal3Owns)
            {
                NotifyProposal3();
                return;
            }
            ApplyLegacyResultBgm();
        }

        /// <summary>既存案で、結果画面の曲を勝敗の曲へ替える。</summary>
        private void ApplyLegacyResultBgm()
        {
            if (_resultBgmOverride == null) return;

            // 「賭けの合図」は、結果・勝ち負けの画面でも同じ曲のまま
            if (_fixedMatchBgm != null) return;

            // **従来の「負け」の曲（bgm_lose）は 2026-10-09 に消した**（WebGL のビルドを100MB未満にするため。
            // ユーザーの判断）。従来を選んでいて負けたときは、結果の曲のまま鳴らし続ける
            if (_resultBgmOverride == "bgm_lose") return;

            var clip = GetPhaseBgmClip(_resultBgmOverride);
            if (clip == null) return;

            currentPhaseBgmName = _resultBgmOverride;
            if (bgmSwapCoroutine != null) StopCoroutine(bgmSwapCoroutine);
            bgmSwapCoroutine = StartCoroutine(SwapBgmAtNextBar(clip));
        }

        // --- チュートリアル用の経路（2026-09-11） ---
        //
        // **フェイズではなく台詞で音が動く。** 対局の `SetPhaseBgm` は
        //   ・次の小節頭まで待つ
        //   ・行き先を `PhaseBgmNames` から引く
        // という作りで、どちらもチュートリアルには合わない。
        // 台本の「ロン。」は小節を待っていては遅い（裏切りの間が死ぬ）ので、
        // 待たずに切る経路を別に用意する。
        //
        // なおチュートリアル中は `GameUIManager.ApplyBgmFilterForCurrentPhase` が
        // `IsTutorialMode` で早期 return するため、`SetPhaseBgm` は呼ばれない。
        // つまりこの経路と喧嘩しない。

        /// <summary>
        /// 台本の指示でBGMを差し替える。**小節頭を待たず、頭から鳴らす。**
        /// 曲ごとにテンポも長さも違うので、再生位置の引き継ぎはしない。
        ///
        /// **同じ曲がもう鳴っていれば何もしない（2026-10-23）。** 説明用と対局用の曲を行き来するので、
        /// 同じ曲を指定し直すたびに頭出しすると、続いているはずの曲が途中で戻って聞こえる。
        /// 止まっている（断ち切った後など）ときは頭から鳴らす。
        /// </summary>
        public void PlayTutorialBgm(string name)
        {
            if (!CanPlay) return;
            if (bgmSource == null || string.IsNullOrEmpty(name)) return;

            var clip = GetPhaseBgmClip(name);
            if (clip == null) return;
            if (IsTutorialBgmPlaying(name)) return;

            if (bgmSwapCoroutine != null) { StopCoroutine(bgmSwapCoroutine); bgmSwapCoroutine = null; }
            currentPhaseBgmName = name;

            StopProposal3();   // チュートリアルは第3案を使わない。鳴っていたら畳む

            bgmSource.clip = clip;
            bgmSource.loop = true;
            bgmSource.timeSamples = 0;
            bgmSource.volume = BgmMaster;
            bgmSource.Play();
        }

        /// <summary>
        /// チュートリアルの曲を**ゆっくり**入れ替える。いまの曲を <paramref name="fadeOutSeconds"/> かけて消し、
        /// 次の曲を頭から <paramref name="fadeInSeconds"/> かけて上げる（2026-10-30 プランナー「ゆっくり遷移VERを見せて」）。
        /// 同じ曲がもう鳴っていれば何もしない
        /// </summary>
        public void PlayTutorialBgmSlow(string name, float fadeOutSeconds, float fadeInSeconds)
        {
            if (!CanPlay) return;
            if (bgmSource == null || string.IsNullOrEmpty(name)) return;
            var clip = GetPhaseBgmClip(name);
            if (clip == null || IsTutorialBgmPlaying(name)) return;
            if (bgmSwapCoroutine != null) StopCoroutine(bgmSwapCoroutine);
            bgmSwapCoroutine = StartCoroutine(SlowTutorialBgmSwap(name, clip, fadeOutSeconds, fadeInSeconds));
        }

        private IEnumerator SlowTutorialBgmSwap(string name, AudioClip clip, float fadeOutSeconds, float fadeInSeconds)
        {
            float from = bgmSource.isPlaying ? bgmSource.volume : 0f;
            for (float t = 0f; t < fadeOutSeconds && from > 0f; t += Time.unscaledDeltaTime)
            {
                bgmSource.volume = Mathf.Lerp(from, 0f, t / fadeOutSeconds);
                yield return null;
            }
            currentPhaseBgmName = name;
            StopProposal3();
            bgmSource.clip = clip;
            bgmSource.loop = true;
            bgmSource.timeSamples = 0;
            bgmSource.volume = 0f;
            bgmSource.Play();
            for (float t = 0f; t < fadeInSeconds; t += Time.unscaledDeltaTime)
            {
                bgmSource.volume = Mathf.Lerp(0f, BgmMaster, t / fadeInSeconds);
                yield return null;
            }
            bgmSource.volume = BgmMaster;
            bgmSwapCoroutine = null;
        }

        /// <summary>チュートリアルの曲 <paramref name="name"/> がいま鳴っているか。</summary>
        public bool IsTutorialBgmPlaying(string name)
        {
            if (bgmSource == null || string.IsNullOrEmpty(name) || currentPhaseBgmName != name) return false;
            var clip = GetPhaseBgmClip(name);
            return clip != null && bgmSource.clip == clip && bgmSource.isPlaying;
        }

        /// <summary>
        /// **1フレームで断つ。** フェードもしないし小節も待たない。
        ///
        /// 第3局の「ロン。」で、温かい曲を途中で断ち切るために要る。
        /// フェードアウトさせると「終わった」に聞こえてしまい、
        /// 裏切りの不意打ちにならない。
        /// </summary>
        public void CutBgmImmediately()
        {
            if (bgmSwapCoroutine != null) { StopCoroutine(bgmSwapCoroutine); bgmSwapCoroutine = null; }
            if (bgmSource != null) bgmSource.Stop();
            StopLayeredBgm();             // 層で鳴っていたらそれも断つ
            StopPairBgm();                // 採用した2曲で鳴っていたらそれも断つ
            StopProposal3();              // 第3案で鳴っていたらそれも断つ
            currentPhaseBgmName = null;   // 同じ曲を鳴らし直せるようにしておく
        }

        /// <summary>止めたあと、次に同じフェイズで呼ばれても鳴らし直せるようにしておく。</summary>
        private void ResetPhaseBgmState()
        {
            currentPhaseBgmName = null;
            _resultBgmOverride = null;
            if (bgmSwapCoroutine != null) { StopCoroutine(bgmSwapCoroutine); bgmSwapCoroutine = null; }
        }
    }
}

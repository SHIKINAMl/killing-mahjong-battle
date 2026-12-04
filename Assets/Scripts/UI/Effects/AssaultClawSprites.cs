using UnityEngine;

namespace KillingMahjong.UI.Effects
{
    /// <summary>
    /// 強襲の爪痕の絵（2026-12-04）。Aseprite で描いた平塗りのドット絵を読む。
    ///
    /// **ユーザーの指示:** 線をコードで計算して描いた爪痕（照準・十字の光・破線の輪・ちらつく消え方）は
    /// 「ちょっとAIくさい」。ほかの絵に合わせて単純にする。グラデーションを使うなら Aseprite で。
    /// コードで色を混ぜたグラデーションは作らない。
    ///
    /// 元の絵と描き方のスクリプトは km-bridge/art_src/assault_claw/（.aseprite と make_claw.lua）。
    ///   ・assault_claw_sheet.png … 128x128 が横に6コマ（走り出し → 走る途中 → 当たって白く光る → 赤に白い芯 → 細る → 消えかけ）
    ///   ・assault_claw_icon.png  … 40x40。局の終わりまで血袋に残る小さい爪痕のアイコン。
    ///     画面に出す大きさのまま描いて等倍で出す（縮めると線が崩れてぼやけたため、斬撃とは別に描いた。2026-12-04）
    /// 爪は両端がとがった、少し弓なりの刃の形（前の版の爪っぽさを残す。2026-12-04 ユーザー）。
    /// 形は半分の細かさのマス目で描いて2倍に広げ、縁だけ1画素で付けている（縁をほかの絵と同じ細さにするため。2026-12-04）。
    /// 爪は右上から左下へ。相手が左にいるときは左右を返して使う。
    /// </summary>
    internal static class AssaultClawSprites
    {
        private const string SheetPath = "Effects/assault_claw_sheet";
        private const string MarkPath = "Effects/assault_claw_icon";
        public const int FrameSize = 128;
        public const int FrameCount = 6;
        public const int MarkSize = 40;

        private static Sprite[] _slash;
        private static Sprite _mark;

        /// <summary>斬撃の6コマ。読めなければ空の配列。</summary>
        public static Sprite[] SlashFrames
        {
            get
            {
                if (_slash != null) return _slash;
                var tex = Load(SheetPath);
                if (tex == null || tex.width != FrameSize * FrameCount || tex.height != FrameSize)
                {
                    if (tex != null) Debug.LogWarning("[AssaultClaw] 斬撃のシートの大きさが想定と違います: " + tex.width + "x" + tex.height);
                    return _slash = new Sprite[0];
                }
                _slash = new Sprite[FrameCount];
                for (int i = 0; i < FrameCount; i++)
                {
                    _slash[i] = Sprite.Create(tex, new Rect(i * FrameSize, 0, FrameSize, FrameSize), new Vector2(.5f, .5f), FrameSize);
                    _slash[i].name = "assault_claw_" + i.ToString("00");
                }
                return _slash;
            }
        }

        /// <summary>残る爪痕。読めなければ null。</summary>
        public static Sprite Mark
        {
            get
            {
                if (_mark != null) return _mark;
                var tex = Load(MarkPath);
                if (tex == null) return null;
                _mark = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f), tex.width);
                _mark.name = "assault_claw_mark";
                return _mark;
            }
        }

        private static Texture2D Load(string path)
        {
            var tex = Resources.Load<Texture2D>(path);
            if (tex == null)
            {
                Debug.LogWarning("[AssaultClaw] 絵が見つかりません: Resources/" + path);
                return null;
            }
            // にじませない。読み込み設定が変わっていても点で拾う
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace KillingMahjong.UI.Effects
{
    /// <summary>
    /// 四角と線を、その場で並べて描くための板（2026-10-08）。
    ///
    /// 能力の演出（役強化・強襲）は、血の粒・光の柱・照準の線のように
    /// 「毎コマ形が変わる図形」を何十個も出す。1つずつ Image を作って動かすと
    /// オブジェクトが増えるだけなので、**コマごとに形を全部並べ直して1枚で描く。**
    ///
    ///     shapes.Begin();
    ///     shapes.Box(...); shapes.Line(...);
    ///     shapes.End();
    ///
    /// 座標は、この板の中心を原点にした Canvas の単位。
    /// シェーダーもテクスチャも使わない（<see cref="PerspectiveDarkenLayer"/> などと同じ流儀）。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class PixelShapeGraphic : MaskableGraphic
    {
        private struct Quad
        {
            public Vector2 A, B, C, D;
            public Color32 Color;
        }

        private readonly List<Quad> _quads = new List<Quad>(256);

        /// <summary>並べ直しを始める。前のコマの形は捨てる。</summary>
        public void Begin()
        {
            _quads.Clear();
        }

        /// <summary>並べ終えた。次の描画で反映する。</summary>
        public void End()
        {
            SetVerticesDirty();
        }

        public void Box(float xMin, float yMin, float xMax, float yMax, Color color)
        {
            if (xMax <= xMin || yMax <= yMin || color.a <= 0f) return;
            _quads.Add(new Quad
            {
                A = new Vector2(xMin, yMin),
                B = new Vector2(xMin, yMax),
                C = new Vector2(xMax, yMax),
                D = new Vector2(xMax, yMin),
                Color = color,
            });
        }

        public void Box(Rect rect, Color color)
        {
            Box(rect.xMin, rect.yMin, rect.xMax, rect.yMax, color);
        }

        public void BoxCentered(Vector2 center, float width, float height, Color color)
        {
            Box(center.x - width * 0.5f, center.y - height * 0.5f,
                center.x + width * 0.5f, center.y + height * 0.5f, color);
        }

        /// <summary>斜めも引ける線。太さは線に直角な向きに取る。</summary>
        public void Line(Vector2 from, Vector2 to, float thickness, Color color)
        {
            Vector2 dir = to - from;
            if (dir.sqrMagnitude < 0.0001f || color.a <= 0f) return;

            Vector2 n = new Vector2(-dir.y, dir.x).normalized * (thickness * 0.5f);
            _quads.Add(new Quad { A = from - n, B = from + n, C = to + n, D = to - n, Color = color });
        }

        /// <summary>両端が鋭く尖り、中央が太い継ぎ目なしの斬撃ブレード（ひし形2分割）を描く。</summary>
        public void Blade(Vector2 from, Vector2 to, float maxThickness, Color color, float peakRatio = 0.45f)
        {
            Vector2 dir = to - from;
            if (dir.sqrMagnitude < 0.0001f || maxThickness <= 0.1f || color.a <= 0f) return;

            Vector2 mid = Vector2.Lerp(from, to, Mathf.Clamp(peakRatio, 0.15f, 0.85f));
            Vector2 n = new Vector2(-dir.y, dir.x).normalized * (maxThickness * 0.5f);
            _quads.Add(new Quad { A = from, B = mid + n, C = to, D = mid - n, Color = color });
        }

        /// <summary>四角い枠（中は抜く）。</summary>
        public void Frame(Rect r, float thickness, Color color)
        {
            Box(r.xMin, r.yMax - thickness, r.xMax, r.yMax, color);
            Box(r.xMin, r.yMin, r.xMax, r.yMin + thickness, color);
            Box(r.xMin, r.yMin + thickness, r.xMin + thickness, r.yMax - thickness, color);
            Box(r.xMax - thickness, r.yMin + thickness, r.xMax, r.yMax - thickness, color);
        }

        /// <summary>
        /// 四隅のかぎ形。<paramref name="grow"/> だけ全方向へ太らせて描ける
        /// （先に暗い色で太らせて描き、上から本来の色で描くと縁になる）。
        /// </summary>
        public void Brackets(Rect f, float arm, float thickness, float grow, Color color)
        {
            float t = thickness;
            arm = Mathf.Min(arm, Mathf.Min(f.width, f.height) * 0.5f);

            Box(f.xMin - grow, f.yMin - grow, f.xMin + arm + grow, f.yMin + t + grow, color);
            Box(f.xMin - grow, f.yMin - grow, f.xMin + t + grow, f.yMin + arm + grow, color);

            Box(f.xMax - arm - grow, f.yMin - grow, f.xMax + grow, f.yMin + t + grow, color);
            Box(f.xMax - t - grow, f.yMin - grow, f.xMax + grow, f.yMin + arm + grow, color);

            Box(f.xMin - grow, f.yMax - t - grow, f.xMin + arm + grow, f.yMax + grow, color);
            Box(f.xMin - grow, f.yMax - arm - grow, f.xMin + t + grow, f.yMax + grow, color);

            Box(f.xMax - arm - grow, f.yMax - t - grow, f.xMax + grow, f.yMax + grow, color);
            Box(f.xMax - t - grow, f.yMax - arm - grow, f.xMax + grow, f.yMax + grow, color);
        }

        /// <summary>塗りつぶした丸。横の帯を積んで作る（ドット絵の丸になる）。</summary>
        public void Disc(Vector2 center, float radius, Color color)
        {
            if (radius <= 0.5f || color.a <= 0f) return;

            const float row = 2f;
            for (float y = -radius; y < radius; y += row)
            {
                float mid = y + row * 0.5f;
                float half = Mathf.Sqrt(Mathf.Max(0f, radius * radius - mid * mid));
                if (half < 0.5f) continue;
                Box(center.x - half, center.y + y, center.x + half, center.y + y + row, color);
            }
        }

        /// <summary>輪。小さな四角を円周に並べて作る。</summary>
        public void Ring(Vector2 center, float radius, float thickness, Color color)
        {
            if (radius <= 0.5f || color.a <= 0f) return;

            int count = Mathf.Clamp(Mathf.CeilToInt(radius * 0.9f), 12, 64);
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                Vector2 p = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                BoxCentered(p, thickness, thickness, color);
            }
        }

        /// <summary>
        /// 途切れない輪。円周を <paramref name="grid"/> 刻みで回り、点をその格子に寄せて置く（ドット絵の輪になる）。
        /// <see cref="Ring"/> は点の数に上限があり、大きな輪では点線になる。
        /// </summary>
        public void PixelRing(Vector2 center, float radius, float thickness, float grid, Color color)
        {
            if (radius <= 0.5f || color.a <= 0f || grid <= 0f) return;

            int count = Mathf.Clamp(Mathf.CeilToInt(2f * Mathf.PI * radius / grid), 8, 720);
            var used = new HashSet<Vector2Int>();
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                var cell = new Vector2Int(Mathf.RoundToInt(Mathf.Cos(a) * radius / grid), Mathf.RoundToInt(Mathf.Sin(a) * radius / grid));
                if (!used.Add(cell)) continue;
                BoxCentered(center + new Vector2(cell.x * grid, cell.y * grid), thickness, thickness, color);
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            var v = UIVertex.simpleVert;
            for (int i = 0; i < _quads.Count; i++)
            {
                Quad q = _quads[i];
                int index = vh.currentVertCount;
                v.color = q.Color;

                v.position = q.A; vh.AddVert(v);
                v.position = q.B; vh.AddVert(v);
                v.position = q.C; vh.AddVert(v);
                v.position = q.D; vh.AddVert(v);

                vh.AddTriangle(index, index + 1, index + 2);
                vh.AddTriangle(index + 2, index + 3, index);
            }
        }
    }

    /// <summary>
    /// 整数ドット格子にパレット番号を書き込み、1ドットの黒縁を自動付与して <see cref="PixelShapeGraphic"/> へ出力するドット絵ラスタライザ。
    /// 斜め線や回転ポリゴンを一切使わず、すべての形を正方ドット（階段状のピクセル）と固定色パレットだけで描く。
    /// </summary>
    internal sealed class PixelGridCanvas
    {
        public const byte Empty = 0;
        public const byte Outline = 1;
        public const byte CrestFill = 2;
        public const byte BloodDark = 3;
        public const byte Blood = 4;
        public const byte Bright = 5;
        public const byte Shine = 6;

        private static readonly Color32[] DefaultPalette =
        {
            new Color32(0, 0, 0, 0),          // 0: Empty
            new Color32(20, 2, 8, 255),       // 1: Outline（1ドットの黒赤縁）
            new Color32(46, 6, 14, 255),      // 2: CrestFill（血鉄の暗い台座）
            new Color32(112, 8, 22, 255),     // 3: BloodDark（濃い影血）
            new Color32(186, 18, 38, 255),    // 4: Blood（基本の赤）
            new Color32(238, 44, 48, 255),    // 5: Bright（鮮やかな斬撃赤）
            new Color32(255, 222, 226, 255),  // 6: Shine（白桃ハイライト芯）
        };

        private readonly float _dotSize;
        private readonly int _cols;
        private readonly int _rows;
        private readonly int _originX;
        private readonly int _originY;
        private readonly byte[,] _grid;

        private int _minX, _maxX, _minY, _maxY;

        public float DotSize => _dotSize;

        public PixelGridCanvas(float dotSize, int cols = 220, int rows = 170)
        {
            _dotSize = Mathf.Max(1f, dotSize);
            _cols = cols;
            _rows = rows;
            _originX = cols / 2;
            _originY = rows / 2;
            _grid = new byte[cols, rows];
            ResetBounds();
        }

        private void ResetBounds()
        {
            _minX = _cols;
            _maxX = -1;
            _minY = _rows;
            _maxY = -1;
        }

        public void Clear()
        {
            if (_maxX >= _minX && _maxY >= _minY)
            {
                int x0 = Mathf.Max(0, _minX - 2);
                int x1 = Mathf.Min(_cols - 1, _maxX + 2);
                int y0 = Mathf.Max(0, _minY - 2);
                int y1 = Mathf.Min(_rows - 1, _maxY + 2);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                        _grid[x, y] = Empty;
            }
            ResetBounds();
        }

        public void WorldToCell(Vector2 worldPos, out int gx, out int gy)
        {
            gx = Mathf.RoundToInt(worldPos.x / _dotSize) + _originX;
            gy = Mathf.RoundToInt(worldPos.y / _dotSize) + _originY;
        }

        public void SetDot(int gx, int gy, byte pal)
        {
            if (pal == Empty || gx < 1 || gx >= _cols - 1 || gy < 1 || gy >= _rows - 1) return;
            if (pal > _grid[gx, gy]) _grid[gx, gy] = pal;
            if (gx < _minX) _minX = gx;
            if (gx > _maxX) _maxX = gx;
            if (gy < _minY) _minY = gy;
            if (gy > _maxY) _maxY = gy;
        }

        public void PlotDisc(int cx, int cy, int radiusDots, byte pal)
        {
            if (radiusDots <= 0)
            {
                SetDot(cx, cy, pal);
                return;
            }
            int limit = radiusDots * radiusDots + radiusDots / 2;
            for (int dy = -radiusDots; dy <= radiusDots; dy++)
            {
                for (int dx = -radiusDots; dx <= radiusDots; dx++)
                {
                    if (dx * dx + dy * dy <= limit)
                        SetDot(cx + dx, cy + dy, pal);
                }
            }
        }

        /// <summary>両端が1ドットに尖り、腹が太い階段ドットの斬撃を描く（オプションで消滅時のドット破断ディザ付き）。</summary>
        public void PlotTaperedSlash(Vector2 from, Vector2 to, float maxHalfWidthDots, bool includeShine, bool brokenDither = false)
        {
            WorldToCell(from, out int x0, out int y0);
            WorldToCell(to, out int x1, out int y1);
            int steps = Mathf.Max(1, Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)) * 2);

            for (int i = 0; i <= steps; i++)
            {
                if (brokenDither && ((i / 3) % 2 == 1)) continue;

                float u = (float)i / steps;
                int gx = Mathf.RoundToInt(Mathf.Lerp(x0, x1, u));
                int gy = Mathf.RoundToInt(Mathf.Lerp(y0, y1, u));

                // 0.0 / 1.0 の両端は 0 ドット（1x1ピクセルの鋭い切っ先）、u≒0.44 付近で最大幅になる
                float warped = Mathf.Pow(u, 0.85f);
                float env = Mathf.Sin(warped * Mathf.PI);
                float hw = maxHalfWidthDots * env;

                int outerR = Mathf.FloorToInt(hw + 0.45f);
                int brightR = Mathf.FloorToInt(hw * 0.72f + 0.15f);

                if (outerR <= 0)
                {
                    SetDot(gx, gy, u > 0.12f && u < 0.88f ? Bright : Blood);
                }
                else
                {
                    PlotDisc(gx, gy, outerR, BloodDark);
                    PlotDisc(gx, gy, Mathf.Max(0, outerR - 1), Blood);
                    PlotDisc(gx, gy, brightR, Bright);
                    if (includeShine && hw >= 0.85f && u > 0.16f && u < 0.84f)
                    {
                        SetDot(gx, gy, Shine);
                        if (hw >= 1.75f)
                        {
                            SetDot(gx + 1, gy, Shine);
                            SetDot(gx, gy + 1, Shine);
                        }
                    }
                }
            }
        }

        /// <summary>四隅のドットかぎ括弧を描く。</summary>
        public void PlotBrackets(Rect worldRect, int armDots, int thickDots, byte pal)
        {
            WorldToCell(new Vector2(worldRect.xMin, worldRect.yMin), out int x0, out int y0);
            WorldToCell(new Vector2(worldRect.xMax, worldRect.yMax), out int x1, out int y1);
            if (x1 < x0) { int t = x0; x0 = x1; x1 = t; }
            if (y1 < y0) { int t = y0; y0 = y1; y1 = t; }

            armDots = Mathf.Max(2, armDots);
            thickDots = Mathf.Max(1, thickDots);

            for (int t = 0; t < thickDots; t++)
            {
                for (int a = 0; a < armDots; a++)
                {
                    // 左下
                    SetDot(x0 + a, y0 + t, pal);
                    SetDot(x0 + t, y0 + a, pal);
                    // 右下
                    SetDot(x1 - a, y0 + t, pal);
                    SetDot(x1 - t, y0 + a, pal);
                    // 左上
                    SetDot(x0 + a, y1 - t, pal);
                    SetDot(x0 + t, y1 - a, pal);
                    // 右上
                    SetDot(x1 - a, y1 - t, pal);
                    SetDot(x1 - t, y1 - a, pal);
                }
            }
        }

        /// <summary>ドット絵の十字・8方向キラリ閃光を描く。</summary>
        public void PlotSparkCross(Vector2 center, int armDots, bool diagonalRays)
        {
            if (armDots <= 0) return;
            WorldToCell(center, out int cx, out int cy);
            for (int i = -armDots; i <= armDots; i++)
            {
                byte col = Mathf.Abs(i) <= armDots / 3 ? Shine : Bright;
                SetDot(cx + i, cy, col);
                SetDot(cx, cy + i, col);
            }
            if (diagonalRays)
            {
                int diag = Mathf.Max(1, armDots / 2);
                for (int i = -diag; i <= diag; i++)
                {
                    byte col = Mathf.Abs(i) <= 1 ? Shine : Blood;
                    SetDot(cx + i, cy + i, col);
                    SetDot(cx + i, cy - i, col);
                }
            }
            PlotDisc(cx, cy, armDots >= 5 ? 1 : 0, Shine);
        }

        /// <summary>ドット格子の輪（広がると破線状に千切れるピクセル衝撃波に対応）。</summary>
        public void PlotSegmentedRing(Vector2 center, float radiusWorld, int thickDots, byte pal, int gapMod = 0)
        {
            if (radiusWorld <= _dotSize) return;
            WorldToCell(center, out int cx, out int cy);
            float rDots = radiusWorld / _dotSize;
            int steps = Mathf.Clamp(Mathf.CeilToInt(2f * Mathf.PI * rDots * 1.5f), 16, 256);
            int halfT = Mathf.Max(0, thickDots - 1);

            for (int i = 0; i < steps; i++)
            {
                if (gapMod > 0 && ((i / 3) % gapMod == 0)) continue;
                float a = i * Mathf.PI * 2f / steps;
                int px = cx + Mathf.RoundToInt(Mathf.Cos(a) * rDots);
                int py = cy + Mathf.RoundToInt(Mathf.Sin(a) * rDots);
                PlotDisc(px, py, halfT, pal);
            }
        }

        /// <summary>ドット絵の血粒（0: 1x1小粒 ／ 1: 2x2照り粒 ／ 2: 3x4しずく粒）。</summary>
        public void PlotBloodDrop(Vector2 pos, int sizeTier)
        {
            WorldToCell(pos, out int cx, out int cy);
            if (sizeTier <= 0)
            {
                SetDot(cx, cy, Bright);
            }
            else if (sizeTier == 1)
            {
                SetDot(cx, cy, Bright);
                SetDot(cx + 1, cy, Blood);
                SetDot(cx, cy - 1, Blood);
                SetDot(cx + 1, cy - 1, BloodDark);
                SetDot(cx, cy, Shine);
            }
            else
            {
                // 3x4 のドット絵しずく（上が尖り、左上に1ドット照り、下に影血）
                SetDot(cx, cy + 2, Bright);
                SetDot(cx - 1, cy + 1, Shine);
                SetDot(cx, cy + 1, Bright);
                SetDot(cx + 1, cy + 1, Blood);
                SetDot(cx - 1, cy, Bright);
                SetDot(cx, cy, Blood);
                SetDot(cx + 1, cy, BloodDark);
                SetDot(cx, cy - 1, BloodDark);
            }
        }

        /// <summary>
        /// 暗い菱形の血紋を3本のドット爪痕が斜めに突き破る「爪痕の血刻印」ドット絵を描く。
        /// </summary>
        public void PlotClawScarEmblem(Vector2 center, bool mirror, bool hotShine, int scaleStep = 1)
        {
            scaleStep = Mathf.Clamp(scaleStep, 1, 3);
            WorldToCell(center, out int cx, out int cy);
            int dirX = mirror ? -1 : 1;

            // 1. 暗い血鉄のドット菱形台座（マンハッタン距離）
            int diamondR = 5 * scaleStep;
            for (int dy = -diamondR; dy <= diamondR; dy++)
            {
                for (int dx = -diamondR; dx <= diamondR; dx++)
                {
                    int md = Mathf.Abs(dx) + Mathf.Abs(dy);
                    if (md > diamondR) continue;
                    SetDot(cx + dx, cy + dy, md >= diamondR - scaleStep + 1 ? BloodDark : CrestFill);
                }
            }

            // 2. 台座の外まで鋭く突き出す3本のドット爪痕
            PlotClawLine(cx, cy, dirX, -3 * scaleStep, 2 * scaleStep, -4 * scaleStep, 5 * scaleStep, scaleStep, hotShine, false);
            PlotClawLine(cx, cy, dirX, 0, 0, -7 * scaleStep, 7 * scaleStep, scaleStep, hotShine, true);
            PlotClawLine(cx, cy, dirX, 3 * scaleStep, -2 * scaleStep, -5 * scaleStep, 4 * scaleStep, scaleStep, hotShine, false);
        }

        private void PlotClawLine(int cx, int cy, int dirX, int offX, int offY, int kMin, int kMax, int scaleStep, bool hotShine, bool isMain)
        {
            for (int k = kMin; k <= kMax; k++)
            {
                int px = cx + (k + offX) * dirX;
                int py = cy + k + offY;
                bool isTip = (k == kMin || k == kMax);
                bool isMid = (k > kMin + scaleStep && k < kMax - scaleStep);

                if (isTip)
                {
                    SetDot(px, py, Bright);
                }
                else
                {
                    byte core = (hotShine && isMid && (isMain || Mathf.Abs(k) <= scaleStep)) ? Shine : Bright;
                    SetDot(px, py, core);
                    // 階段ドットの厚みと濃い血の影縁
                    SetDot(px - dirX, py, isMain && isMid ? Bright : Blood);
                    SetDot(px, py - 1, BloodDark);
                    if (scaleStep >= 2)
                    {
                        PlotDisc(px, py, scaleStep - 1, core);
                        PlotDisc(px - dirX, py - 1, scaleStep - 1, Blood);
                    }
                }
            }
        }

        /// <summary>描かれたすべてのドットの外周1ドットに暗い縁取り（Outline）を自動付与する。</summary>
        public void AutoOutline(bool eightWay = true)
        {
            if (_maxX < _minX || _maxY < _minY) return;

            int x0 = Mathf.Max(1, _minX - 1);
            int x1 = Mathf.Min(_cols - 2, _maxX + 1);
            int y0 = Mathf.Max(1, _minY - 1);
            int y1 = Mathf.Min(_rows - 2, _maxY + 1);

            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (_grid[x, y] != Empty) continue;
                    bool adj =
                        _grid[x - 1, y] >= CrestFill ||
                        _grid[x + 1, y] >= CrestFill ||
                        _grid[x, y - 1] >= CrestFill ||
                        _grid[x, y + 1] >= CrestFill;
                    if (!adj && eightWay)
                    {
                        adj =
                            _grid[x - 1, y - 1] >= CrestFill ||
                            _grid[x + 1, y - 1] >= CrestFill ||
                            _grid[x - 1, y + 1] >= CrestFill ||
                            _grid[x + 1, y + 1] >= CrestFill;
                    }
                    if (adj) _grid[x, y] = Outline;
                }
            }
            _minX = x0; _maxX = x1; _minY = y0; _maxY = y1;
        }

        /// <summary>横方向に連続する同色ドットを1枚の矩形にまとめて <see cref="PixelShapeGraphic"/> へ書き出す。</summary>
        public void FlushTo(PixelShapeGraphic g)
        {
            if (g == null || _maxX < _minX || _maxY < _minY) return;

            int x0 = Mathf.Max(0, _minX);
            int x1 = Mathf.Min(_cols - 1, _maxX);
            int y0 = Mathf.Max(0, _minY);
            int y1 = Mathf.Min(_rows - 1, _maxY);
            float half = _dotSize * 0.5f;

            for (int y = y0; y <= y1; y++)
            {
                float wyMin = (y - _originY) * _dotSize - half;
                float wyMax = wyMin + _dotSize;

                int x = x0;
                while (x <= x1)
                {
                    byte pal = _grid[x, y];
                    if (pal == Empty)
                    {
                        x++;
                        continue;
                    }
                    int runEnd = x;
                    while (runEnd + 1 <= x1 && _grid[runEnd + 1, y] == pal)
                        runEnd++;

                    float wxMin = (x - _originX) * _dotSize - half;
                    float wxMax = (runEnd - _originX) * _dotSize + half;
                    g.Box(wxMin, wyMin, wxMax, wyMax, DefaultPalette[pal]);
                    x = runEnd + 1;
                }
            }
        }
    }
}

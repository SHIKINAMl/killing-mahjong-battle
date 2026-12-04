using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using KillingMahjong.Common;

namespace KillingMahjong.UI.Effects
{
    /// <summary>
    /// 強襲を撃ったあと、狙われた側の血の表示に局の終わりまで残る小さい爪痕。
    ///
    /// 2026-12-04: コードで描いていた刻印（菱形の台座・脈打つ輪・落ちる血の粒・明滅する芯）は「AIくさい」ので、
    /// Aseprite で描いた平塗りの絵（<see cref="AssaultClawSprites.Mark"/>）を置くだけにした。
    /// </summary>
    public class AssaultMarkUI : MonoBehaviour
    {
        public static readonly Color Blood = new Color32(238, 44, 48, 255);
        public static readonly Color BloodDark = new Color32(112, 8, 22, 255);
        public static readonly Color BloodShine = new Color32(255, 222, 226, 255);
        public static readonly Color CrestFill = new Color32(46, 6, 14, 255);
        public static readonly Color Outline = new Color32(20, 2, 8, 255);

        /// <summary>刻印の基準半径（800x600 Canvas 単位）。</summary>
        public const float Radius = 12f;

        /// <summary>26x26 の絵を1.5倍で出す。</summary>
        // 等倍で出す（縮めると線が崩れてぼやける）
        private const float MarkSize = AssaultClawSprites.MarkSize;

        private static readonly List<AssaultMarkUI> ActiveMarks = new List<AssaultMarkUI>();

        private SkillEffectStage _stage;
        private Image _image;
        private RectTransform _target;
        private bool _attachToLeft;
        private float _clock;

        /// <summary>対象の血の表示に爪痕の刻印を出す。同じ対象には重ねず、自分・相手それぞれの刻印を独立して残す。</summary>
        public static void Show(RectTransform target, bool attachToLeft = false)
        {
            if (!Application.isPlaying || target == null) return;

            var mark = ActiveMarks.Find(m => m != null && m._target == target);
            if (mark == null)
            {
                var go = new GameObject("AssaultMarkUI");
                DontDestroyOnLoad(go);
                mark = go.AddComponent<AssaultMarkUI>();
                mark._stage = new SkillEffectStage("AssaultMarkStage", UISortingOrders.AssaultMark, go.transform);
                mark._image = mark._stage.AddSprite("ClawMark", AssaultClawSprites.Mark, Vector2.zero, new Vector2(MarkSize, MarkSize));
                mark._image.maskable = false;
                ActiveMarks.Add(mark);
            }

            mark._target = target;
            mark._attachToLeft = attachToLeft;
            mark._clock = 0f;
            mark._coverCheckedFrame = -100;
            mark.Redraw();
        }

        /// <summary>すべての刻印を消す（局の切り替え時など）。</summary>
        public static void Clear()
        {
            foreach (var mark in ActiveMarks.ToArray())
                if (mark != null) Destroy(mark.gameObject);
            ActiveMarks.Clear();
        }

        /// <summary>指定した対象の刻印だけを消す（試写のクリーンアップ用）。</summary>
        public static void ClearTarget(RectTransform target)
        {
            foreach (var mark in ActiveMarks.ToArray())
            {
                if (mark == null || mark._target != target) continue;
                ActiveMarks.Remove(mark);
                Destroy(mark.gameObject);
            }
        }

        private void OnDestroy()
        {
            ActiveMarks.Remove(this);
        }

        private void LateUpdate()
        {
            if (_target == null)
            {
                Destroy(gameObject);
                return;
            }
            _clock += Time.deltaTime;
            Redraw();
        }

        private void Redraw()
        {
            if (_image == null || _stage == null) return;

            bool visible = _image.sprite != null && _target != null && _target.gameObject.activeInHierarchy && !IsCovered();
            _image.enabled = visible;
            if (!visible) return;
            _image.rectTransform.anchoredPosition = MarkPosition(_stage, _target, _attachToLeft);
            _image.rectTransform.localScale = new Vector3(_attachToLeft ? -1f : 1f, 1f, 1f);
        }

        private GameUIManager _ui;
        private bool _covered;
        private int _coverCheckedFrame = -100;
        private readonly List<RaycastResult> _hits = new List<RaycastResult>();

        private bool IsCovered()
        {
            if (_ui == null) _ui = FindFirstObjectByType<GameUIManager>();
            if (_ui != null && _ui.isActiveAndEnabled && _ui.IsCoveredByPhaseEffect) return true;

            if (Time.frameCount - _coverCheckedFrame < 3) return _covered;
            _coverCheckedFrame = Time.frameCount;
            _covered = false;

            var eventSystem = EventSystem.current;
            if (eventSystem == null || _stage == null || _stage.Canvas == null || _target == null) return false;

            Vector2 at = MarkPosition(_stage, _target, _attachToLeft);
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, _stage.Rect.TransformPoint(at));

            var pointer = new PointerEventData(eventSystem) { position = screen };
            _hits.Clear();
            eventSystem.RaycastAll(pointer, _hits);
            foreach (var hit in _hits)
            {
                if (hit.gameObject == null) continue;
                var graphic = hit.gameObject.GetComponent<Graphic>();
                if (graphic == null || graphic.color.a * graphic.canvasRenderer.GetInheritedAlpha() < 0.5f) continue;

                var canvas = hit.gameObject.GetComponentInParent<Canvas>();
                if (canvas == null) continue;
                if (hit.gameObject.transform.IsChildOf(transform)) continue;

                Canvas hitRoot = canvas.rootCanvas;
                if (hitRoot.renderMode == RenderMode.ScreenSpaceOverlay && hitRoot.sortingOrder > UISortingOrders.AssaultMark)
                {
                    _covered = true;
                    break;
                }
            }
            return _covered;
        }

        /// <summary>刻印を置く基準座標（800x600 舞台座標、2単位ドット格子スナップ）。</summary>
        internal static Vector2 MarkPosition(SkillEffectStage stage, RectTransform target, bool attachToLeft = false)
        {
            if (target == null || stage == null) return Vector2.zero;
            Rect hp = stage.LocalVisibleRectOf(target);
            float shoulderY = hp.yMin + Mathf.Min(hp.height * 0.82f, 115f);
            return SkillEffectStage.Snap(new Vector2(attachToLeft ? hp.xMin - 2f : hp.xMax - 2f, shoulderY));
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace KillingMahjong.UI
{
    /// <summary>部屋の透明なボタンにマウスが乗っているかを <see cref="MainMenuLabelMotion"/> へ伝える。</summary>
    public class MainMenuLabelHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Action<bool> Changed;
        public void OnPointerEnter(PointerEventData eventData) => Changed?.Invoke(true);
        public void OnPointerExit(PointerEventData eventData) => Changed?.Invoke(false);
        private void OnDisable() => Changed?.Invoke(false);
    }
}

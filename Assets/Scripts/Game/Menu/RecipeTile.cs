using System;

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>One flavor in the recipe book grid: tile in the tier color with the scoop on it. Lifts 1 pixel on hover.</summary>
    public class RecipeTile : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        [SerializeField] Image background;
        [SerializeField] Image scoop;
        [Tooltip("Pixels the scoop rises while hovered")]
        [SerializeField] float lift = 1f;

        Vector2 scoopHome;
        Action<RecipeTile> clicked;

        public int Index { get; private set; }

        void Awake() => scoopHome = scoop.rectTransform.anchoredPosition;

        public void Bind(int index, Sprite tile, Sprite sprite, Color tint, Action<RecipeTile> onClick)
        {
            Index = index;
            clicked = onClick;
            background.sprite = tile;
            scoop.sprite = sprite;
            scoop.color = tint;
            scoop.rectTransform.anchoredPosition = scoopHome;
        }

        public void OnPointerEnter(PointerEventData e) => scoop.rectTransform.anchoredPosition = scoopHome + Vector2.up * lift;
        public void OnPointerExit(PointerEventData e) => scoop.rectTransform.anchoredPosition = scoopHome;

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) clicked?.Invoke(this);
        }
    }
}

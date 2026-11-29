using System;

using TMPro;

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// A row of the recipe book table: icon, name and one value per scoop level.
    /// Hovered, it lights up and asks the book to explain the stat.
    /// </summary>
    public class RecipeRow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Image icon;
        public TMP_Text nameLabel;
        [Tooltip("One per level, left to right")]
        public TMP_Text[] values;
        [Tooltip("Band behind the row (also catches the pointer): transparent, colored while hovered")]
        public Image highlight;
        public Color highlightColor = new Color32(0xfa, 0xd8, 0x7d, 0x99);

        /// <summary>The pointer entered (true) or left (false) the row.</summary>
        public event Action<RecipeRow, bool> Hovered;

        public void OnPointerEnter(PointerEventData e)
        {
            SetLit(true);
            Hovered?.Invoke(this, true);
        }

        public void OnPointerExit(PointerEventData e)
        {
            SetLit(false);
            Hovered?.Invoke(this, false);
        }

        public void SetLit(bool lit)
        {
            if (highlight != null) highlight.color = lit ? highlightColor : Color.clear;
        }

        void OnDisable() => SetLit(false);
    }
}

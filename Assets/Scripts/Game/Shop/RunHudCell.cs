using UnityEngine;
using UnityEngine.EventSystems;

namespace ScoopBattle.UI
{
    /// <summary>
    /// One cell of the run info box. Hovering it asks the <see cref="RunHudView"/> to open the tooltip
    /// that explains the cell. Needs a Graphic with Raycast Target on the same object (a transparent Image).
    /// </summary>
    /// <example>
    /// Put it on RunHud/Coins with kind = Coins and hud = the RunHudView of the box.
    /// </example>
    public class RunHudCell : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public enum Kind { Coins, Day, Wins, Lives }

        [SerializeField] RunHudView hud;
        [SerializeField] Kind kind;

        public Kind CellKind => kind;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (hud != null) hud.ShowTooltip(this);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (hud != null) hud.HideTooltip(this);
        }
    }
}

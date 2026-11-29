using ScoopBattle.Core;

using TMPro;

using UnityEngine;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Run info box (UI_RunHud, 2x2 cells): coins, current day, wins (out of the wins needed) and lives (milk bottles).
    /// Repainted by the ShopController whenever the run state changes. Hovering a cell
    /// (<see cref="RunHudCell"/>) opens a small tooltip that explains it, placed under the cell.
    /// </summary>
    /// <example>
    /// <code>
    /// runHud.Show(state, shop.CoinsTomorrow, run.Lives, battleConfig.startingLives, battleConfig.winsToWin);
    /// </code>
    /// </example>
    public class RunHudView : MonoBehaviour
    {
        [SerializeField] TMP_Text coinsLabel;
        [SerializeField] TMP_Text dayLabel;
        [SerializeField] TMP_Text winsLabel;
        [SerializeField] TMP_Text livesLabel;
        [Tooltip("Fallback goal when Show gets none: shown as wins/goal (e.g. 3/10). 0 = only the number of wins")]
        [SerializeField] int winsGoal;

        [Header("Tooltip")]
        [Tooltip("Dark 9-slice panel (UI_Tooltip), pivot top-left, child of the root canvas. Its height follows the text.")]
        [SerializeField] RectTransform tooltip;
        [SerializeField] TMP_Text tooltipTitle;
        [SerializeField] TMP_Text tooltipBody;
        [SerializeField] float tooltipPadding = 5f;
        [SerializeField] float titleGap = 2f;
        [Tooltip("Distance between the cell and the tooltip")]
        [SerializeField] float tooltipGap = 3f;
        [SerializeField] int tooltipSortingOrder = 200;

        readonly Vector3[] corners = new Vector3[4];
        RunState state;
        int coinsPerDay;
        int lives;
        int maxLives;
        int goal;
        RunHudCell hovered;

        void Awake()
        {
            if (tooltip == null) return;
            // above every scoop (and the dragged one), on the sorting layer of the root canvas
            var canvas = tooltip.GetComponent<Canvas>();
            if (canvas != null)
            {
                canvas.overrideSorting = true;
                canvas.sortingLayerID = canvas.rootCanvas.sortingLayerID;
                canvas.sortingOrder = tooltipSortingOrder;
            }
            tooltip.gameObject.SetActive(false);
        }

        void OnDisable()
        {
            hovered = null;
            if (tooltip != null) tooltip.gameObject.SetActive(false);
        }

        public void Show(RunState runState, int coinsPerDayNext, int livesLeft, int livesMax) =>
            Show(runState, coinsPerDayNext, livesLeft, livesMax, winsGoal);

        /// <param name="winsToWin">Wins needed to complete the run (BattleConfig.winsToWin); shown only in the tooltip (0 = no goal)</param>
        public void Show(RunState runState, int coinsPerDayNext, int livesLeft, int livesMax, int winsToWin)
        {
            state = runState;
            goal = winsToWin;
            coinsPerDay = coinsPerDayNext;
            lives = livesLeft;
            maxLives = livesMax;

            coinsLabel.text = state.Coins.ToString();
            dayLabel.text = state.Day.ToString();
            // only the stars earned: the goal is in the tooltip
            winsLabel.text = state.Wins.ToString();
            if (livesLabel != null) livesLabel.text = lives.ToString();

            // the numbers can change while the mouse is over a cell
            if (hovered != null) ShowTooltip(hovered);
        }

        // ---------- Tooltip ----------

        public void ShowTooltip(RunHudCell cell)
        {
            hovered = cell;
            if (tooltip == null || state == null) return;

            string title, body;
            switch (cell.CellKind)
            {
                case RunHudCell.Kind.Coins:
                    title = "COINS";
                    body = $"Spend them on scoops and rerolls.\nUnspent coins are kept.\nTomorrow you'll start with {coinsPerDay} coins.";
                    break;
                case RunHudCell.Kind.Day:
                    title = "DAY";
                    body = $"Days played in this run: {state.Day}.";
                    break;
                case RunHudCell.Kind.Wins:
                    title = "WINS";
                    body = goal > 0
                        ? $"Battles won: {state.Wins}/{goal}.\nWin {goal} to complete the run."
                        : $"Battles won in this run: {state.Wins}.";
                    break;
                default:
                    title = "LIVES";
                    body = $"Milk bottles left: {lives}/{maxLives}.\nLose a battle and you lose one. At zero the run is over.";
                    break;
            }

            float width = tooltip.sizeDelta.x;
            float inner = width - 2f * tooltipPadding;
            tooltipTitle.text = title;
            tooltipBody.text = body;
            float titleH = Mathf.Ceil(tooltipTitle.GetPreferredValues(title, inner, 0f).y);
            float bodyH = Mathf.Ceil(tooltipBody.GetPreferredValues(body, inner, 0f).y);
            SetTopLeft(tooltipTitle.rectTransform, tooltipPadding, -tooltipPadding, inner, titleH);
            SetTopLeft(tooltipBody.rectTransform, tooltipPadding, -tooltipPadding - titleH - titleGap, inner, bodyH);
            float height = Mathf.Ceil(2f * tooltipPadding + titleH + titleGap + bodyH);
            tooltip.sizeDelta = new Vector2(width, height);

            tooltip.gameObject.SetActive(true);
            Place((RectTransform)cell.transform, width, height);
        }

        public void HideTooltip(RunHudCell cell)
        {
            if (hovered != cell) return;
            hovered = null;
            if (tooltip != null) tooltip.gameObject.SetActive(false);
        }

        // under the cell, right-aligned with it, kept inside the canvas
        void Place(RectTransform target, float width, float height)
        {
            var parent = (RectTransform)tooltip.parent;
            Rect bounds = parent.rect;

            target.GetWorldCorners(corners);
            Vector2 min = parent.InverseTransformPoint(corners[0]);
            Vector2 max = parent.InverseTransformPoint(corners[2]);

            float x = Mathf.Clamp(max.x - width, bounds.xMin, bounds.xMax - width);
            float top = min.y - tooltipGap;
            if (top - height < bounds.yMin) top = max.y + tooltipGap + height; // no room below: above

            tooltip.anchorMin = tooltip.anchorMax = new Vector2(0.5f, 0.5f);
            tooltip.pivot = new Vector2(0f, 1f);
            tooltip.anchoredPosition = new Vector2(Mathf.Round(x), Mathf.Round(top)) - bounds.center;
        }

        static void SetTopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}

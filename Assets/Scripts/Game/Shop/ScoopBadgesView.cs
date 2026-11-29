using ScoopBattle.Core;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Compact stats on a team scoop, readable at a glance: the Like number in the middle of the scoop
    /// and one corner badge (icon + number) per status. Badge positions are set in the scene
    /// (e.g. status 1 bottom-right, status 2 bottom-left); unused badges are hidden.
    /// Drawn on its own canvas above the neighboring scoops (below the hover ring and the dragged scoop).
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public class ScoopBadgesView : MonoBehaviour
    {
        [System.Serializable]
        public struct Badge
        {
            public Image icon;
            public TMP_Text value;
        }

        [Tooltip("Like number shown in the middle of the scoop")]
        [SerializeField] TMP_Text likeLabel;
        [Tooltip("One badge per status, in the order of the flavor's statuses (extra statuses are not shown)")]
        [SerializeField] Badge[] statusBadges;
        [SerializeField] StatusIconCatalog statusIcons;
        [Tooltip("Above every resting scoop (1-6), below the hover ring (40), the drop rings (50) and the dragged scoop (100)")]
        [SerializeField] int sortingOrder = 30;

        Canvas canvas;
        BattleConfig battleConfig;

        // read lazily: Show can run while this object is still inactive (Awake not called yet)
        BattleConfig Config
        {
            get
            {
                if (battleConfig == null)
                {
                    var session = Flow.GameSession.Instance;
                    if (session != null && session.Settings != null) battleConfig = session.Settings.battleConfig;
                }
                return battleConfig;
            }
        }

        // a Canvas loses its sorting override while inactive: set it every time the badges appear
        void OnEnable()
        {
            if (canvas == null) canvas = GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingLayerID = canvas.rootCanvas.sortingLayerID;
            canvas.sortingOrder = sortingOrder;
        }

        public void Show(ScoopInstance scoop)
        {
            if (likeLabel != null) likeLabel.text = scoop.Like.ToString();

            var statuses = scoop.Data.onLickStatuses;
            for (int i = 0; i < statusBadges.Length; i++)
            {
                bool used = i < statuses.Count;
                statusBadges[i].icon.gameObject.SetActive(used);
                if (!used) continue;
                statusBadges[i].icon.sprite = statusIcons != null ? statusIcons.IconFor(statuses[i].status) : null;
                // what a lick really applies at this level, with the Grow bonus (same number as the detail card)
                var status = statuses[i].status;
                ScoopStat? stat = ScoopEffects.StatOf(status);
                int bonus = stat.HasValue ? scoop.Growth(stat.Value) : 0;
                statusBadges[i].value.text = status == StatusType.Shift
                    ? StatusText.EffectiveAmount(status, statuses[i].amount, scoop.Level, Config).ToString()
                    : ScoopEffects.StatusAmount(scoop.Data, status, scoop.Level, bonus, Config).ToString();
            }
        }
    }
}

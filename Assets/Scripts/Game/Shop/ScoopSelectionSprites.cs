using UnityEngine;

namespace ScoopBattle.UI
{
    /// <summary>
    /// UI_ScoopSelect sprites (24x24, same canvas as the scoop sprites: an Image of 24x24 centered on the scoop
    /// lines up at any scale). Set once on the ShopController and shared by every card and slot.
    /// </summary>
    [System.Serializable]
    public class ScoopSelectionSprites
    {
        [Tooltip("Thin ring while the pointer is over a scoop")]
        public Sprite hover;
        [Tooltip("Gold arcs while the scoop is pressed or dragged, looped")]
        public Sprite[] select;
        public float selectFrameTime = 0.3f;
        [Tooltip("Dashed ring on the slot under the dragged scoop: the drop is allowed")]
        public Sprite targetOk;
        [Tooltip("Dashed ring on the slot under the dragged scoop: the drop is not allowed")]
        public Sprite targetNo;

        /// <summary>Select frame for the given time (unscaled seconds since the selection started).</summary>
        public Sprite SelectFrame(float time)
        {
            if (select == null || select.Length == 0) return null;
            int frame = selectFrameTime > 0f ? (int)(time / selectFrameTime) % select.Length : 0;
            return select[frame];
        }
    }
}

using ScoopBattle.Core;

using UnityEngine;

namespace ScoopBattle.UI
{
    /// <summary>Read-only access to the battle views and events the tutorial needs (see TutorialDirector).</summary>
    public partial class BattleController
    {
        /// <summary>The judges swapped seats.</summary>
        public event System.Action TutorialShifted;

        public bool IsBattleFinished => sim != null && sim.IsFinished;

        public RectTransform PlayerBarRect => playerBar != null ? (RectTransform)playerBar.transform : null;
        public RectTransform OpponentBarRect => opponentBar != null ? (RectTransform)opponentBar.transform : null;
        public RectTransform TargetLabelRect => targetLabel != null ? (RectTransform)targetLabel.transform : null;
        /// <summary>The scoops on the player's cone (the cone view itself covers the whole screen).</summary>
        public System.Collections.Generic.IEnumerable<RectTransform> PlayerScoopRects()
        {
            if (playerCone == null) yield break;
            int slots = ((IEffectArrowCone)playerCone).SlotCount;
            for (int i = 0; i < slots; i++)
                if (playerCone.ScoopAt(i) != null) yield return playerCone.GetSpot(i);
        }

        /// <summary>The judge sitting at a seat right now (they swap on a Shift).</summary>
        public RectTransform JudgeRectAt(BattleSide seat) =>
            sim != null ? (RectTransform)ViewOf(sim.JudgeAt(seat)).transform : null;
    }
}

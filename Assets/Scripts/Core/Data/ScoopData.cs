using System.Collections.Generic;

using UnityEngine;

namespace ScoopBattle.Core
{
    /// <summary>Flavor definition asset.</summary>
    [CreateAssetMenu(menuName = "ScoopBattle/Scoop", fileName = "Scoop_")]
    public class ScoopData : ScriptableObject
    {
        [Tooltip("Stable identifier saved in team snapshots. Never change it once published")]
        public string id;

        [Header("Presentation")]
        public string displayName;
        [TextArea] public string description;
        [Tooltip("Scoop sprite (cone, tub, cards). If empty, a generic one tinted with Color is used")]
        public Sprite sprite;
        [Tooltip("Sprite shown inside the shop case. If empty, a generic one tinted with Color is used")]
        public Sprite caseSprite;
        [Tooltip("Placeholder color until sprites are ready")]
        public Color color = Color.white;

        [Header("Shop")]
        [Tooltip("Coins to buy one scoop of this flavor")]
        [Min(0)] public int cost = 3;
        public ScoopFamily family;
        [Range(1, 3)] public int tier = 1;

        [Header("Combat")]
        [Tooltip("Liking given on each lick (level 1)")]
        [Min(0)] public int like = 2;
        [Tooltip("Seconds between licks")]
        [Min(0.1f)] public float cooldown = 2f;
        [Tooltip("Statuses applied to the judge on each lick")]
        public List<StatusApplication> onLickStatuses = new List<StatusApplication>();

        [Header("Effects")]
        [Tooltip("Optional triggered effects (On Battle Start / On Lick / On Shift / On Victory / On Defeat). " +
                 "Their text on the cards is generated from these, so keep the description for the flavor only")]
        public List<ScoopEffect> effects = new List<ScoopEffect>();

        void OnValidate()
        {
            if (effects == null) return;
            foreach (var e in effects)
                if (!ScoopEffects.IsValid(e))
                    Debug.LogWarning($"[{name}] On {e.trigger} only Grow and Coin work (there are no licks after the battle): {e.action} is ignored.", this);
        }
    }
}

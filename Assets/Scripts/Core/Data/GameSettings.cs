using UnityEngine;

namespace ScoopBattle.Core
{
    [CreateAssetMenu(menuName = "ScoopBattle/Game Settings", fileName = "GameSettings")]
    public class GameSettings : ScriptableObject
    {
        public const string ResourcePath = "GameSettings";

        public ShopConfig shopConfig;
        public ScoopDatabase scoopDatabase;
        public BattleConfig battleConfig;
        public OpponentDatabase opponentDatabase;

        [Header("Scenes")]
        public string startScene = "Start";
        public string shopScene = "Shop";
        public string battleScene = "Battle";

        [Header("Scene transitions")]
        [Tooltip("Seconds the screen and the music take to fade out before the next scene loads")]
        [Min(0f)] public float fadeOutDuration = 0.5f;
        [Tooltip("Seconds the screen stays covered after the scene has loaded")]
        [Min(0f)] public float fadeHoldDuration = 0.1f;
        [Tooltip("Seconds the new scene takes to fade in")]
        [Min(0f)] public float fadeInDuration = 0.6f;
        [Tooltip("Color covering the screen between two scenes")]
        public Color fadeColor = new Color32(252, 246, 229, 255);
        [Tooltip("Shop -> battle transition (VersusIntro prefab). Empty = plain fade")]
        public GameObject versusIntroPrefab;
    }
}

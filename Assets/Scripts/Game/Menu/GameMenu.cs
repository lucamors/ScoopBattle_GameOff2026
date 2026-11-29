using DG.Tweening;

using ScoopBattle.Flow;

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Menu overlay of a scene (prefab GameMenu): the corner buttons, always in the top-left corner
    /// (gear = settings, book = recipe book), and the panels they open. Esc closes the open panel,
    /// or opens the settings when none is open.
    /// </summary>
    public class GameMenu : MonoBehaviour
    {
        [SerializeField] SettingsPanel settings;
        [SerializeField] RecipeBookPanel recipes;

        [Header("Corner")]
        [SerializeField] RectTransform corner;
        [SerializeField] Button settingsButton;
        [SerializeField] Button recipesButton;
        [Tooltip("Show the book in the corner (off on the title screen, which has its own button)")]
        [SerializeField] bool showRecipesButton = true;
        [Tooltip("The corner starts hidden: someone calls RevealCorner (e.g. the title screen after its intro)")]
        [SerializeField] bool hideCornerAtStart;

        static GameMenu current;

        /// <summary>Whether a menu panel is open (the scene under it must ignore its own shortcuts).</summary>
        public static bool AnyOpen => current != null && current.IsAnyOpen;

        public static void OpenRecipesFromAnywhere()
        {
            if (current != null) current.OpenRecipes();
        }

        bool IsAnyOpen => (settings != null && settings.IsOpen) || (recipes != null && recipes.IsOpen);

        void Awake()
        {
            current = this;
            if (settingsButton != null) settingsButton.onClick.AddListener(OpenSettings);
            if (recipesButton != null)
            {
                recipesButton.onClick.AddListener(OpenRecipes);
                recipesButton.gameObject.SetActive(showRecipesButton);
            }
            if (corner != null && hideCornerAtStart) corner.localScale = Vector3.zero;
        }

        void OnDestroy()
        {
            if (current == this) current = null;
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame) return;
            if (PlayerNameTag.BlocksEscape) return;   // Esc cancels the name being typed on the title screen
            if (recipes != null && recipes.IsOpen) recipes.Close();
            else if (settings != null && settings.IsOpen) settings.Close();
            else OpenSettings();
        }

        public void OpenSettings()
        {
            if (settings == null || SceneFader.IsBusy || IsAnyOpen) return;
            settings.Open();
        }

        public void OpenRecipes()
        {
            if (recipes == null || SceneFader.IsBusy || IsAnyOpen) return;
            recipes.Open();
        }

        /// <summary>The corner buttons pop in (they start hidden when <c>hideCornerAtStart</c> is on).</summary>
        public void RevealCorner(float delay = 0f)
        {
            if (corner == null) return;
            corner.DOKill();
            corner.localScale = Vector3.zero;
            corner.DOScale(1f, 0.3f).SetDelay(delay).SetEase(Ease.OutBack, 2.5f).SetUpdate(true).SetLink(gameObject);
        }
    }
}

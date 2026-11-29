using ScoopBattle.Online;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// The player's name on the title screen, next to the gear, with a pencil to change it.
    /// Pencil (or a click on the name) = edit; Enter or a click elsewhere = save; Esc = keep the old name.
    /// The box fits the name; the pencil hides while typing.
    /// </summary>
    public class PlayerNameTag : MonoBehaviour
    {
        [SerializeField] TMP_InputField input;
        [SerializeField] Button editButton;
        [Tooltip("Pixels of padding around the name inside the box (left + right)")]
        [SerializeField] float padding = 9f;
        [SerializeField] float minWidth = 32f;

        static bool editing;
        static int endFrame = -10;

        /// <summary>True while the name is being typed (and the frame after): Esc belongs to the name box, not to the menu.</summary>
        public static bool BlocksEscape => editing || Time.frameCount - endFrame <= 1;

        RectTransform box;

        void Awake()
        {
            box = (RectTransform)input.transform;
            input.characterLimit = PlayerProfile.MaxNameLength;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.restoreOriginalTextOnEscape = true;
            input.onValidateInput = (text, index, c) => PlayerProfile.IsAllowed(c) ? c : '\0';
            input.onSelect.AddListener(_ => SetEditing(true));
            input.onValueChanged.AddListener(_ => Fit());
            input.onEndEdit.AddListener(Save);
            if (editButton != null) editButton.onClick.AddListener(Edit);
        }

        void OnEnable()
        {
            PlayerProfile.Changed += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            PlayerProfile.Changed -= Refresh;
            if (editing) SetEditing(false);
        }

        void Edit()
        {
            if (GameMenu.AnyOpen) return;
            input.Select();
            input.ActivateInputField();
        }

        void Save(string value)
        {
            PlayerProfile.DisplayName = value;   // empty or invalid input keeps the previous name
            SetEditing(false);
            Refresh();
        }

        void SetEditing(bool on)
        {
            editing = on;
            if (!on) endFrame = Time.frameCount;
            if (editButton != null) editButton.gameObject.SetActive(!on);
            Fit();
        }

        void Refresh()
        {
            if (editing) return;
            input.SetTextWithoutNotify(PlayerProfile.DisplayName);
            Fit();
        }

        // while typing the box keeps room for the longest name, so it doesn't jump at every key
        void Fit()
        {
            var text = input.textComponent;
            string sample = editing ? new string('W', PlayerProfile.MaxNameLength) : input.text;
            float w = Mathf.Ceil(text.GetPreferredValues(sample).x + padding);
            box.sizeDelta = new Vector2(Mathf.Max(minWidth, w), box.sizeDelta.y);
        }
    }
}

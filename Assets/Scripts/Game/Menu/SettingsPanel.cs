using System.Globalization;

using ScoopBattle.Audio;
using ScoopBattle.Flow;
using ScoopBattle.Online;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Settings window (opened from the gear in the screen corner, or Esc): player name and
    /// music / sound effect volumes, saved at once. During a run it also offers to quit to the title screen
    /// (two clicks: the button asks for confirmation first).
    /// </summary>
    public class SettingsPanel : MenuPanel
    {
        [Header("Player name")]
        [Tooltip("Name other players see when they face your team")]
        [SerializeField] TMP_InputField nameInput;

        [Header("Music")]
        [SerializeField] Slider musicSlider;
        [SerializeField] TMP_Text musicValue;

        [Header("Sound effects")]
        [SerializeField] Slider sfxSlider;
        [SerializeField] TMP_Text sfxValue;
        [Tooltip("Optional: played when the SFX slider moves, at the new volume")]
        [SerializeField] AudioClip sfxPreview;
        [SerializeField] AudioSource previewSource;

        [Header("Quit the run (only during a run)")]
        [SerializeField] Button quitRunButton;
        [SerializeField] TMP_Text quitRunLabel;
        [SerializeField] string quitRunText = "MAIN MENU";
        [SerializeField] string confirmText = "SURE?";
        [Tooltip("Seconds the button waits for the second click")]
        [SerializeField] float confirmTime = 3f;
        [Tooltip("Optional: the window loses this many pixels of height when the quit button is hidden")]
        [SerializeField] RectTransform resizedWindow;
        [SerializeField] float heightWithoutQuit = 22f;

        float confirmUntil = -1f;

        // "Replay tutorial" box: built from code under the sound rows (no scene edit), ticks TutorialSettings
        const float TutorialRowHeight = 20f;
        Image tutorialBox;
        Sprite tutorialOn;
        Sprite tutorialOff;

        protected override void Awake()
        {
            base.Awake();
            SetupName();
            Setup(musicSlider, v =>
            {
                AudioVolumes.Music = v;
                Show(musicValue, v);
            });
            Setup(sfxSlider, v =>
            {
                AudioVolumes.Sfx = v;
                Show(sfxValue, v);
                if (sfxPreview != null && previewSource != null)
                    previewSource.PlayOneShot(sfxPreview, AudioVolumes.SfxGain);
            });
            if (quitRunButton != null) quitRunButton.onClick.AddListener(QuitRun);
            BuildTutorialRow();
        }

        void BuildTutorialRow()
        {
            if (sfxSlider == null) return;
            Transform parent = sfxSlider.transform.parent;
            Transform labelSource = parent.Find("SfxLabel");
            tutorialOn = Resources.Load<Sprite>("Tutorial/UI_CheckBox_on");
            tutorialOff = Resources.Load<Sprite>("Tutorial/UI_CheckBox_off");
            if (labelSource == null || tutorialOn == null || tutorialOff == null) return;

            // label, copied from the "SFX" one
            var label = Instantiate(labelSource.gameObject, parent).GetComponent<RectTransform>();
            label.name = "TutorialLabel";
            label.anchoredPosition = new Vector2(14f, -86f);
            label.sizeDelta = new Vector2(110f, label.sizeDelta.y);
            var labelText = label.GetComponent<TMP_Text>();
            if (labelText != null)
            {
                labelText.text = "REPLAY TUTORIAL";
                labelText.raycastTarget = false;
            }

            // a click anywhere on the row ticks the box
            var hitGo = new GameObject("TutorialToggle", typeof(RectTransform), typeof(Image));
            var hit = (RectTransform)hitGo.transform;
            hit.SetParent(parent, false);
            hit.anchorMin = hit.anchorMax = new Vector2(0f, 1f);
            hit.pivot = new Vector2(0f, 1f);
            hit.anchoredPosition = new Vector2(11f, -85f);
            hit.sizeDelta = new Vector2(150f, 15f);
            var hitImage = hitGo.GetComponent<Image>();
            hitImage.color = new Color(0f, 0f, 0f, 0f);

            var boxGo = new GameObject("Box", typeof(RectTransform), typeof(Image));
            var boxRect = (RectTransform)boxGo.transform;
            boxRect.SetParent(hit, false);
            boxRect.anchorMin = boxRect.anchorMax = new Vector2(0f, 1f);
            boxRect.pivot = new Vector2(0f, 1f);
            boxRect.anchoredPosition = new Vector2(129f, -2f);
            boxRect.sizeDelta = new Vector2(11f, 11f);
            tutorialBox = boxGo.GetComponent<Image>();
            tutorialBox.raycastTarget = false;

            var button = hitGo.AddComponent<Button>();
            button.targetGraphic = tutorialBox;
            var colors = button.colors;
            colors.highlightedColor = new Color(1f, 0.92f, 0.7f, 1f);
            colors.pressedColor = new Color(0.85f, 0.75f, 0.6f, 1f);
            colors.selectedColor = Color.white;
            button.colors = colors;
            button.onClick.AddListener(() =>
            {
                TutorialSettings.Enabled = !TutorialSettings.Enabled;
                RefreshTutorialBox();
            });

            // the quit button and the window make room for the new row
            if (quitRunButton != null) ((RectTransform)quitRunButton.transform).anchoredPosition += new Vector2(0f, -TutorialRowHeight);
            RefreshTutorialBox();
        }

        void RefreshTutorialBox()
        {
            if (tutorialBox != null) tutorialBox.sprite = TutorialSettings.Enabled ? tutorialOn : tutorialOff;
        }

        protected override void OnOpening()
        {
            if (nameInput != null) nameInput.SetTextWithoutNotify(PlayerProfile.DisplayName);
            if (musicSlider != null) musicSlider.SetValueWithoutNotify(Mathf.Round(AudioVolumes.Music * 10f));
            if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(Mathf.Round(AudioVolumes.Sfx * 10f));
            Show(musicValue, AudioVolumes.Music);
            Show(sfxValue, AudioVolumes.Sfx);

            bool inRun = GameSession.Instance != null && GameSession.Instance.HasRun;
            if (quitRunButton != null) quitRunButton.gameObject.SetActive(inRun);
            if (resizedWindow != null)
            {
                if (fullHeight < 0f) fullHeight = resizedWindow.sizeDelta.y + (tutorialBox != null ? TutorialRowHeight : 0f);
                // the window is anchored by its top edge: it shrinks from the bottom
                resizedWindow.sizeDelta = new Vector2(resizedWindow.sizeDelta.x, inRun ? fullHeight : fullHeight - heightWithoutQuit);
            }
            RefreshTutorialBox();
            ResetConfirm();
        }

        float fullHeight = -1f;

        protected override void OnClosing()
        {
            if (nameInput != null) SaveName(nameInput.text);
            ResetConfirm();
        }

        void Update()
        {
            if (confirmUntil > 0f && Time.unscaledTime > confirmUntil) ResetConfirm();
        }

        // sliders go 0..10 in whole steps (10% each): chunky, like the pixel art
        static void Setup(Slider slider, System.Action<float> changed)
        {
            if (slider == null) return;
            slider.minValue = 0f;
            slider.maxValue = 10f;
            slider.wholeNumbers = true;
            slider.onValueChanged.AddListener(v => changed(v / 10f));
        }

        static void Show(TMP_Text label, float value)
        {
            if (label != null) label.text = Mathf.RoundToInt(value * 100f).ToString(CultureInfo.InvariantCulture) + "%";
        }

        void SetupName()
        {
            if (nameInput == null) return;
            nameInput.characterLimit = PlayerProfile.MaxNameLength;
            nameInput.lineType = TMP_InputField.LineType.SingleLine;
            nameInput.onValidateInput = (text, index, c) => PlayerProfile.IsAllowed(c) ? c : '\0';
            nameInput.onEndEdit.AddListener(SaveName);
        }

        void SaveName(string value)
        {
            PlayerProfile.DisplayName = value;
            nameInput.SetTextWithoutNotify(PlayerProfile.DisplayName);   // shows the cleaned name (or the old one if empty)
        }

        // ---------- Quit the run ----------

        void QuitRun()
        {
            if (SceneFader.IsBusy) return;
            if (confirmUntil < 0f)
            {
                confirmUntil = Time.unscaledTime + confirmTime;
                if (quitRunLabel != null) quitRunLabel.text = confirmText;
                return;
            }
            var session = GameSession.Instance;
            Close();
            session.EndRun();
            session.GoToStart();
        }

        void ResetConfirm()
        {
            confirmUntil = -1f;
            if (quitRunLabel != null) quitRunLabel.text = quitRunText;
        }
    }
}

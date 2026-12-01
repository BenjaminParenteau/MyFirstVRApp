using HighStakes.Environment;
using HighStakes.Environment.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

namespace HighStakes.UI
{
    /// <summary>
    /// The start screen in MVP_Main: a small dark lobby with the title hologram and a console table. The player picks
    /// how to move and turn (the two comfort choices first-time VR players need before taking a step), then presses
    /// START NIGHT; <see cref="SceneFlow.Begin"/> fades out, loads the casino, and this hides the lobby and puts the rig
    /// at the casino's start. The same choices stay in the notebook's SETTINGS spread.
    /// </summary>
    public sealed class StartScreen : MonoBehaviour
    {
        [Tooltip("The lobby (floor, rail, hologram, console), hidden once the casino has loaded.")]
        [SerializeField] GameObject lobby;
        [Tooltip("Where the rig stands when the night starts (the casino's start).")]
        [SerializeField] Transform startPoint;
        [SerializeField] TMP_Text moveLabel;
        [SerializeField] TMP_Text turnLabel;
        [SerializeField] TMP_Text noteText;
        [Tooltip("The 'which stick does what' line on the title hologram; follows the MOVE choice.")]
        [SerializeField] TMP_Text controlsText;

        ComfortSettings settings;

        void OnEnable()
        {
            settings = ComfortSettings.Instance != null ? ComfortSettings.Instance : FindFirstObjectByType<ComfortSettings>();
            if (settings != null) settings.Changed += OnChanged;
            Refresh(-1);
        }

        // ComfortSettings loads the saved choices in its own Awake, which may run after this OnEnable.
        void Start() => Refresh(-1);

        void OnDisable()
        {
            if (settings != null) settings.Changed -= OnChanged;
        }

        // The notebook's SETTINGS rows change the same choices; keep the console's labels in step.
        void OnChanged(ComfortChoices _) => Refresh(-1);

        public void ToggleMove() => Press(SettingsLogic.Move);

        public void ToggleTurn() => Press(SettingsLogic.Turn);

        void Press(int row)
        {
            Soundscape.Play("ui.start.select");
            if (settings != null) settings.Toggle(row);   // raises Changed -> Refresh(-1); the line below adds the note
            Refresh(row);
        }

        public void StartNight()
        {
            var flow = SceneFlow.Instance;
            if (flow == null) return;
            bool started = flow.Begin(() =>
            {
                DoorPortal.MoveRig(startPoint);
                lobby.SetActive(false);
            });
            if (started) Soundscape.Play("ui.start.confirm");   // a second pull during the fade stays quiet
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void Refresh(int pressed)
        {
            var choices = settings != null ? settings.Choices : SettingsLogic.Default;
            moveLabel.text = SettingsLogic.Label(choices, SettingsLogic.Move);
            turnLabel.text = SettingsLogic.Label(choices, SettingsLogic.Turn);
            noteText.text = pressed >= 0 ? SettingsLogic.Describe(choices, pressed)
                : "Choose how you move and turn, then press START NIGHT.";
            if (controlsText != null) controlsText.text = SettingsLogic.HowToMove(choices, XRSettings.isDeviceActive);
        }
    }
}

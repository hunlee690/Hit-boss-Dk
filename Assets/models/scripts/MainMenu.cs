using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using HitBoss.Multiplayer;
using HitBoss.Items;
using TMPro;

[DefaultExecutionOrder(-50)]
public class MainMenu : MonoBehaviour
{
    public GameObject mainMenu, customizeMenu, shopMenu, gamePassMenu, spinMenu, settingsMenu;
    public Button customizeButton, playButton, customizeBackButton;
    public Button shopButton, coinShopButton, gemShopButton, gamePassButton, dailySpinButton, gemSpinButton, settingsButton;
    public Button shopBackButton, gamePassBackButton, spinBackButton, settingsBackButton;
    public Button[] shopCategoryButtons;
    public TMP_Text shopStatus, spinTitle;
    public ShopManager itemShop;
    public SpinManager spinManager;
    public Slider masterVolume, musicVolume, effectsVolume;
    public Toggle fullscreenToggle;
    public Button qualityButton;
    public TMP_Text qualityLabel;
    public GameObject playerSetup;
    public PlayerController playerController;
    public PlayerCamera playerCamera;
    public PlayerCustomizationManager customizationManager;
    public RoomMenuController roomMenuController;
    [SerializeField] GameObject playModesMenu;
    [SerializeField] Button championRaceButton, playModesBackButton;
    [SerializeField] PlayModeOption[] playModeOptions;
    [System.Serializable]
    sealed class PlayModeOption
    {
        public RoundMode mode;
        public Button button;
    }
    public Transform playerModel;
    public float rotateSpeed = .25f;
    [SerializeField] AudioClip buttonClickSound;

    bool spinOpenedFromShop;
    readonly HashSet<Button> soundButtons = new HashSet<Button>();
    readonly List<Button> buttonBuffer = new List<Button>();
    AudioSource buttonAudio;
    float nextButtonScan;

    void Awake()
    {
        if (playerController != null)
        {
            playerController.enabled = false;
            var body = playerController.GetComponent<Rigidbody>();
            if (body != null) { body.isKinematic = true; body.useGravity = false; }
        }
        if (playerCamera != null)
        {
            playerCamera.enabled = false;
            var camera = playerCamera.GetComponent<Camera>(); if (camera != null) camera.enabled = false;
            var listener = playerCamera.GetComponent<AudioListener>(); if (listener != null) listener.enabled = false;
        }
        if (playerSetup != null) { playerSetup.transform.SetParent(null); DontDestroyOnLoad(playerSetup); }
    }

    void Start()
    {
        if (customizationManager != null) customizationManager.InitializeCustomization();
        if (customizeButton != null) customizeButton.onClick.AddListener(OpenCustomization);
        if (customizeBackButton != null) customizeBackButton.onClick.AddListener(OpenMainMenu);
        Bind(playButton, OpenPlayModes);
        Bind(playModesBackButton, OpenMainMenu);
        Bind(championRaceButton, () => StartOnlineMatch(null));
        if (playModeOptions != null)
            foreach (var option in playModeOptions)
                if (option != null) Bind(option.button, () => StartOnlineMatch(option.mode));
        Bind(shopButton, OpenShop); Bind(coinShopButton, OpenShop); Bind(gemShopButton, OpenGemShop);
        Bind(gamePassButton, OpenGamePass); Bind(dailySpinButton, () => OpenSpin("DAILY SPIN"));
        Bind(gemSpinButton, () => OpenSpin("FREE GEM SPIN")); Bind(settingsButton, OpenSettings);
        Bind(shopBackButton, OpenMainMenu); Bind(gamePassBackButton, OpenMainMenu);
        if (spinBackButton != null)
        {
            spinBackButton.onClick.RemoveAllListeners();
            spinBackButton.onClick.AddListener(CloseSpin);
        }
        Bind(settingsBackButton, OpenMainMenu);

        if (shopCategoryButtons != null)
            for (int i = 0; i < shopCategoryButtons.Length; i++)
            {
                int index = i;
                Bind(shopCategoryButtons[i], () => SelectShopSection(index));
            }

        SetupSettings();

        OpenMainMenu();
    }

    void LateUpdate()
    {
        if (buttonClickSound == null || Time.unscaledTime < nextButtonScan) return;
        nextButtonScan = Time.unscaledTime + .25f;
        soundButtons.RemoveWhere(button => button == null);
        foreach (var root in gameObject.scene.GetRootGameObjects())
        {
            root.GetComponentsInChildren(true, buttonBuffer);
            foreach (var button in buttonBuffer)
            {
                if (!soundButtons.Add(button)) continue;
                button.onClick.AddListener(PlayButtonSound);
            }
        }
    }

    void PlayButtonSound()
    {
        if (buttonAudio == null)
        {
            buttonAudio = gameObject.AddComponent<AudioSource>();
            buttonAudio.playOnAwake = false;
            buttonAudio.spatialBlend = 0f;
        }
        buttonAudio.PlayOneShot(buttonClickSound, PlayerPrefs.GetFloat("settings.effects", 1f));
    }

    void OnDestroy()
    {
        foreach (var button in soundButtons)
            if (button != null) button.onClick.RemoveListener(PlayButtonSound);
    }

    public void OpenMainMenu() => SetMenu(mainMenu);
    public void OpenCustomization() { SetMenu(customizeMenu); if (customizationManager != null) customizationManager.ShowHeadAccessories(); }
    public void OpenShop() { SetMenu(shopMenu); SelectShopSection(3); }
    void OpenGemShop() { SetMenu(shopMenu); itemShop?.OpenGemPacks(); }
    public void OpenGamePass() => SetMenu(gamePassMenu);
    public void OpenSpin(string title) { spinOpenedFromShop = false; SetMenu(spinMenu); if (spinTitle != null) spinTitle.text = title; spinManager?.Open(title); }
    public void OpenSpin(int spinIndex) { spinOpenedFromShop = true; SetMenu(spinMenu); spinManager?.OpenSpin(spinIndex); }
    public void CloseSpin()
    {
        if (spinOpenedFromShop) SetMenu(shopMenu);
        else OpenMainMenu();
    }
    public void OpenSettings() => SetMenu(settingsMenu);
    public void HideAllMenus() => SetMenu(null, false);

    static void Bind(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button != null) button.onClick.AddListener(action);
    }

    void SetMenu(GameObject menu, bool closeRoomUI = true)
    {
        if (closeRoomUI && roomMenuController != null) roomMenuController.HideRoomUI();
        if (mainMenu != null) mainMenu.SetActive(menu == mainMenu);
        if (customizeMenu != null) customizeMenu.SetActive(menu == customizeMenu);
        if (shopMenu != null) shopMenu.SetActive(menu == shopMenu);
        if (gamePassMenu != null) gamePassMenu.SetActive(menu == gamePassMenu);
        if (spinMenu != null) spinMenu.SetActive(menu == spinMenu);
        if (settingsMenu != null) settingsMenu.SetActive(menu == settingsMenu);
        if (playModesMenu != null) playModesMenu.SetActive(menu == playModesMenu);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void SelectShopSection(int index)
    {
        if (index == 0) { itemShop?.OpenSpins(ShopCurrency.Gems); return; }
        if (index == 1) { itemShop?.OpenSpins(ShopCurrency.Coins); return; }
        if (index == 3) { itemShop?.Open(); return; }
        itemShop?.OpenGemPacks();
    }

    void SetupSettings()
    {
        float master = PlayerPrefs.GetFloat("settings.master", 1);
        float music = PlayerPrefs.GetFloat("settings.music", .8f);
        float effects = PlayerPrefs.GetFloat("settings.effects", 1);

        if (masterVolume != null)
        {
            masterVolume.SetValueWithoutNotify(master);
            masterVolume.onValueChanged.AddListener(v => { AudioListener.volume = v; PlayerPrefs.SetFloat("settings.master", v); });
        }

        if (musicVolume != null)
        {
            musicVolume.SetValueWithoutNotify(music);
            musicVolume.onValueChanged.AddListener(v => PlayerPrefs.SetFloat("settings.music", v));
        }

        if (effectsVolume != null)
        {
            effectsVolume.SetValueWithoutNotify(effects);
            effectsVolume.onValueChanged.AddListener(v => PlayerPrefs.SetFloat("settings.effects", v));
        }

        AudioListener.volume = master;

        if (fullscreenToggle != null)
        {
            fullscreenToggle.SetIsOnWithoutNotify(Screen.fullScreen);
            fullscreenToggle.onValueChanged.AddListener(v => Screen.fullScreen = v);
        }

        if (qualityButton != null)
        {
            RefreshQualityLabel();
            qualityButton.onClick.AddListener(() =>
            {
                QualitySettings.SetQualityLevel((QualitySettings.GetQualityLevel() + 1) % QualitySettings.names.Length, true);
                RefreshQualityLabel();
            });
        }
    }

    void RefreshQualityLabel()
    {
        if (qualityLabel != null && QualitySettings.names.Length > 0)
            qualityLabel.text = QualitySettings.names[QualitySettings.GetQualityLevel()];
    }

    public void OpenPlayModes()
    {
        if (RoomManager.Instance?.Room != null)
        {
            RoomManager.Instance.SetStatus("Leave your current room before finding another match.");
            roomMenuController?.Open();
            return;
        }
        if (playModesMenu != null)
        {
            SetMenu(playModesMenu);
            playModesMenu.transform.SetAsLastSibling();
        }
    }

    void StartOnlineMatch(RoundMode? challenge)
    {
        var rooms = roomMenuController != null
            ? roomMenuController
            : FindFirstObjectByType<RoomMenuController>();

        if (RoomManager.Instance?.Room != null)
        {
            RoomManager.Instance.SetStatus("Leave your current room before finding another match.");
            rooms?.Open();
            return;
        }

        var mode = RoomManager.Instance?.modes?.FirstOrDefault(value => value != null);
        if (rooms != null && mode != null)
            rooms.FindOnlineMode(mode.sceneName, challenge);
        else
            RoomManager.Instance?.SetStatus("Matchmaking menu is not ready yet.");
    }

    void Update()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (playerModel == null || Mouse.current == null || !Mouse.current.leftButton.isPressed) return;
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

        playerModel.Rotate(Vector3.up, -Mouse.current.delta.ReadValue().x * rotateSpeed, Space.World);
    }
}

using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Landscape on-screen joystick + interact button for Android / touch play.
/// Persists across Restaurant ↔ Kitchen; hidden on Main Menu and modal overlays.
/// Does not replace keyboard input — only feeds <see cref="MobileTouchInput"/>.
/// </summary>
public class MobileTouchControls : MonoBehaviour
{
    public static MobileTouchControls Instance { get; private set; }

    [SerializeField] private bool showInEditor = true;
    [SerializeField] private float joystickRadius = 78f;
    [SerializeField] private float knobRange = 54f;
    [SerializeField] private float interactButtonSize = 108f;

    private Canvas canvas;
    private RectTransform safeRoot;
    private GameObject gameplayRoot;
    private RectTransform joystickArea;
    private RectTransform knob;
    private Image interactImage;
    private TextMeshProUGUI interactLabel;
    private bool pointerHeld;
    private int pointerId = -1;
    private bool sceneHooked;
    private Color interactNormal = new Color(0.95f, 0.72f, 0.18f, 0.88f);
    private Color interactPressed = new Color(1f, 0.88f, 0.45f, 1f);
    private Color zoneColor = new Color(0.05f, 0.12f, 0.18f, 0.42f);
    private Color ringColor = new Color(0.95f, 0.85f, 0.55f, 0.55f);
    private Color knobColor = new Color(0.98f, 0.78f, 0.28f, 0.92f);

    public static MobileTouchControls EnsureExists()
    {
        if (Instance != null)
            return Instance;

        MobileTouchControls existing = FindFirstObjectByType<MobileTouchControls>();
        if (existing != null)
            return existing;

        GameObject go = new GameObject("MobileTouchControls");
        return go.AddComponent<MobileTouchControls>();
    }

    public static void TearDown()
    {
        if (Instance != null)
        {
            MobileTouchInput.SetControlsActive(false);
            DestroyImmediate(Instance.gameObject);
            Instance = null;
            return;
        }

        MobileTouchControls[] all = FindObjectsByType<MobileTouchControls>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null)
                DestroyImmediate(all[i].gameObject);
        }

        MobileTouchInput.SetControlsActive(false);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureEventSystem();
        BuildUi();
        HookScene();
        RefreshVisibility();
    }

    private void OnEnable()
    {
        HookScene();
    }

    private void OnDisable()
    {
        UnhookScene();
        MobileTouchInput.ClearMoveAxis();
        MobileTouchInput.SetControlsActive(false);
    }

    private void OnDestroy()
    {
        UnhookScene();
        if (Instance == this)
            Instance = null;
        MobileTouchInput.SetControlsActive(false);
    }

    private void Update()
    {
        RefreshVisibility();
    }

    private void HookScene()
    {
        if (sceneHooked)
            return;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        sceneHooked = true;
    }

    private void UnhookScene()
    {
        if (!sceneHooked)
            return;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        sceneHooked = false;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "MainMenu")
        {
            TearDown();
            return;
        }

        // Always clear stick/axis on scene change. Players typically hold a direction
        // while walking into a door; without a reset that axis persists and can pin
        // them against a wall at the destination spawn (e.g. Kitchen left side).
        ResetInputState();
        RefreshVisibility();
    }

    /// <summary>
    /// Clears held pointer state, knob position, and <see cref="MobileTouchInput"/> axis.
    /// Safe to call during scene transitions.
    /// </summary>
    public void ResetInputState()
    {
        pointerHeld = false;
        pointerId = -1;
        MobileTouchInput.ClearMoveAxis();
        ResetKnob();
        SetInteractVisual(false);

        if (joystickArea != null)
        {
            MobileVirtualJoystick stick = joystickArea.GetComponent<MobileVirtualJoystick>();
            if (stick != null)
                stick.ForceRelease();
        }
    }

    private bool ShouldShowControls()
    {
        string scene = SceneManager.GetActiveScene().name;
        if (scene != "Restaurant" && scene != "Kitchen")
            return false;

        if (!IsTouchPreferred())
            return false;

        if (GamePauseController.Instance != null && GamePauseController.Instance.IsPaused)
            return false;

        if (GameOverUI.Instance != null && GameOverUI.Instance.IsVisible)
            return false;

        if (LevelCompleteUI.Instance != null && LevelCompleteUI.Instance.IsVisible)
            return false;

        return true;
    }

    private bool IsTouchPreferred()
    {
        if (Application.isMobilePlatform)
            return true;
#if UNITY_EDITOR
        return showInEditor;
#else
        return Input.touchSupported;
#endif
    }

    private void RefreshVisibility()
    {
        bool show = ShouldShowControls();
        if (gameplayRoot != null && gameplayRoot.activeSelf != show)
            gameplayRoot.SetActive(show);

        MobileTouchInput.SetControlsActive(show);
        if (!show)
        {
            pointerHeld = false;
            pointerId = -1;
            MobileTouchInput.ClearMoveAxis();
            ResetKnob();
            SetInteractVisual(false);
        }
    }

    private void BuildUi()
    {
        canvas = gameObject.GetComponent<Canvas>();
        if (canvas == null)
            canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 80;

        if (gameObject.GetComponent<CanvasScaler>() == null)
        {
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        if (gameObject.GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();

        GameObject safeGo = new GameObject("SafeArea", typeof(RectTransform), typeof(SafeAreaFitter));
        safeGo.transform.SetParent(transform, false);
        safeRoot = safeGo.GetComponent<RectTransform>();
        safeRoot.anchorMin = Vector2.zero;
        safeRoot.anchorMax = Vector2.one;
        safeRoot.offsetMin = Vector2.zero;
        safeRoot.offsetMax = Vector2.zero;

        gameplayRoot = new GameObject("GameplayControls", typeof(RectTransform));
        gameplayRoot.transform.SetParent(safeRoot, false);
        RectTransform rootRt = gameplayRoot.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;

        BuildJoystick(gameplayRoot.transform);
        BuildInteractButton(gameplayRoot.transform);
    }

    private void BuildJoystick(Transform parent)
    {
        GameObject zoneGo = new GameObject(
            "JoystickZone",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(MobileVirtualJoystick));
        zoneGo.transform.SetParent(parent, false);
        joystickArea = zoneGo.GetComponent<RectTransform>();
        joystickArea.anchorMin = new Vector2(0f, 0f);
        joystickArea.anchorMax = new Vector2(0f, 0f);
        joystickArea.pivot = new Vector2(0.5f, 0.5f);
        joystickArea.sizeDelta = new Vector2(joystickRadius * 2.4f, joystickRadius * 2.4f);
        joystickArea.anchoredPosition = new Vector2(200f, 150f);

        Image zoneImg = zoneGo.GetComponent<Image>();
        zoneImg.sprite = UiWhiteSprite.Sprite;
        zoneImg.color = zoneColor;
        zoneImg.raycastTarget = true;

        GameObject ringGo = new GameObject("Ring", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        ringGo.transform.SetParent(joystickArea, false);
        RectTransform ringRt = ringGo.GetComponent<RectTransform>();
        ringRt.anchorMin = new Vector2(0.5f, 0.5f);
        ringRt.anchorMax = new Vector2(0.5f, 0.5f);
        ringRt.pivot = new Vector2(0.5f, 0.5f);
        ringRt.sizeDelta = new Vector2(joystickRadius * 2f, joystickRadius * 2f);
        ringRt.anchoredPosition = Vector2.zero;
        Image ringImg = ringGo.GetComponent<Image>();
        ringImg.sprite = UiWhiteSprite.Sprite;
        ringImg.color = ringColor;
        ringImg.raycastTarget = false;

        GameObject knobGo = new GameObject("Knob", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        knobGo.transform.SetParent(joystickArea, false);
        knob = knobGo.GetComponent<RectTransform>();
        knob.anchorMin = new Vector2(0.5f, 0.5f);
        knob.anchorMax = new Vector2(0.5f, 0.5f);
        knob.pivot = new Vector2(0.5f, 0.5f);
        knob.sizeDelta = new Vector2(72f, 72f);
        knob.anchoredPosition = Vector2.zero;
        Image knobImg = knobGo.GetComponent<Image>();
        knobImg.sprite = UiWhiteSprite.Sprite;
        knobImg.color = knobColor;
        knobImg.raycastTarget = false;

        MobileVirtualJoystick stick = zoneGo.GetComponent<MobileVirtualJoystick>();
        stick.Initialize(this, joystickArea, knob, knobRange);
    }

    private void BuildInteractButton(Transform parent)
    {
        GameObject btnGo = new GameObject(
            "InteractButton",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(Button));
        btnGo.transform.SetParent(parent, false);
        RectTransform rt = btnGo.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(1f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(interactButtonSize, interactButtonSize);
        rt.anchoredPosition = new Vector2(-150f, 150f);

        interactImage = btnGo.GetComponent<Image>();
        interactImage.sprite = UiWhiteSprite.Sprite;
        interactImage.color = interactNormal;
        interactImage.raycastTarget = true;

        Button button = btnGo.GetComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(OnInteractClicked);

        // Pressed visual via event triggers
        EventTrigger trigger = btnGo.AddComponent<EventTrigger>();
        AddTrigger(trigger, EventTriggerType.PointerDown, _ => SetInteractVisual(true));
        AddTrigger(trigger, EventTriggerType.PointerUp, _ => SetInteractVisual(false));
        AddTrigger(trigger, EventTriggerType.PointerExit, _ => SetInteractVisual(false));

        GameObject labelGo = new GameObject("Label", typeof(RectTransform));
        labelGo.transform.SetParent(btnGo.transform, false);
        RectTransform labelRt = labelGo.GetComponent<RectTransform>();
        labelRt.anchorMin = Vector2.zero;
        labelRt.anchorMax = Vector2.one;
        labelRt.offsetMin = Vector2.zero;
        labelRt.offsetMax = Vector2.zero;
        interactLabel = labelGo.AddComponent<TextMeshProUGUI>();
        interactLabel.text = "ACT";
        interactLabel.alignment = TextAlignmentOptions.Center;
        interactLabel.fontSize = 36f;
        interactLabel.fontStyle = FontStyles.Bold;
        interactLabel.color = new Color(0.12f, 0.08f, 0.04f, 1f);
        interactLabel.raycastTarget = false;
        if (LocalizationManager.Instance != null)
            LocalizationManager.Instance.ApplyStyle(interactLabel);
    }

    private static void AddTrigger(EventTrigger trigger, EventTriggerType type, UnityEngine.Events.UnityAction<BaseEventData> action)
    {
        EventTrigger.Entry entry = new EventTrigger.Entry();
        entry.eventID = type;
        entry.callback.AddListener(action);
        trigger.triggers.Add(entry);
    }

    private void OnInteractClicked()
    {
        if (!MobileTouchInput.ControlsActive)
            return;

        // Primary contextual station action (not Deliver — E-path handles delivery once).
        StationActionPanel panel = StationActionPanel.Instance;
        if (panel != null && panel.IsOpen && panel.CurrentMode != StationActionPanel.Mode.Deliver)
            panel.RequestAt(0);

        MobileTouchInput.NotifyInteractPressed();
    }

    private void SetInteractVisual(bool pressed)
    {
        if (interactImage != null)
            interactImage.color = pressed ? interactPressed : interactNormal;
    }

    public void ResetKnob()
    {
        if (knob != null)
            knob.anchoredPosition = Vector2.zero;
    }

    private static void EnsureEventSystem()
    {
        if (EventSystem.current != null)
            return;

        EventSystem existing = FindFirstObjectByType<EventSystem>();
        if (existing != null)
            return;

        GameObject es = new GameObject("EventSystem", typeof(EventSystem));
        // Prefer Input System UI module when available; fall back to standalone.
        System.Type inputModuleType = System.Type.GetType(
            "UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
        if (inputModuleType != null)
            es.AddComponent(inputModuleType);
        else
            es.AddComponent<StandaloneInputModule>();
    }
}

/// <summary>
/// Drag handler for the virtual joystick zone. Blocks raycasts so touches stay on UI.
/// </summary>
public class MobileVirtualJoystick : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
{
    private MobileTouchControls owner;
    private RectTransform area;
    private RectTransform knob;
    private float range;
    private bool held;
    private int pointerId = int.MinValue;

    public void Initialize(MobileTouchControls owner, RectTransform area, RectTransform knob, float range)
    {
        this.owner = owner;
        this.area = area;
        this.knob = knob;
        this.range = range;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (held)
            return;
        held = true;
        pointerId = eventData.pointerId;
        UpdateStick(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!held || eventData.pointerId != pointerId)
            return;
        UpdateStick(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!held || eventData.pointerId != pointerId)
            return;
        ForceRelease();
    }

    /// <summary>Clears held drag without requiring a matching pointer-up event.</summary>
    public void ForceRelease()
    {
        held = false;
        pointerId = int.MinValue;
        if (knob != null)
            knob.anchoredPosition = Vector2.zero;
        MobileTouchInput.ClearMoveAxis();
    }

    private void UpdateStick(PointerEventData eventData)
    {
        if (area == null)
            return;

        Vector2 local;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            area, eventData.position, eventData.pressEventCamera, out local);

        Vector2 clamped = Vector2.ClampMagnitude(local, range);
        if (knob != null)
            knob.anchoredPosition = clamped;

        Vector2 axis = range > 0.01f ? clamped / range : Vector2.zero;
        if (axis.sqrMagnitude < 0.02f)
            axis = Vector2.zero;
        MobileTouchInput.SetMoveAxis(axis);
    }
}

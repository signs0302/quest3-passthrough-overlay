using UnityEngine;

[DisallowMultipleComponent]
public class DepthMaskInput : MonoBehaviour
{
    [System.Serializable]
    public struct ControllerButton
    {
        public OVRInput.Controller controller;
        public OVRInput.Button button;

        public bool GetDown()
        {
            return OVRInput.GetDown(button, controller);
        }

        public bool Get()
        {
            return OVRInput.Get(button, controller);
        }
    }

    [Header("References")]
    [SerializeField] private PassthroughTableMaskController controller;
    [SerializeField] private DepthMaskHud hud;
    [SerializeField] private DepthMaskAdjustmentStore adjustmentStore;

    [Header("Controller Input")]
    [SerializeField] private bool useControllerInput = true;
    [SerializeField] private ControllerButton displayModeButton = new ControllerButton { controller = OVRInput.Controller.RTouch, button = OVRInput.Button.One };
    [SerializeField] private ControllerButton upwardIncreaseButton = new ControllerButton { controller = OVRInput.Controller.LTouch, button = OVRInput.Button.Two };
    [SerializeField] private ControllerButton upwardDecreaseButton = new ControllerButton { controller = OVRInput.Controller.LTouch, button = OVRInput.Button.One };
    [SerializeField] private ControllerButton reloadMrukButton = new ControllerButton { controller = OVRInput.Controller.LTouch, button = OVRInput.Button.One };
    [SerializeField] private ControllerButton roomSetupButton = new ControllerButton { controller = OVRInput.Controller.LTouch, button = OVRInput.Button.Two };
    [SerializeField] private ControllerButton selectTableButton = new ControllerButton { controller = OVRInput.Controller.RTouch, button = OVRInput.Button.PrimaryIndexTrigger };
    [SerializeField] private ControllerButton snapFakeTableButton = new ControllerButton { controller = OVRInput.Controller.RTouch, button = OVRInput.Button.Two };
    [SerializeField] private ControllerButton toggleSelectionRayButton = new ControllerButton { controller = OVRInput.Controller.RTouch, button = OVRInput.Button.Two };
    [SerializeField] private float upwardAdjustSpeed = 0.3f;
    [SerializeField] private float insideAlphaAdjustSpeed = 0.5f;
    [SerializeField] private float playerMoveSpeed = 1.0f;
    [SerializeField] private float playerTurnSpeed = 60.0f;
    [SerializeField] private float resetHoldSeconds = 1.0f;

    private Vector2 _lastStickValue;
    private bool _lastRightGripAdjust;
    private Vector2 _lastLeftStickValue;
    private bool _lastLeftIndexAdjust;
    private bool _lastLeftGripAdjust;
    private int _selectedTrimTarget;
    private float _resetHoldStartTime = -1f;
    private bool _resetHoldTriggered;

    public Vector2 RightStickValue => _lastStickValue;
    public Vector2 LeftStickValue => _lastLeftStickValue;
    public bool RightGripHeld => _lastRightGripAdjust;
    public bool LeftIndexHeld => _lastLeftIndexAdjust;
    public bool LeftGripHeld => _lastLeftGripAdjust;
    public int SelectedTrimTarget => _selectedTrimTarget;
    public bool ResetHoldInProgress => _resetHoldStartTime >= 0f && !_resetHoldTriggered;
    public bool RightControllerConnected => OVRInput.IsControllerConnected(OVRInput.Controller.RTouch);
    public bool LeftControllerConnected => OVRInput.IsControllerConnected(OVRInput.Controller.LTouch);

    private void Awake()
    {
        if (controller == null) controller = GetComponent<PassthroughTableMaskController>();
        if (hud == null) hud = GetComponent<DepthMaskHud>();
        if (adjustmentStore == null) adjustmentStore = GetComponent<DepthMaskAdjustmentStore>();
    }

    // A: 表示モード、右Grip+A: HUD、右Trigger: TABLE選択、B: 選択レイ表示切替。右Stick: MRUK空間の移動/旋回。
    // Y/X 長押し: 高さを広げる/狭める、左Grip+X: 再読込、左Grip+Y: Room Setup。
    // 左Stick上下: 内側alpha、左Stick+Trigger/Grip: 自分から見た側面を拡張/縮小。左X+Y+Trigger+Grip 長押し: 調整値リセット。
    private void Update()
    {
        if (controller == null) return;

        if (!useControllerInput)
        {
            ResetHoldState();
            controller.HideSelectionRay();
            return;
        }
        if (controller.AppPaused || !controller.AppHasFocus)
        {
            ResetHoldState();
            controller.HideSelectionRay();
            return;
        }

        controller.PrepareControllerInputFrame();

        _lastRightGripAdjust = OVRInput.Get(OVRInput.Axis1D.PrimaryHandTrigger, OVRInput.Controller.RTouch) > 0.5f;
        _lastLeftGripAdjust = OVRInput.Get(OVRInput.Axis1D.PrimaryHandTrigger, OVRInput.Controller.LTouch) > 0.5f;
        _lastLeftIndexAdjust = OVRInput.Get(OVRInput.Axis1D.PrimaryIndexTrigger, OVRInput.Controller.LTouch) > 0.5f;

        bool leftXHeld = OVRInput.Get(OVRInput.Button.One, OVRInput.Controller.LTouch);
        bool leftYHeld = OVRInput.Get(OVRInput.Button.Two, OVRInput.Controller.LTouch);
        bool resetChordHeld = leftXHeld && leftYHeld && _lastLeftIndexAdjust && _lastLeftGripAdjust;
        UpdateResetHold(resetChordHeld);

        if (displayModeButton.GetDown())
        {
            if (_lastRightGripAdjust)
            {
                if (hud != null) hud.ToggleVisible();
                return;
            }

            controller.CycleDisplayMode();
        }

        if (_lastLeftGripAdjust && !_lastLeftIndexAdjust && reloadMrukButton.GetDown())
            controller.ReloadMruk();

        if (_lastLeftGripAdjust && !_lastLeftIndexAdjust && roomSetupButton.GetDown())
            controller.RequestRoomSetupAndReload();

        if (!resetChordHeld && !_lastLeftGripAdjust)
        {
            float upwardInput = (upwardIncreaseButton.Get() ? 1f : 0f)
                               - (upwardDecreaseButton.Get() ? 1f : 0f);
            if (!Mathf.Approximately(upwardInput, 0f))
                controller.AdjustUpwardExtension(upwardInput * upwardAdjustSpeed * Time.deltaTime);
        }

        if (selectTableButton.GetDown())
            controller.SelectAimedTable();

        bool snapFakeTablePressed = controller.EnableFakeTable
                                    && _lastRightGripAdjust
                                    && snapFakeTableButton.GetDown();
        if (snapFakeTablePressed)
        {
            if (controller.HasReferenceCamera)
                controller.SnapFakeTableToView();
        }
        else if (toggleSelectionRayButton.GetDown())
        {
            controller.ToggleSelectionRay();
        }

        _lastStickValue = GetRightThumbstick();
        const float stickDeadzone = 0.25f;
        controller.ApplyMrukTrackingSpaceLocomotion(
            _lastStickValue, stickDeadzone, playerMoveSpeed, playerTurnSpeed);

        _lastLeftStickValue = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, OVRInput.Controller.LTouch);
        _selectedTrimTarget = controller.SelectTrimTarget(_lastLeftStickValue, stickDeadzone);
        if (!resetChordHeld && !_lastLeftIndexAdjust && !_lastLeftGripAdjust)
        {
            if (Mathf.Abs(_lastLeftStickValue.y) > stickDeadzone)
                controller.AdjustInsideAlpha(-_lastLeftStickValue.y * insideAlphaAdjustSpeed * Time.deltaTime);
        }
        else if (!resetChordHeld)
        {
            controller.AdjustSelectedTrimTarget(
                _selectedTrimTarget, _lastLeftIndexAdjust, _lastLeftGripAdjust);
        }
    }

    private void UpdateResetHold(bool resetChordHeld)
    {
        if (!resetChordHeld)
        {
            ResetHoldState();
            return;
        }

        if (_resetHoldStartTime < 0f)
            _resetHoldStartTime = Time.realtimeSinceStartup;

        if (!_resetHoldTriggered
            && Time.realtimeSinceStartup - _resetHoldStartTime >= Mathf.Max(0f, resetHoldSeconds))
        {
            _resetHoldTriggered = true;
            if (adjustmentStore != null) adjustmentStore.ResetAdjustments();
        }
    }

    private void ResetHoldState()
    {
        _resetHoldStartTime = -1f;
        _resetHoldTriggered = false;
    }

    private static Vector2 GetRightThumbstick()
    {
        Vector2 primary = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, OVRInput.Controller.RTouch);
        Vector2 secondary = OVRInput.Get(OVRInput.Axis2D.SecondaryThumbstick, OVRInput.Controller.RTouch);

        Vector2 stick = secondary.sqrMagnitude > primary.sqrMagnitude ? secondary : primary;
        if (OVRInput.Get(OVRInput.Button.PrimaryThumbstickUp, OVRInput.Controller.RTouch)) stick.y = Mathf.Max(stick.y, 1f);
        if (OVRInput.Get(OVRInput.Button.PrimaryThumbstickDown, OVRInput.Controller.RTouch)) stick.y = Mathf.Min(stick.y, -1f);
        if (OVRInput.Get(OVRInput.Button.PrimaryThumbstickRight, OVRInput.Controller.RTouch)) stick.x = Mathf.Max(stick.x, 1f);
        if (OVRInput.Get(OVRInput.Button.PrimaryThumbstickLeft, OVRInput.Controller.RTouch)) stick.x = Mathf.Min(stick.x, -1f);

        return stick;
    }
}

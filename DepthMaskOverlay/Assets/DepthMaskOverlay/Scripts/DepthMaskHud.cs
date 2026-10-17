using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(10)]
[DisallowMultipleComponent]
public class DepthMaskHud : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PassthroughTableMaskController controller;
    [SerializeField] private DepthMaskInput input;
    [SerializeField] private DepthMaskAdjustmentStore adjustmentStore;

    [Header("Status HUD")]
    [SerializeField] private bool autoCreateHUD = true;
    [SerializeField] private float hudDistance = 1.0f;
    [SerializeField] private float hudVerticalOffset = -0.45f;
    [SerializeField] private int hudFontSize = 28;

    private Text _statusText;
    private Canvas _hudCanvas;
    private bool _debugHudVisible;

    public bool IsVisible => _debugHudVisible;

    private void Awake()
    {
        if (controller == null) controller = GetComponent<PassthroughTableMaskController>();
        if (input == null) input = GetComponent<DepthMaskInput>();
        if (adjustmentStore == null) adjustmentStore = GetComponent<DepthMaskAdjustmentStore>();
    }

    public void Initialize()
    {
        if (autoCreateHUD) EnsureHUD();
    }

    public void ToggleVisible()
    {
        _debugHudVisible = !_debugHudVisible;
        UpdateHUDVisibility();
        Debug.Log($"[PTMC] Debug HUD = {(_debugHudVisible ? "ON" : "OFF")}");
    }

    private void LateUpdate()
    {
        bool appVisible = controller != null && !controller.AppPaused && controller.AppHasFocus;
        if (!appVisible) return;

        UpdateHUDPose();
        RefreshStatusText();
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus && _hudCanvas != null) _hudCanvas.enabled = false;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus && _hudCanvas != null) _hudCanvas.enabled = false;
    }

    private void EnsureHUD()
    {
        if (_statusText != null) return;
        var cam = controller != null ? controller.ReferenceCamera : null;

        var canvasGO = new GameObject("PassthroughTableMask_HUD");
        canvasGO.transform.localScale = Vector3.one * 0.001f;

        _hudCanvas = canvasGO.AddComponent<Canvas>();
        _hudCanvas.renderMode = RenderMode.WorldSpace;
        _hudCanvas.sortingOrder = 32767;
        if (cam != null) _hudCanvas.worldCamera = cam;
        _hudCanvas.enabled = _debugHudVisible;

        var canvasRT = canvasGO.GetComponent<RectTransform>();
        canvasRT.sizeDelta = new Vector2(1600, 800);

        var bgGO = new GameObject("BG", typeof(RectTransform), typeof(Image));
        bgGO.transform.SetParent(canvasGO.transform, false);
        var bg = bgGO.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.6f);
        var bgRT = (RectTransform)bgGO.transform;
        bgRT.anchorMin = Vector2.zero; bgRT.anchorMax = Vector2.one;
        bgRT.offsetMin = Vector2.zero; bgRT.offsetMax = Vector2.zero;

        var textGO = new GameObject("StatusText", typeof(RectTransform), typeof(Text), typeof(Outline));
        textGO.transform.SetParent(canvasGO.transform, false);

        _statusText = textGO.GetComponent<Text>();
        _statusText.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        _statusText.fontSize = hudFontSize;
        _statusText.color = Color.white;
        _statusText.alignment = TextAnchor.UpperLeft;
        _statusText.horizontalOverflow = HorizontalWrapMode.Overflow;
        _statusText.verticalOverflow = VerticalWrapMode.Overflow;
        _statusText.raycastTarget = false;

        var outline = textGO.GetComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(2f, -2f);

        var textRT = (RectTransform)textGO.transform;
        textRT.anchorMin = new Vector2(0f, 1f);
        textRT.anchorMax = new Vector2(0f, 1f);
        textRT.pivot = new Vector2(0f, 1f);
        textRT.anchoredPosition = new Vector2(40f, -40f);
        textRT.sizeDelta = new Vector2(1500f, 700f);

        UpdateHUDPose();
    }

    private void UpdateHUDPose()
    {
        if (_hudCanvas == null) return;
        var cam = controller != null ? controller.ReferenceCamera : null;
        if (cam == null)
        {
            _hudCanvas.transform.position = new Vector3(0f, 1.5f, 1f);
            _hudCanvas.transform.rotation = Quaternion.identity;
            return;
        }
        if (_hudCanvas.transform.parent != cam.transform)
            _hudCanvas.transform.SetParent(cam.transform, false);
        _hudCanvas.transform.localPosition = new Vector3(0f, hudVerticalOffset, hudDistance);
        _hudCanvas.transform.localRotation = Quaternion.identity;
        _hudCanvas.transform.localScale = Vector3.one * 0.001f;
    }

    public void UpdateHUDVisibility(bool appVisible = true)
    {
        if (_hudCanvas == null) return;
        bool shouldShow = appVisible && _debugHudVisible;
        if (_hudCanvas.enabled != shouldShow)
            _hudCanvas.enabled = shouldShow;
    }

    private void RefreshStatusText()
    {
        if (_statusText == null || controller == null) return;

        int roomCount = MRUK.Instance != null && MRUK.Instance.Rooms != null ? MRUK.Instance.Rooms.Count : 0;
        bool worldLockActive = MRUK.Instance != null && MRUK.Instance.IsWorldLockActive;
        var currentRoomName = "(null)";
        if (MRUK.Instance != null)
        {
            var cr = MRUK.Instance.GetCurrentRoom();
            if (cr != null) currentRoomName = cr.name;
        }
        string dataSourceStr = (MRUK.Instance != null && MRUK.Instance.SceneSettings != null)
            ? MRUK.Instance.SceneSettings.DataSource.ToString()
            : "(null)";

        bool hasTableSource = controller.HasTableSource;
        string activeSource = controller.SelectedTable != null ? "MRUK" : (controller.UsingFakeTable ? "FakeTable" : "None");
        string tableInfo = hasTableSource
            ? $"src={activeSource}  size={controller.LastBoundsSize}  center={controller.LastBoundsCenter}"
            : "Wait";

        string mrukTableInfo;
        if (controller.SelectedTable != null)
        {
            Vector3 anchorWorldPos = controller.SelectedTable.transform.position;
            Camera referenceCamera = controller.ReferenceCamera;
            float distToCam = referenceCamera != null
                ? Vector3.Distance(anchorWorldPos, referenceCamera.transform.position)
                : -1f;
            mrukTableInfo = $"[{controller.SelectedTableIndex+1}/{controller.TableCount}] {controller.SelectedTable.name} pos=({anchorWorldPos.x:F2},{anchorWorldPos.y:F2},{anchorWorldPos.z:F2}) dist={distToCam:F2}m";
        }
        else
        {
            mrukTableInfo = "no TABLE anchor found";
        }

        string labelCountStr = "";
        int shown = 0;
        foreach (var kv in controller.LabelCounts)
        {
            if (shown >= 5) break;
            labelCountStr += $"{kv.Key}={kv.Value} ";
            shown++;
        }
        if (string.IsNullOrEmpty(labelCountStr)) labelCountStr = "(no anchors)";

        string upInfo = hasTableSource
            ? $"axis={(controller.UpAxisIndex == 0 ? "X" : controller.UpAxisIndex == 1 ? "Y" : "Z")} sign={(controller.UpAxisSign > 0 ? "+" : "-")}"
            : "n/a";
        string horizontalInfo = hasTableSource
            ? $"W={AxisName(controller.WidthAxisIndex)} D={AxisName(controller.DepthAxisIndex)}"
            : "n/a";

        Camera cam = controller.ReferenceCamera;
        Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
        Vector3 camFwd = cam != null ? cam.transform.forward : Vector3.forward;
        Transform root = controller.PlayerRoot;
        string playerInfo = root != null
            ? $"{root.name} pos=({root.position.x:F2},{root.position.y:F2},{root.position.z:F2}) yaw={root.eulerAngles.y:F1}"
            : "none";
        string offsetInfo = MRUK.Instance != null
            ? $"pos=({MRUK.Instance.TrackingSpaceOffset.GetColumn(3).x:F2},{MRUK.Instance.TrackingSpaceOffset.GetColumn(3).y:F2},{MRUK.Instance.TrackingSpaceOffset.GetColumn(3).z:F2}) yaw={MRUK.Instance.TrackingSpaceOffset.rotation.eulerAngles.y:F1}"
            : "n/a";

        Vector2 rightStick = input != null ? input.RightStickValue : Vector2.zero;
        int selectedTrimTarget = input != null ? input.SelectedTrimTarget : 0;
        bool aFlash = Time.time - controller.LastDisplayModePressTime < 0.5f;
        string aInd = aFlash ? "[A!]" : "[ A ]";
        string stickInd =
            (rightStick.y > 0.5f ? "↑" : rightStick.y < -0.5f ? "↓" : "・") +
            (rightStick.x > 0.5f ? "→" : rightStick.x < -0.5f ? "←" : "・");
        string leftStickInd = TrimTargetName(selectedTrimTarget);
        string trimInfo = GetSelectedTrimInfo(selectedTrimTarget);
        bool leftIndexAdjust = input != null && input.LeftIndexHeld;
        bool leftGripAdjust = input != null && input.LeftGripHeld;
        string trimMode = leftIndexAdjust == leftGripAdjust
            ? "Hold"
            : leftIndexAdjust ? "Grow" : "Shrink";
        const string rightMode = "MRUKMove";
        bool rConnected = input != null && input.RightControllerConnected;
        bool lConnected = input != null && input.LeftControllerConnected;
        string savedStatus = adjustmentStore != null ? adjustmentStore.SavedStatus : "off";

        string err = string.IsNullOrEmpty(controller.LastError) || controller.SelectedTable != null
            ? ""
            : $"\nERR: {controller.LastError}";

        _statusText.text =
            "=== Passthrough Table Mask (official MRUK + AnchorPrefabSpawner) ===\n" +
            $"Mode: {controller.DisplayModeName}    Mask: {(controller.MaskEnabled ? "ON" : "OFF")}    WorldLock: {worldLockActive}    Spawner: {(controller.HasAnchorSpawner ? "OK" : "NULL")}    Spawned: {controller.SpawnedAnchorCount}\n" +
            $"Supported: {controller.DepthSupported}   DepthReady: {controller.DepthReady}   DepthEnabled: {controller.DepthEnabled}\n" +
            $"MRUK: RoomsTotal={roomCount}  Current={currentRoomName}  Subscribed={controller.MrukSubscribed}\n" +
            $"DataSource: {dataSourceStr}  DevResult: {controller.LastDevResult}\n" +
            $"Anchors(current room): {labelCountStr}\n" +
            $"MRUK Tbl: {mrukTableInfo}\n" +
            $"Active Src: {tableInfo}\n" +
            $"RaySelect: {controller.LastTableSelectInfo}  Ray: {(controller.ShowSelectionRay ? "ON" : "OFF")}  SpaceSetup: {(controller.SpaceSetupInProgress ? "Busy" : "Ready")}\n" +
            $"Axes: Up={upInfo}  {horizontalInfo}\n" +
            $"MaskRange: Up={controller.UpwardExtension:F2}m  W-={controller.WidthMinInset:F2} W+={controller.WidthMaxInset:F2}  D-={controller.DepthMinInset:F2} D+={controller.DepthMaxInset:F2}\n" +
            $"{trimInfo}\n" +
            $"InsideAlpha={controller.InsideAlpha:F2}  Saved: {savedStatus}\n" +
            $"ShaderDebug: {(controller.ShaderDebugMode > 0.5f ? "ON" : "OFF")} mode={controller.ShaderDebugMode:F1}\n" +
            $"Cam: ({camPos.x:F2},{camPos.y:F2},{camPos.z:F2})  fwd=({camFwd.x:F2},{camFwd.y:F2},{camFwd.z:F2})\n" +
            $"PlayerRoot: {playerInfo}\n" +
            $"TrackingSpaceOffset: {offsetInfo}  MaskMirror={(controller.MirrorMrukOffsetToMask ? "ON" : "OFF")}\n" +
            $"Input: {aInd} R-stick:{stickInd} {rightMode}  L-select:{leftStickInd} {trimMode}  R={rConnected} L={lConnected}\n" +
            $"A=display mode  R-stick Y=MRUK offset move  R-stick X=MRUK offset turn  R-grip+A=debug HUD  B=ray{(controller.EnableFakeTable ? "  R-grip+B=snap fake" : "")}\n" +
            "L-stick Y=inside alpha  L-stick+index/grip selects side by user direction (left/right/near/far) and grows/shrinks\n" +
            "Y/X=height up/down  L-grip+X=MRUK reload  L-grip+Y=room setup\n" +
            "L-X+Y+index+grip hold=reset" +
            err;
    }

    private string GetSelectedTrimInfo(int selectedTrimTarget)
    {
        if (selectedTrimTarget == 0) return "Trim: -";

        string userDirection = "n/a";
        if (controller.TryGetTrimOutwardNormal(selectedTrimTarget, out Vector3 normal)
            && controller.TryGetUserHorizontalAxes(out Vector3 right, out Vector3 forward))
        {
            userDirection = "right";
            float bestDot = Vector3.Dot(normal, right);

            float dot = Vector3.Dot(normal, -right);
            if (dot > bestDot)
            {
                userDirection = "left";
                bestDot = dot;
            }

            dot = Vector3.Dot(normal, forward);
            if (dot > bestDot)
            {
                userDirection = "far";
                bestDot = dot;
            }

            dot = Vector3.Dot(normal, -forward);
            if (dot > bestDot)
                userDirection = "near";
        }

        return $"Trim: {TrimTargetName(selectedTrimTarget)} (user {userDirection})";
    }

    private static string TrimTargetName(int target)
    {
        switch (target)
        {
            case 1: return "W-";
            case 2: return "W+";
            case 3: return "D-";
            case 4: return "D+";
            default: return "--";
        }
    }

    private static string AxisName(int axis)
    {
        return axis == 0 ? "X" : axis == 1 ? "Y" : "Z";
    }
}

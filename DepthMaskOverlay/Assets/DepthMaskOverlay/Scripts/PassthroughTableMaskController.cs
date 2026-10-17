using System.Collections;
using Meta.XR.EnvironmentDepth;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

/// <summary>
/// 公式 MRUK パターンに従った机マスクコントローラ。
/// 移動は MRUK.TrackingSpaceOffset に適用し、World Lock と競合させない。
/// マスクと選択判定にも同じオフセットを反映し、Y ボタンから Room Setup を要求できる。
/// シーンの管理オブジェクトに付け、EnvironmentDepthManager、OVRPassthroughLayer、参照カメラを割り当てる。
/// maskRenderer にはカメラを囲む球と PassthroughTableMask マテリアルを割り当てる。
/// </summary>
[DisallowMultipleComponent]
public class PassthroughTableMaskController : MonoBehaviour
{
    private enum DisplayMode
    {
        PassthroughOnly = 0,
        TablePassthroughOverVr = 1,
        VrOnly = 2,
    }

    [System.Serializable]
    private struct ControllerButton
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
    [SerializeField] private Renderer maskRenderer;
    [SerializeField] private EnvironmentDepthManager depthManager;
    [SerializeField] private OVRPassthroughLayer passthroughLayer;
    [SerializeField] private Camera referenceCamera;
    [Tooltip("公式 AnchorPrefabSpawner（ワイヤーフレーム可視化）。SceneBuilder が自動セット。")]
    [SerializeField] private AnchorPrefabSpawner anchorSpawner;

    [Header("Mask Parameters")]
    [SerializeField] private DisplayMode displayMode = DisplayMode.TablePassthroughOverVr;
    [SerializeField] private bool maskEnabled = false;
    [SerializeField, Range(0f, 2f)] private float upwardExtension = 0.5f;

    [Header("Persistence")]
    [SerializeField] private bool persistAdjustments = true;
    [SerializeField] private string persistenceKeyPrefix = "DepthMaskOverlay.";
    [SerializeField] private float resetHoldSeconds = 1.0f;

    [Header("Occlusion Mode")]
    [SerializeField] private OcclusionShadersMode occlusionMode = OcclusionShadersMode.HardOcclusion;
    [SerializeField] private bool enableDepthOnlyWhileMaskEnabled = true;

    [Header("Virtual Scene")]
    [Tooltip("シーンのルートでこの名前を持つオブジェクトを仮想環境として扱い、表示モードに応じて表示／非表示を切り替える。")]
    [SerializeField] private string[] virtualSceneRootNames = { "Environment" };

    [Header("Debug")]
    [SerializeField] private bool enableFakeTable = false;
    [Tooltip("セットすると Room Setup なしでこの Transform を机として扱う")]
    [SerializeField] private Transform debugFakeTable;
    [SerializeField] private Vector3 debugFakeTableSize = new Vector3(1.2f, 0.05f, 0.6f);
    [SerializeField] private float fakeTableHeight = 0.70f;
    [SerializeField] private float fakeTableForwardDistance = 0.5f;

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
    [Tooltip("机の内側に書く alpha。0 でパススルーのみ、1 で VR のみ")]
    [SerializeField, Range(0f, 1f)] private float insideAlpha = 0f;
    [SerializeField] private float insideAlphaAdjustSpeed = 0.5f;
    [SerializeField] private float tableSelectRayLength = 5f;
    [SerializeField] private bool showSelectionRay = true;
    [SerializeField] private float selectionRayWidth = 0.01f;
    [SerializeField] private Color selectionRayColor = new Color(1f, 1f, 0f, 1f);
    [SerializeField] private Color selectionRayHitColor = new Color(0f, 1f, 0f, 1f);

    [Header("MRUK Locomotion")]
    [Tooltip("Debug display only. Locomotion updates MRUK.TrackingSpaceOffset so it does not fight MRUK World Lock.")]
    [SerializeField] private Transform playerRoot;
    [SerializeField] private bool mirrorMrukOffsetToPlayer = true;
    [SerializeField] private bool mirrorMrukOffsetToMask = true;
    [SerializeField] private float playerMoveSpeed = 1.0f;
    [SerializeField] private float playerTurnSpeed = 60.0f;

    [Header("MRUK Loading")]
    [SerializeField] private bool autoLoadMRUKAfterStartup = true;
    [SerializeField, Range(0f, 10f)] private float startupMRUKLoadDelay = 3.0f;
    [SerializeField, Range(0f, 5f)] private float resumeMRUKLoadGuardSeconds = 1.0f;

    [Header("Status HUD")]
    [SerializeField] private bool autoCreateHUD = true;
    [SerializeField] private float hudDistance = 1.0f;
    [SerializeField] private float hudVerticalOffset = -0.45f;
    [SerializeField] private int hudFontSize = 28;

    [Header("Selected TABLE Highlight (tints AnchorPrefabSpawner objects)")]
    [SerializeField] private Color selectedColor = new Color(1f, 0f, 1f, 1f);
    [SerializeField] private Color tableColor    = new Color(1f, 0.2f, 0.2f, 1f);

    private const string ScenePermission = "com.oculus.permission.USE_SCENE";
    private const float DebugMaskModeValue = 0f; // 0 = normal mask rendering.
    private const float DebugOverlayAlpha = 0.85f;
    private const float HorizontalInsetAdjustSpeed = 0.25f;
    private const float MaxHorizontalOutset = 1.0f;
    private const float AdjustmentSaveDelay = 1.0f;

    private static readonly int BoundsMinID = Shader.PropertyToID("_BoundsMin");
    private static readonly int BoundsMaxID = Shader.PropertyToID("_BoundsMax");
    private static readonly int W2BLocalID  = Shader.PropertyToID("_TableWorldToBoundsLocal");
    private static readonly int InsideAlphaID = Shader.PropertyToID("_InsideAlpha");
    private static readonly int DebugMaskModeID = Shader.PropertyToID("_DebugMaskMode");
    private static readonly int DebugOverlayAlphaID = Shader.PropertyToID("_DebugOverlayAlpha");

    private MaterialPropertyBlock _mpb;
    private MRUKAnchor _table;
    private bool _depthSupported;
    private bool _mrukSubscribed;
    private string _lastError = "";
    private string _lastDevResult = "(none)";

    private readonly System.Collections.Generic.List<MRUKAnchor> _allTables
        = new System.Collections.Generic.List<MRUKAnchor>();
    private readonly System.Collections.Generic.Dictionary<string, int> _labelCounts
        = new System.Collections.Generic.Dictionary<string, int>();
    private readonly System.Collections.Generic.HashSet<MRUKRoom> _subscribedRooms
        = new System.Collections.Generic.HashSet<MRUKRoom>();
    private int _selectedTableIndex = 0;
    private MRUKAnchor _aimedTable;
    private string _lastTableSelectInfo = "aim:none";
    private bool _spaceSetupInProgress;
    private bool _mrukLoadInProgress;
    private bool _autoMRUKLoadDone;
    private bool _appPaused;
    private bool _appHasFocus = true;
    private float _resumeDepthEnableTime;
    private GameObject[] _virtualSceneRoots;
    private bool? _virtualSceneVisible;
    private bool? _passthroughOnlyCameraMode;
    private Transform _resolvedPlayerRoot;
    private Matrix4x4 _playerBaseMatrix = Matrix4x4.identity;
    private bool _playerBaseCaptured;
    private Matrix4x4 _locomotionOffset = Matrix4x4.identity;
    private LineRenderer _selectionRayRenderer;
    private Material _selectionRayMaterial;

    // HUD
    private Text _statusText;
    private Canvas _hudCanvas;
    private bool _debugHudVisible;

    // Diagnostic
    private int _upAxisIndex;
    private float _upAxisSign;
    private int _widthAxisIndex;
    private int _depthAxisIndex;
    private float _widthMinInset;
    private float _widthMaxInset;
    private float _depthMinInset;
    private float _depthMaxInset;
    private float _defaultInsideAlpha;
    private float _defaultUpwardExtension;
    private float _defaultWidthMinInset;
    private float _defaultWidthMaxInset;
    private float _defaultDepthMinInset;
    private float _defaultDepthMaxInset;
    private Vector3 _lastBoundsCenter;
    private Vector3 _lastBoundsSize;
    private readonly Vector3[] _sideOutwardNormals = new Vector3[5];
    private bool _sideNormalsValid;

    // Input visualization
    private float _lastAPressTime = -10f;
    private Vector2 _lastStickValue;
    private bool _lastRightGripAdjust;
    private Vector2 _lastLeftStickValue;
    private bool _lastLeftIndexAdjust;
    private bool _lastLeftGripAdjust;
    private int _selectedTrimTarget;
    private bool _insideAlphaInitialized;
    private bool _adjustmentsDirty;
    private float _lastAdjustmentChangeTime;
    private float _resetHoldStartTime = -1f;
    private bool _resetHoldTriggered;
    private float _lastResetTime = -10f;

    // ===== Unity lifecycle =====

    private void Awake()
    {
        _mpb = new MaterialPropertyBlock();

        _depthSupported = EnvironmentDepthManager.IsSupported;
        if (!_depthSupported)
            Debug.LogWarning("[PTMC] Environment Depth API is not supported.");

#if UNITY_ANDROID && !UNITY_EDITOR
        if (!Permission.HasUserAuthorizedPermission(ScenePermission))
            Permission.RequestUserPermission(ScenePermission);
#endif

        // MRUK 公式が推奨する FloorLevel
        if (OVRManager.instance != null)
        {
            OVRManager.instance.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
            Debug.Log("[PTMC] TrackingOrigin set to FloorLevel");
        }

        // Eye buffer を straight alpha で合成させる。マスクは alpha だけを書くので、premultiplied だと alpha 0 でも VR の RGB が残る。
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN || UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX || UNITY_ANDROID
        OVRManager.eyeFovPremultipliedAlphaModeEnabled = false;
        Debug.Log("[PTMC] EyeFov premultiplied alpha mode disabled");
#endif

        if (depthManager != null)
        {
            depthManager.OcclusionShadersMode = occlusionMode;
            depthManager.enabled = !enableDepthOnlyWhileMaskEnabled && maskEnabled;
        }
    }

    private void Start()
    {
        InitializeInsideAlpha();
        CaptureDefaultAdjustments();
        LoadAdjustments();
        ResolveCamera();
        ResolvePassthroughLayer();
        ResolveVirtualSceneRoots();
        PreparePlayerFollowRoot();
        ApplyDisplayMode(displayMode, false);
        if (autoCreateHUD) EnsureHUD();
        StartCoroutine(InitMRUK());
    }

    private void InitializeInsideAlpha()
    {
        if (_insideAlphaInitialized || maskRenderer == null || maskRenderer.sharedMaterial == null
            || !maskRenderer.sharedMaterial.HasProperty(InsideAlphaID)) return;

        insideAlpha = maskRenderer.sharedMaterial.GetFloat(InsideAlphaID);
        _insideAlphaInitialized = true;
    }

    private void CaptureDefaultAdjustments()
    {
        _defaultInsideAlpha = insideAlpha;
        _defaultUpwardExtension = upwardExtension;
        _defaultWidthMinInset = _widthMinInset;
        _defaultWidthMaxInset = _widthMaxInset;
        _defaultDepthMinInset = _depthMinInset;
        _defaultDepthMaxInset = _depthMaxInset;
    }

    private string InsideAlphaPreferenceKey => persistenceKeyPrefix + "InsideAlpha";
    private string UpwardExtensionPreferenceKey => persistenceKeyPrefix + "UpwardExtension";
    private string WidthMinInsetPreferenceKey => persistenceKeyPrefix + "WidthMinInset";
    private string WidthMaxInsetPreferenceKey => persistenceKeyPrefix + "WidthMaxInset";
    private string DepthMinInsetPreferenceKey => persistenceKeyPrefix + "DepthMinInset";
    private string DepthMaxInsetPreferenceKey => persistenceKeyPrefix + "DepthMaxInset";

    private void LoadAdjustments()
    {
        if (!persistAdjustments) return;

        bool loadedAny = false;
        if (PlayerPrefs.HasKey(InsideAlphaPreferenceKey))
        {
            insideAlpha = Mathf.Clamp01(PlayerPrefs.GetFloat(InsideAlphaPreferenceKey));
            loadedAny = true;
        }
        if (PlayerPrefs.HasKey(UpwardExtensionPreferenceKey))
        {
            upwardExtension = Mathf.Clamp(PlayerPrefs.GetFloat(UpwardExtensionPreferenceKey), 0f, 2f);
            loadedAny = true;
        }
        if (PlayerPrefs.HasKey(WidthMinInsetPreferenceKey))
        {
            _widthMinInset = ClampStoredSideInset(PlayerPrefs.GetFloat(WidthMinInsetPreferenceKey));
            loadedAny = true;
        }
        if (PlayerPrefs.HasKey(WidthMaxInsetPreferenceKey))
        {
            _widthMaxInset = ClampStoredSideInset(PlayerPrefs.GetFloat(WidthMaxInsetPreferenceKey));
            loadedAny = true;
        }
        if (PlayerPrefs.HasKey(DepthMinInsetPreferenceKey))
        {
            _depthMinInset = ClampStoredSideInset(PlayerPrefs.GetFloat(DepthMinInsetPreferenceKey));
            loadedAny = true;
        }
        if (PlayerPrefs.HasKey(DepthMaxInsetPreferenceKey))
        {
            _depthMaxInset = ClampStoredSideInset(PlayerPrefs.GetFloat(DepthMaxInsetPreferenceKey));
            loadedAny = true;
        }

        if (loadedAny)
        {
            Debug.Log($"[PTMC] Loaded adjustments: InsideAlpha={insideAlpha:F3}, UpwardExtension={upwardExtension:F3}, " +
                      $"WidthMinInset={_widthMinInset:F3}, WidthMaxInset={_widthMaxInset:F3}, " +
                      $"DepthMinInset={_depthMinInset:F3}, DepthMaxInset={_depthMaxInset:F3}");
        }
    }

    private void MarkAdjustmentsDirty()
    {
        if (!persistAdjustments) return;
        _adjustmentsDirty = true;
        _lastAdjustmentChangeTime = Time.realtimeSinceStartup;
    }

    private void TrySaveAdjustments()
    {
        if (_adjustmentsDirty && Time.realtimeSinceStartup - _lastAdjustmentChangeTime >= AdjustmentSaveDelay)
            SaveAdjustments();
    }

    private void SaveAdjustments()
    {
        if (!_adjustmentsDirty) return;
        if (!persistAdjustments)
        {
            _adjustmentsDirty = false;
            return;
        }

        PlayerPrefs.SetFloat(InsideAlphaPreferenceKey, insideAlpha);
        PlayerPrefs.SetFloat(UpwardExtensionPreferenceKey, upwardExtension);
        PlayerPrefs.SetFloat(WidthMinInsetPreferenceKey, _widthMinInset);
        PlayerPrefs.SetFloat(WidthMaxInsetPreferenceKey, _widthMaxInset);
        PlayerPrefs.SetFloat(DepthMinInsetPreferenceKey, _depthMinInset);
        PlayerPrefs.SetFloat(DepthMaxInsetPreferenceKey, _depthMaxInset);
        PlayerPrefs.Save();
        _adjustmentsDirty = false;
        Debug.Log("[PTMC] Saved adjustments");
    }

    [ContextMenu("Clear Saved Adjustments")]
    public void ClearSavedAdjustments()
    {
        PlayerPrefs.DeleteKey(InsideAlphaPreferenceKey);
        PlayerPrefs.DeleteKey(UpwardExtensionPreferenceKey);
        PlayerPrefs.DeleteKey(WidthMinInsetPreferenceKey);
        PlayerPrefs.DeleteKey(WidthMaxInsetPreferenceKey);
        PlayerPrefs.DeleteKey(DepthMinInsetPreferenceKey);
        PlayerPrefs.DeleteKey(DepthMaxInsetPreferenceKey);
        PlayerPrefs.Save();
        _adjustmentsDirty = false;
    }

    private void ResetAdjustments()
    {
        insideAlpha = _defaultInsideAlpha;
        upwardExtension = _defaultUpwardExtension;
        _widthMinInset = _defaultWidthMinInset;
        _widthMaxInset = _defaultWidthMaxInset;
        _depthMinInset = _defaultDepthMinInset;
        _depthMaxInset = _defaultDepthMaxInset;
        ClearSavedAdjustments();
        _adjustmentsDirty = false;
        _lastResetTime = Time.realtimeSinceStartup;
        Debug.Log("[PTMC] Adjustments reset to defaults");
    }

    private void OnDisable()
    {
        SaveAdjustments();

        if (_mrukSubscribed && MRUK.Instance != null)
        {
            MRUK.Instance.SceneLoadedEvent.RemoveListener(OnSceneLoaded);
            _mrukSubscribed = false;
        }

        HideSelectionRayVisual();
    }

    // Environment Depth はフォーカス遷移中に触ると Provider の停止順と競合することがある。
    // Pause/Focus 復帰後は即時に戻さず、_resumeDepthEnableTime まで待つ。
    private void OnApplicationPause(bool pauseStatus)
    {
        Debug.Log($"[PTMC] OnApplicationPause({pauseStatus}) t={Time.realtimeSinceStartup:F2}");
        _appPaused = pauseStatus;

        if (pauseStatus)
        {
            SaveAdjustments();
            if (maskRenderer != null) maskRenderer.enabled = false;
            if (depthManager != null) depthManager.enabled = false;
            if (passthroughLayer != null) passthroughLayer.enabled = false;
            if (_hudCanvas != null) _hudCanvas.enabled = false;
            HideSelectionRayVisual();
        }
        else
        {
            _resumeDepthEnableTime = Time.realtimeSinceStartup + 1.0f;
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        Debug.Log($"[PTMC] OnApplicationFocus({hasFocus}) t={Time.realtimeSinceStartup:F2}");
        _appHasFocus = hasFocus;

        if (!hasFocus)
        {
            SaveAdjustments();
            if (maskRenderer != null) maskRenderer.enabled = false;
            if (depthManager != null) depthManager.enabled = false;
            if (passthroughLayer != null) passthroughLayer.enabled = false;
            if (_hudCanvas != null) _hudCanvas.enabled = false;
        }
        else
        {
            _resumeDepthEnableTime = Time.realtimeSinceStartup + 1.0f;
        }
    }

    private void OnApplicationQuit()
    {
        SaveAdjustments();
    }

    private Camera ResolveCamera()
    {
        if (referenceCamera != null) return referenceCamera;
        referenceCamera = Camera.main;
        if (referenceCamera == null)
            referenceCamera = FindAnyObjectByType<Camera>();
        return referenceCamera;
    }

    private OVRPassthroughLayer ResolvePassthroughLayer()
    {
        if (passthroughLayer != null) return passthroughLayer;
        passthroughLayer = FindAnyObjectByType<OVRPassthroughLayer>();
        return passthroughLayer;
    }

    // ===== MRUK =====

    private IEnumerator InitMRUK()
    {
        float waitStart = Time.time;
        while (MRUK.Instance == null)
        {
            if (Time.time - waitStart > 10f)
            {
                _lastError = "MRUK.Instance never became available";
                Debug.LogError("[PTMC] " + _lastError);
                yield break;
            }
            yield return null;
        }

        MRUK.Instance.SceneLoadedEvent.AddListener(OnSceneLoaded);
        _mrukSubscribed = true;

        // 既にロード済みなら即処理
        if (MRUK.Instance.Rooms != null && MRUK.Instance.Rooms.Count > 0)
        {
            ResubscribeAnchorEvents();
            TryFindTable();
        }

        if (autoLoadMRUKAfterStartup)
            StartCoroutine(AutoLoadMRUKAfterStartup());
    }

    private IEnumerator AutoLoadMRUKAfterStartup()
    {
        // OS の権限処理やフォーカス遷移と重ねないため、起動直後の自動ロードを遅らせる。
        if (_autoMRUKLoadDone) yield break;
        _autoMRUKLoadDone = true;
        _lastDevResult = $"AutoLoad wait {startupMRUKLoadDelay:F1}s";

        float start = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - start < startupMRUKLoadDelay)
        {
            if (_appPaused || !_appHasFocus)
                start = Time.realtimeSinceStartup;
            yield return null;
        }

        while (!CanRunMRUKOperation())
            yield return null;

        if (MRUK.Instance != null && MRUK.Instance.Rooms != null && MRUK.Instance.Rooms.Count > 0)
        {
            _lastDevResult = "AutoLoad skipped: rooms already loaded";
            yield break;
        }

        yield return LoadMRUKScene("startup-delayed");
    }

    private IEnumerator ReloadMRUKScene()
    {
        yield return LoadMRUKScene("manual-x");
    }

    private bool CanRunMRUKOperation()
    {
        if (MRUK.Instance == null) return false;
        if (_appPaused || !_appHasFocus) return false;
        if (_spaceSetupInProgress || _mrukLoadInProgress) return false;
        if (Time.realtimeSinceStartup < _resumeDepthEnableTime + resumeMRUKLoadGuardSeconds) return false;
        return true;
    }

    private IEnumerator LoadMRUKScene(string reason)
    {
        if (!CanRunMRUKOperation())
        {
            _lastDevResult = $"MRUK load skipped: {reason}";
            yield break;
        }

        _mrukLoadInProgress = true;
        _lastError = "";
        _lastDevResult = $"Load:{reason}";
        Debug.Log($"[PTMC] LoadSceneFromDevice ({reason})");
        var task = MRUK.Instance.LoadSceneFromDevice(false);
        while (!task.IsCompleted)
        {
            yield return null;
        }

        try
        {
            _lastDevResult = task.Result.ToString();
            Debug.Log($"[PTMC] LoadSceneFromDevice ({reason}) result: {task.Result}");
            if (task.Result == MRUK.LoadDeviceResult.Success)
            {
                ResubscribeAnchorEvents();
                TryFindTable();
            }
            else
            {
                _lastError = $"LoadSceneFromDevice: {task.Result}";
            }
        }
        finally
        {
            _mrukLoadInProgress = false;
        }
    }

    private async void RequestRoomSetupAndReload()
    {
        if (!CanRunMRUKOperation()) return;
        _spaceSetupInProgress = true;
        _mrukLoadInProgress = true;
        _lastError = "";
        _lastDevResult = "RequestSpaceSetup";

        try
        {
            Debug.Log("[PTMC] RequestSpaceSetup");
            bool setupResult = await OVRScene.RequestSpaceSetup();
            Debug.Log($"[PTMC] RequestSpaceSetup result: {setupResult}");
            _lastDevResult = $"SpaceSetup:{setupResult}";

            if (_appPaused || !_appHasFocus)
            {
                _lastDevResult = $"SpaceSetup:{setupResult} paused";
                return;
            }

            _subscribedRooms.Clear();
            MRUK.Instance.ClearScene();

            Debug.Log("[PTMC] LoadSceneFromDevice after space setup");
            var loadResult = await MRUK.Instance.LoadSceneFromDevice(false);

            _lastDevResult = $"Setup:{setupResult} Load:{loadResult}";
            Debug.Log($"[PTMC] LoadSceneFromDevice after setup result: {loadResult}");
            if (loadResult == MRUK.LoadDeviceResult.Success)
            {
                ResubscribeAnchorEvents();
                TryFindTable();
            }
            else
            {
                _lastError = $"LoadSceneFromDevice after setup: {loadResult}";
            }
        }
        catch (System.Exception e)
        {
            _lastError = $"Room setup failed: {e.Message}";
            Debug.LogError("[PTMC] " + _lastError);
        }
        finally
        {
            _mrukLoadInProgress = false;
            _spaceSetupInProgress = false;
        }
    }

    private void OnSceneLoaded()
    {
        ResubscribeAnchorEvents();
        TryFindTable();
    }

    private void ResubscribeAnchorEvents()
    {
        if (MRUK.Instance == null) return;
        foreach (var room in MRUK.Instance.Rooms)
        {
            if (room == null || _subscribedRooms.Contains(room)) continue;
            room.AnchorCreatedEvent.AddListener(_ => OnAnchorChanged());
            room.AnchorRemovedEvent.AddListener(_ => OnAnchorChanged());
            room.AnchorUpdatedEvent.AddListener(_ => OnAnchorChanged());
            _subscribedRooms.Add(room);
        }
    }

    private void OnAnchorChanged()
    {
        TryFindTable();
    }

    private void TryFindTable()
    {
        if (MRUK.Instance == null) return;

        Vector3 camPos = referenceCamera != null ? referenceCamera.transform.position : Vector3.zero;
        _allTables.Clear();
        _labelCounts.Clear();

        // 公式パターン: 現在の部屋のみ走査（他の場所でスキャンした部屋を混ぜない）
        var currentRoom = MRUK.Instance.GetCurrentRoom();
        if (currentRoom != null)
        {
            foreach (var a in currentRoom.Anchors)
            {
                if (a == null) continue;
                string lblName = a.Label.ToString();
                if (!_labelCounts.ContainsKey(lblName)) _labelCounts[lblName] = 0;
                _labelCounts[lblName]++;
                if (a.HasAnyLabel(MRUKAnchor.SceneLabels.TABLE))
                    _allTables.Add(a);
            }
        }

        _allTables.Sort((x, y) => Vector3.Distance(x.transform.position, camPos)
                                     .CompareTo(Vector3.Distance(y.transform.position, camPos)));

        if (_allTables.Count > 0)
        {
            _selectedTableIndex = Mathf.Clamp(_selectedTableIndex, 0, _allTables.Count - 1);
            _table = _allTables[_selectedTableIndex];
        }
        else
        {
            _table = null;
        }
        _sideNormalsValid = false;

        // 可視化は AnchorPrefabSpawner（公式）が担当。ここでは色のみ更新。
        RecolorSelected();
    }

    private void CycleTable(int delta)
    {
        if (_allTables.Count == 0) return;
        _selectedTableIndex = (_selectedTableIndex + delta + _allTables.Count) % _allTables.Count;
        _table = _allTables[_selectedTableIndex];
        _sideNormalsValid = false;
        RecolorSelected();
    }

    // ===== TABLE 選択ハイライト =====
    // 可視化自体は公式 AnchorPrefabSpawner が担当（CurrentRoomOnly でスポーン）。
    // ここでは「現在選択中の TABLE」のみ色を上書きして強調する。

    private void RecolorSelected()
    {
        if (anchorSpawner == null) return;
        foreach (var kv in anchorSpawner.AnchorPrefabSpawnerObjects)
        {
            var anchor = kv.Key;
            var go = kv.Value;
            if (anchor == null || go == null) continue;
            if (!anchor.HasAnyLabel(MRUKAnchor.SceneLabels.TABLE)) continue;

            bool isSelected = (anchor == _table);
            bool isAimed = !isSelected && anchor == _aimedTable;
            Color c = isSelected ? selectedColor : (isAimed ? Color.yellow : tableColor);
            var lrs = go.GetComponentsInChildren<LineRenderer>(true);
            foreach (var lr in lrs)
            {
                lr.startColor = c;
                lr.endColor = c;
            }
        }
    }

    // ===== Update / input =====

    // A: 表示モード、右Grip+A: HUD、右Trigger: TABLE選択、B: 選択レイ表示切替。右Stick: MRUK空間の移動/旋回。
    // Y/X 長押し: 高さを広げる/狭める、左Grip+X: 再読込、左Grip+Y: Room Setup。
    // 左Stick上下: 内側alpha、左Stick+Trigger/Grip: 自分から見た側面を拡張/縮小。左X+Y+Trigger+Grip 長押し: 調整値リセット。
    private void Update()
    {
        if (!useControllerInput)
        {
            _resetHoldStartTime = -1f;
            _resetHoldTriggered = false;
            HideSelectionRayVisual();
            return;
        }
        if (_appPaused || !_appHasFocus)
        {
            _resetHoldStartTime = -1f;
            _resetHoldTriggered = false;
            HideSelectionRayVisual();
            return;
        }

        UpdatePassthroughLayerState();

        if (depthManager != null && !depthManager.enabled && Time.realtimeSinceStartup >= _resumeDepthEnableTime)
        {
            UpdateDepthManagerState();
        }

        UpdateAimedTable();

        _lastRightGripAdjust = OVRInput.Get(OVRInput.Axis1D.PrimaryHandTrigger, OVRInput.Controller.RTouch) > 0.5f;
        _lastLeftGripAdjust = OVRInput.Get(OVRInput.Axis1D.PrimaryHandTrigger, OVRInput.Controller.LTouch) > 0.5f;
        _lastLeftIndexAdjust = OVRInput.Get(OVRInput.Axis1D.PrimaryIndexTrigger, OVRInput.Controller.LTouch) > 0.5f;

        bool leftXHeld = OVRInput.Get(OVRInput.Button.One, OVRInput.Controller.LTouch);
        bool leftYHeld = OVRInput.Get(OVRInput.Button.Two, OVRInput.Controller.LTouch);
        bool resetChordHeld = leftXHeld && leftYHeld && _lastLeftIndexAdjust && _lastLeftGripAdjust;
        UpdateResetHold(resetChordHeld);

        // A button: TablePassthroughOverVr -> VrOnly -> PassthroughOnly.
        if (displayModeButton.GetDown())
        {
            if (_lastRightGripAdjust)
            {
                _debugHudVisible = !_debugHudVisible;
                UpdateHUDVisibility();
                Debug.Log($"[PTMC] Debug HUD = {(_debugHudVisible ? "ON" : "OFF")}");
                return;
            }

            CycleDisplayMode();
        }

        if (_lastLeftGripAdjust && !_lastLeftIndexAdjust && reloadMrukButton.GetDown())
            StartCoroutine(ReloadMRUKScene());

        if (_lastLeftGripAdjust && !_lastLeftIndexAdjust && roomSetupButton.GetDown())
            RequestRoomSetupAndReload();

        if (!resetChordHeld && !_lastLeftGripAdjust)
        {
            float upwardInput = (upwardIncreaseButton.Get() ? 1f : 0f)
                               - (upwardDecreaseButton.Get() ? 1f : 0f);
            if (!Mathf.Approximately(upwardInput, 0f))
            {
                float adjustedUpwardExtension = Mathf.Clamp(
                    upwardExtension + upwardInput * upwardAdjustSpeed * Time.deltaTime,
                    0f,
                    2f);
                if (!Mathf.Approximately(adjustedUpwardExtension, upwardExtension))
                {
                    upwardExtension = adjustedUpwardExtension;
                    MarkAdjustmentsDirty();
                }
            }
        }

        if (selectTableButton.GetDown())
            SelectAimedTable();

        bool snapFakeTablePressed = enableFakeTable
                                    && _lastRightGripAdjust
                                    && snapFakeTableButton.GetDown();
        if (snapFakeTablePressed)
        {
            if (referenceCamera != null)
                SnapFakeTableToView();
        }
        else if (toggleSelectionRayButton.GetDown())
        {
            showSelectionRay = !showSelectionRay;
            Debug.Log($"[PTMC] SelectionRay = {(showSelectionRay ? "ON" : "OFF")}");
        }

        _lastStickValue = GetRightThumbstick();
        const float stickDeadzone = 0.25f;
        ApplyMrukTrackingSpaceLocomotion(_lastStickValue, stickDeadzone);

        // Left stick selects a trim side by user-relative direction. Left index grows, left grip shrinks.
        _lastLeftStickValue = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, OVRInput.Controller.LTouch);
        _selectedTrimTarget = GetDominantTrimTarget(_lastLeftStickValue, stickDeadzone);
        if (!resetChordHeld && !_lastLeftIndexAdjust && !_lastLeftGripAdjust)
        {
            if (Mathf.Abs(_lastLeftStickValue.y) > stickDeadzone)
            {
                float adjustedInsideAlpha = Mathf.Clamp01(insideAlpha - _lastLeftStickValue.y * insideAlphaAdjustSpeed * Time.deltaTime);
                if (!Mathf.Approximately(adjustedInsideAlpha, insideAlpha))
                {
                    insideAlpha = adjustedInsideAlpha;
                    MarkAdjustmentsDirty();
                }
            }
        }
        else if (!resetChordHeld)
        {
            AdjustSelectedTrimTarget(_selectedTrimTarget, _lastLeftIndexAdjust, _lastLeftGripAdjust);
        }
    }

    private void UpdateResetHold(bool resetChordHeld)
    {
        if (!resetChordHeld)
        {
            _resetHoldStartTime = -1f;
            _resetHoldTriggered = false;
            return;
        }

        if (_resetHoldStartTime < 0f)
            _resetHoldStartTime = Time.realtimeSinceStartup;

        if (!_resetHoldTriggered
            && Time.realtimeSinceStartup - _resetHoldStartTime >= Mathf.Max(0f, resetHoldSeconds))
        {
            _resetHoldTriggered = true;
            ResetAdjustments();
        }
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

    private void ApplyMrukTrackingSpaceLocomotion(Vector2 stick, float deadzone)
    {
        float moveInput = Mathf.Abs(stick.y) > deadzone ? stick.y : 0f;
        float turnInput = Mathf.Abs(stick.x) > deadzone ? stick.x : 0f;
        if (Mathf.Approximately(moveInput, 0f) && Mathf.Approximately(turnInput, 0f)) return;

        // World Lock は trackingSpace を毎フレーム更新するため、Rig を直接動かさず公式のオフセットを使う。
        MRUK mruk = MRUK.Instance;
        if (mruk == null) return;

        Matrix4x4 offset = mruk.TrackingSpaceOffset;

        if (!Mathf.Approximately(moveInput, 0f))
        {
            Vector3 forward = referenceCamera != null ? referenceCamera.transform.forward : Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude >= 0.0001f)
            {
                Vector3 delta = forward.normalized * (moveInput * playerMoveSpeed * Time.deltaTime);
                offset = Matrix4x4.Translate(delta) * offset;
            }
        }

        if (!Mathf.Approximately(turnInput, 0f))
        {
            float yaw = turnInput * playerTurnSpeed * Time.deltaTime;
            Quaternion rotation = Quaternion.AngleAxis(yaw, Vector3.up);
            Vector3 pivot = referenceCamera != null ? referenceCamera.transform.position : Vector3.zero;
            Matrix4x4 rotateAroundCamera =
                Matrix4x4.Translate(pivot) *
                Matrix4x4.Rotate(rotation) *
                Matrix4x4.Translate(-pivot);
            offset = rotateAroundCamera * offset;
        }

        mruk.TrackingSpaceOffset = offset;
        _locomotionOffset = offset;
        ApplyMrukOffsetToPlayer(offset);
    }

    private void PreparePlayerFollowRoot()
    {
        Transform root = ResolvePlayerRoot();
        if (root == null) return;

        _playerBaseMatrix = Matrix4x4.TRS(root.position, root.rotation, Vector3.one);
        _playerBaseCaptured = true;

    }

    private void ApplyMrukOffsetToPlayer(Matrix4x4 offset)
    {
        if (!mirrorMrukOffsetToPlayer) return;

        Transform root = ResolvePlayerRoot();
        if (root == null) return;

        if (!_playerBaseCaptured)
        {
            _playerBaseMatrix = Matrix4x4.TRS(root.position, root.rotation, Vector3.one);
            _playerBaseCaptured = true;
        }

        Matrix4x4 playerMatrix = offset * _playerBaseMatrix;
        root.SetPositionAndRotation(playerMatrix.GetColumn(3), playerMatrix.rotation);
    }

    private Transform ResolvePlayerRoot()
    {
        if (playerRoot != null) return playerRoot;
        if (_resolvedPlayerRoot != null) return _resolvedPlayerRoot;

        GameObject player = GameObject.Find("Player");
        if (player != null)
        {
            _resolvedPlayerRoot = player.transform;
            return _resolvedPlayerRoot;
        }

        if (referenceCamera != null)
        {
            OVRCameraRig rig = referenceCamera.GetComponentInParent<OVRCameraRig>();
            if (rig != null)
            {
                _resolvedPlayerRoot = rig.transform;
                return _resolvedPlayerRoot;
            }
        }

        return null;
    }

    private int GetDominantTrimTarget(Vector2 stick, float deadzone)
    {
        float absX = Mathf.Abs(stick.x);
        float absY = Mathf.Abs(stick.y);
        if (absX < deadzone && absY < deadzone) return 0;

        if (_sideNormalsValid && TryGetUserHorizontalAxes(out Vector3 right, out Vector3 forward))
        {
            Vector3 direction = right * stick.x + forward * stick.y;
            if (direction.sqrMagnitude >= 0.0001f)
            {
                int bestTarget = 1;
                float bestDot = Vector3.Dot(_sideOutwardNormals[bestTarget], direction);
                for (int target = 2; target <= 4; target++)
                {
                    float dot = Vector3.Dot(_sideOutwardNormals[target], direction);
                    if (dot > bestDot)
                    {
                        bestTarget = target;
                        bestDot = dot;
                    }
                }
                return bestTarget;
            }
        }

        if (absX >= absY) return stick.x < 0f ? 1 : 2; // W-, W+
        return stick.y < 0f ? 3 : 4; // D-, D+
    }

    private bool TryGetUserHorizontalAxes(out Vector3 right, out Vector3 forward)
    {
        Camera cam = referenceCamera != null ? referenceCamera : ResolveCamera();
        if (cam == null)
        {
            right = Vector3.zero;
            forward = Vector3.zero;
            return false;
        }

        right = cam.transform.right;
        forward = cam.transform.forward;
        right.y = 0f;
        forward.y = 0f;
        if (right.sqrMagnitude < 0.0001f || forward.sqrMagnitude < 0.0001f)
            return false;

        right.Normalize();
        forward.Normalize();
        return true;
    }

    private void AdjustSelectedTrimTarget(int target, bool grow, bool shrink)
    {
        if (target == 0 || grow == shrink) return;

        float delta = HorizontalInsetAdjustSpeed * Time.deltaTime;
        float signedDelta = grow ? -delta : delta;
        float previousValue;
        float adjustedValue;

        switch (target)
        {
            case 1:
                previousValue = _widthMinInset;
                adjustedValue = ClampStoredSideInset(previousValue + signedDelta);
                _widthMinInset = adjustedValue;
                break;
            case 2:
                previousValue = _widthMaxInset;
                adjustedValue = ClampStoredSideInset(previousValue + signedDelta);
                _widthMaxInset = adjustedValue;
                break;
            case 3:
                previousValue = _depthMinInset;
                adjustedValue = ClampStoredSideInset(previousValue + signedDelta);
                _depthMinInset = adjustedValue;
                break;
            case 4:
                previousValue = _depthMaxInset;
                adjustedValue = ClampStoredSideInset(previousValue + signedDelta);
                _depthMaxInset = adjustedValue;
                break;
            default:
                return;
        }

        if (!Mathf.Approximately(adjustedValue, previousValue))
            MarkAdjustmentsDirty();
    }

    private static float ClampStoredSideInset(float value)
    {
        return Mathf.Clamp(value, -MaxHorizontalOutset, 1f);
    }

    private bool IsTableMode()
    {
        return displayMode == DisplayMode.TablePassthroughOverVr;
    }

    private bool IsVrVisibleMode()
    {
        return displayMode == DisplayMode.TablePassthroughOverVr || displayMode == DisplayMode.VrOnly;
    }

    private void CycleDisplayMode()
    {
        var next = (DisplayMode)(((int)displayMode + 1) % 3);
        ApplyDisplayMode(next, true);
    }

    private void ApplyDisplayMode(DisplayMode mode, bool log)
    {
        displayMode = mode;
        maskEnabled = IsTableMode();
        _lastAPressTime = Time.time;

        if (!IsTableMode() && maskRenderer != null)
            maskRenderer.enabled = false;

        UpdateVirtualSceneState(IsVrVisibleMode());
        UpdateDepthManagerState();

        if (log)
            Debug.Log($"[PTMC] DisplayMode = {displayMode}");
    }

    private void UpdateAimedTable()
    {
        MRUKAnchor previous = _aimedTable;
        _aimedTable = null;

        if (_allTables.Count == 0)
        {
            _lastTableSelectInfo = "aim:none";
            UpdateSelectionRayVisual(GetSelectionRay(), tableSelectRayLength, false);
            if (previous != null) RecolorSelected();
            return;
        }

        Ray ray = GetSelectionRay();
        float bestDistance = tableSelectRayLength;
        foreach (var table in _allTables)
        {
            if (table == null) continue;
            if (TryRaycastTable(table, ray, out float distance) && distance < bestDistance)
            {
                bestDistance = distance;
                _aimedTable = table;
            }
        }

        UpdateSelectionRayVisual(ray, _aimedTable != null ? bestDistance : tableSelectRayLength, _aimedTable != null);

        _lastTableSelectInfo = _aimedTable != null
            ? $"aim={_allTables.IndexOf(_aimedTable) + 1}/{_allTables.Count} d={bestDistance:F2}m"
            : "aim:none";

        if (previous != _aimedTable) RecolorSelected();
    }

    private void SelectAimedTable()
    {
        if (_aimedTable == null) return;
        int index = _allTables.IndexOf(_aimedTable);
        if (index < 0) return;
        _selectedTableIndex = index;
        _table = _aimedTable;
        _sideNormalsValid = false;
        _lastTableSelectInfo = $"selected={_selectedTableIndex + 1}/{_allTables.Count}";
        RecolorSelected();
    }

    private Ray GetSelectionRay()
    {
        var rig = FindAnyObjectByType<OVRCameraRig>();
        if (rig != null && rig.rightControllerAnchor != null)
            return new Ray(rig.rightControllerAnchor.position, rig.rightControllerAnchor.forward);

        var cam = ResolveCamera();
        if (cam != null)
            return new Ray(cam.transform.position, cam.transform.forward);

        return new Ray(Vector3.zero, Vector3.forward);
    }

    private void UpdateSelectionRayVisual(Ray ray, float length, bool hit)
    {
        if (!showSelectionRay)
        {
            HideSelectionRayVisual();
            return;
        }

        LineRenderer lr = EnsureSelectionRayRenderer();
        if (lr == null) return;

        lr.enabled = true;
        lr.startWidth = selectionRayWidth;
        lr.endWidth = selectionRayWidth;
        Color color = hit ? selectionRayHitColor : selectionRayColor;
        lr.startColor = color;
        lr.endColor = color;
        lr.SetPosition(0, ray.origin);
        lr.SetPosition(1, ray.origin + ray.direction.normalized * Mathf.Max(0.01f, length));
    }

    private LineRenderer EnsureSelectionRayRenderer()
    {
        if (_selectionRayRenderer != null) return _selectionRayRenderer;

        var go = new GameObject("PTMC_SelectionRay");
        _selectionRayRenderer = go.AddComponent<LineRenderer>();
        _selectionRayRenderer.useWorldSpace = true;
        _selectionRayRenderer.positionCount = 2;
        _selectionRayRenderer.numCapVertices = 4;
        _selectionRayRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _selectionRayRenderer.receiveShadows = false;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader != null)
        {
            _selectionRayMaterial = new Material(shader);
            _selectionRayRenderer.sharedMaterial = _selectionRayMaterial;
        }

        return _selectionRayRenderer;
    }

    private void HideSelectionRayVisual()
    {
        if (_selectionRayRenderer != null && _selectionRayRenderer.enabled)
            _selectionRayRenderer.enabled = false;
    }

    private bool TryRaycastTable(MRUKAnchor table, Ray worldRay, out float worldDistance)
    {
        Matrix4x4 tableLocalToWorld = table.transform.localToWorldMatrix;
        if (mirrorMrukOffsetToMask)
            tableLocalToWorld = _locomotionOffset * tableLocalToWorld;

        Matrix4x4 worldToLocal = tableLocalToWorld.inverse;
        Vector3 localOrigin = worldToLocal.MultiplyPoint3x4(worldRay.origin);
        Vector3 localDirection = worldToLocal.MultiplyVector(worldRay.direction);
        Ray localRay = new Ray(localOrigin, localDirection.normalized);
        Bounds bounds = table.VolumeBounds ?? new Bounds(Vector3.zero, Vector3.one * 0.5f);

        if (bounds.IntersectRay(localRay, out float localDistance))
        {
            Vector3 localHit = localOrigin + localRay.direction * localDistance;
            Vector3 worldHit = tableLocalToWorld.MultiplyPoint3x4(localHit);
            worldDistance = Vector3.Distance(worldRay.origin, worldHit);
            return true;
        }

        worldDistance = 0f;
        return false;
    }

    private void LateUpdate()
    {
        TrySaveAdjustments();

        if (_appPaused || !_appHasFocus)
        {
            if (maskRenderer != null && maskRenderer.enabled) maskRenderer.enabled = false;
            return;
        }

        UpdateHUDPose();
        RefreshStatusText();

        if (maskRenderer == null) return;

        if (depthManager != null && !depthManager.enabled)
        {
            if (maskRenderer.enabled) maskRenderer.enabled = false;
            return;
        }

        if (_table == null && MRUK.Instance != null && MRUK.Instance.GetCurrentRoom() != null)
            TryFindTable();

        bool depthReady = depthManager != null && depthManager.enabled && depthManager.IsDepthAvailable;
        bool useMRUKTable = _table != null;
        bool useFakeTable = enableFakeTable && !useMRUKTable && debugFakeTable != null;
        bool hasTableSource = useMRUKTable || useFakeTable;
        if (!hasTableSource) _sideNormalsValid = false;
        bool shouldRender = IsTableMode() && depthReady && hasTableSource && _depthSupported;

        UpdateVirtualSceneState(IsVrVisibleMode());

        if (maskRenderer.enabled != shouldRender)
            maskRenderer.enabled = shouldRender;
        if (!shouldRender) return;

        Matrix4x4 tableLocalToWorld;
        Vector3 halfSize;
        Vector3 boundsCenter;

        if (useFakeTable)
        {
            tableLocalToWorld = debugFakeTable.localToWorldMatrix;
            halfSize     = debugFakeTableSize * 0.5f;
            boundsCenter = Vector3.zero;
        }
        else
        {
            // MRUK anchor の姿勢を基準にし、必要なら下でロコモーションオフセットを重ねる。
            tableLocalToWorld = _table.transform.localToWorldMatrix;
            var b = _table.VolumeBounds ?? new Bounds(Vector3.zero, Vector3.one * 0.5f);
            halfSize     = b.extents;
            boundsCenter = b.center;
        }

        if (mirrorMrukOffsetToMask)
            tableLocalToWorld = _locomotionOffset * tableLocalToWorld;

        Matrix4x4 worldToLocal       = tableLocalToWorld.inverse;
        // Bounds.center を原点へ移し、深度から復元したワールド座標を机OBBのローカル座標へ変換する。
        Matrix4x4 worldToBoundsLocal = Matrix4x4.Translate(-boundsCenter) * worldToLocal;

        // MRUK の VolumeBounds は上方向のローカル軸が固定とは限らないため、ワールド上向きに最も近い軸を選ぶ。
        Vector3 worldUp = Vector3.up;
        Vector3 boundsLocalUp = worldToBoundsLocal.MultiplyVector(worldUp);
        Vector3 absUp = new Vector3(Mathf.Abs(boundsLocalUp.x), Mathf.Abs(boundsLocalUp.y), Mathf.Abs(boundsLocalUp.z));
        _upAxisIndex = (absUp.x >= absUp.y && absUp.x >= absUp.z) ? 0
                     : (absUp.y >= absUp.z) ? 1 : 2;
        _upAxisSign = boundsLocalUp[_upAxisIndex] >= 0f ? +1f : -1f;

        int horizontalA = _upAxisIndex == 0 ? 1 : 0;
        int horizontalB = _upAxisIndex == 2 ? 1 : 2;
        if (halfSize[horizontalA] >= halfSize[horizontalB])
        {
            _widthAxisIndex = horizontalA;
            _depthAxisIndex = horizontalB;
        }
        else
        {
            _widthAxisIndex = horizontalB;
            _depthAxisIndex = horizontalA;
        }

        Vector3 widthWorldDirection = Vector3.zero;
        widthWorldDirection[_widthAxisIndex] = 1f;
        widthWorldDirection = tableLocalToWorld.MultiplyVector(widthWorldDirection).normalized;
        widthWorldDirection.y = 0f;

        Vector3 depthWorldDirection = Vector3.zero;
        depthWorldDirection[_depthAxisIndex] = 1f;
        depthWorldDirection = tableLocalToWorld.MultiplyVector(depthWorldDirection).normalized;
        depthWorldDirection.y = 0f;

        _sideNormalsValid = widthWorldDirection.sqrMagnitude >= 0.0001f
                         && depthWorldDirection.sqrMagnitude >= 0.0001f;
        if (_sideNormalsValid)
        {
            widthWorldDirection.Normalize();
            depthWorldDirection.Normalize();
            _sideOutwardNormals[1] = -widthWorldDirection;
            _sideOutwardNormals[2] = widthWorldDirection;
            _sideOutwardNormals[3] = -depthWorldDirection;
            _sideOutwardNormals[4] = depthWorldDirection;
        }

        Vector3 boundsMin = -halfSize;
        Vector3 boundsMax =  halfSize;
        if (_upAxisSign > 0f) boundsMax[_upAxisIndex] += upwardExtension;
        else                  boundsMin[_upAxisIndex] -= upwardExtension;

        // 拡張量と各側面の inset/outset は、机ローカル軸に沿ったメートル値。
        ApplySideInsets(ref boundsMin, ref boundsMax, _widthAxisIndex, _widthMinInset, _widthMaxInset);
        ApplySideInsets(ref boundsMin, ref boundsMax, _depthAxisIndex, _depthMinInset, _depthMaxInset);

        _lastBoundsCenter = boundsCenter;
        _lastBoundsSize   = boundsMax - boundsMin;

        maskRenderer.GetPropertyBlock(_mpb);
        _mpb.SetVector(BoundsMinID, boundsMin);
        _mpb.SetVector(BoundsMaxID, boundsMax);
        _mpb.SetMatrix(W2BLocalID,  worldToBoundsLocal);
        _mpb.SetFloat(InsideAlphaID, insideAlpha);
        _mpb.SetFloat(DebugMaskModeID, DebugMaskModeValue);
        _mpb.SetFloat(DebugOverlayAlphaID, DebugOverlayAlpha);
        maskRenderer.SetPropertyBlock(_mpb);
    }

    private static void ApplySideInsets(ref Vector3 boundsMin, ref Vector3 boundsMax, int axis, float minInset, float maxInset)
    {
        float available = Mathf.Max(0f, boundsMax[axis] - boundsMin[axis] - 0.02f);
        float appliedMinInset = ClampSideInset(minInset, available);
        float remaining = available - Mathf.Max(0f, appliedMinInset);
        float appliedMaxInset = ClampSideInset(maxInset, remaining);
        boundsMin[axis] += appliedMinInset;
        boundsMax[axis] -= appliedMaxInset;
    }

    private static float ClampSideInset(float value, float positiveLimit)
    {
        if (value < 0f)
            return Mathf.Clamp(value, -MaxHorizontalOutset, 0f);
        return Mathf.Clamp(value, 0f, positiveLimit);
    }

    private void UpdatePassthroughLayerState()
    {
        bool shouldEnable = !_appPaused
                         && _appHasFocus
                         && Time.realtimeSinceStartup >= _resumeDepthEnableTime
                         && displayMode != DisplayMode.VrOnly;

        UpdateHUDVisibility(!_appPaused && _appHasFocus);

        var layer = ResolvePassthroughLayer();
        if (layer == null) return;

        layer.textureOpacity = 1f;

        if (layer.enabled == shouldEnable) return;
        layer.enabled = shouldEnable;
        Debug.Log($"[PTMC] OVRPassthroughLayer {(shouldEnable ? "enabled" : "disabled")}");
    }

    private void UpdateHUDVisibility(bool appVisible = true)
    {
        if (_hudCanvas == null) return;
        bool shouldShow = appVisible && _debugHudVisible;
        if (_hudCanvas.enabled != shouldShow)
            _hudCanvas.enabled = shouldShow;
    }

    private void ResolveVirtualSceneRoots()
    {
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        var matches = new System.Collections.Generic.List<GameObject>();
        foreach (var root in roots)
        {
            if (root == null) continue;
            if (virtualSceneRootNames != null && System.Array.IndexOf(virtualSceneRootNames, root.name) >= 0)
                matches.Add(root);
        }

        _virtualSceneRoots = matches.ToArray();
        Debug.Log($"[PTMC] Virtual scene roots: {_virtualSceneRoots.Length}");
    }

    private void UpdateVirtualSceneState(bool tableMaskMode)
    {
        bool showVirtualScene = tableMaskMode;
        if (_virtualSceneVisible != showVirtualScene)
        {
            if (_virtualSceneRoots == null) ResolveVirtualSceneRoots();
            foreach (var root in _virtualSceneRoots)
            {
                if (root != null && root.activeSelf != showVirtualScene)
                    root.SetActive(showVirtualScene);
            }
            _virtualSceneVisible = showVirtualScene;
        }

        var cam = ResolveCamera();
        bool passthroughOnly = !tableMaskMode;
        if (cam != null && _passthroughOnlyCameraMode != passthroughOnly)
        {
            if (passthroughOnly)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            }
            else
            {
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.backgroundColor = Color.black;
            }
            _passthroughOnlyCameraMode = passthroughOnly;
        }

        var layer = ResolvePassthroughLayer();
        if (layer != null)
        {
            layer.textureOpacity = 1f;
        }

        UpdatePassthroughLayerState();
    }

    private void UpdateDepthManagerState()
    {
        if (depthManager == null) return;

        bool shouldEnable = _depthSupported
                         && !_appPaused
                         && _appHasFocus
                         && Time.realtimeSinceStartup >= _resumeDepthEnableTime
                         && (!enableDepthOnlyWhileMaskEnabled || IsTableMode());

        if (depthManager.enabled == shouldEnable) return;

        depthManager.enabled = shouldEnable;
        if (shouldEnable)
        {
            depthManager.OcclusionShadersMode = occlusionMode;
            Debug.Log("[PTMC] EnvironmentDepthManager enabled");
        }
        else
        {
            if (maskRenderer != null) maskRenderer.enabled = false;
            Debug.Log("[PTMC] EnvironmentDepthManager disabled");
        }
    }

    // ===== HUD =====

    private void EnsureHUD()
    {
        if (_statusText != null) return;
        var cam = ResolveCamera();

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
        textRT.pivot     = new Vector2(0f, 1f);
        textRT.anchoredPosition = new Vector2(40f, -40f);
        textRT.sizeDelta = new Vector2(1500f, 700f);

        UpdateHUDPose();
    }

    private void UpdateHUDPose()
    {
        if (_hudCanvas == null) return;
        var cam = ResolveCamera();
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

    private void RefreshStatusText()
    {
        if (_statusText == null) return;

        bool depthReady = depthManager != null && depthManager.enabled && depthManager.IsDepthAvailable;
        bool depthEnabled = depthManager != null && depthManager.enabled;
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

        bool useFakeTable = enableFakeTable && _table == null && debugFakeTable != null;
        bool hasTableSource = _table != null || useFakeTable;
        string activeSource = (_table != null) ? "MRUK" : (useFakeTable ? "FakeTable" : "None");
        string tableInfo = hasTableSource
            ? $"src={activeSource}  size={_lastBoundsSize}  center={_lastBoundsCenter}"
            : "Wait";

        string mrukTableInfo;
        if (_table != null)
        {
            Vector3 anchorWorldPos = _table.transform.position;
            float distToCam = referenceCamera != null
                ? Vector3.Distance(anchorWorldPos, referenceCamera.transform.position)
                : -1f;
            mrukTableInfo = $"[{_selectedTableIndex+1}/{_allTables.Count}] {_table.name} pos=({anchorWorldPos.x:F2},{anchorWorldPos.y:F2},{anchorWorldPos.z:F2}) dist={distToCam:F2}m";
        }
        else
        {
            mrukTableInfo = "no TABLE anchor found";
        }

        string labelCountStr = "";
        int shown = 0;
        foreach (var kv in _labelCounts)
        {
            if (shown >= 5) break;
            labelCountStr += $"{kv.Key}={kv.Value} ";
            shown++;
        }
        if (string.IsNullOrEmpty(labelCountStr)) labelCountStr = "(no anchors)";

        string upInfo = hasTableSource
            ? $"axis={(_upAxisIndex == 0 ? "X" : _upAxisIndex == 1 ? "Y" : "Z")} sign={(_upAxisSign > 0 ? "+" : "-")}"
            : "n/a";
        string horizontalInfo = hasTableSource
            ? $"W={AxisName(_widthAxisIndex)} D={AxisName(_depthAxisIndex)}"
            : "n/a";

        Vector3 camPos = referenceCamera != null ? referenceCamera.transform.position : Vector3.zero;
        Vector3 camFwd = referenceCamera != null ? referenceCamera.transform.forward  : Vector3.forward;
        Transform root = ResolvePlayerRoot();
        string playerInfo = root != null
            ? $"{root.name} pos=({root.position.x:F2},{root.position.y:F2},{root.position.z:F2}) yaw={root.eulerAngles.y:F1}"
            : "none";
        string offsetInfo = MRUK.Instance != null
            ? $"pos=({MRUK.Instance.TrackingSpaceOffset.GetColumn(3).x:F2},{MRUK.Instance.TrackingSpaceOffset.GetColumn(3).y:F2},{MRUK.Instance.TrackingSpaceOffset.GetColumn(3).z:F2}) yaw={MRUK.Instance.TrackingSpaceOffset.rotation.eulerAngles.y:F1}"
            : "n/a";

        bool aFlash = Time.time - _lastAPressTime < 0.5f;
        string aInd = aFlash ? "[A!]" : "[ A ]";
        string stickInd =
            (_lastStickValue.y >  0.5f ? "↑" : _lastStickValue.y < -0.5f ? "↓" : "・") +
            (_lastStickValue.x >  0.5f ? "→" : _lastStickValue.x < -0.5f ? "←" : "・");
        string leftStickInd = TrimTargetName(_selectedTrimTarget);
        string trimInfo = GetSelectedTrimInfo();
        string trimMode = _lastLeftIndexAdjust == _lastLeftGripAdjust
            ? "Hold"
            : _lastLeftIndexAdjust ? "Grow" : "Shrink";
        const string rightMode = "MRUKMove";
        bool rConnected = OVRInput.IsControllerConnected(OVRInput.Controller.RTouch);
        bool lConnected = OVRInput.IsControllerConnected(OVRInput.Controller.LTouch);
        string savedStatus = Time.realtimeSinceStartup - _lastResetTime < 2f
            ? "Reset"
            : persistAdjustments ? (_adjustmentsDirty ? "pending" : "yes") : "off";

        string err = string.IsNullOrEmpty(_lastError) || _table != null ? "" : $"\nERR: {_lastError}";

        int spawnedCount = anchorSpawner != null ? anchorSpawner.AnchorPrefabSpawnerObjects.Count : 0;
        _statusText.text =
            "=== Passthrough Table Mask (official MRUK + AnchorPrefabSpawner) ===\n" +
            $"Mode: {displayMode}    Mask: {(maskEnabled ? "ON" : "OFF")}    WorldLock: {worldLockActive}    Spawner: {(anchorSpawner != null ? "OK" : "NULL")}    Spawned: {spawnedCount}\n" +
            $"Supported: {_depthSupported}   DepthReady: {depthReady}   DepthEnabled: {depthEnabled}\n" +
            $"MRUK: RoomsTotal={roomCount}  Current={currentRoomName}  Subscribed={_mrukSubscribed}\n" +
            $"DataSource: {dataSourceStr}  DevResult: {_lastDevResult}\n" +
            $"Anchors(current room): {labelCountStr}\n" +
            $"MRUK Tbl: {mrukTableInfo}\n" +
            $"Active Src: {tableInfo}\n" +
            $"RaySelect: {_lastTableSelectInfo}  Ray: {(showSelectionRay ? "ON" : "OFF")}  SpaceSetup: {(_spaceSetupInProgress ? "Busy" : "Ready")}\n" +
            $"Axes: Up={upInfo}  {horizontalInfo}\n" +
            $"MaskRange: Up={upwardExtension:F2}m  W-={_widthMinInset:F2} W+={_widthMaxInset:F2}  D-={_depthMinInset:F2} D+={_depthMaxInset:F2}\n" +
            $"{trimInfo}\n" +
            $"InsideAlpha={insideAlpha:F2}  Saved: {savedStatus}\n" +
            $"ShaderDebug: {(DebugMaskModeValue > 0.5f ? "ON" : "OFF")} mode={DebugMaskModeValue:F1}\n" +
            $"Cam: ({camPos.x:F2},{camPos.y:F2},{camPos.z:F2})  fwd=({camFwd.x:F2},{camFwd.y:F2},{camFwd.z:F2})\n" +
            $"PlayerRoot: {playerInfo}\n" +
            $"TrackingSpaceOffset: {offsetInfo}  MaskMirror={(mirrorMrukOffsetToMask ? "ON" : "OFF")}\n" +
            $"Input: {aInd} R-stick:{stickInd} {rightMode}  L-select:{leftStickInd} {trimMode}  R={rConnected} L={lConnected}\n" +
            $"A=display mode  R-stick Y=MRUK offset move  R-stick X=MRUK offset turn  R-grip+A=debug HUD  B=ray{(enableFakeTable ? "  R-grip+B=snap fake" : "")}\n" +
            "L-stick Y=inside alpha  L-stick+index/grip selects side by user direction (left/right/near/far) and grows/shrinks\n" +
            "Y/X=height up/down  L-grip+X=MRUK reload  L-grip+Y=room setup\n" +
            "L-X+Y+index+grip hold=reset" +
            err;
    }

    private string GetSelectedTrimInfo()
    {
        if (_selectedTrimTarget == 0) return "Trim: -";

        string userDirection = "n/a";
        if (_sideNormalsValid
            && _selectedTrimTarget < _sideOutwardNormals.Length
            && TryGetUserHorizontalAxes(out Vector3 right, out Vector3 forward))
        {
            Vector3 normal = _sideOutwardNormals[_selectedTrimTarget];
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

        return $"Trim: {TrimTargetName(_selectedTrimTarget)} (user {userDirection})";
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

    // ===== Public API =====

    public void SetMaskEnabled(bool value) => ApplyDisplayMode(value ? DisplayMode.TablePassthroughOverVr : DisplayMode.PassthroughOnly, false);
    public void ToggleMask()                => CycleDisplayMode();
    public void SetUpwardExtension(float m)
    {
        float adjustedValue = Mathf.Clamp(m, 0f, 2f);
        if (Mathf.Approximately(adjustedValue, upwardExtension)) return;
        upwardExtension = adjustedValue;
        MarkAdjustmentsDirty();
    }

    public void SetWidthInset(float m)
    {
        float inset = ClampStoredSideInset(m);
        bool changed = !Mathf.Approximately(inset, _widthMinInset)
                    || !Mathf.Approximately(inset, _widthMaxInset);
        _widthMinInset = inset;
        _widthMaxInset = inset;
        if (changed) MarkAdjustmentsDirty();
    }

    public void SetDepthInset(float m)
    {
        float inset = ClampStoredSideInset(m);
        bool changed = !Mathf.Approximately(inset, _depthMinInset)
                    || !Mathf.Approximately(inset, _depthMaxInset);
        _depthMinInset = inset;
        _depthMaxInset = inset;
        if (changed) MarkAdjustmentsDirty();
    }

    public void SnapFakeTableToView()
    {
        var cam = ResolveCamera();
        if (cam == null) return;
        if (debugFakeTable == null)
        {
            var go = new GameObject("FakeTable_Auto");
            debugFakeTable = go.transform;
        }
        Vector3 fwd = cam.transform.forward;
        Vector3 horizFwd = new Vector3(fwd.x, 0f, fwd.z);
        if (horizFwd.sqrMagnitude < 0.0001f) horizFwd = Vector3.forward;
        horizFwd.Normalize();
        Vector3 horizPos = cam.transform.position + horizFwd * fakeTableForwardDistance;
        debugFakeTable.position = new Vector3(horizPos.x, fakeTableHeight, horizPos.z);
        debugFakeTable.rotation = Quaternion.LookRotation(horizFwd, Vector3.up);
        debugFakeTable.localScale = Vector3.one;
        _sideNormalsValid = false;
    }
}

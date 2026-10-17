using UnityEngine;

[DisallowMultipleComponent]
public class DepthMaskAdjustmentStore : MonoBehaviour
{
    private const float AdjustmentSaveDelay = 1.0f;

    [Header("References")]
    [SerializeField] private PassthroughTableMaskController controller;
    [SerializeField] private DepthMaskInput input;
    [SerializeField] private DepthMaskHud hud;

    [Header("Persistence")]
    [SerializeField] private bool persistAdjustments = true;
    [SerializeField] private string persistenceKeyPrefix = "DepthMaskOverlay.";

    private float _defaultInsideAlpha;
    private float _defaultUpwardExtension;
    private float _defaultWidthMinInset;
    private float _defaultWidthMaxInset;
    private float _defaultDepthMinInset;
    private float _defaultDepthMaxInset;
    private bool _adjustmentsDirty;
    private float _lastAdjustmentChangeTime;
    private float _lastResetTime = -10f;
    private bool _subscribed;
    private bool _suppressAdjustmentChanged;

    private string InsideAlphaPreferenceKey => persistenceKeyPrefix + "InsideAlpha";
    private string UpwardExtensionPreferenceKey => persistenceKeyPrefix + "UpwardExtension";
    private string WidthMinInsetPreferenceKey => persistenceKeyPrefix + "WidthMinInset";
    private string WidthMaxInsetPreferenceKey => persistenceKeyPrefix + "WidthMaxInset";
    private string DepthMinInsetPreferenceKey => persistenceKeyPrefix + "DepthMinInset";
    private string DepthMaxInsetPreferenceKey => persistenceKeyPrefix + "DepthMaxInset";

    public bool PersistAdjustments => persistAdjustments;
    public bool AdjustmentsDirty => _adjustmentsDirty;
    public float LastResetTime => _lastResetTime;
    public string SavedStatus => Time.realtimeSinceStartup - _lastResetTime < 2f
        ? "Reset"
        : persistAdjustments ? (_adjustmentsDirty ? "pending" : "yes") : "off";

    private void Awake()
    {
        if (controller == null) controller = GetComponent<PassthroughTableMaskController>();
        if (input == null) input = GetComponent<DepthMaskInput>();
        if (hud == null) hud = GetComponent<DepthMaskHud>();
    }

    private void OnEnable()
    {
        Subscribe();
    }

    private void Subscribe()
    {
        if (_subscribed || controller == null) return;
        controller.AdjustmentChanged += MarkAdjustmentsDirty;
        _subscribed = true;
    }

    public void CaptureDefaultAdjustments()
    {
        if (controller == null) return;
        _defaultInsideAlpha = controller.InsideAlpha;
        _defaultUpwardExtension = controller.UpwardExtension;
        _defaultWidthMinInset = controller.WidthMinInset;
        _defaultWidthMaxInset = controller.WidthMaxInset;
        _defaultDepthMinInset = controller.DepthMinInset;
        _defaultDepthMaxInset = controller.DepthMaxInset;
    }

    public void LoadAdjustments()
    {
        if (!persistAdjustments || controller == null) return;

        bool loadedAny = false;
        _suppressAdjustmentChanged = true;
        try
        {
            if (PlayerPrefs.HasKey(InsideAlphaPreferenceKey))
            {
                controller.InsideAlpha = PlayerPrefs.GetFloat(InsideAlphaPreferenceKey);
                loadedAny = true;
            }
            if (PlayerPrefs.HasKey(UpwardExtensionPreferenceKey))
            {
                controller.UpwardExtension = PlayerPrefs.GetFloat(UpwardExtensionPreferenceKey);
                loadedAny = true;
            }
            if (PlayerPrefs.HasKey(WidthMinInsetPreferenceKey))
            {
                controller.WidthMinInset = PlayerPrefs.GetFloat(WidthMinInsetPreferenceKey);
                loadedAny = true;
            }
            if (PlayerPrefs.HasKey(WidthMaxInsetPreferenceKey))
            {
                controller.WidthMaxInset = PlayerPrefs.GetFloat(WidthMaxInsetPreferenceKey);
                loadedAny = true;
            }
            if (PlayerPrefs.HasKey(DepthMinInsetPreferenceKey))
            {
                controller.DepthMinInset = PlayerPrefs.GetFloat(DepthMinInsetPreferenceKey);
                loadedAny = true;
            }
            if (PlayerPrefs.HasKey(DepthMaxInsetPreferenceKey))
            {
                controller.DepthMaxInset = PlayerPrefs.GetFloat(DepthMaxInsetPreferenceKey);
                loadedAny = true;
            }
        }
        finally
        {
            _suppressAdjustmentChanged = false;
        }

        if (loadedAny)
        {
            Debug.Log($"[PTMC] Loaded adjustments: InsideAlpha={controller.InsideAlpha:F3}, UpwardExtension={controller.UpwardExtension:F3}, " +
                      $"WidthMinInset={controller.WidthMinInset:F3}, WidthMaxInset={controller.WidthMaxInset:F3}, " +
                      $"DepthMinInset={controller.DepthMinInset:F3}, DepthMaxInset={controller.DepthMaxInset:F3}");
        }
    }

    public void MarkAdjustmentsDirty()
    {
        if (_suppressAdjustmentChanged || !persistAdjustments) return;
        _adjustmentsDirty = true;
        _lastAdjustmentChangeTime = Time.realtimeSinceStartup;
    }

    public void TrySaveAdjustments()
    {
        if (_adjustmentsDirty && Time.realtimeSinceStartup - _lastAdjustmentChangeTime >= AdjustmentSaveDelay)
            SaveAdjustments();
    }

    public void SaveAdjustments()
    {
        if (!_adjustmentsDirty) return;
        if (!persistAdjustments)
        {
            _adjustmentsDirty = false;
            return;
        }
        if (controller == null) return;

        PlayerPrefs.SetFloat(InsideAlphaPreferenceKey, controller.InsideAlpha);
        PlayerPrefs.SetFloat(UpwardExtensionPreferenceKey, controller.UpwardExtension);
        PlayerPrefs.SetFloat(WidthMinInsetPreferenceKey, controller.WidthMinInset);
        PlayerPrefs.SetFloat(WidthMaxInsetPreferenceKey, controller.WidthMaxInset);
        PlayerPrefs.SetFloat(DepthMinInsetPreferenceKey, controller.DepthMinInset);
        PlayerPrefs.SetFloat(DepthMaxInsetPreferenceKey, controller.DepthMaxInset);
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

    public void ResetAdjustments()
    {
        if (controller == null) return;

        _suppressAdjustmentChanged = true;
        try
        {
            controller.InsideAlpha = _defaultInsideAlpha;
            controller.UpwardExtension = _defaultUpwardExtension;
            controller.WidthMinInset = _defaultWidthMinInset;
            controller.WidthMaxInset = _defaultWidthMaxInset;
            controller.DepthMinInset = _defaultDepthMinInset;
            controller.DepthMaxInset = _defaultDepthMaxInset;
        }
        finally
        {
            _suppressAdjustmentChanged = false;
        }

        ClearSavedAdjustments();
        _adjustmentsDirty = false;
        _lastResetTime = Time.realtimeSinceStartup;
        Debug.Log("[PTMC] Adjustments reset to defaults");
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus) SaveAdjustments();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) SaveAdjustments();
    }

    private void OnApplicationQuit()
    {
        SaveAdjustments();
    }

    private void OnDisable()
    {
        SaveAdjustments();
        if (_subscribed && controller != null)
        {
            controller.AdjustmentChanged -= MarkAdjustmentsDirty;
            _subscribed = false;
        }
    }
}

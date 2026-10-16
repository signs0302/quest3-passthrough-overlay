using System.Collections.Generic;
using Meta.XR;
using PassthroughCameraSamples.CameraToWorld;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>
/// 通常クロマキー + クロップモード切替。
/// Mode 0 DownOnly : keyMask(最大ブロブ + minBlobPixels超) → 下方向Dilate → クロップ（緑は透過）
/// Mode 1 InFill   : keyMask(最大ブロブ + minBlobPixels超) → 下方向Dilate → クロップ（緑エリアも表示）
/// Mode 2 ChromaKey: 通常クロマキー（指定色を透過）
/// Mode 3 InvChroma: インバースクロマキー（指定色のみ表示）
/// Mode 4 HandOnly : 左右の手ボーンから作ったマスク領域のみ表示
/// 左眼用の PassthroughCameraAccess、RawImage、Canvas、右コントローラを Inspector で割り当てて使う。
/// Hidden シェーダは prefab から参照済み。独自構成で Shader.Find に頼る場合のみ Always Included Shaders に登録する。
/// </summary>
public class CropChromaKeyController : MonoBehaviour
{
    private static readonly string[] ModeNames = { "DownOnly", "InFill", "ChromaKey", "InvChroma", "HandOnly" };
    private const float BlobInterval = 0.1f;

    [System.Serializable]
    private struct Slot
    {
        public float hueRange;
        public float satRange;
        public float valRange;
        public int   downsample;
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
    }

    // カメラごとに独立させるGPU/CPUリソース一式。
    private sealed class CameraPipeline
    {
        public string                    label;
        public PassthroughCameraAccess   cameraAccess;
        public Canvas                    canvas;
        public RawImage                  rawImage;
        public AlwaysOnTopCanvas         alwaysOnTopCanvas;

        public RenderTexture keyMaskRT;
        public RenderTexture filteredMaskRT;
        public RenderTexture dilateA;
        public RenderTexture dilateB;
        public RenderTexture outputRT;

        public Texture2D readableTex;
        public Texture2D handMaskTex;
        public Color32[] handMaskBuf;
        public string handDebugStr = "";
        public string camDebugStr = "";

        public Texture2D blobWriteTex;
        public Color32[] blobWriteBuf;
        public int[] blobLabels;
        public int[] blobQueue;
        public int[] blobSizes;
        public float blobTimer;
        public bool blobRequestPending;
        public int blobGeneration;

        public bool canvasScaleSet;
        public GameObject runtimeCameraObject;
        public GameObject runtimeCanvasObject;
    }

    [Header("References")]
    [FormerlySerializedAs("camManager")]
    [SerializeField] private PassthroughCameraAccess camAccess;
    [SerializeField] private RawImage             targetRawImage;
    [SerializeField] private Transform            rightController;
    [SerializeField] private Canvas               targetCanvas;
    [SerializeField] private Transform            locomotionRoot;
    [SerializeField] private Shader               cropShader;

    [Header("Stereo")]
    [SerializeField] private bool stereoCameras = true;
    [SerializeField] private CanvasPosition canvasPosition;

    [Header("Crop Mode")]
    [SerializeField] private int cropMethod  = 0;
    [SerializeField, Range(0, 5000)] private int minBlobPixels = 0;

    [Header("UI (Optional)")]
    [SerializeField] private Text  statusText;
    [SerializeField] private Image keyColorPreview;
    [SerializeField] private bool  autoCreateUI          = true;
    [SerializeField] private float statusRefreshInterval = 0.15f;

    [Header("Hand Mask")]
    [SerializeField] private OVRSkeleton leftHandSkeleton;
    [SerializeField] private OVRSkeleton rightHandSkeleton;
    [SerializeField, Range(0.01f, 0.15f)] private float handJointRadius = 0.04f;

    [Header("Display")]
    [SerializeField] private bool showDefaultImage      = false;
    [SerializeField] private bool transparentBackground = true;
    [SerializeField] private bool renderCanvasInFrontOfScene = true;
    [SerializeField] private bool useRightGripAndStickForMinBlobPixels = true;

    [Header("Controller Input")]
    [SerializeField] private ControllerButton toggleHudButton = new ControllerButton { controller = OVRInput.Controller.RTouch, button = OVRInput.Button.One };
    [SerializeField] private ControllerButton nextPresetButton = new ControllerButton { controller = OVRInput.Controller.RTouch, button = OVRInput.Button.Two };
    [SerializeField] private ControllerButton toggleDefaultImageButton = new ControllerButton { controller = OVRInput.Controller.LTouch, button = OVRInput.Button.One };
    [SerializeField] private ControllerButton nextDisplayModeButton = new ControllerButton { controller = OVRInput.Controller.LTouch, button = OVRInput.Button.Two };
    [SerializeField] private ControllerButton pickKeyColorButton = new ControllerButton { controller = OVRInput.Controller.RTouch, button = OVRInput.Button.PrimaryIndexTrigger };

    [Header("Slots")]
    [SerializeField] private int    activeSlotIndex = 1;
    [SerializeField] private Slot[] slots = new Slot[5]
    {
        new Slot { hueRange = 0.06f, satRange = 0.28f, valRange = 0.28f, downsample = 6 },
        new Slot { hueRange = 0.08f, satRange = 0.35f, valRange = 0.35f, downsample = 6 },
        new Slot { hueRange = 0.10f, satRange = 0.45f, valRange = 0.45f, downsample = 5 },
        new Slot { hueRange = 0.12f, satRange = 0.55f, valRange = 0.55f, downsample = 4 },
        new Slot { hueRange = 0.14f, satRange = 0.65f, valRange = 0.65f, downsample = 4 },
    };

    private Material cropMat;
    private CameraPipeline leftPipeline;
    private CameraPipeline rightPipeline;
    private bool stereoActive;
    private bool handMeshHidden;
    private bool hudVisible = true;

    private Vector3 locomotionInitialPosition;
    private Quaternion locomotionInitialRotation = Quaternion.identity;

    private Color selectedKeyColor = new Color(0f, 1f, 0f, 1f);
    private float hueRange;
    private float satRange;
    private float valRange;
    private int   downsample;
    private float statusTimer;

    private void Start()
    {
        if (!rightController || !locomotionRoot)
        {
            var rig = FindAnyObjectByType<OVRCameraRig>();
            if (!rig)
            {
                Debug.LogError("[CropChromaKeyController] OVRCameraRig がシーンに必要です。");
                enabled = false;
                return;
            }

            if (!rightController)
                rightController = rig.rightHandAnchor;
            if (!locomotionRoot)
                locomotionRoot = rig.transform;
        }

        if (!leftHandSkeleton || !rightHandSkeleton)
        {
            foreach (var skeleton in FindObjectsByType<OVRSkeleton>(FindObjectsInactive.Include,
                                                                    FindObjectsSortMode.None))
            {
                var skeletonType = skeleton.GetSkeletonType();
                if (!leftHandSkeleton &&
                    (skeletonType == OVRSkeleton.SkeletonType.HandLeft ||
                     skeletonType == OVRSkeleton.SkeletonType.XRHandLeft))
                {
                    leftHandSkeleton = skeleton;
                }
                else if (!rightHandSkeleton &&
                         (skeletonType == OVRSkeleton.SkeletonType.HandRight ||
                          skeletonType == OVRSkeleton.SkeletonType.XRHandRight))
                {
                    rightHandSkeleton = skeleton;
                }

                if (leftHandSkeleton && rightHandSkeleton)
                    break;
            }
        }

        if (!camAccess || !targetRawImage || !rightController || !targetCanvas)
        {
            Debug.LogError("[CropChromaKeyController] Missing inspector references.");
            enabled = false;
            return;
        }

        if (!canvasPosition)
            canvasPosition = FindObjectOfType<CanvasPosition>();

        if (!targetCanvas.gameObject.activeSelf)
            targetCanvas.gameObject.SetActive(true);

        CaptureInitialLocomotionPose();

        targetRawImage.material      = null;
        targetRawImage.raycastTarget = true;
        showDefaultImage = true;

        if (!cropShader)
            cropShader = Shader.Find("Hidden/CK/CropChromaKey");
        if (!cropShader)
        {
            Debug.LogError("[CropChromaKeyController] Shader 'Hidden/CK/CropChromaKey' not found.");
            enabled = false;
            return;
        }
        cropMat = new Material(cropShader);

        var leftAlwaysOnTop = targetCanvas.GetComponent<AlwaysOnTopCanvas>();
        if ((renderCanvasInFrontOfScene || stereoCameras) && !leftAlwaysOnTop)
            leftAlwaysOnTop = targetCanvas.gameObject.AddComponent<AlwaysOnTopCanvas>();

        leftPipeline = new CameraPipeline
        {
            label = "L",
            cameraAccess = camAccess,
            canvas = targetCanvas,
            rawImage = targetRawImage,
            alwaysOnTopCanvas = leftAlwaysOnTop,
        };

        // HUDを複製しないよう、EnsureUIより先に右Canvasを作る。
        if (stereoCameras)
            CreateRightPipeline();

        activeSlotIndex = Mathf.Clamp(activeSlotIndex, 0, slots.Length - 1);
        cropMethod      = Mathf.Clamp(cropMethod, 0, ModeNames.Length - 1);
        ApplySlot(activeSlotIndex);
        EnsureUI();
        UpdateStereoDisplayState();
        RefreshUI(true);
    }

    private void CreateRightPipeline()
    {
        GameObject rightCanvasObject = Instantiate(targetCanvas.gameObject);
        rightCanvasObject.name = targetCanvas.gameObject.name + "_RightEye_Runtime";
        rightCanvasObject.SetActive(false);

        Transform rawTransform = FindCloneTransform(targetCanvas.transform, targetRawImage.transform,
                                                     rightCanvasObject.transform);
        var rightCanvas = rightCanvasObject.GetComponent<Canvas>();
        var rightRawImage = rawTransform ? rawTransform.GetComponent<RawImage>() : null;
        if (!rightCanvas || !rightRawImage)
        {
            Debug.LogWarning("[CropChromaKeyController] Failed to clone right-eye Canvas. Stereo is disabled.");
            Destroy(rightCanvasObject);
            return;
        }

        // 複製元の左カメラ参照を持つコンポーネントは右Canvasでは使わない。
        foreach (var canvasDriver in rightCanvasObject.GetComponentsInChildren<CameraToWorldCameraCanvas>(true))
        {
            canvasDriver.enabled = false;
            Destroy(canvasDriver);
        }
        foreach (var colorPicker in rightCanvasObject.GetComponentsInChildren<ColorPickerFromRawImage>(true))
        {
            colorPicker.enabled = false;
            Destroy(colorPicker);
        }
        RemoveClonedUI(statusText ? statusText.transform : null, targetCanvas.transform, rightCanvasObject.transform);
        RemoveClonedUI(keyColorPreview ? keyColorPreview.transform : null, targetCanvas.transform, rightCanvasObject.transform);

        rightRawImage.material = null;
        rightRawImage.raycastTarget = true;
        var rightAlwaysOnTop = rightCanvasObject.GetComponent<AlwaysOnTopCanvas>();
        if ((renderCanvasInFrontOfScene || stereoCameras) && !rightAlwaysOnTop)
            rightAlwaysOnTop = rightCanvasObject.AddComponent<AlwaysOnTopCanvas>();

        // HUDは左Canvasの子なので、右目でも右の映像より手前に出るよう左Canvasを後から描く。
        if (rightAlwaysOnTop && leftPipeline.alwaysOnTopCanvas)
            rightAlwaysOnTop.SortingOrder = leftPipeline.alwaysOnTopCanvas.SortingOrder - 1;

        // PassthroughCameraAccessはOnEnableで再生を始めるため、非アクティブ中に設定する。
        var cameraObject = new GameObject("PassthroughCameraAccess_Right_Runtime");
        cameraObject.SetActive(false);
        var rightCameraAccess = cameraObject.AddComponent<PassthroughCameraAccess>();
        rightCameraAccess.CameraPosition = PassthroughCameraAccess.CameraPositionType.Right;
        rightCameraAccess.RequestedResolution = camAccess.RequestedResolution;

        rightPipeline = new CameraPipeline
        {
            label = "R",
            cameraAccess = rightCameraAccess,
            canvas = rightCanvas,
            rawImage = rightRawImage,
            alwaysOnTopCanvas = rightAlwaysOnTop,
            blobTimer = -BlobInterval * 0.5f,
            runtimeCameraObject = cameraObject,
            runtimeCanvasObject = rightCanvasObject,
        };

        cameraObject.SetActive(true);
    }

    private static Transform FindCloneTransform(Transform originalRoot, Transform originalTarget, Transform cloneRoot)
    {
        if (originalTarget == originalRoot) return cloneRoot;

        var pathParts = new List<string>();
        Transform current = originalTarget;
        while (current && current != originalRoot)
        {
            pathParts.Add(current.name);
            current = current.parent;
        }
        if (current != originalRoot) return null;

        pathParts.Reverse();
        return cloneRoot.Find(string.Join("/", pathParts));
    }

    private static void RemoveClonedUI(Transform original, Transform originalRoot, Transform cloneRoot)
    {
        if (!original) return;
        Transform clone = FindCloneTransform(originalRoot, original, cloneRoot);
        if (clone && clone != cloneRoot)
            Destroy(clone.gameObject);
    }

    private void OnDestroy()
    {
        if (leftPipeline != null && leftPipeline.alwaysOnTopCanvas)
            leftPipeline.alwaysOnTopCanvas.SetEyeFilter(leftPipeline.rawImage, -1);

        ReleasePipeline(leftPipeline);
        ReleasePipeline(rightPipeline);
        if (cropMat) Destroy(cropMat);

        if (rightPipeline != null)
        {
            if (rightPipeline.runtimeCanvasObject)
                Destroy(rightPipeline.runtimeCanvasObject);
            if (rightPipeline.runtimeCameraObject)
                Destroy(rightPipeline.runtimeCameraObject);
        }
    }

    private bool TryHideHandMesh(OVRSkeleton skeleton)
    {
        // Hand Tracking Building Block がないシーンでは、非表示処理は完了扱いにする。
        if (!skeleton) return true;
        // OVRMeshRenderer が毎フレーム SkinnedMeshRenderer を再 enable するため、
        // OVRMeshRenderer 自体を無効化する
        var mr = skeleton.GetComponent<OVRMeshRenderer>();
        if (mr == null) return false;
        mr.enabled = false;
        return true;
    }

    private void Update()
    {
        if (!handMeshHidden)
        {
            bool l = TryHideHandMesh(leftHandSkeleton);
            bool r = TryHideHandMesh(rightHandSkeleton);
            if (l && r) handMeshHidden = true;
        }

        UpdateStereoDisplayState();

        if (leftPipeline == null || !leftPipeline.cameraAccess.IsPlaying)
        {
            RefreshUI();
            return;
        }

        UpdateCameraDebugString(leftPipeline);
        if (rightPipeline != null && rightPipeline.cameraAccess.IsPlaying)
            UpdateCameraDebugString(rightPipeline);

        if (!targetCanvas.gameObject.activeSelf)
            targetCanvas.gameObject.SetActive(true);

        HandleInput();
        UpdatePipeline(leftPipeline);
        if (stereoActive)
            UpdatePipeline(rightPipeline);
        RefreshUI();
    }

    private void HandleInput()
    {
        // Right B: 次のスロット
        if (nextPresetButton.GetDown())
            ApplySlot((activeSlotIndex + 1) % slots.Length);

        // Right A: HUD（ステータス文字とキーカラープレビュー）の表示切替
        if (toggleHudButton.GetDown())
        {
            hudVisible = !hudVisible;
            if (statusText)      statusText.gameObject.SetActive(hudVisible);
            if (keyColorPreview) keyColorPreview.gameObject.SetActive(hudVisible);
            RefreshUI(true);
        }

        // Left X: Default/Crop切替
        if (toggleDefaultImageButton.GetDown())
        {
            showDefaultImage = !showDefaultImage;
            RefreshUI(true);
        }

        // Left Y: クロップモード切替
        if (nextDisplayModeButton.GetDown())
        {
            cropMethod = (cropMethod + 1) % ModeNames.Length;
            RefreshUI(true);
        }

        // Right Trigger: キーカラーピック
        if (pickKeyColorButton.GetDown())
            TryPickKeyColor();

        // Right Stick: minBlobPixels調整（Mode 0/1のみ）
        Vector2 rStick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, OVRInput.Controller.RTouch);
        bool rightGripHeld = OVRInput.Get(OVRInput.Button.PrimaryHandTrigger, OVRInput.Controller.RTouch);
        if (useRightGripAndStickForMinBlobPixels && rightGripHeld && Mathf.Abs(rStick.y) > 0.15f && cropMethod <= 1)
        {
            float speed = Time.deltaTime * 200f;
            minBlobPixels = Mathf.Clamp(minBlobPixels + Mathf.RoundToInt(rStick.y * speed), 0, 5000);
        }

        // Left Stick: HSV調整
        if (OVRInput.Get(OVRInput.Button.PrimaryThumbstickUp,    OVRInput.Controller.LTouch))
            hueRange = Mathf.Clamp01(hueRange + 0.3f * Time.deltaTime);
        if (OVRInput.Get(OVRInput.Button.PrimaryThumbstickDown,  OVRInput.Controller.LTouch))
            hueRange = Mathf.Clamp01(hueRange - 0.3f * Time.deltaTime);
        if (OVRInput.Get(OVRInput.Button.PrimaryThumbstickRight, OVRInput.Controller.LTouch))
            satRange = Mathf.Clamp01(satRange + 0.3f * Time.deltaTime);
        if (OVRInput.Get(OVRInput.Button.PrimaryThumbstickLeft,  OVRInput.Controller.LTouch))
            satRange = Mathf.Clamp01(satRange - 0.3f * Time.deltaTime);
        if (OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger,    OVRInput.Controller.LTouch))
            valRange = Mathf.Clamp01(valRange + 0.3f * Time.deltaTime);
        if (OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,     OVRInput.Controller.LTouch))
            valRange = Mathf.Clamp01(valRange - 0.3f * Time.deltaTime);
    }

    private void UpdateStereoDisplayState()
    {
        bool rightPlaying = rightPipeline != null && rightPipeline.cameraAccess && rightPipeline.cameraAccess.IsPlaying;
        bool leftPlaying = leftPipeline != null && leftPipeline.cameraAccess && leftPipeline.cameraAccess.IsPlaying;
        bool shouldUseStereo = stereoCameras && leftPlaying && rightPlaying;

        if (rightPlaying)
            UpdateRightCanvasTransform(rightPipeline);

        if (leftPipeline != null && leftPipeline.alwaysOnTopCanvas)
            leftPipeline.alwaysOnTopCanvas.SetEyeFilter(leftPipeline.rawImage, shouldUseStereo ? 0 : -1);

        if (rightPipeline != null)
        {
            if (shouldUseStereo && rightPipeline.runtimeCanvasObject && !rightPipeline.runtimeCanvasObject.activeSelf)
                rightPipeline.runtimeCanvasObject.SetActive(true);
            if (rightPipeline.alwaysOnTopCanvas)
                rightPipeline.alwaysOnTopCanvas.SetEyeFilter(rightPipeline.rawImage, 1);
            if (!shouldUseStereo && rightPipeline.runtimeCanvasObject && rightPipeline.runtimeCanvasObject.activeSelf)
                rightPipeline.runtimeCanvasObject.SetActive(false);
        }

        stereoActive = shouldUseStereo;
    }

    private void UpdateRightCanvasTransform(CameraPipeline pipeline)
    {
        float distance = canvasPosition ? canvasPosition.CanvasDistance : 1f;
        if (!pipeline.canvasScaleSet)
        {
            var canvasRectTransform = pipeline.canvas.GetComponentInChildren<RectTransform>(true);
            var leftRay  = pipeline.cameraAccess.ViewportPointToRay(new Vector2(0f, 0.5f));
            var rightRay = pipeline.cameraAccess.ViewportPointToRay(new Vector2(1f, 0.5f));
            float horizontalFoVDegrees = Vector3.Angle(leftRay.direction, rightRay.direction);
            float horizontalFoVRadians = horizontalFoVDegrees / 180f * Mathf.PI;
            if (canvasRectTransform && Mathf.Abs(canvasRectTransform.sizeDelta.x) > Mathf.Epsilon)
            {
                float canvasWidthInMeters = 2f * distance * Mathf.Tan(horizontalFoVRadians * 0.5f);
                float localScale = canvasWidthInMeters / canvasRectTransform.sizeDelta.x;
                canvasRectTransform.localScale = new Vector3(localScale, localScale, localScale);
                pipeline.canvasScaleSet = true;
            }
        }

        Pose cameraPose = pipeline.cameraAccess.GetCameraPose();
        ApplyLocomotionOffset(cameraPose.position, cameraPose.rotation,
                              out var cameraPosition, out var cameraRotation);
        pipeline.canvas.transform.position = cameraPosition + cameraRotation * Vector3.forward * distance;
        pipeline.canvas.transform.rotation = cameraRotation;
    }

    private void UpdatePipeline(CameraPipeline pipeline)
    {
        if (pipeline == null || !pipeline.cameraAccess.IsPlaying) return;
        Texture camTex = pipeline.cameraAccess.GetTexture();
        if (!camTex) return;

        if (showDefaultImage)
        {
            pipeline.rawImage.texture  = camTex;
            pipeline.rawImage.material = null;
            return;
        }

        Vector2Int resolution = pipeline.cameraAccess.CurrentResolution;
        EnsureRT(pipeline, resolution.x, resolution.y);
        RunGpuPipeline(pipeline, camTex);
        pipeline.rawImage.texture  = pipeline.outputRT;
        pipeline.rawImage.material = null;
    }

    private void RunGpuPipeline(CameraPipeline pipeline, Texture camTex)
    {
        // Graphics.Blit の pass 番号は CK_CropChromaKey.shader の Pass 順に対応する。
        // Step 1: 緑マスク（全モード共通）
        cropMat.SetColor("_KeyColor", selectedKeyColor);
        cropMat.SetFloat("_HueRange", hueRange);
        cropMat.SetFloat("_SatRange", satRange);
        cropMat.SetFloat("_ValRange", valRange);
        Graphics.Blit(camTex, pipeline.keyMaskRT, cropMat, 0);

        if (cropMethod == 2)
        {
            // Mode 2: ChromaKey — 通常クロマキー（指定色を透過）
            Graphics.Blit(camTex, pipeline.outputRT, cropMat, 7);
            return;
        }
        if (cropMethod == 3)
        {
            // Mode 3: InvChroma — インバースクロマキー（指定色のみ表示）
            Graphics.Blit(camTex, pipeline.outputRT, cropMat, 8);
            return;
        }
        if (cropMethod == 4)
        {
            // Mode 4: HandOnly — ハンドマスク領域のみ表示（デバッグ用）
            UpdateHandMask(pipeline, pipeline.keyMaskRT.width, pipeline.keyMaskRT.height);
            Graphics.Blit(camTex, pipeline.outputRT, cropMat, 9);
            return;
        }

        // Step 2: 最大ブロブと minBlobPixels 超のブロブを選別（Mode 0/1のみ）
        UpdateLargestBlob(pipeline);  // filteredMaskRT = 最大ブロブ + minBlobPixels超のブロブ

        UpdateHandMask(pipeline, pipeline.keyMaskRT.width, pipeline.keyMaskRT.height);

        if (cropMethod == 0)
        {
            // Mode 0: DownOnly — 選別済みブロブマスクを下方向に伝播してクロップ（緑は透過）
            StrideOp(pipeline, pipeline.filteredMaskRT, 1, pipeline.keyMaskRT.height);
            cropMat.SetTexture("_CropMaskTex",  pipeline.dilateA);
            cropMat.SetTexture("_GreenMaskTex", pipeline.filteredMaskRT);
            cropMat.SetFloat("_TransparentBackground", transparentBackground ? 1f : 0f);
            Graphics.Blit(camTex, pipeline.outputRT, cropMat, 2);
        }
        else
        {
            // Mode 1: InFill — Mode 0 と同じ範囲 + 緑エリアも透過しない
            StrideOp(pipeline, pipeline.filteredMaskRT, 1, pipeline.keyMaskRT.height);
            cropMat.SetTexture("_CropMaskTex",  pipeline.dilateA);
            cropMat.SetTexture("_GreenMaskTex", Texture2D.blackTexture);
            cropMat.SetFloat("_TransparentBackground", transparentBackground ? 1f : 0f);
            Graphics.Blit(camTex, pipeline.outputRT, cropMat, 2);
        }
    }

    /// ストライド倍増Dilate。結果は常にpipeline.dilateAに書き込まれる。
    private void StrideOp(CameraPipeline pipeline, Texture src, int pass, int maxCoverage)
    {
        RenderTexture curr  = (src == pipeline.dilateA) ? pipeline.dilateB : pipeline.dilateA;
        RenderTexture other = (curr == pipeline.dilateA) ? pipeline.dilateB : pipeline.dilateA;

        cropMat.SetFloat("_StepSize", 1f);
        Graphics.Blit(src, curr, cropMat, pass);
        int covered = 1, stride = 2;

        while (covered < maxCoverage)
        {
            cropMat.SetFloat("_StepSize", stride);
            Graphics.Blit(curr, other, cropMat, pass);
            var sw = curr; curr = other; other = sw;
            covered += stride; stride *= 2;
        }
        cropMat.SetFloat("_StepSize", 1f);

        if (curr != pipeline.dilateA)
            Graphics.Blit(curr, pipeline.dilateA);
    }

    private void UpdateHandMask(CameraPipeline pipeline, int lowW, int lowH)
    {
        System.Array.Clear(pipeline.handMaskBuf, 0, pipeline.handMaskBuf.Length);

        var skelPairs = new[] {
            (skel: leftHandSkeleton,  label: "L"),
            (skel: rightHandSkeleton, label: "R"),
        };
        // handJointRadius はメートルではなく、低解像度マスクの横幅に対する比率として使う。
        int rPx = Mathf.Max(1, Mathf.RoundToInt(handJointRadius * lowW));

        var dbg = new System.Text.StringBuilder();
        foreach (var (skel, label) in skelPairs)
        {
            // Skeleton がない場合も空マスクのまま処理を継続し、HandOnly を安全に表示する。
            if (!skel) { dbg.Append($"{label}:なし "); continue; }
            bool init  = skel.IsInitialized;
            bool valid = skel.IsDataValid;
            int  cnt   = skel.Bones != null ? skel.Bones.Count : 0;
            dbg.Append($"{label}:init={init} valid={valid} bones={cnt}");

            if (!init || !valid || cnt == 0) { dbg.Append(" | "); continue; }

            var wristUV = pipeline.cameraAccess.WorldToViewportPoint(ToCameraTrackingWorld(skel.Bones[0].Transform.position));
            dbg.Append($" wrist=({wristUV.x:F2},{wristUV.y:F2}) | ");

            // ① 全ボーンのUV座標をDictionaryに収集
            var uvMap = new Dictionary<Transform, Vector2>();
            foreach (var bone in skel.Bones)
            {
                Vector2 uv = pipeline.cameraAccess.WorldToViewportPoint(ToCameraTrackingWorld(bone.Transform.position));
                if (uv.x < -0.1f || uv.x > 1.1f || uv.y < -0.1f || uv.y > 1.1f) continue;
                uvMap[bone.Transform] = uv;
            }

            // ② 各ボーンとその親ボーン間にカプセルを描画
            foreach (var bone in skel.Bones)
            {
                if (!uvMap.TryGetValue(bone.Transform, out Vector2 uvB)) continue;
                if (!uvMap.TryGetValue(bone.Transform.parent, out Vector2 uvA)) continue;
                DrawCapsule(uvA, uvB, rPx, pipeline.handMaskBuf, lowW, lowH);
            }
        }

        int totalPixels = 0;
        for (int i = 0; i < pipeline.handMaskBuf.Length; i++)
            if (pipeline.handMaskBuf[i].r > 0) totalPixels++;
        dbg.Append($"px={totalPixels}");
        pipeline.handDebugStr = dbg.ToString();

        pipeline.handMaskTex.SetPixels32(pipeline.handMaskBuf);
        pipeline.handMaskTex.Apply(false);
        cropMat.SetTexture("_HandMaskTex", pipeline.handMaskTex);
    }

    // 実際に得られた解像度と画角（要求解像度が非対応だと黙って別の解像度になるためHUDで確認する）
    private static string BuildCamDebugStr(CameraPipeline pipeline)
    {
        var res    = pipeline.cameraAccess.CurrentResolution;
        var intr   = pipeline.cameraAccess.Intrinsics;
        float hFov = Vector3.Angle(pipeline.cameraAccess.ViewportPointToRay(new Vector2(0f, 0.5f)).direction,
                                   pipeline.cameraAccess.ViewportPointToRay(new Vector2(1f, 0.5f)).direction);
        float vFov = Vector3.Angle(pipeline.cameraAccess.ViewportPointToRay(new Vector2(0.5f, 0f)).direction,
                                   pipeline.cameraAccess.ViewportPointToRay(new Vector2(0.5f, 1f)).direction);
        return $"{res.x}x{res.y}  FoV: {hFov:F1}x{vFov:F1}  " +
               $"Sensor: {intr.SensorResolution.x}x{intr.SensorResolution.y}  " +
               $"PP: {intr.PrincipalPoint.x:F0},{intr.PrincipalPoint.y:F0}";
    }

    private static void UpdateCameraDebugString(CameraPipeline pipeline)
    {
        if (pipeline.camDebugStr.Length == 0)
            pipeline.camDebugStr = BuildCamDebugStr(pipeline);
    }

    private void CaptureInitialLocomotionPose()
    {
        if (!locomotionRoot)
            return;

        locomotionInitialPosition = locomotionRoot.position;
        locomotionInitialRotation = locomotionRoot.rotation;
    }

    private void ApplyLocomotionOffset(Vector3 position, Quaternion rotation,
                                       out Vector3 offsetPosition, out Quaternion offsetRotation)
    {
        if (!locomotionRoot)
        {
            offsetPosition = position;
            offsetRotation = rotation;
            return;
        }

        Quaternion deltaRotation = locomotionRoot.rotation * Quaternion.Inverse(locomotionInitialRotation);
        offsetPosition = locomotionRoot.position + deltaRotation * (position - locomotionInitialPosition);
        offsetRotation = deltaRotation * rotation;
    }

    private Vector3 ToCameraTrackingWorld(Vector3 worldPosition)
    {
        if (!locomotionRoot)
            return worldPosition;

        // PCA の WorldToViewportPoint はカメラ取得時のトラッキング空間を前提にする。
        // 表示側へ加えたロコモーション差分を逆変換してから投影する。
        Quaternion deltaRotation = locomotionRoot.rotation * Quaternion.Inverse(locomotionInitialRotation);
        return locomotionInitialPosition + Quaternion.Inverse(deltaRotation) * (worldPosition - locomotionRoot.position);
    }

    private static void DrawCapsule(Vector2 uvA, Vector2 uvB, int rPx,
                                    Color32[] buf, int w, int h)
    {
        int x0 = Mathf.RoundToInt(uvA.x * w);
        int y0 = Mathf.RoundToInt(uvA.y * h);
        int x1 = Mathf.RoundToInt(uvB.x * w);
        int y1 = Mathf.RoundToInt(uvB.y * h);

        int minX = Mathf.Clamp(Mathf.Min(x0, x1) - rPx, 0, w - 1);
        int maxX = Mathf.Clamp(Mathf.Max(x0, x1) + rPx, 0, w - 1);
        int minY = Mathf.Clamp(Mathf.Min(y0, y1) - rPx, 0, h - 1);
        int maxY = Mathf.Clamp(Mathf.Max(y0, y1) + rPx, 0, h - 1);

        float rSq     = rPx * rPx;
        float abX     = x1 - x0, abY = y1 - y0;
        float abSqLen = abX * abX + abY * abY;

        for (int py = minY; py <= maxY; py++)
        for (int px = minX; px <= maxX; px++)
        {
            float apX = px - x0, apY = py - y0;
            float t = abSqLen > 0f
                ? Mathf.Clamp01((apX * abX + apY * abY) / abSqLen)
                : 0f;
            float cx = x0 + t * abX, cy = y0 + t * abY;
            float dx = px - cx, dy = py - cy;
            if (dx * dx + dy * dy <= rSq)
                buf[py * w + px] = new Color32(255, 0, 0, 255);
        }
    }

    // AsyncGPUReadbackリクエストを発行（ノンブロッキング）
    private void UpdateLargestBlob(CameraPipeline pipeline)
    {
        pipeline.blobTimer += Time.deltaTime;
        if (pipeline.blobTimer < BlobInterval || pipeline.blobRequestPending) return;
        pipeline.blobTimer = 0f;
        pipeline.blobRequestPending = true;

        int W = pipeline.keyMaskRT.width, H = pipeline.keyMaskRT.height, N = W * H;
        EnsureBlobBuffers(pipeline, W, H, N);
        int generation = pipeline.blobGeneration;

        AsyncGPUReadback.Request(pipeline.keyMaskRT, 0, TextureFormat.RGBA32,
            req => OnBlobReadback(pipeline, req, W, H, N, generation));
    }

    private static void EnsureBlobBuffers(CameraPipeline pipeline, int W, int H, int N)
    {
        if (pipeline.blobWriteTex != null &&
            pipeline.blobWriteTex.width == W && pipeline.blobWriteTex.height == H) return;
        if (pipeline.blobWriteTex) Destroy(pipeline.blobWriteTex);
        pipeline.blobWriteTex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        pipeline.blobWriteBuf = new Color32[N];
        pipeline.blobLabels   = new int[N];
        pipeline.blobQueue    = new int[N];
        pipeline.blobSizes    = new int[N + 1];
    }

    // GPUリードバック完了コールバック（フレームをまたいで呼ばれる、同期ストールなし）
    private void OnBlobReadback(CameraPipeline pipeline, AsyncGPUReadbackRequest req,
                                int W, int H, int N, int generation)
    {
        // RT 再生成・破棄後に遅れて戻ったコールバックは、世代番号で書き込みを止める。
        if (!this || generation != pipeline.blobGeneration) return;
        pipeline.blobRequestPending = false;
        if (req.hasError || !pipeline.filteredMaskRT ||
            pipeline.filteredMaskRT.width != W || pipeline.filteredMaskRT.height != H ||
            pipeline.blobLabels == null || pipeline.blobLabels.Length < N) return;

        NativeArray<byte> raw = req.GetData<byte>();  // RGBA32: 4 bytes/pixel

        System.Array.Clear(pipeline.blobLabels, 0, N);
        System.Array.Clear(pipeline.blobSizes,  0, pipeline.blobSizes.Length);

        int nextLabel = 1, bestLabel = 0, bestSize = 0;

        for (int i = 0; i < N; i++)
        {
            if (raw[i * 4] <= 127 || pipeline.blobLabels[i] != 0) continue;

            int head = 0, tail = 0;
            pipeline.blobLabels[i] = nextLabel;
            pipeline.blobQueue[tail++] = i;

            while (head < tail)
            {
                int idx = pipeline.blobQueue[head++];
                int x = idx % W, y = idx / W;
                if (x > 0   && raw[(idx-1)*4] > 127 && pipeline.blobLabels[idx-1] == 0) { pipeline.blobLabels[idx-1] = nextLabel; pipeline.blobQueue[tail++] = idx-1; }
                if (x < W-1 && raw[(idx+1)*4] > 127 && pipeline.blobLabels[idx+1] == 0) { pipeline.blobLabels[idx+1] = nextLabel; pipeline.blobQueue[tail++] = idx+1; }
                if (y > 0   && raw[(idx-W)*4] > 127 && pipeline.blobLabels[idx-W] == 0) { pipeline.blobLabels[idx-W] = nextLabel; pipeline.blobQueue[tail++] = idx-W; }
                if (y < H-1 && raw[(idx+W)*4] > 127 && pipeline.blobLabels[idx+W] == 0) { pipeline.blobLabels[idx+W] = nextLabel; pipeline.blobQueue[tail++] = idx+W; }
            }

            pipeline.blobSizes[nextLabel] = tail;
            if (tail > bestSize) { bestSize = tail; bestLabel = nextLabel; }
            nextLabel++;
        }

        var white = new Color32(255, 255, 255, 255);
        var black = new Color32(0,   0,   0,   255);
        for (int i = 0; i < N; i++)
        {
            int lbl = pipeline.blobLabels[i];
            pipeline.blobWriteBuf[i] = (lbl > 0 && (lbl == bestLabel || pipeline.blobSizes[lbl] > minBlobPixels)) ? white : black;
        }

        pipeline.blobWriteTex.SetPixels32(pipeline.blobWriteBuf);
        pipeline.blobWriteTex.Apply(false);
        Graphics.Blit(pipeline.blobWriteTex, pipeline.filteredMaskRT);
    }

    private void ApplySlot(int idx)
    {
        idx = Mathf.Clamp(idx, 0, slots.Length - 1);
        activeSlotIndex = idx;
        hueRange   = Mathf.Clamp01(slots[idx].hueRange);
        satRange   = Mathf.Clamp01(slots[idx].satRange);
        valRange   = Mathf.Clamp01(slots[idx].valRange);
        downsample = Mathf.Clamp(slots[idx].downsample, 1, 8);
        RefreshUI(true);
    }

    private static void EnsureRT(CameraPipeline pipeline, int srcW, int srcH, int downsample)
    {
        int lowW = Mathf.Max(16, srcW / downsample);
        int lowH = Mathf.Max(16, srcH / downsample);

        if (!pipeline.keyMaskRT || pipeline.keyMaskRT.width != lowW || pipeline.keyMaskRT.height != lowH)
        {
            pipeline.blobGeneration++;
            pipeline.blobRequestPending = false;
            ReleaseRT(ref pipeline.keyMaskRT);
            ReleaseRT(ref pipeline.filteredMaskRT);
            ReleaseRT(ref pipeline.dilateA);
            ReleaseRT(ref pipeline.dilateB);
            ReleaseRT(ref pipeline.outputRT);
            if (pipeline.blobWriteTex) { Destroy(pipeline.blobWriteTex); pipeline.blobWriteTex = null; }

            pipeline.keyMaskRT      = CreateRT(lowW, lowH, RenderTextureFormat.ARGB32, FilterMode.Bilinear);
            pipeline.filteredMaskRT = CreateRT(lowW, lowH, RenderTextureFormat.ARGB32, FilterMode.Bilinear);
            pipeline.dilateA        = CreateRT(lowW, lowH, RenderTextureFormat.ARGB32, FilterMode.Bilinear);
            pipeline.dilateB        = CreateRT(lowW, lowH, RenderTextureFormat.ARGB32, FilterMode.Bilinear);
            pipeline.outputRT       = CreateRT(srcW, srcH, RenderTextureFormat.ARGB32, FilterMode.Bilinear);
        }

        if (pipeline.handMaskTex == null ||
            pipeline.handMaskTex.width != lowW || pipeline.handMaskTex.height != lowH)
        {
            if (pipeline.handMaskTex) Destroy(pipeline.handMaskTex);
            pipeline.handMaskTex = new Texture2D(lowW, lowH, TextureFormat.R8, false);
            pipeline.handMaskTex.filterMode = FilterMode.Bilinear;
            pipeline.handMaskTex.wrapMode   = TextureWrapMode.Clamp;
            pipeline.handMaskBuf = new Color32[lowW * lowH];
        }

        if (!pipeline.outputRT || pipeline.outputRT.width != srcW || pipeline.outputRT.height != srcH)
        {
            ReleaseRT(ref pipeline.outputRT);
            pipeline.outputRT = CreateRT(srcW, srcH, RenderTextureFormat.ARGB32, FilterMode.Bilinear);
        }
    }

    private void EnsureRT(CameraPipeline pipeline, int srcW, int srcH)
    {
        EnsureRT(pipeline, srcW, srcH, downsample);
    }

    private void TryPickKeyColor()
    {
        Ray ray = new Ray(rightController.position, rightController.forward);
        if (!Physics.Raycast(ray, out var hit)) return;

        RawImage img = hit.collider.GetComponent<RawImage>();
        if (img == null) img = hit.collider.GetComponentInParent<RawImage>();
        if (img == null) return;

        CameraPipeline pipeline = leftPipeline;
        if (rightPipeline != null &&
            (img == rightPipeline.rawImage || img.transform.IsChildOf(rightPipeline.canvas.transform)))
            pipeline = rightPipeline;
        if (pipeline == null || !pipeline.cameraAccess.IsPlaying) return;

        var res = pipeline.cameraAccess.CurrentResolution;
        if (pipeline.readableTex == null ||
            pipeline.readableTex.width != res.x || pipeline.readableTex.height != res.y)
        {
            if (pipeline.readableTex) Destroy(pipeline.readableTex);
            pipeline.readableTex = new Texture2D(res.x, res.y, TextureFormat.RGBA32, false);
        }

        // MRUK v83 の GetColors() は画素数より大きい配列を返すため、実解像度分だけ使う。
        NativeArray<Color32> colors = pipeline.cameraAccess.GetColors();
        int pixelCount = res.x * res.y;
        if (!colors.IsCreated || colors.Length < pixelCount) return;
        pipeline.readableTex.SetPixelData(colors.GetSubArray(0, pixelCount), 0);
        pipeline.readableTex.Apply(false);

        Camera mainCamera = Camera.main;
        if (!mainCamera) return;
        RectTransform rect = img.rectTransform;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            rect, mainCamera.WorldToScreenPoint(hit.point), mainCamera, out var localPoint);

        Rect r = rect.rect;
        float u = Mathf.InverseLerp(r.xMin, r.xMax, localPoint.x);
        float v = Mathf.InverseLerp(r.yMin, r.yMax, localPoint.y);
        int x = Mathf.Clamp((int)(u * pipeline.readableTex.width),  0, pipeline.readableTex.width  - 1);
        int y = Mathf.Clamp((int)(v * pipeline.readableTex.height), 0, pipeline.readableTex.height - 1);

        selectedKeyColor   = pipeline.readableTex.GetPixel(x, y);
        selectedKeyColor.a = 1f;
        RefreshUI(true);
    }

    private void EnsureUI()
    {
        if (!autoCreateUI || targetCanvas == null) return;

        if (!statusText)
        {
            var go = new GameObject("CropCK_StatusText", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(targetCanvas.transform, false);
            statusText = go.GetComponent<Text>();
            statusText.font               = Resources.GetBuiltinResource<Font>("Arial.ttf");
            statusText.fontSize           = 24;
            statusText.alignment          = TextAnchor.UpperLeft;
            statusText.horizontalOverflow = HorizontalWrapMode.Overflow;
            statusText.verticalOverflow   = VerticalWrapMode.Overflow;
            statusText.color              = Color.white;
            var rt = (RectTransform)go.transform;
            rt.anchorMin        = new Vector2(0f, 1f);
            rt.anchorMax        = new Vector2(0f, 1f);
            rt.pivot            = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(20f, -20f);
            rt.sizeDelta        = new Vector2(1400f, 380f);
        }

        if (!keyColorPreview)
        {
            var go = new GameObject("CropCK_KeyPreview", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(targetCanvas.transform, false);
            keyColorPreview = go.GetComponent<Image>();
            var rt = (RectTransform)go.transform;
            rt.anchorMin        = new Vector2(0f, 1f);
            rt.anchorMax        = new Vector2(0f, 1f);
            rt.pivot            = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(20f, -400f);
            rt.sizeDelta        = new Vector2(120f, 60f);
        }
    }

    private void RefreshUI(bool force = false)
    {
        if (!hudVisible) return;

        statusTimer += Time.deltaTime;
        if (!force && statusTimer < statusRefreshInterval) return;
        statusTimer = 0f;

        if (statusText)
        {
            string modeExtra = cropMethod == 0 ? $"  MinBlob:{minBlobPixels}"
                             : cropMethod == 1 ? $"  MinBlob:{minBlobPixels}"
                             : "";
            bool rightPlaying = rightPipeline != null && rightPipeline.cameraAccess && rightPipeline.cameraAccess.IsPlaying;
            string rightCamStatus = rightPipeline == null ? "Unavailable"
                                  : rightPlaying ? (rightPipeline.camDebugStr.Length > 0 ? rightPipeline.camDebugStr : "Starting")
                                  : "Not playing";
            string leftHandStatus = leftPipeline != null ? leftPipeline.handDebugStr : "";
            string rightHandStatus = rightPipeline != null ? rightPipeline.handDebugStr : "";
            string handTrackingStatus = !leftHandSkeleton && !rightHandSkeleton
                ? "hand tracking なし\n"
                : (!leftHandSkeleton || !rightHandSkeleton ? "hand tracking 一部のみ\n" : "");
            string leftCamStatus = leftPipeline != null && leftPipeline.camDebugStr.Length > 0
                ? leftPipeline.camDebugStr
                : "Starting";

            statusText.text =
                "CropChromaKey Status\n" +
                $"View: {(showDefaultImage ? "Default" : "Crop")}  Slot: {activeSlotIndex + 1}/{slots.Length}\n" +
                $"Mode: {ModeNames[cropMethod]}{modeExtra}\n" +
                $"Stereo: {(stereoActive ? "On" : "Off")}  RightCamera: {(rightPlaying ? "Playing" : "Not playing")}\n" +
                $"HSV: {hueRange:F3}/{satRange:F3}/{valRange:F3}  DS: {downsample}\n" +
                $"Key RGB: {selectedKeyColor.r:F2},{selectedKeyColor.g:F2},{selectedKeyColor.b:F2}\n" +
                handTrackingStatus +
                $"Hand LCam: {leftHandStatus}\n" +
                $"Hand RCam: {rightHandStatus}\n" +
                $"Cam L: {leftCamStatus}\n" +
                $"Cam R: {rightCamStatus}\n" +
                "RightA:HUD  RightB:Slot  LeftX:View  LeftY:Mode  RightTrig:Pick\n" +
                "LeftStick: HSV  LTrig:Val+  LGrip:Val-\n" +
                "RightStick Y:Move X:Turn  RGrip+RightStickY:MinBlob";
        }

        if (keyColorPreview)
            keyColorPreview.color = selectedKeyColor;
    }

    private void ReleasePipeline(CameraPipeline pipeline)
    {
        if (pipeline == null) return;
        pipeline.blobGeneration++;
        pipeline.blobRequestPending = false;
        ReleaseRT(ref pipeline.keyMaskRT);
        ReleaseRT(ref pipeline.filteredMaskRT);
        ReleaseRT(ref pipeline.dilateA);
        ReleaseRT(ref pipeline.dilateB);
        ReleaseRT(ref pipeline.outputRT);
        if (pipeline.readableTex)  Destroy(pipeline.readableTex);
        if (pipeline.blobWriteTex) Destroy(pipeline.blobWriteTex);
        if (pipeline.handMaskTex)  Destroy(pipeline.handMaskTex);
    }

    private static RenderTexture CreateRT(int w, int h, RenderTextureFormat fmt, FilterMode filter)
    {
        var usedFmt = SystemInfo.SupportsRenderTextureFormat(fmt) ? fmt : RenderTextureFormat.ARGB32;
        var rt = new RenderTexture(w, h, 0, usedFmt);
        rt.filterMode = filter;
        rt.wrapMode   = TextureWrapMode.Clamp;
        rt.Create();
        return rt;
    }

    private static void ReleaseRT(ref RenderTexture rt)
    {
        if (!rt) return;
        rt.Release();
        Object.Destroy(rt);
        rt = null;
    }
}

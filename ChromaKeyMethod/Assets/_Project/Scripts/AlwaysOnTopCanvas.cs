using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Canvas と同じ GameObject に付け、子の Graphic を深度判定なしで描画する。
// 左右眼を分ける RawImage だけ個別マテリアルを持ち、HUD などは両眼用を共有する。
// テンプレート未指定時は Shader.Find を使うため、シェーダをビルドから除外しないこと。
[DisallowMultipleComponent]
[RequireComponent(typeof(Canvas))]
public sealed class AlwaysOnTopCanvas : MonoBehaviour
{
    [SerializeField] private int sortingOrder = 32767;
    [SerializeField] private Material alwaysOnTopMaterialTemplate;

    private Canvas targetCanvas;
    private Material alwaysOnTopMaterial;
    private readonly Dictionary<Graphic, Material> eyeFilteredMaterials = new();

    public int SortingOrder
    {
        get => sortingOrder;
        set => sortingOrder = value;
    }

    private void Awake()
    {
        targetCanvas = GetComponent<Canvas>();
        if (alwaysOnTopMaterialTemplate)
            alwaysOnTopMaterial = new Material(alwaysOnTopMaterialTemplate);
        else
        {
            var shader = Shader.Find("UI/Default Always On Top");
            if (shader)
                alwaysOnTopMaterial = new Material(shader);
        }

        if (!alwaysOnTopMaterial)
            Debug.LogWarning("[AlwaysOnTopCanvas] Shader 'UI/Default Always On Top' not found.");
    }

    private void OnDestroy()
    {
        foreach (var material in eyeFilteredMaterials.Values)
        {
            if (material)
                Destroy(material);
        }
        eyeFilteredMaterials.Clear();

        if (alwaysOnTopMaterial)
            Destroy(alwaysOnTopMaterial);
    }

    public void SetEyeFilter(Graphic graphic, int eye)
    {
        // eye は -1 で両眼、0 で左眼、1 で右眼。非ステレオ描画ではシェーダ側が無視する。
        if (!graphic) return;

        if (eye < 0)
        {
            if (eyeFilteredMaterials.TryGetValue(graphic, out var oldMaterial))
            {
                eyeFilteredMaterials.Remove(graphic);
                if (oldMaterial)
                    Destroy(oldMaterial);
            }
            if (alwaysOnTopMaterial && graphic.material != alwaysOnTopMaterial)
                graphic.material = alwaysOnTopMaterial;
            return;
        }

        eye = Mathf.Clamp(eye, 0, 1);
        if (!alwaysOnTopMaterial) return;

        if (!eyeFilteredMaterials.TryGetValue(graphic, out var material) || !material)
        {
            material = new Material(alwaysOnTopMaterial);
            eyeFilteredMaterials[graphic] = material;
        }
        material.SetFloat("_EyeFilter", eye);
        if (graphic.material != material)
            graphic.material = material;
    }

    private void LateUpdate()
    {
        Apply();
    }

    private void OnEnable()
    {
        Apply();
    }

    private void Apply()
    {
        if (!targetCanvas)
            targetCanvas = GetComponent<Canvas>();

        targetCanvas.overrideSorting = true;
        targetCanvas.sortingOrder = sortingOrder;

        if (!alwaysOnTopMaterial) return;

        // 実行時に追加された HUD も対象にするため、LateUpdate ごとに子を拾い直す。
        var graphics = GetComponentsInChildren<Graphic>(true);
        foreach (var graphic in graphics)
        {
            Material material = eyeFilteredMaterials.TryGetValue(graphic, out var eyeMaterial) && eyeMaterial
                ? eyeMaterial
                : alwaysOnTopMaterial;
            if (graphic.material != material)
                graphic.material = material;
        }
    }
}

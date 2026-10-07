using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// RawImage 上のローカル座標から色を拾い、マテリアルの _KeyColor へ渡す。
// RenderTexture は Start 時点で読み戻すため、以後の映像更新には追従しない。
// RenderTexture 以外を使う場合は、読み取り可能な Texture2D を割り当てる。
public class ColorPickerFromRawImage : MonoBehaviour
{
    [SerializeField] private RawImage targetRawImage;
    [SerializeField] private Material targetMaterial;

    private Texture2D readableTex;

    void Start()
    {
        if (targetRawImage == null || targetRawImage.texture == null)
        {
            Debug.LogError("[ColorPickerFromRawImage] RawImage or Texture not assigned!");
            return;
        }

        // RawImage のテクスチャを読み取り可能にする
        RenderTexture rt = targetRawImage.texture as RenderTexture;
        if (rt != null)
        {
            Texture2D tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            readableTex = tex;
        }
        else
        {
            readableTex = targetRawImage.texture as Texture2D;
        }
    }

    public void PickColor(Vector2 localPoint)
    {
        if (readableTex == null) return;

        Rect rect = targetRawImage.rectTransform.rect;

        // ローカル座標をUVに変換
        float u = Mathf.InverseLerp(rect.xMin, rect.xMax, localPoint.x);
        float v = Mathf.InverseLerp(rect.yMin, rect.yMax, localPoint.y);

        int x = Mathf.Clamp((int)(u * readableTex.width), 0, readableTex.width - 1);
        int y = Mathf.Clamp((int)(v * readableTex.height), 0, readableTex.height - 1);

        Color picked = readableTex.GetPixel(x, y);
        targetMaterial.SetColor("_KeyColor", picked);

        Debug.Log($"[ColorPicker] Picked color: {picked}");
    }
}
// Copyright (c) Meta Platforms, Inc. and affiliates.

using System.Collections;
using Meta.XR;
using Meta.XR.Samples;
using UnityEngine;
using UnityEngine.UI;

namespace PassthroughCameraSamples.CameraToWorld
{
    [MetaCodeSample("PassthroughCameraApiSamples-CameraToWorld")]
    public class CameraToWorldCameraCanvas : MonoBehaviour
    {
        [SerializeField] private PassthroughCameraAccess m_cameraAccess;
        //[SerializeField] private Text m_debugText;
        [SerializeField] private RawImage m_image;
        private Texture2D m_cameraSnapshot;

        public void MakeCameraSnapshot()
        {
            if (!m_cameraAccess.IsPlaying)
                return;

            var res = m_cameraAccess.CurrentResolution;
            if (m_cameraSnapshot == null)
            {
                m_cameraSnapshot = new Texture2D(res.x, res.y, TextureFormat.RGBA32, false);
            }

            m_cameraSnapshot.SetPixelData(m_cameraAccess.GetColors(), 0);
            m_cameraSnapshot.Apply();

            m_image.texture = m_cameraSnapshot;
        }

        public void ResumeStreamingFromCamera()
        {
            m_image.texture = m_cameraAccess.GetTexture();
        }

        private IEnumerator Start()
        {
            while (!m_cameraAccess.IsPlaying)
            {
                yield return null;
            }
            ResumeStreamingFromCamera();
        }

        private void Update()
        {
        }
    }
}

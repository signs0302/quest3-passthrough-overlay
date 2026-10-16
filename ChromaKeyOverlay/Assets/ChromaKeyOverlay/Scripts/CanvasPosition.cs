// Copyright (c) Meta Platforms, Inc. and affiliates.

using System;
using System.Collections;
using Meta.XR;
using Meta.XR.Samples;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace PassthroughCameraSamples.CameraToWorld
{
    [MetaCodeSample("PassthroughCameraApiSamples-CameraToWorld")]
    public class CanvasPosition : MonoBehaviour
    {
        [FormerlySerializedAs("m_webCamTextureManager")]
        [SerializeField] private PassthroughCameraAccess m_cameraAccess;

        [SerializeField] private GameObject m_centerEyeAnchor;
        [SerializeField] private Transform m_locomotionRoot;

        [SerializeField] private GameObject m_headMarker;
        [SerializeField] private GameObject m_cameraMarker;
        [SerializeField] private GameObject m_rayMarker;

        [SerializeField] private CameraToWorldCameraCanvas m_cameraCanvas;

        [SerializeField] private float m_canvasDistance = 1f;

        [SerializeField] private Vector3 m_headSpaceDebugShift = new(0, -.15f, .4f);

        private GameObject m_rayGo1, m_rayGo2, m_rayGo3, m_rayGo4;

        private bool m_isDebugOn;

        private bool m_snapshotTaken;

        private OVRPose m_snapshotHeadPose;
        private Vector3 m_initialLocomotionPosition;
        private Quaternion m_initialLocomotionRotation = Quaternion.identity;

        private void Awake()
        {
            if (!m_centerEyeAnchor || !m_locomotionRoot)
            {
                var rig = FindAnyObjectByType<OVRCameraRig>();
                if (!rig)
                {
                    Debug.LogError("[CanvasPosition] OVRCameraRig がシーンに必要です。");
                    enabled = false;
                    return;
                }

                if (!m_centerEyeAnchor)
                    m_centerEyeAnchor = rig.centerEyeAnchor.gameObject;
                if (!m_locomotionRoot)
                    m_locomotionRoot = rig.transform;
            }

            OVRManager.display.RecenteredPose += RecenterCallBack;
            CaptureInitialLocomotionPose();
        }

        public Vector3 CenterPosition => m_centerEyeAnchor.transform.position;
        public Quaternion RelativeCanvasRotation => Quaternion.Inverse(m_centerEyeAnchor.transform.rotation) * m_cameraCanvas.transform.rotation;
        public Quaternion finalWorldRotation => m_centerEyeAnchor.transform.rotation * RelativeCanvasRotation;
        public float CenterToCanvasDistance => Vector3.Distance(m_centerEyeAnchor.transform.position, m_cameraCanvas.transform.position);
        public float CanvasDistance => m_canvasDistance;

        private IEnumerator Start()
        {
            if (m_cameraAccess == null)
            {
                Debug.LogError("PassthroughCameraAccessが設定されていません！");
                enabled = false;
                yield break;
            }

            while (!m_cameraAccess.IsPlaying)
            {
                yield return null;
            }

            ScaleCameraCanvas();

            m_rayGo1 = m_rayMarker;
            m_rayGo2 = Instantiate(m_rayMarker);
            m_rayGo3 = Instantiate(m_rayMarker);
            m_rayGo4 = Instantiate(m_rayMarker);

            UpdateRaysRendering();
        }

        private void Update()
        {
            if (!m_cameraAccess.IsPlaying)
                return;

            if (!m_snapshotTaken)
            {
                UpdateMarkerPoses();

                if (m_isDebugOn)
                {
                    TranslateMarkersForDebug(moveForward: true);
                }
            }
        }

        private void ScaleCameraCanvas()
        {
            var cameraCanvasRectTransform = m_cameraCanvas.GetComponentInChildren<RectTransform>();
            var leftRay  = m_cameraAccess.ViewportPointToRay(new Vector2(0f, 0.5f));
            var rightRay = m_cameraAccess.ViewportPointToRay(new Vector2(1f, 0.5f));
            var bottomRay = m_cameraAccess.ViewportPointToRay(new Vector2(0.5f, 0f));
            var topRay = m_cameraAccess.ViewportPointToRay(new Vector2(0.5f, 1f));
            var horizontalFoVDegrees = Vector3.Angle(leftRay.direction, rightRay.direction);
            var verticalFoVDegrees = Vector3.Angle(bottomRay.direction, topRay.direction);
            var currentResolution = m_cameraAccess.CurrentResolution;
            Debug.Log($"Passthrough camera: {currentResolution.x}x{currentResolution.y}, " +
                      $"horizontal FoV {horizontalFoVDegrees:F1} degrees, vertical FoV {verticalFoVDegrees:F1} degrees");
            var horizontalFoVRadians = horizontalFoVDegrees / 180 * Math.PI;
            var newCanvasWidthInMeters = 2 * m_canvasDistance * Math.Tan(horizontalFoVRadians / 2);
            var localScale = (float)(newCanvasWidthInMeters / cameraCanvasRectTransform.sizeDelta.x);
            cameraCanvasRectTransform.localScale = new Vector3(localScale, localScale, localScale);
        }

        private void UpdateRaysRendering()
        {
            foreach (var rayGo in new[] { m_rayGo1, m_rayGo2, m_rayGo3, m_rayGo4 })
            {
                rayGo.GetComponent<CameraToWorldRayRenderer>().RenderMiddleSegment(m_snapshotTaken || m_isDebugOn);
            }
        }

        private void UpdateMarkerPoses()
        {
            var headPose = OVRPlugin.GetNodePoseStateImmediate(OVRPlugin.Node.Head).Pose.ToOVRPose();
            ApplyLocomotionOffset(headPose.position, headPose.orientation, out var headPosition, out var headRotation);
            m_headMarker.transform.position = headPosition;
            m_headMarker.transform.rotation = headRotation;

            var cameraPose = m_cameraAccess.GetCameraPose();
            ApplyLocomotionOffset(cameraPose.position, cameraPose.rotation, out var cameraPosition, out var cameraRotation);
            m_cameraMarker.transform.position = cameraPosition;
            m_cameraMarker.transform.rotation = cameraRotation;

            m_cameraCanvas.transform.position = cameraPosition + cameraRotation * Vector3.forward * m_canvasDistance;
            m_cameraCanvas.transform.rotation = cameraRotation;

            var rays = new[]
            {
                new { rayGo = m_rayGo1, u = 0f, v = 0f },
                new { rayGo = m_rayGo2, u = 0f, v = 1f },
                new { rayGo = m_rayGo3, u = 1f, v = 1f },
                new { rayGo = m_rayGo4, u = 1f, v = 0f }
            };

            foreach (var item in rays)
            {
                var rayInWorld = m_cameraAccess.ViewportPointToRay(new Vector2(item.u, item.v));
                ApplyLocomotionOffset(rayInWorld.origin, Quaternion.LookRotation(rayInWorld.direction), out var rayOrigin, out var rayRotation);
                item.rayGo.transform.position = rayOrigin;
                item.rayGo.transform.rotation = rayRotation;

                var angleWithCameraForwardDegree = Vector3.Angle(item.rayGo.transform.forward, cameraRotation * Vector3.forward);
                var zScale = (float)(m_canvasDistance / Math.Cos(angleWithCameraForwardDegree / 180 * Math.PI) / 0.5);
                item.rayGo.transform.localScale = new Vector3(item.rayGo.transform.localScale.x, item.rayGo.transform.localScale.y, zScale);

                var label = item.rayGo.GetComponentInChildren<Text>();
                label.text = $"({item.u:F1}, {item.v:F1})";
            }
        }

        private void CaptureInitialLocomotionPose()
        {
            if (!m_locomotionRoot)
                return;

            m_initialLocomotionPosition = m_locomotionRoot.position;
            m_initialLocomotionRotation = m_locomotionRoot.rotation;
        }

        private void ApplyLocomotionOffset(Vector3 position, Quaternion rotation, out Vector3 offsetPosition, out Quaternion offsetRotation)
        {
            if (!m_locomotionRoot)
            {
                offsetPosition = position;
                offsetRotation = rotation;
                return;
            }

            Quaternion deltaRotation = m_locomotionRoot.rotation * Quaternion.Inverse(m_initialLocomotionRotation);
            offsetPosition = m_locomotionRoot.position + deltaRotation * (position - m_initialLocomotionPosition);
            offsetRotation = deltaRotation * rotation;
        }

        private void TranslateMarkersForDebug(bool moveForward)
        {
            var gameObjects = new[]
            {
                m_headMarker, m_cameraMarker, m_cameraCanvas.gameObject, m_rayGo1, m_rayGo2, m_rayGo3, m_rayGo4
            };

            var direction = m_snapshotTaken ? m_snapshotHeadPose.orientation : m_centerEyeAnchor.transform.rotation;

            foreach (var go in gameObjects)
            {
                go.transform.position += direction * m_headSpaceDebugShift * (moveForward ? 1 : -1);
            }
        }

        private void RecenterCallBack()
        {
            if (m_snapshotTaken)
            {
                m_snapshotTaken = false;
                m_cameraCanvas.ResumeStreamingFromCamera();
                m_snapshotHeadPose = OVRPose.identity;
            }
        }

        private Texture2D GetCameraTexture2D()
        {
            if (!m_cameraAccess.IsPlaying)
            {
                Debug.LogWarning("CameraAccessが使えません。");
                return null;
            }
            var res = m_cameraAccess.CurrentResolution;
            Texture2D tex = new Texture2D(res.x, res.y, TextureFormat.RGBA32, false);
            tex.SetPixelData(m_cameraAccess.GetColors(), 0);
            tex.Apply();
            return tex;
        }
    }
}

using UnityEngine;

// OVRCameraRig など移動させるルートに付け、centerEyeAnchor に頭位置を割り当てる。
// スティック縦は視線の水平前方へ移動し、横は現在の頭位置を中心にヨー回転する。
// ignoreInputWhileGripHeld が有効なら、右グリップ中の入力を CropChromaKeyController の調整操作へ譲る。
[DisallowMultipleComponent]
public sealed class CameraRigStickLocomotion : MonoBehaviour
{
    [SerializeField] private Transform centerEyeAnchor;
    [SerializeField] private OVRInput.Controller controller = OVRInput.Controller.RTouch;
    [SerializeField] private float moveSpeedMetersPerSecond = 1.25f;
    [SerializeField] private float turnSpeedDegreesPerSecond = 90f;
    [SerializeField, Range(0f, 0.95f)] private float deadzone = 0.15f;
    [SerializeField] private bool ignoreInputWhileGripHeld = true;

    private void Update()
    {
        if (!centerEyeAnchor)
            return;

        if (ignoreInputWhileGripHeld && OVRInput.Get(OVRInput.Button.PrimaryHandTrigger, controller))
            return;

        // 斜め入力では絶対値が大きい軸だけを採用し、移動と旋回を同時に行わない。
        Vector2 stick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, controller);
        float absX = Mathf.Abs(stick.x);
        float absY = Mathf.Abs(stick.y);
        float moveInput = 0f;
        float turnInput = 0f;

        if (absY > deadzone && absY >= absX)
            moveInput = stick.y;
        else if (absX > deadzone)
            turnInput = stick.x;

        if (moveInput != 0f)
            MoveForwardRelativeToHead(moveInput);

        if (turnInput != 0f)
            RotateAroundHead(turnInput);
    }

    private void MoveForwardRelativeToHead(float input)
    {
        Vector3 forward = centerEyeAnchor.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
            return;

        transform.position += forward.normalized * (input * moveSpeedMetersPerSecond * Time.deltaTime);
    }

    private void RotateAroundHead(float input)
    {
        float yawDegrees = input * turnSpeedDegreesPerSecond * Time.deltaTime;
        transform.RotateAround(centerEyeAnchor.position, Vector3.up, yawDegrees);
    }
}

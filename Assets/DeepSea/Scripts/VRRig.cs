using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace DeepSea
{
    /// <summary>
    /// 座席に固定された VR リグ。HMD・コントローラーのトラッキングを行い、
    /// ヘッドセットが接続されていない場合はマウス視点のデスクトップモードで動作する。
    ///
    /// 階層: VRRig (目の位置) / CameraOffset / {Main Camera, LeftHand, RightHand}
    /// </summary>
    public class VRRig : MonoBehaviour
    {
        public Transform cameraOffset;
        public Camera headCamera;
        public Transform leftHand;
        public Transform rightHand;
        public SubInput input;
        public float mouseSensitivity = 0.12f;
        [Tooltip("Quest 単体 (Android) でもポストプロセス (ブルームなど) を使う。重いので通常はオフ")] public bool mobilePostProcessing;

        public static bool IsVR { get; private set; }

        TrackedPoseDriver headDriver, leftDriver, rightDriver, aimDriver, leftAimDriver;
        Transform rightAim, leftAim;
        SubmarineController sub;
        bool recentered;
        float trackedTime;
        float yaw, pitch;
        bool modeInitialized;
        readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();

        /// <summary>スキャナーの照準。VR では右コントローラー、デスクトップではカメラ。</summary>
        public Transform AimTransform
        {
            get
            {
                if (!IsVR) return headCamera.transform;
                return PoseAvailable(aimDriver) ? rightAim : rightHand;
            }
        }

        static bool PoseAvailable(TrackedPoseDriver driver) => driver != null && driver.rotationInput.action != null
                                                               && driver.rotationInput.action.controls.Count > 0;

        void Awake()
        {
            // Quest 単体では全画面のポストプロセスが重く、フレームレートを保てないので切る
            if (Application.isMobilePlatform && !mobilePostProcessing)
                headCamera.GetUniversalAdditionalCameraData().renderPostProcessing = false;

            headDriver = AddDriver(headCamera.gameObject, "<XRHMD>/centerEyePosition", "<XRHMD>/centerEyeRotation");
            leftDriver = AddDriver(leftHand.gameObject,
                "<XRController>{LeftHand}/devicePosition", "<XRController>{LeftHand}/deviceRotation");
            rightDriver = AddDriver(rightHand.gameObject,
                "<XRController>{RightHand}/devicePosition", "<XRController>{RightHand}/deviceRotation");

            // OpenXR の「ポインター」ポーズ (指し示す向き) が取れればそちらを照準に使う
            rightAim = new GameObject("RightAim").transform;
            rightAim.SetParent(cameraOffset, false);
            aimDriver = AddDriver(rightAim.gameObject,
                "<XRController>{RightHand}/pointerPosition", "<XRController>{RightHand}/pointerRotation");

            // 左コントローラーはライトの向きに使う
            leftAim = new GameObject("LeftAim").transform;
            leftAim.SetParent(cameraOffset, false);
            leftAimDriver = AddDriver(leftAim.gameObject,
                "<XRController>{LeftHand}/pointerPosition", "<XRController>{LeftHand}/pointerRotation");
            sub = GetComponentInParent<SubmarineController>();
        }

        static TrackedPoseDriver AddDriver(GameObject go, string position, string rotation)
        {
            var driver = go.GetComponent<TrackedPoseDriver>();
            if (driver == null) driver = go.AddComponent<TrackedPoseDriver>();
            driver.enabled = false;
            driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            driver.ignoreTrackingState = true;
            driver.positionInput = new InputActionProperty(new InputAction(binding: position, expectedControlType: "Vector3"));
            driver.rotationInput = new InputActionProperty(new InputAction(binding: rotation, expectedControlType: "Quaternion"));
            driver.enabled = true;
            return driver;
        }

        void Start()
        {
            ApplyMode(DetectVR());
        }

        bool DetectVR()
        {
            SubsystemManager.GetSubsystems(displays);
            foreach (var d in displays)
                if (d.running) return true;
            return false;
        }

        void ApplyMode(bool vr)
        {
            if (modeInitialized && vr == IsVR) return;
            modeInitialized = true;
            IsVR = vr;

            headDriver.enabled = vr;
            leftHand.gameObject.SetActive(vr);
            rightHand.gameObject.SetActive(vr);
            rightAim.gameObject.SetActive(vr);
            leftAim.gameObject.SetActive(vr);

            if (vr)
            {
                var xrInputs = new List<XRInputSubsystem>();
                SubsystemManager.GetSubsystems(xrInputs);
                foreach (var s in xrInputs) s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Device);
                recentered = false;
                trackedTime = 0f;
            }
            else
            {
                cameraOffset.localPosition = Vector3.zero;
                cameraOffset.localRotation = Quaternion.identity;
                headCamera.transform.localPosition = Vector3.zero;
                headCamera.transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
                headCamera.fieldOfView = 70f;
                if (sub != null) sub.ResetLightAim();
            }
        }

        void Update()
        {
            ApplyMode(DetectVR());

            if (IsVR)
            {
                // トラッキング開始後に一度だけ自動で頭の位置を座席に合わせる
                if (!recentered)
                {
                    if (headCamera.transform.localPosition != Vector3.zero || headCamera.transform.localRotation != Quaternion.identity)
                        trackedTime += Time.unscaledDeltaTime;
                    if (trackedTime > 0.5f)
                    {
                        Recenter();
                        recentered = true;
                    }
                }
                if (input.RecenterPressed) Recenter();

                // 左コントローラーを向けた方向をライトで照らす (コントローラーが無ければ元の向きのまま)
                if (sub != null)
                {
                    if (PoseAvailable(leftAimDriver)) sub.AimLights(leftAim.forward);
                    else if (PoseAvailable(leftDriver)) sub.AimLights(leftHand.forward);
                }
            }
            else
            {
                Vector2 d = input.MouseLook;
                yaw = Mathf.Clamp(yaw + d.x * mouseSensitivity, -150f, 150f);
                pitch = Mathf.Clamp(pitch - d.y * mouseSensitivity, -70f, 70f);
                headCamera.transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
            }
        }

        /// <summary>現在の頭の位置・向きが座席の目の位置・正面になるようにオフセットを調整する。</summary>
        public void Recenter()
        {
            Transform head = headCamera.transform;
            float headYaw = head.localEulerAngles.y;
            Quaternion inverseYaw = Quaternion.Euler(0f, -headYaw, 0f);
            cameraOffset.localRotation = inverseYaw;
            cameraOffset.localPosition = -(inverseYaw * head.localPosition);
        }
    }
}

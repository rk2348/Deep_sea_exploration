using UnityEngine;
using UnityEngine.InputSystem;

namespace DeepSea
{
    /// <summary>
    /// 操縦入力。VR コントローラー (OpenXR) / キーボード+マウス / ゲームパッドを同時にサポートする。
    ///
    /// VR:   左スティック=前後・左右移動, 右スティック=旋回(X)・上昇下降(Y),
    ///       右トリガー=スキャン, 左トリガー=ソナー, A=ライト, X=視点リセット, B/メニュー=決定
    /// PC:   WASD=移動, Q/E=旋回, Space/R=上昇, Ctrl/F=下降, 左クリック長押し=スキャン,
    ///       右ドラッグ=視点, X=ソナー, L=ライト, Enter=決定
    /// </summary>
    public class SubInput : MonoBehaviour
    {
        const string XRDeadzone = "stickDeadzone(min=0.15,max=0.95)";

        InputAction move, turnLift, scan, sonar, lights, recenter, confirm, look, lookHold;

        public Vector2 Move => move.ReadValue<Vector2>();
        /// <summary>x = 旋回, y = 上昇/下降</summary>
        public Vector2 TurnLift => turnLift.ReadValue<Vector2>();
        public bool ScanHeld => scan.IsPressed();
        public bool ScanPressed => scan.WasPressedThisFrame();
        public bool SonarPressed => sonar.WasPressedThisFrame();
        public bool LightsPressed => lights.WasPressedThisFrame();
        public bool RecenterPressed => recenter.WasPressedThisFrame();
        public bool ConfirmPressed => confirm.WasPressedThisFrame();
        public Vector2 MouseLook => lookHold.IsPressed() ? look.ReadValue<Vector2>() : Vector2.zero;

        void Awake()
        {
            move = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
            move.AddBinding("<XRController>{LeftHand}/{Primary2DAxis}").WithProcessor(XRDeadzone);
            move.AddBinding("<Gamepad>/leftStick");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");

            turnLift = new InputAction("TurnLift", InputActionType.Value, expectedControlType: "Vector2");
            turnLift.AddBinding("<XRController>{RightHand}/{Primary2DAxis}").WithProcessor(XRDeadzone);
            turnLift.AddBinding("<Gamepad>/rightStick");
            turnLift.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/space").With("Up", "<Keyboard>/r")
                .With("Down", "<Keyboard>/leftCtrl").With("Down", "<Keyboard>/f")
                .With("Left", "<Keyboard>/q").With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/e").With("Right", "<Keyboard>/rightArrow");

            scan = new InputAction("Scan", InputActionType.Button);
            scan.AddBinding("<XRController>{RightHand}/{TriggerButton}");
            scan.AddBinding("<Mouse>/leftButton");
            scan.AddBinding("<Gamepad>/rightTrigger");

            sonar = new InputAction("Sonar", InputActionType.Button);
            sonar.AddBinding("<XRController>{LeftHand}/{TriggerButton}");
            sonar.AddBinding("<Keyboard>/x");
            sonar.AddBinding("<Gamepad>/leftTrigger");

            lights = new InputAction("Lights", InputActionType.Button);
            lights.AddBinding("<XRController>{RightHand}/{PrimaryButton}");
            lights.AddBinding("<Keyboard>/l");
            lights.AddBinding("<Gamepad>/buttonNorth");

            recenter = new InputAction("Recenter", InputActionType.Button);
            recenter.AddBinding("<XRController>{LeftHand}/{PrimaryButton}");

            confirm = new InputAction("Confirm", InputActionType.Button);
            confirm.AddBinding("<XRController>{RightHand}/{SecondaryButton}");
            confirm.AddBinding("<XRController>{LeftHand}/{MenuButton}");
            confirm.AddBinding("<Keyboard>/enter");
            confirm.AddBinding("<Keyboard>/numpadEnter");
            confirm.AddBinding("<Gamepad>/start");
            confirm.AddBinding("<Gamepad>/buttonSouth");

            look = new InputAction("Look", InputActionType.Value, "<Mouse>/delta");
            lookHold = new InputAction("LookHold", InputActionType.Button, "<Mouse>/rightButton");
        }

        InputAction[] All => new[] { move, turnLift, scan, sonar, lights, recenter, confirm, look, lookHold };

        void OnEnable() { foreach (var a in All) a.Enable(); }
        void OnDisable() { foreach (var a in All) a.Disable(); }
        void OnDestroy() { foreach (var a in All) a.Dispose(); }
    }
}

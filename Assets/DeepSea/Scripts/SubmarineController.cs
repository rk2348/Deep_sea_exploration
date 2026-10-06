using System;
using UnityEngine;

namespace DeepSea
{
    /// <summary>
    /// 潜水艇の操縦。VR 酔いを抑えるため、艇は常に水平を保ち (ピッチ・ロールなし)、
    /// 旋回はヨーのみ・加減速はなめらかに行う。
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class SubmarineController : MonoBehaviour
    {
        public SubInput input;
        public Light[] headlights;

        [Header("推進")]
        public float forwardThrust = 5f;
        public float strafeThrust = 2.5f;
        public float verticalThrust = 3.5f;
        public float yawSpeed = 35f;
        public float yawResponse = 4f;

        [Header("航行範囲")]
        public float surfaceLimit = -1.5f;
        public float boundaryRadius = 370f;

        [Header("ライト")]
        [Tooltip("ライトを正面から振れる最大角度。大きくしすぎると船体の内側を照らしてしまう")] public float lightAimLimit = 60f;
        public float lightAimResponse = 10f;

        [NonSerialized] public bool controlsEnabled;

        public event Action<float> Collided;

        Rigidbody body;
        float bobPhase;
        float railSpeed;
        Quaternion[] lightRest;

        /// <summary>コースに沿って自動で運ばれている (アトラクションモード)。</summary>
        public bool OnRails { get; private set; }
        public float Speed => OnRails ? railSpeed : body.linearVelocity.magnitude;
        public float Heading => transform.eulerAngles.y;
        public float Depth => Mathf.Max(0f, -transform.position.y);
        public bool LightsOn => headlights.Length > 0 && headlights[0].enabled;
        public bool OutOfBounds { get; private set; }
        /// <summary>操縦入力の大きさ (0..1)。エンジン音に使う。</summary>
        public float ThrottleAmount { get; private set; }

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.useGravity = false;
            body.linearDamping = 1.1f;
            body.angularDamping = 0.5f;
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            lightRest = new Quaternion[headlights.Length];
            for (int i = 0; i < headlights.Length; i++) lightRest[i] = headlights[i].transform.localRotation;
        }

        /// <summary>ライトをワールド方向 direction へ向ける (正面から lightAimLimit 度まで)。毎フレーム呼ぶ。</summary>
        public void AimLights(Vector3 direction)
        {
            Vector3 local = transform.InverseTransformDirection(direction);
            local = Vector3.RotateTowards(Vector3.forward, local, lightAimLimit * Mathf.Deg2Rad, 0f);
            Quaternion aim = Quaternion.LookRotation(local);
            // 手の細かな震えで光が揺れないよう、なめらかに追従させる
            float t = 1f - Mathf.Exp(-lightAimResponse * Time.deltaTime);
            for (int i = 0; i < headlights.Length; i++)
            {
                // 左右のライトの開きは残す
                Quaternion target = aim * Quaternion.Euler(0f, lightRest[i].eulerAngles.y, 0f);
                Transform l = headlights[i].transform;
                l.localRotation = Quaternion.Slerp(l.localRotation, target, t);
            }
        }

        /// <summary>ライトを元の向き (正面やや下) に戻す。</summary>
        public void ResetLightAim()
        {
            for (int i = 0; i < headlights.Length; i++) headlights[i].transform.localRotation = lightRest[i];
        }

        public void ToggleLights() => SetLights(!LightsOn);

        public void SetLights(bool on)
        {
            foreach (var l in headlights) l.enabled = on;
        }

        /// <summary>操縦を切り離し、以後は MoveOnRails で運ぶ。地形に押されないよう物理演算からも外す。</summary>
        public void EnterRails()
        {
            OnRails = true;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.isKinematic = true;
        }

        /// <summary>FixedUpdate から呼ぶ。speed は計器とエンジン音に使う。</summary>
        public void MoveOnRails(Vector3 position, Quaternion rotation, float speed)
        {
            railSpeed = speed;
            ThrottleAmount = Mathf.Clamp01(speed / 8f);
            body.MovePosition(position);
            body.MoveRotation(rotation);
        }

        void FixedUpdate()
        {
            if (OnRails) return;
            float dt = Time.fixedDeltaTime;
            Vector2 move = controlsEnabled ? input.Move : Vector2.zero;
            Vector2 turnLift = controlsEnabled ? input.TurnLift : Vector2.zero;
            ThrottleAmount = Mathf.Clamp01(Mathf.Max(move.magnitude, Mathf.Abs(turnLift.y)));

            var thrust = new Vector3(move.x * strafeThrust, turnLift.y * verticalThrust, move.y * forwardThrust);
            body.AddRelativeForce(thrust, ForceMode.Acceleration);

            // ヨーのみの旋回
            Vector3 av = body.angularVelocity;
            float targetYaw = turnLift.x * yawSpeed * Mathf.Deg2Rad;
            av.y = Mathf.Lerp(av.y, targetYaw, 1f - Mathf.Exp(-yawResponse * dt));
            av.x = av.z = 0f;
            body.angularVelocity = av;

            // わずかな上下のゆらぎ (水中の浮遊感)
            bobPhase += dt;
            body.AddForce(Vector3.up * Mathf.Sin(bobPhase * 0.7f) * 0.08f, ForceMode.Acceleration);

            // 水面より上には出られない
            Vector3 pos = body.position;
            if (pos.y > surfaceLimit)
            {
                body.AddForce(Vector3.down * (pos.y - surfaceLimit) * 8f, ForceMode.Acceleration);
                Vector3 v = body.linearVelocity;
                if (v.y > 0f) body.linearVelocity = new Vector3(v.x, v.y * 0.5f, v.z);
            }

            // 探査区域の外に出ようとすると押し戻す
            var flat = new Vector2(pos.x, pos.z);
            float dist = flat.magnitude;
            OutOfBounds = dist > boundaryRadius;
            if (OutOfBounds)
            {
                Vector2 back = -flat.normalized * (dist - boundaryRadius) * 1.5f;
                body.AddForce(new Vector3(back.x, 0f, back.y), ForceMode.Acceleration);
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            Collided?.Invoke(collision.relativeVelocity.magnitude);
        }
    }
}

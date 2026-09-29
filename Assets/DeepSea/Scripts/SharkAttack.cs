using UnityEngine;

namespace DeepSea
{
    /// <summary>
    /// 巨大ザメの襲撃イベント。一定時間ごとに視線の先の暗がりから現れ、視点めがけて突進して噛みつき、
    /// 船体にダメージを与えたあと艇の脇の下をくぐって去っていく。モデルは +Z が前向き。
    /// 操縦で突進の軌道から外れれば噛みつきをかわせる。
    /// </summary>
    public class SharkAttack : MonoBehaviour
    {
        enum Phase { Waiting, Approach, Bite, Retreat }

        /// <summary>HUD の警告表示に使う状態。</summary>
        public enum AlertLevel { None, Approaching, Impact, Leaving }

        public GameManager game;
        public SubmarineController sub;
        [Tooltip("プレイヤーの視点 (VR では HMD のカメラ)")] public Transform viewer;
        public Animator animator;
        [Tooltip("深海でも姿が見えるよう魚体をうっすら照らすライト")] public Light glow;
        [Tooltip("モデルの全長 (m)")] public float bodyLength = 16f;

        [Header("出現タイミング")]
        public float firstAttackDelay = 75f;
        public Vector2 attackInterval = new Vector2(150f, 240f);
        [Tooltip("これより浅い場所では襲ってこない")] public float minDepth = 25f;

        [Header("突進")]
        public float spawnDistance = 65f;
        public float cruiseSpeed = 7f;
        public float chargeSpeed = 14f;
        [Tooltip("この距離まで近づくと全速で突っ込んでくる")] public float chargeDistance = 35f;
        [Tooltip("接近中の旋回速度 (度/秒)。小さいほどかわしやすい")] public float turnRate = 35f;
        [Tooltip("口先が潜水艇の中心からこの距離まで来たら噛みつく (船体の手前で止まる)")] public float biteDistance = 0f;
        [Tooltip("噛みつく直前の減速の強さ (m/s²)")] public float brakeDecel = 25f;

        [Header("すり抜け防止")]
        [Tooltip("潜水艇の船体の半径 (m)")] public float hullRadius = 2f;
        [Tooltip("サメの胴の太さの半分 (m)")] public float bodyRadius = 3f;

        [Header("噛みつき")]
        [Range(0f, 1f)] public float damage = 0.2f;
        [Tooltip("噛みつかれたときに艇が押される速さ (m/s)")] public float knockback = 2f;
        public float biteDuration = 0.9f;
        public float retreatTime = 7f;

        Phase phase = Phase.Waiting;
        float timer;
        float phaseTime;
        float speed;
        Vector3 retreatDir;
        string loopState;
        bool jawsOpen;
        bool charging;
        Collider hull;

        public bool Active => phase != Phase.Waiting;
        public AlertLevel Alert =>
            phase == Phase.Approach ? AlertLevel.Approaching :
            phase == Phase.Bite ? AlertLevel.Impact :
            phase == Phase.Retreat && phaseTime < 3f ? AlertLevel.Leaving : AlertLevel.None;
        /// <summary>今回の突進をかわしたか (Leaving 中の表示用)。</summary>
        public bool Dodged { get; private set; }
        /// <summary>サメの口先から船体表面までの距離 (m)。</summary>
        public float Distance => Active ? Mathf.Max(0f, Vector3.Distance(Mouth, HullCenter) - hullRadius) : spawnDistance;
        public float Speed => speed;
        /// <summary>出現位置で 0、噛みつく距離で 1。</summary>
        public float Proximity => 1f - Mathf.InverseLerp(biteDistance, spawnDistance, Vector3.Distance(Mouth, HullCenter));
        Vector3 Mouth => transform.position + transform.forward * bodyLength * 0.5f;
        Vector3 Tail => transform.position - transform.forward * bodyLength * 0.5f;
        Vector3 HullCenter => hull != null ? hull.bounds.center : sub.transform.position;

        void Awake()
        {
            if (sub != null) hull = sub.GetComponent<Collider>();
            timer = firstAttackDelay;
            SetVisible(false);
        }

        void Update()
        {
            if (game == null || sub == null || viewer == null) return;
            float dt = Time.deltaTime;
            phaseTime += dt;

            switch (phase)
            {
                case Phase.Waiting:
                    if (!game.Playing || game.AtBase || sub.Depth < minDepth) return;
                    timer -= dt;
                    if (timer <= 0f && !TryBeginAttack()) timer = 5f;
                    return;
                case Phase.Approach: UpdateApproach(dt); break;
                case Phase.Bite: UpdateBite(dt); break;
                case Phase.Retreat: UpdateRetreat(dt); break;
            }

            if (phase != Phase.Waiting) KeepOutOfHull();
            KeepLoopAnimation();
        }

        /// <summary>条件を無視して今すぐ襲わせる (動作確認用)。</summary>
        [ContextMenu("今すぐ襲わせる")]
        public void TriggerNow()
        {
            if (phase == Phase.Waiting) TryBeginAttack();
        }

        bool TryBeginAttack()
        {
            Vector3 eye = viewer.position;
            Vector3 ahead = Flat(viewer.forward);
            if (ahead == Vector3.zero) ahead = Flat(sub.transform.forward);

            // 正面が地形でふさがっていれば手前に出す。近すぎて突進の間合いが取れないなら今回は見送る
            float dist = spawnDistance;
            if (Physics.Raycast(eye + ahead * 3f, ahead, out RaycastHit hit, spawnDistance, ~0, QueryTriggerInteraction.Ignore))
                dist = hit.distance + 3f - bodyLength * 0.6f;
            if (dist < chargeDistance) return false;

            Vector3 pos = ClampHeight(eye + ahead * dist + Vector3.down * 1.5f);
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(eye - pos, Vector3.up));
            speed = cruiseSpeed;
            jawsOpen = false;
            charging = false;
            Dodged = false;

            SetVisible(true);
            animator.Play("fastswim", 0, 0f);
            loopState = "fastswim";

            game.sfx.PlayWarning();
            game.sfx.SetAlarm(true);
            Enter(Phase.Approach);
            return true;
        }

        void UpdateApproach(float dt)
        {
            if (!game.Playing) { BeginRetreat(); return; }

            Vector3 target = HullCenter;
            Vector3 toTarget = target - Mouth;
            float dist = toTarget.magnitude;

            // 口先が視点を通り過ぎた = かわされた
            if (Vector3.Dot(transform.forward, toTarget) < 0f)
            {
                Dodged = true;
                BeginRetreat();
                return;
            }

            if (!charging && dist < chargeDistance)
            {
                charging = true;
                game.sfx.PlaySharkRush();
            }

            Steer(target - transform.position, turnRate, dt);
            speed = Mathf.MoveTowards(speed, charging ? chargeSpeed : cruiseSpeed, 8f * dt);
            // 船体の手前でぴたりと止まれるよう、残りの距離に応じて減速する
            speed = Mathf.Min(speed, Mathf.Sqrt(2f * brakeDecel * Mathf.Max(0f, dist - biteDistance)) + 1.5f);
            transform.position += transform.forward * speed * dt;
            animator.speed = Mathf.Lerp(1f, 1.3f, Mathf.InverseLerp(cruiseSpeed, chargeSpeed, speed));

            // 接触の少し手前で口を開く
            if (!jawsOpen && dist < biteDistance + 4f)
            {
                jawsOpen = true;
                loopState = null;
                animator.speed = 1f;
                animator.CrossFadeInFixedTime("attack", 0.1f);
            }

            if (dist < Mathf.Max(biteDistance, 0.3f)) Bite(); // 0m でも噛みつけるよう少し余裕を持たせる
            else if (phaseTime > 15f) BeginRetreat();
        }

        void Bite()
        {
            Enter(Phase.Bite);
            game.SharkBite(damage);
            var body = sub.GetComponent<Rigidbody>();
            if (body != null) body.AddForce(Flat(transform.forward) * knockback, ForceMode.VelocityChange);
        }

        void UpdateBite(float dt)
        {
            // 船体の手前で食らいついたまま勢いを殺す
            speed = Mathf.MoveTowards(speed, 0f, 30f * dt);
            if (Vector3.Distance(Mouth, HullCenter) < biteDistance - 0.5f) speed = 0f;
            transform.position += transform.forward * speed * dt;
            if (phaseTime > biteDuration) BeginRetreat();
        }

        void BeginRetreat()
        {
            // 艇の左右どちらかの下へ潜り込むように離れていく
            float side = Random.value < 0.5f ? -1f : 1f;
            retreatDir = (Flat(viewer.right) * side + Vector3.down * 0.5f + Flat(transform.forward) * 0.3f).normalized;
            animator.speed = 1.2f;
            loopState = "fastswim";
            animator.CrossFadeInFixedTime(loopState, 0.3f);
            game.sfx.SetAlarm(false);
            Enter(Phase.Retreat);
        }

        void UpdateRetreat(float dt)
        {
            Steer(retreatDir, 110f, dt);
            speed = Mathf.MoveTowards(speed, chargeSpeed * 0.8f, 8f * dt);
            transform.position = ClampHeight(transform.position + transform.forward * speed * dt);

            if (phaseTime > retreatTime || Vector3.Distance(transform.position, viewer.position) > spawnDistance + 10f)
            {
                SetVisible(false);
                timer = Random.Range(attackInterval.x, attackInterval.y);
                Enter(Phase.Waiting);
            }
        }

        /// <summary>サメの胴 (尾から口先までの線分) が船体に食い込んでいたら外へ押し出す。</summary>
        void KeepOutOfHull()
        {
            Vector3 center = HullCenter;
            Vector3 tail = Tail, axis = Mouth - tail;
            float t = Mathf.Clamp01(Vector3.Dot(center - tail, axis) / axis.sqrMagnitude);
            Vector3 away = tail + axis * t - center;
            // 口先が噛みつく距離まで届くよう、押し出しはそれより少し内側までにとどめる
            float minDist = Mathf.Min(hullRadius + bodyRadius, biteDistance - 0.5f);
            float d = away.magnitude;
            if (d >= minDist) return;
            if (d < 1e-3f) away = Vector3.down;
            transform.position += away.normalized * (minDist - d);
        }

        void Enter(Phase next)
        {
            phase = next;
            phaseTime = 0f;
        }

        /// <summary>アニメーターの自動遷移で別の状態へ移っても、ループさせたい泳ぎに戻す。</summary>
        void KeepLoopAnimation()
        {
            if (loopState == null || !animator.isActiveAndEnabled || animator.IsInTransition(0)) return;
            if (!animator.GetCurrentAnimatorStateInfo(0).IsName(loopState))
                animator.CrossFadeInFixedTime(loopState, 0.25f);
        }

        void Steer(Vector3 dir, float degreesPerSecond, float dt)
        {
            if (dir.sqrMagnitude < 1e-4f) return;
            var look = Quaternion.LookRotation(dir.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, degreesPerSecond * dt);
        }

        /// <summary>海底にめり込まず、水面にも出ない高さに収める。</summary>
        Vector3 ClampHeight(Vector3 p)
        {
            var terrain = Terrain.activeTerrain;
            if (terrain != null)
                p.y = Mathf.Max(p.y, terrain.SampleHeight(p) + terrain.transform.position.y + 4f);
            p.y = Mathf.Min(p.y, sub.surfaceLimit - 3f);
            return p;
        }

        void SetVisible(bool visible)
        {
            if (animator != null) animator.gameObject.SetActive(visible);
            if (glow != null) glow.enabled = visible;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.zero;
        }
    }
}

using UnityEngine;

namespace DeepSea
{
    /// <summary>
    /// 照準の先にある発見物をスキャンする。トリガー(左クリック)を押し続けると記録される。
    /// VR では右コントローラーからレーザーを表示する。
    /// </summary>
    public class Scanner : MonoBehaviour
    {
        public VRRig rig;
        public SubInput input;
        public GameManager game;
        public SubAudio sfx;
        public Material beamMaterial;
        public Transform reticle;
        public Renderer reticleRenderer;

        public float range = 45f;
        public float aimTolerance = 6f;

        static readonly Color IdleColor = new Color(0.3f, 0.9f, 1f, 0.35f);
        static readonly Color LockColor = new Color(1f, 0.85f, 0.2f, 0.9f);
        static readonly Color KnownColor = new Color(0.4f, 1f, 0.5f, 0.6f);

        LineRenderer beam;
        MaterialPropertyBlock block;

        /// <summary>照準中の発見物 (記録済みを含む)</summary>
        public ScanTarget Aimed { get; private set; }
        public float Progress { get; private set; }
        public bool Scanning => Aimed != null && !Aimed.Discovered && input.ScanHeld;

        void Awake()
        {
            beam = gameObject.AddComponent<LineRenderer>();
            beam.useWorldSpace = true;
            beam.positionCount = 2;
            beam.widthMultiplier = 0.006f;
            beam.numCapVertices = 2;
            beam.sharedMaterial = beamMaterial;
            beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            beam.receiveShadows = false;
            block = new MaterialPropertyBlock();
        }

        void Update()
        {
            Transform aim = rig.AimTransform;
            Vector3 origin = aim.position;
            Vector3 dir = aim.forward;

            ScanTarget prevAimed = Aimed;
            Aimed = game.Playing ? FindAimed(origin, dir) : null;

            bool held = game.Playing && input.ScanHeld;
            if (held && Aimed != null && !Aimed.Discovered)
            {
                if (Aimed != prevAimed) Progress = 0f;
                Progress += Time.deltaTime / Aimed.scanTime;
                if (Progress >= 1f)
                {
                    game.Discover(Aimed);
                    Progress = 0f;
                }
            }
            else
            {
                Progress = 0f;
            }
            sfx.SetScanTone(held && Aimed != null && !Aimed.Discovered, Progress);

            Color color = Aimed == null ? IdleColor : Aimed.Discovered ? KnownColor : LockColor;
            float length = Aimed != null ? Vector3.Distance(origin, Aimed.Position) : range;

            // VR: レーザー / デスクトップ: 画面中央のレティクル
            beam.enabled = game.Playing && VRRig.IsVR;
            if (beam.enabled)
            {
                beam.SetPosition(0, origin + dir * 0.05f);
                beam.SetPosition(1, origin + dir * Mathf.Min(length, range));
                beam.startColor = color;
                beam.endColor = new Color(color.r, color.g, color.b, 0f);
                beam.widthMultiplier = held ? 0.012f : 0.005f;
            }

            if (reticle != null)
            {
                reticle.gameObject.SetActive(game.Playing && !VRRig.IsVR);
                reticle.position = origin + dir * 3f;
                reticle.rotation = Quaternion.LookRotation(dir);
                reticle.localScale = Vector3.one * (held ? 0.05f : 0.035f);
                block.SetColor("_BaseColor", color);
                reticleRenderer.SetPropertyBlock(block);
            }
        }

        ScanTarget FindAimed(Vector3 origin, Vector3 dir)
        {
            ScanTarget best = null;
            float bestScore = float.MaxValue;
            foreach (var t in ScanTarget.All)
            {
                Vector3 to = t.Position - origin;
                float dist = to.magnitude;
                if (dist > range + t.radius) continue;
                float angle = Vector3.Angle(dir, to);
                float tolerance = aimTolerance + Mathf.Atan2(t.radius, Mathf.Max(dist, 0.1f)) * Mathf.Rad2Deg;
                if (angle > tolerance) continue;
                // 未記録のものを優先
                float score = angle / tolerance + (t.Discovered ? 1f : 0f);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = t;
                }
            }
            return best;
        }
    }
}

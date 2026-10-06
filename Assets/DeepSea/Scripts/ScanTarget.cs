using System.Collections.Generic;
using UnityEngine;

namespace DeepSea
{
    /// <summary>スキャンして記録できる発見物。</summary>
    public class ScanTarget : MonoBehaviour
    {
        public static readonly List<ScanTarget> All = new List<ScanTarget>();

        public string displayName = "未知の物体";
        [TextArea] public string description = "";
        [Tooltip("照準の許容サイズ (m)")] public float radius = 3f;
        public float scanTime = 2.5f;
        [Tooltip("位置の基準。群れの中心など、動くものを追う場合に指定する")]
        public Transform center;
        [Tooltip("泳いでいる生き物などのおまけ。発見数とは別に数える")] public bool bonus;

        public bool Discovered { get; private set; }
        public Vector3 Position => center != null ? center.position : transform.position;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public void MarkDiscovered() => Discovered = true;
    }
}

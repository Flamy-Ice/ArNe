using UnityEngine;

namespace ArNe.Player
{
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider))]
    [AddComponentMenu("ArNe/World/Ladder Volume")]
    public sealed class LadderVolume : MonoBehaviour
    {
        [SerializeField] private BoxCollider _topPlatform;

        private BoxCollider _volume;
        internal Bounds Bounds => _volume.bounds;
        internal Collider ThroughPlatform
        {
            get
            {
                if (_topPlatform == null || !_topPlatform.enabled)
                    return null;

                var top = _topPlatform.bounds;
                var axis = Bounds.center.x;
                return top.min.x < axis && axis < top.max.x ? _topPlatform : null;
            }
        }

        internal bool TryGetLanding(float skin, out float x)
        {
            x = default;
            if (_topPlatform == null || !_topPlatform.enabled || ThroughPlatform != null)
                return false;

            var platform = _topPlatform.bounds;
            var side = Mathf.Sign(platform.center.x - Bounds.center.x);
            var edge = side > 0f ? platform.min.x : platform.max.x;
            x = edge + side * Mathf.Max(0.06f, 3f * skin);
            return platform.min.x < x && x < platform.max.x;
        }

        internal bool IsAtLanding(Vector3 feet, float radius, float skin, float padding) =>
            TryGetLanding(skin, out var x) && Mathf.Abs(feet.y - Bounds.max.y) <= padding && Mathf.Abs(feet.x - x) <= radius;

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void Awake()
        {
            _volume = GetComponent<BoxCollider>();
            if (!_volume.isTrigger || Quaternion.Angle(transform.rotation, Quaternion.identity) > 0.01f
                || (_topPlatform != null && (_topPlatform.isTrigger
                    || Mathf.Abs(_topPlatform.bounds.max.y - Bounds.max.y) > 0.04f)))
            {
                Debug.LogError("A ladder needs an axis-aligned trigger and a solid landing level with its top.", this);
                enabled = false;
            }
        }
    }
}

using System;
using ArNe.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace ArNe.DebugScenes
{
    [DisallowMultipleComponent]
    public sealed class CombatTestView : MonoBehaviour
    {
        [Serializable]
        private sealed class EnemyView
        {
            [SerializeField] private ArenaEnemy _enemy;
            [SerializeField] private GameObject _body;
            [SerializeField] private Text _label;
            [SerializeField] private string _role;
            [SerializeField] private float _labelHeightMeters = 1.65f;

            private int _lastHealth = -1;
            private ArenaEnemy.Phase _lastPhase;
            private bool _lastHit;

            public void Draw(Camera camera, RectTransform canvas, double now)
            {
                var health = _enemy.Health;
                var phase = _enemy.CurrentPhase;
                var hit = now - health.LastDamageAt < HitFeedbackSeconds;
                if (_lastHealth != health.Current || _lastPhase != phase || _lastHit != hit)
                {
                    _lastHealth = health.Current;
                    _lastPhase = phase;
                    _lastHit = hit;
                    _label.text = hit
                        ? $"{_role}   {health.Current}/{health.Maximum} HP\n{PhaseLabel(phase)}   •   Trafienie"
                        : $"{_role}   {health.Current}/{health.Maximum} HP\n{PhaseLabel(phase)}";
                    _label.color = hit ? HitColor : Color.white;
                    _body.SetActive(health.IsAlive);
                }

                var viewport = camera.WorldToViewportPoint(_enemy.transform.position + Vector3.up * _labelHeightMeters);
                var size = canvas.rect.size;
                _label.rectTransform.anchoredPosition = new Vector2(viewport.x * size.x, viewport.y * size.y);
            }

            private static string PhaseLabel(ArenaEnemy.Phase phase) => phase switch
            {
                ArenaEnemy.Phase.Patrol => "Patroluje",
                ArenaEnemy.Phase.Approach => "Podchodzi",
                ArenaEnemy.Phase.Windup => "Zapowiada cios",
                ArenaEnemy.Phase.Recovery => "Odpoczywa",
                ArenaEnemy.Phase.Down => "Pokonany",
                _ => "Czeka"
            };
        }

        private const double HitFeedbackSeconds = 0.18d;
        private const double StrikeFeedbackSeconds = 0.10d;
        private static readonly Color HitColor = new(1f, 0.83f, 0.53f);

        [SerializeField] private Camera _camera;
        [SerializeField] private RectTransform _canvas;
        [SerializeField] private PlayerMelee _player;
        [SerializeField] private Text _playerStatus;
        [SerializeField] private Image _healthFill;
        [SerializeField] private EnemyView[] _enemies;
        [SerializeField] private ArenaEnemy _striker;
        [SerializeField] private Transform _playerStrike;
        [SerializeField] private Transform _enemyWindup;
        [SerializeField] private Transform _enemyStrike;
        [SerializeField, Min(0.01f)] private float _minimumHalfWidthMeters = 14.5f;
        [SerializeField, Min(0.01f)] private float _minimumHalfHeightMeters = 6.4f;

        private int _lastHealth = -1;
        private bool _lastProtected;

        private void LateUpdate()
        {
            var now = Time.timeAsDouble;
            _camera.orthographicSize = Mathf.Max(_minimumHalfHeightMeters, _minimumHalfWidthMeters / _camera.aspect);
            DrawPlayerHealth(now);
            foreach (var enemy in _enemies)
                enemy.Draw(_camera, _canvas, now);

            ShowVolume(_playerStrike, now - _player.LastAttackAt < StrikeFeedbackSeconds, _player.LastAttackBounds);
            ShowVolume(_enemyWindup, _striker.CurrentPhase == ArenaEnemy.Phase.Windup, _striker.AttackBounds);
            ShowVolume(_enemyStrike, _striker.Health.IsAlive && now - _striker.LastStrikeAt < StrikeFeedbackSeconds,
                _striker.AttackBounds);
        }

        private void DrawPlayerHealth(double now)
        {
            var health = _player.Health;
            var isProtected = health.IsProtected(now);
            if (_lastHealth == health.Current && _lastProtected == isProtected)
                return;

            _lastHealth = health.Current;
            _lastProtected = isProtected;
            _healthFill.rectTransform.anchorMax = new Vector2((float)health.Current / health.Maximum, 1f);
            _healthFill.color = isProtected ? HitColor : Color.white;
            _playerStatus.text = !health.IsAlive
                ? "0 HP  •  Pokonany  •  Zresetuj próbę"
                : isProtected
                    ? $"Gracz   {health.Current}/{health.Maximum} HP  •  Ochrona po trafieniu"
                    : $"Gracz   {health.Current}/{health.Maximum} HP";
        }

        private static void ShowVolume(Transform marker, bool visible, Bounds bounds)
        {
            if (marker.gameObject.activeSelf != visible)
                marker.gameObject.SetActive(visible);
            if (!visible)
                return;

            marker.position = new Vector3(bounds.center.x, bounds.center.y, -0.62f);
            marker.localScale = new Vector3(bounds.size.x, bounds.size.y, 1f);
        }
    }
}

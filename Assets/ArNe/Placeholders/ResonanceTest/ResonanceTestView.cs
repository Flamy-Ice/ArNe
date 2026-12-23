using System;
using ArNe.Combat;
using ArNe.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ArNe.DebugScenes
{
    [DisallowMultipleComponent]
    public sealed class ResonanceTestView : MonoBehaviour
    {
        [Serializable]
        private sealed class EnemyDisplay
        {
            public ArenaEnemy Enemy;
            public GameObject Body;
            public Text Label;
            public string Name;

            private int _lastHp = -1;
            private ArenaEnemy.Phase _lastPhase;
            private bool _lastVulnerable;
            private bool _lastResistance;
            private bool _lastHit;

            public void Draw(Camera camera, Vector2 canvasSize, double now)
            {
                var hp = Enemy.Health.Current;
                var phase = Enemy.CurrentPhase;
                var vulnerable = Enemy.Health.IsVulnerable(now);
                var resistsBlind = Enemy.IsResistingBlind(now);
                var hit = now - Enemy.Health.LastDamageAt < 0.18d;
                if (_lastHp != hp || _lastPhase != phase || _lastVulnerable != vulnerable || _lastHit != hit
                    || _lastResistance != resistsBlind)
                {
                    _lastHp = hp;
                    _lastPhase = phase;
                    _lastVulnerable = vulnerable;
                    _lastResistance = resistsBlind;
                    _lastHit = hit;
                    Body.SetActive(hp > 0);
                    var state = phase switch
                    {
                        ArenaEnemy.Phase.Windup => "Zapowiada cios",
                        ArenaEnemy.Phase.Recovery => "Odpoczywa",
                        ArenaEnemy.Phase.Blinded => "Oślepiony",
                        ArenaEnemy.Phase.Down => "Pokonany",
                        ArenaEnemy.Phase.Patrol => "Patroluje",
                        ArenaEnemy.Phase.Approach => "Podchodzi",
                        _ => "Czeka"
                    };
                    var effect = vulnerable ? "  •  Wrażliwość" : resistsBlind ? "  •  Odp. na oślep." : "";
                    Label.text = $"{Name}  {hp}/{Enemy.Health.Maximum} HP\n{state}{effect}";
                    Label.color = hit ? new Color(1f, 0.82f, 0.54f) : Color.white;
                }

                var height = Enemy.HurtBounds.size.y + 0.14f;
                var point = camera.WorldToViewportPoint(Enemy.transform.position + Vector3.up * height);
                Label.rectTransform.anchoredPosition = Vector2.Scale(point, canvasSize);
            }
        }

        [SerializeField] private Camera _camera;
        [SerializeField] private RectTransform _canvas;
        [SerializeField] private PlayerMelee _melee;
        [SerializeField] private ResonanceCombat _resonance;
        [SerializeField] private PlayerMotor _motor;
        [SerializeField] private Renderer _silhouette;
        [SerializeField] private TrailRenderer _trail;
        [SerializeField] private Material[] _modeMaterials;
        [SerializeField] private Color[] _modeColors;
        [SerializeField] private Text _modeName;
        [SerializeField] private Text _health;
        [SerializeField] private Text _detail;
        [SerializeField] private Text _status;
        [SerializeField] private Image _healthBar;
        [SerializeField] private Image _chargeBar;
        [SerializeField] private Renderer[] _projectiles;
        [SerializeField] private Transform _meleeMarker;
        [SerializeField] private Renderer[] _meleeEdges;
        [SerializeField] private Transform _impact;
        [SerializeField] private Renderer[] _impactEdges;
        [SerializeField] private Renderer _dashTrace;
        [SerializeField] private Transform _enemyWindup;
        [SerializeField] private ArenaEnemy _striker;
        [SerializeField] private EnemyDisplay[] _enemies;
        [SerializeField] private AudioSource _audio;
        [SerializeField] private AudioClip _hit;
        [SerializeField] private AudioClip _impactHit;

        private ResonanceMode _shownMode = ResonanceMode.Neutral;
        private int _shownHp = -1;
        private int _shownCombo = -1;
        private string _shownStatus;
        private double _heardMelee = double.NegativeInfinity;
        private double _heardImpact = double.NegativeInfinity;

        private void LateUpdate()
        {
            var mode = _resonance.Mode;
            var now = Time.timeAsDouble;
            _camera.orthographicSize = Mathf.Max(7f, 16.7f / _camera.aspect);
            if (mode != _shownMode)
                UpdateMode(mode);
            DrawHud(now);

            var canvasSize = _canvas.rect.size;
            foreach (var enemy in _enemies)
                enemy.Draw(_camera, canvasSize, now);
            DrawProjectiles();
            DrawFeedback(now, mode);
        }

        private void UpdateMode(ResonanceMode mode)
        {
            _shownMode = mode;
            var index = Mathf.Max(0, (int)mode - 1);
            var color = _modeColors[index];
            var material = _modeMaterials[index];
            _silhouette.sharedMaterial = material;
            if (_trail != null)
                _trail.sharedMaterial = material;
            _healthBar.color = color;
            _chargeBar.color = color;
            _modeName.color = color;
            (_modeName.text, _detail.text) = mode switch
            {
                ResonanceMode.Anger => ("II  GNIEW", "Ciężki cios  /  Skok + S, Ctrl lub B: mocny spadek  /  Bomba"),
                ResonanceMode.Sadness => ("III  SMUTEK", "Słaby cios  /  Chodzenie po suficie  /  Nietykalna smuga  /  Oślepienie"),
                ResonanceMode.Frustration => ("IV  FRUSTRACJA", "Szybkie ciosy  /  Odbicie  /  Błyski przez żółtą przegrodę  /  Trzy pociski"),
                _ => ("I  INSPIRACJA", "Seria trafień  /  Przytrzymaj, by skoczyć wyżej  /  Przenikanie  /  Blast")
            };
        }

        private void DrawHud(double now)
        {
            var health = _melee.Health;
            var combo = _resonance.Combo;
            if (_shownHp != health.Current || _shownCombo != combo)
            {
                _shownHp = health.Current;
                _shownCombo = combo;
                _health.text = combo > 0
                    ? $"Życie  {health.Current}/{health.Maximum} HP    ·    Seria ×{combo}"
                    : $"Życie  {health.Current}/{health.Maximum} HP";
                _healthBar.rectTransform.anchorMax = new Vector2((float)health.Current / health.Maximum, 1f);
            }
            var jumpCharge = _motor.JumpCharge;
            var rangedCharge = _resonance.RangedCharge;
            var recentDamage = now - health.LastDamageAt < 0.45d && health.LastDamageAt >= _resonance.LastLandingImpactAt;
            var damageStatus = health.LastDamageAt == _resonance.LastBombSelfDamageAt
                ? "Obrażenia od własnego granatu"
                : "Trafienie przeciwnika";
            var status = !health.IsAlive ? "Pokonana  •  Zresetuj próbę"
                : _motor.IsResonanceInvulnerable ? "Nietykalność dasha"
                : _motor.IsCeilingAttached ? "Sufit  •  ruch i dash wzdłuż sufitu, skok puszcza"
                : _resonance.IsRangedCharging ? "Ładowanie pocisku  •  puść, aby wystrzelić"
                : jumpCharge > 0f ? "Wzmocnione wznoszenie  •  przytrzymaj skok"
                : recentDamage ? damageStatus
                : _motor.IsAngerDropping ? "Mocny spadek"
                : now - _resonance.LastLandingRefusedAt < 0.45d ? "Za mało HP na uderzenie obszarowe"
                : now - _resonance.LastLandingImpactAt < 0.45d ? "Mocny spadek  •  koszt HP  •  Wrażliwość"
                : _motor.IsAngerDropRecovering ? "Mocny spadek  •  odnowienie"
                : health.IsProtected(now) ? "Ochrona po trafieniu"
                : _resonance.IsModeSwitchCoolingDown ? "Zmiana emocji  •  odnowienie"
                : _resonance.Mode == ResonanceMode.Frustration ? BlinkStatus(_motor.BlinkCharges)
                : _motor.IsDashRecovering ? "Dash  •  odnowienie" : "";
            if (status != _shownStatus)
            {
                _shownStatus = status;
                _status.text = status;
            }
            _chargeBar.rectTransform.anchorMax = new Vector2(Mathf.Max(jumpCharge, rangedCharge), 1f);
        }

        private static string BlinkStatus(int charges) => charges switch
        {
            3 => "Błyski  3/3",
            2 => "Błyski  2/3",
            1 => "Błyski  1/3",
            _ => "Błyski  0/3  •  odnowienie"
        };

        private void DrawProjectiles()
        {
            for (var index = 0; index < _projectiles.Length; index++)
            {
                var renderer = _projectiles[index];
                var active = _resonance.TryGetProjectile(index, out var position, out var radius, out var kind);
                SetVisible(renderer.gameObject, active);
                if (!active)
                    continue;
                var material = _modeMaterials[(int)kind];
                if (renderer.sharedMaterial != material)
                    renderer.sharedMaterial = material;
                renderer.transform.position = position;
                renderer.transform.localScale = Vector3.one * (radius * 2f);
            }
        }

        private void DrawFeedback(double now, ResonanceMode mode)
        {
            var melee = now - _melee.LastAttackAt < 0.115d;
            ShowBounds(_meleeMarker, melee, _melee.LastAttackBounds);
            if (melee)
                SetMaterials(_meleeEdges, _modeMaterials[Mathf.Max(0, (int)mode - 1)]);
            ShowBounds(_enemyWindup, _striker.CurrentPhase == ArenaEnemy.Phase.Windup, _striker.AttackBounds);

            var impact = now - _resonance.LastImpactAt < 0.19d;
            SetVisible(_impact.gameObject, impact);
            if (impact)
            {
                var position = _resonance.LastImpactPosition;
                _impact.position = new Vector3(position.x, position.y, -0.75f);
                _impact.localScale = Vector3.one * _resonance.LastImpactRadius;
                SetMaterials(_impactEdges, _modeMaterials[(int)_resonance.LastImpactMode - 1]);
            }

            var trace = mode == ResonanceMode.Sadness && (_motor.IsDashing || _motor.IsResonanceInvulnerable)
                || mode == ResonanceMode.Frustration && now - _motor.LastResonantDashAt < 0.12d;
            SetVisible(_dashTrace.gameObject, trace);
            if (trace)
            {
                var from = _motor.LastDashOrigin;
                var end = _motor.LastDashEnd;
                var delta = end - from;
                var line = _dashTrace.transform;
                line.position = (from + end) * 0.5f + new Vector3(0f, _motor.CapsuleHeight * 0.5f, -0.52f);
                line.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
                line.localScale = new Vector3(Mathf.Max(0.10f, delta.magnitude), mode == ResonanceMode.Sadness ? 0.16f : 0.08f, 0.06f);
                _dashTrace.sharedMaterial = _modeMaterials[(int)mode - 1];
            }

            if (_melee.LastMeleeHitAt > _heardMelee && _hit != null)
                _audio.PlayOneShot(_hit);
            else if (_resonance.LastImpactAt > _heardImpact && _resonance.LastImpactHit && _impactHit != null)
                _audio.PlayOneShot(_impactHit);
            _heardMelee = _melee.LastMeleeHitAt;
            _heardImpact = _resonance.LastImpactAt;
        }

        private static void ShowBounds(Transform marker, bool visible, Bounds bounds)
        {
            SetVisible(marker.gameObject, visible);
            if (!visible)
                return;
            marker.position = new Vector3(bounds.center.x, bounds.center.y, -0.70f);
            marker.localScale = new Vector3(bounds.size.x, bounds.size.y, 1f);
        }

        private static void SetVisible(GameObject target, bool visible)
        {
            if (target.activeSelf != visible)
                target.SetActive(visible);
        }

        private static void SetMaterials(Renderer[] renderers, Material material)
        {
            foreach (var renderer in renderers)
            {
                if (renderer.sharedMaterial != material)
                    renderer.sharedMaterial = material;
            }
        }
    }
}

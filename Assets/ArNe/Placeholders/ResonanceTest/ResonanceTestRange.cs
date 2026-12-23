using ArNe.Combat;
using ArNe.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ArNe.DebugScenes
{
    [DisallowMultipleComponent, DefaultExecutionOrder(-20)]
    public sealed class ResonanceTestRange : MonoBehaviour
    {
        private const float EmotionStickPress = 0.65f;
        private const float EmotionStickRelease = 0.30f;

        [SerializeField] private PlayerMelee _melee;
        [SerializeField] private ResonanceCombat _resonance;
        [SerializeField] private PlayerMotor _motor;
        [SerializeField] private PlayerInputAdapter _movement;
        [SerializeField] private Transform _spawn;
        [SerializeField] private ArenaEnemy[] _enemies;
        [SerializeField] private ResonanceObstacle[] _obstacles;
        [SerializeField] private InputActionAsset _actions;

        private InputActionAsset _instance;
        private InputActionMap _map;
        private bool _acceptInput;
        private bool _movementLocked;
        private bool _healRequested;
        private bool _resetRequested;
        private bool _emotionStickArmed = true;
        private bool _meleeRequested;
        private double _rangedPressAt = double.NegativeInfinity;
        private double _rangedReleaseAt = double.NegativeInfinity;
        private ResonanceMode _requestedMode;

        private void Awake()
        {
            if (_melee == null || _resonance == null || _motor == null || _movement == null || _spawn == null
                || _actions == null)
            {
                Debug.LogError("ResonanceTestRange requires the player, spawn and resonance test inputs.", this);
                enabled = false;
                return;
            }

            _instance = Instantiate(_actions);
            _map = _instance.FindActionMap("ResonanceTest");
            if (_map == null)
            {
                Debug.LogError("Missing the ResonanceTest input map.", this);
                enabled = false;
            }
        }

        private void Start() => _resonance.SelectMode(ResonanceMode.Inspiration);

        private void OnEnable()
        {
            if (_map == null)
                return;
            _map.actionTriggered += OnAction;
            InputSystem.onDeviceChange += OnDeviceChange;
            UpdateInputMap();
        }

        private void OnDisable()
        {
            if (_map == null)
                return;
            _map.actionTriggered -= OnAction;
            InputSystem.onDeviceChange -= OnDeviceChange;
            _map.Disable();
            _acceptInput = false;
            ClearRequests();
            SetMovementLocked(false);
        }

        private void OnDestroy()
        {
            if (_instance != null)
                Destroy(_instance);
        }

        private void Update() => UpdateInputMap();

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                ClearRequests();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
                ClearRequests();
        }

        private void FixedUpdate()
        {
            if (_resetRequested)
            {
                ClearRequests();
                foreach (var obstacle in _obstacles)
                    obstacle.ResetObstacle();
                foreach (var enemy in _enemies)
                    enemy.ResetEncounter();
                if (_motor.TryTeleport(_spawn.position))
                {
                    _melee.Health.RestoreFull();
                    _melee.ResetAttack();
                    _resonance.ResetResonance(_resonance.Mode);
                }
                else
                {
                    Debug.LogError("ResonanceTest could not reset the player at the spawn.", this);
                }
            }

            if (_requestedMode != ResonanceMode.Neutral)
            {
                _resonance.SelectMode(_requestedMode);
                _requestedMode = ResonanceMode.Neutral;
            }
            if (_meleeRequested)
                _melee.RequestAttack();
            if (!double.IsNegativeInfinity(_rangedPressAt))
                _resonance.RequestRangedPress(_rangedPressAt);
            if (!double.IsNegativeInfinity(_rangedReleaseAt))
                _resonance.RequestRangedRelease(_rangedReleaseAt);
            ClearAttackRequests();
            if (_healRequested)
            {
                _healRequested = false;
                _melee.Health.TryHeal(40);
            }
            SetMovementLocked(!_melee.Health.IsAlive);
        }

        private void UpdateInputMap()
        {
            var acceptInput = Time.timeScale > 0f;
            if (_acceptInput == acceptInput)
                return;
            _acceptInput = acceptInput;
            if (acceptInput)
                _map.Enable();
            else
            {
                _map.Disable();
                ClearRequests();
            }
        }

        private void SetMovementLocked(bool locked)
        {
            if (locked == _movementLocked)
                return;
            _movementLocked = locked;
            _movement.SetGameplayEnabled(!locked);
        }

        private void ClearRequests()
        {
            _resetRequested = false;
            _healRequested = false;
            _requestedMode = ResonanceMode.Neutral;
            ClearAttackRequests();
            if (_melee != null)
                _melee.CancelRequest();
            if (_resonance != null)
                _resonance.CancelRangedInput();
        }

        private void ClearAttackRequests()
        {
            _meleeRequested = false;
            _rangedPressAt = double.NegativeInfinity;
            _rangedReleaseAt = double.NegativeInfinity;
        }

        private void RequestMode(ResonanceMode mode)
        {
            if (mode == _resonance.Mode || _requestedMode != ResonanceMode.Neutral || !_resonance.CanSwitchMode)
                return;

            ClearAttackRequests();
            _requestedMode = mode;
        }

        private void SelectWithStick(Vector2 direction)
        {
            if (direction.sqrMagnitude <= EmotionStickRelease * EmotionStickRelease)
            {
                _emotionStickArmed = true;
                return;
            }
            if (!_emotionStickArmed || direction.sqrMagnitude < EmotionStickPress * EmotionStickPress)
                return;

            _emotionStickArmed = false;
            if (Mathf.Abs(direction.x) > Mathf.Abs(direction.y))
                RequestMode(direction.x > 0f ? ResonanceMode.Anger : ResonanceMode.Frustration);
            else
                RequestMode(direction.y > 0f ? ResonanceMode.Inspiration : ResonanceMode.Sadness);
        }

        private void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if ((device is Keyboard || device is Mouse || device is Gamepad)
                && change is InputDeviceChange.Disconnected or InputDeviceChange.Removed or InputDeviceChange.Disabled)
                ClearRequests();
        }

        private void OnAction(InputAction.CallbackContext context)
        {
            if (!_acceptInput || Time.timeScale <= 0f)
                return;
            var action = context.action.name;
            if (action == "EmotionSelect" && (context.performed || context.canceled))
            {
                SelectWithStick(context.ReadValue<Vector2>());
                return;
            }
            if (context.canceled && action == "Ranged")
            {
                _rangedReleaseAt = Time.timeAsDouble;
                return;
            }
            if (!context.performed)
                return;

            switch (action)
            {
                case "Melee":
                    _meleeRequested = true;
                    break;
                case "Ranged":
                    _rangedPressAt = Time.timeAsDouble;
                    break;
                case "Inspiration":
                    RequestMode(ResonanceMode.Inspiration);
                    break;
                case "Anger":
                    RequestMode(ResonanceMode.Anger);
                    break;
                case "Sadness":
                    RequestMode(ResonanceMode.Sadness);
                    break;
                case "Frustration":
                    RequestMode(ResonanceMode.Frustration);
                    break;
                case "Next":
                    var previous = _resonance.Mode;
                    RequestMode(previous == ResonanceMode.Frustration ? ResonanceMode.Inspiration : previous + 1);
                    break;
                case "Heal":
                    _healRequested = true;
                    break;
                case "Reset":
                    _resetRequested = true;
                    break;
            }
        }
    }
}

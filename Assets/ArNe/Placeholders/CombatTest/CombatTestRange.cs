using ArNe.Combat;
using ArNe.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ArNe.DebugScenes
{
    [DisallowMultipleComponent, DefaultExecutionOrder(-20)]
    public sealed class CombatTestRange : MonoBehaviour
    {
        [SerializeField] private PlayerMelee _player;
        [SerializeField] private PlayerMotor _motor;
        [SerializeField] private PlayerInputAdapter _movementInput;
        [SerializeField] private Transform _spawn;
        [SerializeField] private ArenaEnemy[] _enemies;
        [SerializeField] private InputActionAsset _actions;

        private InputActionAsset _instance;
        private InputActionMap _map;
        private InputAction _attack;
        private InputAction _heal;
        private InputAction _reset;
        private bool _healRequested;
        private bool _resetRequested;
        private bool _movementLocked;
        private bool _acceptInput;

        private void Awake()
        {
            if (_actions != null)
            {
                _instance = Instantiate(_actions);
                _map = _instance.FindActionMap("CombatTest");
                _attack = _map?.FindAction("Attack");
                _heal = _map?.FindAction("Heal");
                _reset = _map?.FindAction("Reset");
            }
            if (_player == null || _motor == null || _movementInput == null || _spawn == null
                || _enemies == null || _attack == null || _heal == null || _reset == null)
            {
                Debug.LogError("CombatTestRange requires a player, spawn, encounter and CombatTest action map.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            _attack.performed += OnAttack;
            _heal.performed += OnHeal;
            _reset.performed += OnReset;
            UpdateInputMap();
        }

        private void OnDisable()
        {
            if (_attack == null || _heal == null || _reset == null)
                return;

            _attack.performed -= OnAttack;
            _heal.performed -= OnHeal;
            _reset.performed -= OnReset;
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
                if (_motor.TryTeleport(_spawn.position))
                {
                    _player.Health.RestoreFull();
                    _player.ResetAttack();
                    foreach (var enemy in _enemies)
                        enemy.ResetEncounter();
                }
                else
                {
                    Debug.LogError("CombatTest reset failed because the spawn is blocked.", this);
                }
            }

            if (_healRequested)
            {
                _healRequested = false;
                _player.Health.TryHeal(40);
            }

            SetMovementLocked(!_player.Health.IsAlive);
        }

        private void UpdateInputMap()
        {
            var acceptInput = Time.timeScale > 0f;
            if (acceptInput == _acceptInput)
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
            _movementInput.SetGameplayEnabled(!locked);
        }

        private void ClearRequests()
        {
            _healRequested = false;
            _resetRequested = false;
            if (_player != null)
                _player.CancelRequest();
        }

        private void OnAttack(InputAction.CallbackContext context)
        {
            if (Time.timeScale > 0f && _player.Health.IsAlive)
                _player.RequestAttack();
        }

        private void OnHeal(InputAction.CallbackContext context)
        {
            if (Time.timeScale > 0f)
                _healRequested = true;
        }

        private void OnReset(InputAction.CallbackContext context)
        {
            if (Time.timeScale > 0f)
                _resetRequested = true;
        }
    }
}

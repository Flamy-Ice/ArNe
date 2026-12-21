using UnityEngine;
using UnityEngine.InputSystem;

namespace ArNe.Player
{
    [DisallowMultipleComponent]
    [AddComponentMenu("ArNe/Player/Player Input Adapter")]
    public sealed class PlayerInputAdapter : MonoBehaviour
    {
        internal enum Intent { Move, Sprint, Jump, Dash, Crouch, Climb }

        internal readonly struct Command
        {
            public readonly Intent Action;
            public readonly float Value;
            public readonly double Time;
            public readonly Vector2 Direction;

            public Command(Intent action, float value, double time, Vector2 direction)
            {
                Action = action;
                Value = value;
                Time = time;
                Direction = direction;
            }
        }

        [SerializeField] private InputActionAsset _actions;

        private readonly Command[] _pending = new Command[64];
        private InputActionAsset _instance;
        private InputActionMap _gameplay;
        private InputAction _move;
        private InputAction _sprint;
        private InputAction _jump;
        private InputAction _dash;
        private InputAction _crouch;
        private InputAction _climb;
        private InputAction _dashAim;
        private InputAction _legacyAimUp;
        private int _head;
        private int _count;
        private bool _paused;
        private bool _gameplayRequested = true;
        private bool _overflowReported;

        internal int Revision { get; private set; }

        private void Awake()
        {
            if (_actions != null)
            {
                _instance = Instantiate(_actions);
                _gameplay = _instance.FindActionMap("Gameplay");
                _move = _gameplay?.FindAction("Move");
                _sprint = _gameplay?.FindAction("Sprint");
                _jump = _gameplay?.FindAction("Jump");
                _dash = _gameplay?.FindAction("Dash");
                _crouch = _gameplay?.FindAction("Crouch");
                _climb = _gameplay?.FindAction("Climb");
                _dashAim = _gameplay?.FindAction("DashAim");
                _legacyAimUp = _dashAim == null ? _gameplay?.FindAction("AimUp") : null;
            }
            if (_move == null || _sprint == null || _jump == null || _dash == null || _crouch == null)
            {
                Debug.LogError("PlayerInputAdapter requires the Gameplay map with Move, Sprint, Jump, Dash and Crouch.", this);
                _gameplay = null;
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (_gameplay == null)
                return;

            _gameplay.actionTriggered += OnAction;
            InputSystem.onDeviceChange += OnDeviceChange;
            _paused = Time.timeScale <= 0f;
            UpdateMap();
        }

        private void OnDisable()
        {
            if (_gameplay == null)
                return;

            _gameplay.actionTriggered -= OnAction;
            InputSystem.onDeviceChange -= OnDeviceChange;
            _gameplay.Disable();
            ClearCommands();
        }

        private void OnDestroy()
        {
            if (_instance != null)
                Destroy(_instance);
        }

        private void Update()
        {
            var paused = Time.timeScale <= 0f;
            if (_paused == paused)
                return;

            _paused = paused;
            UpdateMap();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                ClearCommands();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
                ClearCommands();
        }

        public void SetGameplayEnabled(bool enabled)
        {
            _gameplayRequested = enabled;
            UpdateMap();
        }

        internal void ClearCommands()
        {
            _head = 0;
            _count = 0;
            Revision++;
        }

        internal void Discard(Intent action)
        {
            var kept = 0;
            for (var index = 0; index < _count; index++)
            {
                var command = _pending[(_head + index) % _pending.Length];
                if (command.Action != action)
                    _pending[(_head + kept++) % _pending.Length] = command;
            }
            _count = kept;
        }

        internal bool TryRead(out Command command)
        {
            if (_count == 0)
            {
                command = default;
                return false;
            }

            command = _pending[_head];
            _head = (_head + 1) % _pending.Length;
            _count--;
            return true;
        }

        private void UpdateMap()
        {
            if (_gameplay == null)
                return;
            if (isActiveAndEnabled && _gameplayRequested && !_paused)
            {
                _gameplay.Enable();
                return;
            }
            _gameplay.Disable();
            ClearCommands();
        }

        private void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if ((device is Keyboard || device is Gamepad)
                && change is InputDeviceChange.Disconnected or InputDeviceChange.Removed or InputDeviceChange.Disabled)
            {
                ClearCommands();
            }
        }

        private void OnAction(InputAction.CallbackContext context)
        {
            if ((!context.performed && !context.canceled) || Time.timeScale <= 0f)
                return;

            var action = context.action;
            if (action == _move)
            {
                Enqueue(Intent.Move, context.ReadValue<float>());
                return;
            }
            if (action == _climb)
            {
                Enqueue(Intent.Climb, context.ReadValue<float>());
                return;
            }

            var value = context.performed ? 1f : 0f;
            if (action == _sprint)
                Enqueue(Intent.Sprint, value);
            else if (action == _jump)
                Enqueue(Intent.Jump, value);
            else if (action == _dash && context.performed)
                Enqueue(Intent.Dash, value, ReadDashDirection());
            else if (action == _crouch)
                Enqueue(Intent.Crouch, value);
        }

        private Vector2 ReadDashDirection()
        {
            if (_dashAim != null)
                return _dashAim.ReadValue<Vector2>();
            if (_legacyAimUp?.IsPressed() == true)
                return Vector2.up;
            return new Vector2(_move.ReadValue<float>(), 0f);
        }

        private void Enqueue(Intent intent, float value, Vector2 direction = default)
        {
            if (_count == _pending.Length)
            {
                ClearCommands();
                if (!_overflowReported)
                {
                    Debug.LogWarning("Movement input buffer overflowed and was cleared.", this);
                    _overflowReported = true;
                }
            }
            _pending[(_head + _count++) % _pending.Length] = new Command(intent, value, Time.timeAsDouble, direction);
        }
    }
}

using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using NaughtyAttributes;
using UnityEngine;
using UnityEngine.InputSystem;
using static KoiAI.Player.PlayerSFXAudioFeature;

namespace KoiAI.Player
{
    using KoiAI.AnimatorSystem;
    using KoiAI.Audio;
    using KoiAI.CustomPhysics;
    using KoiAI.Input;
    using UnityEngine.AI;

    [Serializable]
    public class PlayerMovementExtensionData : PlayerFeatureExtensionData
    {
        #region 보정값 및 추가 이동 데이터
        [SerializeField]
        private AudioData _stepAuidoData;
        [SerializeField]
        private AudioData _stopStepAudioData;
        [SerializeField]
        private AudioData _jumpAudioData;
        [SerializeField]
        private float _moveSpeedMod = 10f;
        [SerializeField]
        private float _jumpForceMod = 10f;
        [SerializeField, Min(0f)]
        private float _jumpLaunchDelay = 0f;
        [SerializeField]
        private bool _lockDirectionAndRotationInAir = false;
        [SerializeField]
        private int _jumpMaxCountMod = 1;
        [SerializeField]
        private float _stepAudioThresold;

        #endregion

        #region 물리 데이터
        [Space(10)]
        [SerializeField]
        private GravityData _gravityData;
        [SerializeField]
        private RigidbodyData _rigidData;
        [SerializeField]
        private CapsuleColliderData _colliderData;
        #endregion

        public GravityData GravityData => _gravityData;
        public RigidbodyData RigidData => _rigidData;
        public CapsuleColliderData ColliderData => _colliderData;
        public AudioData StepAuidoData => _stepAuidoData;
        public AudioData StopStepAudioData => _stopStepAudioData;
        public AudioData JumpAudioData => _jumpAudioData;
        public float MoveSpeedMod => _moveSpeedMod;
        public float JumpForceMod => _jumpForceMod;
        public float JumpLaunchDelay => _jumpLaunchDelay;
        public bool LockDirectionAndRotationInAir => _lockDirectionAndRotationInAir;
        public int JumpMaxCountMod => _jumpMaxCountMod;
        public float StepAudioThresold => _stepAudioThresold;

    }
    
    [Serializable]
    public class PlayerMovementValueData : PlayerFeatureValueData
    {
        #region 이동 데이터
        
        [SerializeField]
        private float _moveSpeed = 10f;
        [SerializeField]
        private float _jumpForce = 10f;
        [SerializeField]
        private int _jumpMaxCount = 1;

        #endregion

        public float MoveSpeed => _moveSpeed;
        public float JumpForce => _jumpForce;
        public int JumpMaxCount => _jumpMaxCount;
    }

    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider), typeof(GravityControl))]
    public class PlayerMovement : PlayerFeature
    {
        [ReadOnly]
        [SerializeField]
        private PlayerMovementValueData _valueData;
        [ReadOnly]
        [SerializeField]
        private PlayerMovementExtensionData _extensionValueData;
        [SerializeField]
        private NavMeshObstacle _playerNavMeshObstacle;
        [SerializeField]
        private Transform _feetPointOverride;
        [SerializeField]
        private AudioSFXTarget _mainSFXTarget;
        [SerializeField]
        private AudioSFXTarget _moveSFXTarget;

        private GravityControl _gravityControl;
        private Rigidbody _rigidBody;
        private CapsuleCollider _capsuleCollider;
        private int _jumpCurCount = 0;
        private Vector3 _moveDir;
        private bool _isMoveStop;
        private UnityEngine.Camera _camera;
        private Vector3 _translation = Vector3.zero;
        private AnimatorData _animatorData;
        private AnimatorParamData _animParamData;
        private CancellationTokenSource _jumpLaunchCts;
        private bool _isJumpPending;
        private bool _isJumping;
        private int _runningJumpLayer = -1;
        private int _runningJumpState;
        private bool _stopImmediatelyOnRelease;
        public override PlayerFeatureProperty FeatureProperty => PlayerFeatureProperty.Movement;
        public float MoveSpeed => _valueData.MoveSpeed + _extensionValueData.MoveSpeedMod;
        public bool IsAirborne => _isJumping || (_gravityControl != null && !_gravityControl.IsGrounded);
        public bool ShouldLockInAir => IsAirborne && _extensionValueData != null && _extensionValueData.LockDirectionAndRotationInAir;

        internal Vector3 EstimateGroundedCoastDisplacement(float maxDistance)
        {
            if (!isActiveAndEnabled || _moveDir.sqrMagnitude > 0f || IsAirborne ||
                _stopImmediatelyOnRelease || !_rigidBody || _rigidBody.linearDamping <= 0f)
            {
                return Vector3.zero;
            }

            Vector3 velocity = _rigidBody.linearVelocity;
            velocity.y = 0f;
            return Vector3.ClampMagnitude(velocity / _rigidBody.linearDamping, maxDistance);
        }

        public void SetImmediateStopOnRelease(bool isEnabled)
        {
            _stopImmediatelyOnRelease = isEnabled;
        }

        public void ConfigureRunningJump(string layerName, string stateName)
        {
            Animator animator = Owner != null ? Owner.PlayerAnimator : null;
            int layer = animator != null ? animator.GetLayerIndex(layerName) : -1;
            int state = UnityEngine.Animator.StringToHash($"{layerName}.{stateName}");
            if (layer < 0 || !animator.HasState(layer, state))
            {
                Debug.LogError($"Running jump animation state '{layerName}.{stateName}' is missing.", this);
                _runningJumpLayer = -1;
                return;
            }

            _runningJumpLayer = layer;
            _runningJumpState = state;
        }

        public override void InitAutoInEnditor()
        {
            _mainSFXTarget = Owner.GetAudioSFXTarget(PlayerSFXAuidoProperty.Main);
            _moveSFXTarget = Owner.GetAudioSFXTarget(PlayerSFXAuidoProperty.Move);
        }

        public override void Init(PlayerFeatureValueData playerFeatureValueData = null, 
            PlayerFeatureExtensionData playerFeatureExtensionData = null)
        {
            if (playerFeatureValueData is not PlayerMovementValueData valueData ||
                playerFeatureExtensionData is not PlayerMovementExtensionData extensionValueData)
            {
                return;
            }
            //이동 데이터 초기화
            _valueData = valueData;
            _extensionValueData = extensionValueData;

            //물리 데이터 초기화
            InitPhysicsData(_extensionValueData.GravityData, _extensionValueData.ColliderData, _extensionValueData.RigidData);
            
            _camera = UnityEngine.Camera.main;
            InputService.PlayerIA.Player.Move.started += OnMove;
            InputService.PlayerIA.Player.Move.performed += OnMove;
            InputService.PlayerIA.Player.Move.canceled += OnMove;
            InputService.PlayerIA.Player.Jump.performed += OnJump;

            if(Owner.PlayerAnimatorData.IsValid())
            {
                //애니메이터 데이터 초기화
                _animatorData = Owner.PlayerAnimatorData;
                //애니메이터 파라미터 데이터 초기화
                _animParamData = Owner.PlayerAnimatorData.AnimParamData;
            }
            else
            {
                Debug.Log("Check: PlayerAnimatorData is not valid.");
            }
        }
        private void OnDisable()
        {
            CancelJumpLaunch();
            _isJumping = false;
            _moveDir = Vector3.zero;
            _isMoveStop = false;
            _translation = Vector3.zero;
            if (_rigidBody != null && !_rigidBody.isKinematic)
            {
                _rigidBody.linearVelocity = new Vector3(0f, _rigidBody.linearVelocity.y, 0f);
            }
            if (Owner != null && Owner.PlayerAnimator != null && Owner.PlayerAnimatorData.IsValid())
            {
                if (_animParamData.MoveParmID != -1)
                {
                    Owner.PlayerAnimator.SetBool(_animParamData.MoveParmID, false);
                }
                if (_animParamData.JumpParmID != -1)
                {
                    Owner.PlayerAnimator.ResetTrigger(_animParamData.JumpParmID);
                }
            }
            if (_moveSFXTarget != null && AudioManager.Instance != null)
            {
                AudioManager.Instance.FadeStopSFX(_moveSFXTarget, 0.1f);
            }
        }

        private void OnDestroy()
        {
            CancelJumpLaunch();
            if (InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Player.Move.started -= OnMove;
            InputService.PlayerIA.Player.Move.performed -= OnMove;
            InputService.PlayerIA.Player.Move.canceled -= OnMove;
            InputService.PlayerIA.Player.Jump.performed -= OnJump;
        }

        public override void UpdateFeature()
        {
            if(!IsValid())
            {
                return;
            }

            if (!_isJumpPending && _gravityControl.IsGrounded)
            {
                _isJumping = false;
                _jumpCurCount = 0;
            }

            if (!ShouldLockInAir && _moveDir.sqrMagnitude > 0)
            {
                if (_moveSFXTarget && !_moveSFXTarget.IsPlayingSFX())
                {
                    AudioManager.Instance.PlaySFX(_moveSFXTarget, _extensionValueData.StepAuidoData, transform.position);
                }
                Vector3 cameraRight = _camera.transform.right;
                cameraRight.y = 0;
                cameraRight.Normalize();
                Vector3 cameraForward = _camera.transform.forward;
                cameraForward.y = 0;
                cameraForward.Normalize();
                
                Vector3 xDir = cameraRight * _moveDir.x;
                Vector3 zDir = cameraForward * _moveDir.z;
                Vector3 dir = (xDir + zDir).normalized;
                dir.y = 0f;
                _translation = (_valueData.MoveSpeed + _extensionValueData.MoveSpeedMod) * dir;
                if (_mainSFXTarget)
                {
                    AudioManager.Instance.UpdateSFXAudioPos(_mainSFXTarget, transform.position);
                }
                if (_moveSFXTarget)
                {
                    AudioManager.Instance.UpdateSFXAudioPos(_moveSFXTarget, transform.position);
                }

            }

            #region 이동 키를 연속 누름으로 인한 애니메이션 및 소리 끊김 방지
            if (!ShouldLockInAir && _isMoveStop)
            {
                _translation = Vector3.zero;
                if (_stopImmediatelyOnRelease && !_rigidBody.isKinematic)
                {
                    _rigidBody.linearVelocity = new Vector3(0f, _rigidBody.linearVelocity.y, 0f);
                }
                Vector3 horizontalVelocity = _rigidBody.linearVelocity;
                horizontalVelocity.y = 0f;
                float sqrHorizontalSpeed = horizontalVelocity.sqrMagnitude;
                float stopAnimThreshold = Mathf.Max(0.5f, _animatorData.StepAnimatorTresold);

                if (sqrHorizontalSpeed <= stopAnimThreshold)
                {
                    if (Owner.PlayerAnimatorData.IsValid() && _animParamData.MoveParmID != -1)
                    {
                        Owner.PlayerAnimator.SetBool(_animParamData.MoveParmID, false);
                    }
                    if (_playerNavMeshObstacle)
                    {
                        _playerNavMeshObstacle.enabled = true;
                    }
                    _isMoveStop = false;
                }
                if (sqrHorizontalSpeed <= _extensionValueData.StepAudioThresold)
                {
                    if (_moveSFXTarget)
                    {
                        AudioManager.Instance.FadeStopSFX(_moveSFXTarget, 0.2f);
                    }
                    if (_mainSFXTarget)
                    {
                        AudioManager.Instance.PlaySFX(_mainSFXTarget, _extensionValueData.StopStepAudioData, transform.position);
                    }
                }
            }
            #endregion
        }
    
        private void FixedUpdate()
        {
            if (!isActiveAndEnabled || (Owner != null && Owner.IsCutScenePlaying) || !IsValid())
            {
                return;
            }
            if ((ShouldLockInAir && _translation.sqrMagnitude > 0f) || _moveDir.sqrMagnitude > 0)
            {
                _rigidBody.linearVelocity = _translation;
            }
        }
    
        private void InitPhysicsData(GravityData? gravityData, CapsuleColliderData? colliderData, RigidbodyData? rigidData)
        {
            _gravityControl = GetComponent<GravityControl>();
            _rigidBody = GetComponent<Rigidbody>();
            _capsuleCollider = GetComponent<CapsuleCollider>();

            if (!gravityData.HasValue || !colliderData.HasValue || !rigidData.HasValue)
            {
                return;
            }
            var gravityValueData = gravityData.Value;
            var colliderValueData = colliderData.Value;
            var rigidValueData = rigidData.Value;

            Transform feetPoint = ResolveFeetPoint();
            gravityValueData.SetFeetPoint(feetPoint);
            _gravityControl.Init(gravityValueData);
            _capsuleCollider.center = colliderValueData.Center;
            _capsuleCollider.radius = colliderValueData.Radius;
            _capsuleCollider.height = colliderValueData.Height;
            _capsuleCollider.direction = colliderValueData.Direction;
            _rigidBody.mass = rigidValueData.Mass;
            _rigidBody.linearDamping = rigidValueData.LinearDamping;
            _rigidBody.angularDamping = rigidValueData.AngularDamping;
            _rigidBody.interpolation = RigidbodyInterpolation.Interpolate;
        }

        public void OnMove(InputAction.CallbackContext context)
        {
            if (!isActiveAndEnabled)
            {
                return;
            }
            Vector2 normalizedDir = context.ReadValue<Vector2>();
            _moveDir = new Vector3(normalizedDir.x, 0f, normalizedDir.y);
            _moveDir.Normalize();

            if (context.canceled)
            {
                _isMoveStop = true;
                if (!ShouldLockInAir)
                {
                    _translation = Vector3.zero;
                }
                if (_playerNavMeshObstacle)
                {
                    _playerNavMeshObstacle.enabled = true;
                }
            }
            else
            {
                _isMoveStop = false;
                if (Owner.PlayerAnimatorData.IsValid() && _animParamData.MoveParmID != -1)
                {
                    Owner.PlayerAnimator.SetBool(_animParamData.MoveParmID, true);
                }
                if (_playerNavMeshObstacle)
                {
                    _playerNavMeshObstacle.enabled = false;
                }
            }
        }

        public void OnJump(InputAction.CallbackContext context)
        {
            if (!isActiveAndEnabled || _isJumpPending)
            {
                return;
            }
            if (context.performed)
            {
                if (_jumpCurCount < (_valueData.JumpMaxCount + _extensionValueData.JumpMaxCountMod))
                {
                    ++_jumpCurCount;
                    _isJumping = true;

                    bool hasJumpAnimation = Owner != null
                        && Owner.PlayerAnimator != null
                        && Owner.PlayerAnimatorData.IsValid()
                        && _animParamData.JumpParmID != -1;
                    bool useRunningJump = hasJumpAnimation && _runningJumpLayer >= 0 && _moveDir.sqrMagnitude > 0f;
                    if (hasJumpAnimation)
                    {
                        Owner.PlayerAnimator.ResetTrigger(_animParamData.JumpParmID);
                        if (useRunningJump)
                        {
                            Owner.PlayerAnimator.CrossFadeInFixedTime(
                                _runningJumpState, 0.1f, _runningJumpLayer, _extensionValueData.JumpLaunchDelay);
                        }
                        else
                        {
                            Owner.PlayerAnimator.SetTrigger(_animParamData.JumpParmID);
                        }
                    }

                    float launchDelay = hasJumpAnimation && !useRunningJump ? _extensionValueData.JumpLaunchDelay : 0f;
                    if (launchDelay > 0f)
                    {
                        LaunchJumpAfterDelayAsync(launchDelay).Forget();
                    }
                    else
                    {
                        ExecuteJumpLaunch();
                    }
                }
            }
        }

        private async UniTaskVoid LaunchJumpAfterDelayAsync(float delay)
        {
            CancelJumpLaunch();
            _isJumpPending = true;
            _jumpLaunchCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            try
            {
                await UniTask.Delay(TimeSpan.FromSeconds(delay), cancellationToken: _jumpLaunchCts.Token);
                if (!isActiveAndEnabled)
                {
                    return;
                }

                ExecuteJumpLaunch();
            }
            catch (OperationCanceledException) { }
            finally
            {
                _isJumpPending = false;
            }
        }

        private void ExecuteJumpLaunch()
        {
            _gravityControl.AddForceUp(_valueData.JumpForce + _extensionValueData.JumpForceMod);
            if (_mainSFXTarget)
            {
                AudioManager.Instance.PlaySFX(_mainSFXTarget, _extensionValueData.JumpAudioData, transform.position);
            }
        }

        private void CancelJumpLaunch()
        {
            _isJumpPending = false;
            if (_jumpLaunchCts != null)
            {
                _jumpLaunchCts.Cancel();
                _jumpLaunchCts.Dispose();
                _jumpLaunchCts = null;
            }
        }

        public void OnClick(InputAction.CallbackContext context)
        {
            if(context.canceled)
            {
                Debug.Log("Mouse Click");
            }
        }

        private Transform ResolveFeetPoint()
        {
            if (_feetPointOverride != null)
            {
                return _feetPointOverride;
            }

            if (Owner != null && Owner.CurrentPlayerSkin != null)
            {
                return Owner.CurrentPlayerSkin.FeetPoint;
            }

            return transform;
        }

        private bool IsValid() => _valueData != null && _extensionValueData != null && _rigidBody != null && _capsuleCollider != null;
    }
}

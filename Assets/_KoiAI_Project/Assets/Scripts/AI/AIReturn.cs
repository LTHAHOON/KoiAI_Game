using Cysharp.Threading.Tasks;
using KoiAI.AnimatorSystem;
using UnityEngine;

namespace KoiAI.AI
{
    public class AIReturn : AIFeature
    {
        private AIMovementValueData _valueData;
        private AnimatorParamData _animParamData;
        private AIMovementExtensionData _extensionData;
        public override void InitFeature(AIFeatureValueData enemyFeatureValueData = null, AIFeatureExtensionData enemyFeatureExtensionData = null)
        {
            if (enemyFeatureValueData is not AIMovementValueData valueData
                || enemyFeatureExtensionData is not AIMovementExtensionData extensionData)
            {
                return;
            }
            _valueData = valueData;
            _extensionData = extensionData;
            if (Brain.AIAnimatorData.IsValid())
            {
                //애니메이터 파라미터 데이터 초기화
                _animParamData = Brain.AIAnimatorData.AnimParamData;
            }
            else
            {
                Debug.Log("Check: EnemyAnimatorData is not valid.");
            }
        }

        public override void EnterFeature()
        {
            Brain.AgentController.StopMovement_Force();
            if (Brain.IsCompanion)
            {
                Brain.AgentController.SetAutoBraking(false);
            }
            if (_animParamData && Brain.AIAnimator)
            {
                _animParamData.SetIdleParameter(Brain.AIAnimator, false);
                _animParamData.SetRunParameter(Brain.AIAnimator, false);
            }
            SetMovementAnimation(Vector3.zero, 0f);
        }

        public override void UpdateFeature()
        {
            if (Brain.IsCompanion && Brain.FollowTarget)
            {
                float sqrDist = (Brain.transform.position - Brain.FollowTarget.position).sqrMagnitude;
                float teleportDist = Brain.FollowTeleportDistance;
                if (sqrDist > teleportDist * teleportDist &&
                    Brain.TryGetComponent(out UnityEngine.AI.NavMeshAgent agent) &&
                    agent.isActiveAndEnabled &&
                    agent.isOnNavMesh)
                {
                    UnityEngine.AI.NavMeshQueryFilter filter = new()
                    {
                        agentTypeID = agent.agentTypeID,
                        areaMask = UnityEngine.AI.NavMesh.AllAreas
                    };
                    if (UnityEngine.AI.NavMesh.SamplePosition(Brain.FollowTarget.position, out UnityEngine.AI.NavMeshHit hit, 5f, filter))
                    {
                        Vector3 warpPosition = hit.position;
                        warpPosition.y += agent.baseOffset;
                        agent.Warp(warpPosition);
                        return;
                    }
                }
            }

            float maxMoveSpeed = _valueData.MoveSpeed + _extensionData.MoveSpeedMod;
            if (Brain.IsCompanion)
            {
                maxMoveSpeed = Brain.GetCompanionFollowSpeed(maxMoveSpeed);
            }

            Brain.AgentController.MoveToDest(Brain.OriginPosition, maxMoveSpeed, Brain.IsCompanion);

            Vector3 horizontalVelocity = Brain.AgentController.CurrentMoveVelocity;
            horizontalVelocity.y = 0f;
            SetMovementAnimation(horizontalVelocity, maxMoveSpeed);
        }

        public override void ExitFeature()
        {
            Brain.AgentController.SetAutoBraking(true);
            Brain.AgentController.StopMovement_Force();
            if (_animParamData && Brain.AIAnimator)
            {
                _animParamData.StopMovementParametersAsync(Brain.AIAnimator, Brain.BeginMovementAnimationStop())
                    .SuppressCancellationThrow().Forget();
            }

        }

        private void SetMovementAnimation(Vector3 velocity, float maxMoveSpeed = 1f)
        {
            Brain.CancelMovementAnimationStop();
            if (_animParamData)
            {
                Vector3 localVelocity = Brain.transform.InverseTransformDirection(velocity);
                _animParamData.SetMovementParameters(Brain.AIAnimator, localVelocity, maxMoveSpeed);
            }
        }
    }
}

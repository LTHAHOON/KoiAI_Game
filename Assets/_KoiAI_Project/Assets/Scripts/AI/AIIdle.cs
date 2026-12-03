using UnityEngine;

namespace KoiAI.AI
{
    using KoiAI.AnimatorSystem;

    public class AIIdle : AIFeature
    {

        private AnimatorParamData _animParamData;
        public override void InitFeature(AIFeatureValueData aiFeatureValueData = null, AIFeatureExtensionData aiFeatureExtensionData = null)
        {
            
            if (Brain.AIAnimatorData.IsValid())
            {
                _animParamData = Brain.AIAnimatorData.AnimParamData;
            }
        }

        public override void EnterFeature()
        {
            Brain.AgentController.StopMovement_Force();
            if (_animParamData && Brain.AIAnimator)
            {
                _animParamData.SetRunParameter(Brain.AIAnimator, false);
                _animParamData.SetIdleParameter(Brain.AIAnimator, true);
            }
        }

        public override void ExitFeature()
        {
            if (_animParamData && Brain.AIAnimator)
            {
                _animParamData.SetIdleParameter(Brain.AIAnimator, false);
            }
        }

        public override void OnDisableRequested()
        {
            if (_animParamData && Brain.AIAnimator)
            {
                _animParamData.SetIdleParameter(Brain.AIAnimator, false);
            }
        }

        public override void OnDisableCanceled()
        {
            if (_animParamData && Brain.AIAnimator)
            {
                _animParamData.SetIdleParameter(Brain.AIAnimator, true);
            }
        }

        public override void UpdateFeature()
        {
  
        }

      
    }
}

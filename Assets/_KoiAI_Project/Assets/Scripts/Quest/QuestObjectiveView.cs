using TMPro;
using UnityEngine;

namespace KoiAI.Quest
{
    public class QuestObjectiveView : MonoBehaviour
    {
        [SerializeField]
        private TMP_Text _description;
        [SerializeField]
        private TMP_Text _requireAmount;
        [SerializeField]
        private TMP_Text _questTimer;
        [SerializeField]
        private TMP_Text _clearText;

        private int _lastCurCount = int.MinValue;
        private int _lastRequirementCount = int.MinValue;
        private int _lastCurSec = int.MinValue;
        private int _lastTimeLimitSec = int.MinValue;

        public void InitView(QuestObjectiveData questObjectiveData)
        {
            _lastCurCount = int.MinValue;
            _lastRequirementCount = int.MinValue;
            _lastCurSec = int.MinValue;
            _lastTimeLimitSec = int.MinValue;

            _description.text = questObjectiveData.Description;

            if (_clearText)
            {
                _clearText.gameObject.SetActive(false);
            }

            if (_requireAmount)
            {
                _requireAmount.gameObject.SetActive(questObjectiveData.RequirementCount > 0);
            }

            if (_questTimer)
            {
                _questTimer.gameObject.SetActive(questObjectiveData.TimeLimit > 0);
            }

            SetRequirementCount(curCount: 0, questObjectiveData.RequirementCount);
            SetTime(curTime: 0, questObjectiveData.TimeLimit);
        }

        public void ClearView()
        {
            _requireAmount.gameObject.SetActive(false);
            _questTimer.gameObject.SetActive(false);
            _clearText.gameObject.SetActive(true);
        }

        public void RefreshView(QuestObjectiveData questObjectiveData, int curCount, float curTime)
        {
            SetRequirementCount(curCount, questObjectiveData.RequirementCount);
            SetTime(curTime, questObjectiveData.TimeLimit);
        }

        private void SetRequirementCount(int curCount, int requirementCount)
        {
            if (requirementCount <= 0)
            {
                return;
            }
            if (_lastCurCount == curCount && _lastRequirementCount == requirementCount)
            {
                return;
            }
            _lastCurCount = curCount;
            _lastRequirementCount = requirementCount;
            _requireAmount.SetText("({0}/{1})", curCount, requirementCount);
        }

        private void SetTime(float curTime, float timeLimit)
        {
            if (timeLimit <= 0)
            {
                return;
            }
            int curSec = (int)curTime;
            int limitSec = (int)timeLimit;
            if (_lastCurSec == curSec && _lastTimeLimitSec == limitSec)
            {
                return;
            }
            _lastCurSec = curSec;
            _lastTimeLimitSec = limitSec;
            _questTimer.SetText("남은 시간: {0:0}/{1:0}", curSec, limitSec);
        }
    }
}

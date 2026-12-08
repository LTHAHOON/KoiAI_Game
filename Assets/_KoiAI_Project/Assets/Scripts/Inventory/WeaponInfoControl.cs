using System.Text;
using TMPro;
using UnityEngine;

namespace KoiAI.UI.HUD
{
    public class WeaponInfoControl : MonoBehaviour
    {
        [SerializeField]
        private TextMeshProUGUI _curCountText;
        [SerializeField]
        private TextMeshProUGUI _remainingCountText;
        [SerializeField]
        private GameObject _divideTextObject;

        private void Awake()
        {
            if (_divideTextObject == null)
            {
                Transform divideTransform = transform.Find("Divide_Text");
                if (divideTransform != null)
                {
                    _divideTextObject = divideTransform.gameObject;
                }
            }
            _curCountText.text = "0";
            _remainingCountText.text = "0";
        }

        public void SetCurCountText(StringBuilder sb)
        {
            SetAmmoTextsActive(true);
            _curCountText.SetText(sb);
        }
        public void SetRemainingCountText(StringBuilder sb)
        {
            SetAmmoTextsActive(true);
            _remainingCountText.SetText(sb);
        }

        public void SetOtherOwnerWeaponText(string ownerName)
        {
            SetAmmoTextsActive(false);
            string displayText = string.IsNullOrEmpty(ownerName) ? "다른 캐릭터 무기" : $"{ownerName} 무기";
            _curCountText.SetText(displayText);
        }

        private void SetAmmoTextsActive(bool active)
        {
            if (_divideTextObject != null && _divideTextObject.activeSelf != active)
            {
                _divideTextObject.SetActive(active);
            }
            if (_remainingCountText != null && _remainingCountText.gameObject.activeSelf != active)
            {
                _remainingCountText.gameObject.SetActive(active);
            }
        }
    }
}

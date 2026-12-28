using System.Text;
using DG.Tweening;
using KoiAI.Core;
using TMPro;
using UnityEngine;

namespace KoiAI.Quest
{
    public class QuestView : MonoBehaviour
    {
        [SerializeField]
        private TMP_Text _questTitle;

        [Header("슬라이드 연출 설정")]
        [SerializeField]
        private float _hiddenOffsetX = 500f;
        [SerializeField]
        private float _slideDuration = 0.7f;
        [SerializeField]
        private Ease _slideEase = Ease.OutBack;

        private readonly StringBuilder _sb = new();
        private RectTransform _rectTransform;
        private Vector2 _shownPosition;
        private Vector2 _hiddenPosition;
        private Tween _slideTween;

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            if (_rectTransform != null)
            {
                _shownPosition = _rectTransform.anchoredPosition;
                _hiddenPosition = new Vector2(_shownPosition.x - _hiddenOffsetX, _shownPosition.y);
                HideImmediate();
            }
        }

        private void OnDestroy()
        {
            _slideTween?.Kill();
        }

        public void ShowStageGuidance(string objective)
        {
            _questTitle.SetText(objective);
            ShowImmediate();
        }

        public void HideImmediate()
        {
            if (_rectTransform == null)
            {
                return;
            }

            _slideTween?.Kill();
            _rectTransform.anchoredPosition = _hiddenPosition;
        }

        public void ShowImmediate()
        {
            if (_rectTransform == null)
            {
                return;
            }

            _slideTween?.Kill();
            _rectTransform.anchoredPosition = _shownPosition;
        }

        public void PlayShowAnimation()
        {
            if (_rectTransform == null)
            {
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.IsCutScenePlaying)
            {
                HideImmediate();
                return;
            }

            _slideTween?.Kill();
            _rectTransform.anchoredPosition = _hiddenPosition;
            _slideTween = _rectTransform
                .DOAnchorPos(_shownPosition, _slideDuration)
                .SetEase(_slideEase)
                .SetLink(gameObject, LinkBehaviour.KillOnDestroy);
        }

        public void SetView(QuestData questData)
        {
            _sb.Clear();
            _sb.Append(questData.QuestTitle);
            _sb.Append(" 퀘스트");
            _questTitle.SetText(_sb);
            PlayShowAnimation();
        }

        public void ClearView(QuestData questData)
        {
            _sb.Clear();
            _sb.Append(questData.QuestTitle);
            _sb.Append(" 퀘스트 완료");
            _questTitle.SetText(_sb);
        }
        
        public void FailView(QuestData questData)
        {
            if (questData == null)
            {
                FailView();
                return;
            }

            _sb.Clear();
            _sb.Append(questData.QuestTitle);
            _sb.Append(" 퀘스트 실패");
            _questTitle.SetText(_sb);
            ShowImmediate();
        }

        public void FailView()
        {
            _sb.Clear();
            _sb.Append("퀘스트 실패");
            _questTitle.SetText(_sb);
            ShowImmediate();
        }
    }
}

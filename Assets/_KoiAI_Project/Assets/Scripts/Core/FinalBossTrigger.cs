using KoiAI.Player;
using UnityEngine;
using UnityEngine.AI;

namespace KoiAI.Core
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class FinalBossTrigger : MonoBehaviour
    {
        [SerializeField] private FinalBossEncounter _encounter;
        [SerializeField] private bool _opensExit;
        [SerializeField] private Transform[] _connectionPanels;
        [SerializeField] private Vector3[] _connectionOpenOffsets;
        [SerializeField] private NavMeshObstacle _connectionNavBlocker;

        private bool _connectionOpening;
        private bool IsConnectionDoor => _connectionPanels is { Length: > 0 };

        private void OnTriggerEnter(Collider other)
        {
            if (_opensExit || IsConnectionDoor)
                return;

            if (other.GetComponentInParent<PlayerController>() is { } player)
                _encounter.TryStart(player.transform);
        }

        private void OnTriggerStay(Collider other)
        {
            if ((!_opensExit && !IsConnectionDoor) ||
                other.GetComponentInParent<PlayerController>() is not { } player)
                return;

            if (_opensExit)
            {
                _encounter.TryOpenExit(player.transform);
                return;
            }

            if (_connectionOpening || !_encounter.CanOpenControlRoomPassage(player.transform))
                return;

            _connectionOpening = true;
            _encounter.OpenPassage(_connectionPanels, _connectionOpenOffsets,
                _connectionNavBlocker, gameObject);
        }
    }
}

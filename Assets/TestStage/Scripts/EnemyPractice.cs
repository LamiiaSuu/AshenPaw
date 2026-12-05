using UnityEngine;

namespace AshenPaw.TestStage
{
    public sealed class EnemyPractice : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float respawnDelay = 2f;
        internal float RespawnDelay => respawnDelay;
    }
}

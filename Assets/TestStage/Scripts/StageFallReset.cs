using UnityEngine;

namespace AshenPaw.TestStage
{
    /// <summary>Handles test-stage falls using a spawn reset or the normal player death sequence.</summary>
    public sealed class StageFallReset : MonoBehaviour
    {
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private bool lethal;

        public void SetSpawn(Transform spawn) => spawnPoint = spawn;
        public void SetLethal() => lethal = true;

        private void OnTriggerEnter2D(Collider2D other)
        {
            Rigidbody2D body = other.attachedRigidbody;
            if (body == null || !body.CompareTag("Player"))
                return;

            if (body.TryGetComponent(out PlayerHealth health))
            {
                if (health.IsDead) return;
                if (lethal)
                {
                    health.DieFromFall();
                    return;
                }
            }
            if (spawnPoint == null) return;
            body.GetComponent<AshenPaw.PlayerMovement>()?.Respawn();
            body.position = spawnPoint.position;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
    }
}

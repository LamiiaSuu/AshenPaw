using UnityEngine;

namespace AshenPaw.TestStage
{
    /// <summary>Handles test-stage falls using a spawn reset or the normal player death sequence.</summary>
    public sealed class StageFallReset : MonoBehaviour
    {
        [SerializeField] private bool lethal;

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
            if (body.TryGetComponent(out PlayerMovement movement)) movement.Respawn();
        }
    }
}

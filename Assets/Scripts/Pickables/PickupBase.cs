using UnityEngine;

public abstract class PickupBase : MonoBehaviour
{
    protected bool isConsumed;

    private void OnTriggerEnter(Collider other)
    {
        if (isConsumed || !other.CompareTag(CombatCollisionHelper.PlayerTag))
            return;

        if (TryConsume(other))
            isConsumed = true;
    }

    protected abstract bool TryConsume(Collider playerCollider);
}

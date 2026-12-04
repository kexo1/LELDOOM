using UnityEngine;

/// <summary>
/// Shared trigger-pickup base class that centralizes Player tag validation
/// and single-consumption locking for all pickable items.
/// </summary>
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

    /// <summary>
    /// Return true if the pickup effect was successfully applied and should be locked as consumed.
    /// </summary>
    protected abstract bool TryConsume(Collider playerCollider);
}

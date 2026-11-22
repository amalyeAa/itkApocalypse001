
using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class FallDamage : MonoBehaviour
{
    [Header("Fall Damage Settings")]
    public float safeFallDistance = 2f;
    public float damagePerMeter = 20f;

    [Header("References")]
    public SurvivalStats survivalStats;

    private CharacterController controller;
    private bool wasGrounded;
    private float fallStartHeight;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        wasGrounded = controller.isGrounded;
        fallStartHeight = transform.position.y;
    }

    void LateUpdate()
    {
        bool isGrounded = controller.isGrounded;

        // Player mulai jatuh atau melompat.
        if (wasGrounded && !isGrounded)
        {
            fallStartHeight = transform.position.y;
        }

        // Player mendarat setelah jatuh.
        if (!wasGrounded && isGrounded)
        {
            float fallDistance = fallStartHeight - transform.position.y;

            if (fallDistance > safeFallDistance)
            {
                float damage = (fallDistance - safeFallDistance) * damagePerMeter;

                if (survivalStats != null)
                {
                    survivalStats.TakeDamage(damage);
                }

                Debug.Log("Fall Distance: " + fallDistance +
                          " | Fall Damage: " + damage);
            }
        }

        wasGrounded = isGrounded;
    }
}

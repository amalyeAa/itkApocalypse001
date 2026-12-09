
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
    private float ignoreFallUntilTime = 0f;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        wasGrounded = controller.isGrounded;
        fallStartHeight = transform.position.y;
    }

    public void ResetFallState(float graceDuration = 0.3f)
    {
        wasGrounded = true;
        fallStartHeight = transform.position.y;
        ignoreFallUntilTime = Time.time + Mathf.Max(0f, graceDuration);
    }

    void LateUpdate()
    {
        if (Time.timeScale == 0f || controller == null || !controller.enabled)
            return;

        bool isGrounded = controller.isGrounded;

        if (Time.time < ignoreFallUntilTime)
        {
            wasGrounded = isGrounded;
            fallStartHeight = transform.position.y;
            return;
        }

        // Player mulai jatuh atau melompat.
        if (wasGrounded && !isGrounded)
        {
            fallStartHeight = transform.position.y;
        }
        else if (!isGrounded)
        {
            // Lacak titik tertinggi saat melompat agar jarak jatuh dihitung dari puncak.
            fallStartHeight = Mathf.Max(fallStartHeight, transform.position.y);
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

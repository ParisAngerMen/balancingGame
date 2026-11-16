using UnityEngine;

public class WizardController : EnemyController
{
    [Header("Wizard")]
    [SerializeField] public float attackRadius;

    public override void SetAttack()
    {
        AttackState = new WizardAttack(this, StateMachine);
    }

    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();

        // The state machine only exists while playing
        bool isAttacking = StateMachine != null && enemyHit != null &&
                           StateMachine.CurrentEnemyState == AttackState;

        if (isAttacking)
        {
            // Area damaged by the next blast, centred on the target
            Gizmos.color = Color.brown;
            Gizmos.DrawWireSphere(enemyHit.transform.position, attackRadius);
        }

        else
        {
            // Preview of the blast size at attack range in front of the wizard
            Gizmos.color = new Color(0.65f, 0.16f, 0.16f, 0.4f);
            Gizmos.DrawWireSphere(transform.position + transform.forward * range, attackRadius);
        }
    }
}

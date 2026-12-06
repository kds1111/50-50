using UnityEngine;

namespace FiftyFifty.Items
{
    /// <summary>
    /// The freeze gun's shot: a glowing ball that curves toward the opponent it was fired at.
    /// It flies through the map rather than off it, and fizzles out after its lifetime. A hit
    /// freezes the target and bails them, unless they wear the Helmet.
    /// </summary>
    public class FreezeShot : MonoBehaviour
    {
        private PlayerItems _owner;
        private PlayerItems _target;
        private Vector3 _velocity;
        private float _life;
        private MeshRenderer _look;

        /// <summary>Fire a shot. A null target flies straight.</summary>
        public static void Fire(PlayerItems owner, Vector3 from, Vector3 velocity, PlayerItems target)
        {
            var go = new GameObject("Freeze Shot");
            go.transform.position = from;
            var shot = go.AddComponent<FreezeShot>();
            shot._owner = owner;
            shot._target = target;
            shot._velocity = velocity;
            shot._life = owner.FreezeShotLifetime;
            shot._look = ItemLook.Glow("Glow", PrimitiveType.Sphere, go.transform, owner.EffectMaterial, owner.FreezeColour, 3f, 0.95f);

            if (shot._look != null)
            {
                shot._look.transform.localScale = Vector3.one * 0.5f;
            }
        }

        // This object is ours and has no rigidbody, so its transform is its true position.
        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            _life -= dt;

            if (_owner == null || _life <= 0f)
            {
                Fizzle();
                return;
            }

            Vector3 position = transform.position;

            if (_target != null && _target.isActiveAndEnabled)
            {
                Vector3 toTarget = _target.Centre - position;

                if (toTarget.magnitude <= _owner.FreezeHitRadius)
                {
                    _target.TakeFreeze(_owner.FreezeColour);
                    Destroy(gameObject);
                    return;
                }

                float speed = _velocity.magnitude;
                Vector3 turned = Vector3.RotateTowards(_velocity, toTarget, _owner.FreezeTurnRate * Mathf.Deg2Rad * dt, 0f);
                _velocity = turned.normalized * speed;
            }

            transform.position = position + (_velocity * dt);
        }

        private void Update()
        {
            if (_look != null)
            {
                _look.transform.Rotate(0f, 0f, 720f * Time.deltaTime, Space.Self);
            }
        }

        private void Fizzle()
        {
            if (_owner != null)
            {
                ItemLook.Burst(transform.position, _owner.FreezeColour, 15, 4f, _owner.SparkMaterial);
            }

            Destroy(gameObject);
        }
    }
}

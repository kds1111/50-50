using UnityEngine;

namespace FiftyFifty.Items
{
    /// <summary>
    /// A landmine: a blinking puck on the floor. Arms a moment after it is dropped, then goes off
    /// under anyone who rides over it, its owner included. Disappears on its own after a while.
    /// </summary>
    public class Landmine : MonoBehaviour
    {
        private PlayerItems _owner;
        private float _age;
        private bool _armed;
        private MeshRenderer _look;

        /// <summary>Drop a mine at a spot, settled onto whatever floor is under it.</summary>
        public static void Drop(PlayerItems owner, Vector3 at)
        {
            Vector3 position = at;

            if (Physics.Raycast(at + (Vector3.up * 2f), Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore))
            {
                position = hit.point;
            }

            var go = new GameObject("Landmine");
            go.transform.position = position;
            var mine = go.AddComponent<Landmine>();
            mine._owner = owner;
            mine._look = ItemLook.Glow("Puck", PrimitiveType.Cylinder, go.transform, owner.EffectMaterial, owner.MineColour, 1.2f, 0.95f);

            if (mine._look != null)
            {
                mine._look.transform.localPosition = new Vector3(0f, 0.06f, 0f);
                mine._look.transform.localScale = new Vector3(0.7f, 0.06f, 0.7f);
            }
        }

        private void FixedUpdate()
        {
            if (_owner == null)
            {
                Destroy(gameObject);
                return;
            }

            _age += Time.fixedDeltaTime;
            _armed = _age >= _owner.MineArmSeconds;

            if (_age >= _owner.MineLifetime)
            {
                Destroy(gameObject);
                return;
            }

            if (!_armed)
            {
                return;
            }

            Vector3 position = transform.position;

            foreach (PlayerItems player in PlayerItems.All)
            {
                if (player.Board.Body == null)
                {
                    continue;
                }

                Vector3 offset = player.Board.Body.position - position;
                bool near = new Vector2(offset.x, offset.z).magnitude <= _owner.MineTriggerRadius;

                // Riding over it, not flying high above it.
                if (near && offset.y < 1.5f && offset.y > -1f)
                {
                    Blast(player);
                    return;
                }
            }
        }

        private void Blast(PlayerItems victim)
        {
            ItemLook.Burst(transform.position + (Vector3.up * 0.3f), _owner.MineColour, 90, 12f, _owner.SparkMaterial);
            FiftyFifty.Audio.SplitScreenAudio.PlayAt(_owner.MineBlastClips, transform.position, _owner.Volume, 1f, _owner.Output);
            victim.TakeBlast(_owner.MineColour, _owner.MineBlastLift);
            Destroy(gameObject);
        }

        private void Update()
        {
            if (_look == null || _owner == null)
            {
                return;
            }

            // Dim while arming, then a steady blink once it is live.
            float flare = _armed ? (Mathf.Repeat(Time.time * 2.5f, 1f) < 0.3f ? 1f : 0f) : 0f;
            ItemLook.Tint(_look, _owner.MineColour, _armed ? 1.6f : 0.6f, 0.95f, flare);
        }
    }
}

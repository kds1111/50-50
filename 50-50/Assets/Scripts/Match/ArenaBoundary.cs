using UnityEngine;

namespace FiftyFifty.Match
{
    /// <summary>
    /// An invisible box around the whole map, walls, ceiling and floor, so neither the ball nor a
    /// player can ever leave it. The ceiling is set high, so a ball in low gravity has room to fly.
    ///
    /// The colliders are made when play starts, from the size below; nothing is drawn. In the
    /// Scene view the box shows as a cyan outline while this object is selected.
    ///
    /// The box's bottom face sits at this object's position, its middle above it. Added and
    /// sized to the map by 50-50 > Add Invisible Boundary To Open Scene.
    /// </summary>
    public class ArenaBoundary : MonoBehaviour
    {
        [Tooltip("Inside size of the box, metres: X is the width, Y the height up to the " +
                 "ceiling, Z the length.")]
        public Vector3 Size = new(45f, 60f, 97f);

        [Tooltip("How thick each invisible wall is, metres. Thick enough that a fast ball cannot " +
                 "pass through in one physics step.")]
        public float Thickness = 4f;

        [Tooltip("Also close the bottom, under the floor, in case anything falls through it.")]
        public bool CloseFloor = true;

        private void Awake()
        {
            var root = new GameObject("Boundary Colliders");
            root.transform.SetParent(transform, false);

            Vector3 half = Size * 0.5f;
            float t = Thickness;
            Vector3 middle = new(0f, half.y, 0f);

            Wall(root, middle + new Vector3(half.x + (t * 0.5f), 0f, 0f), new Vector3(t, Size.y + (2f * t), Size.z + (2f * t)));
            Wall(root, middle - new Vector3(half.x + (t * 0.5f), 0f, 0f), new Vector3(t, Size.y + (2f * t), Size.z + (2f * t)));
            Wall(root, middle + new Vector3(0f, 0f, half.z + (t * 0.5f)), new Vector3(Size.x, Size.y + (2f * t), t));
            Wall(root, middle - new Vector3(0f, 0f, half.z + (t * 0.5f)), new Vector3(Size.x, Size.y + (2f * t), t));
            Wall(root, middle + new Vector3(0f, half.y + (t * 0.5f), 0f), new Vector3(Size.x, t, Size.z));

            if (CloseFloor)
            {
                Wall(root, middle - new Vector3(0f, half.y + (t * 0.5f), 0f), new Vector3(Size.x, t, Size.z));
            }
        }

        private static void Wall(GameObject root, Vector3 localCentre, Vector3 size)
        {
            var wall = new GameObject("Invisible Wall");
            wall.transform.SetParent(root.transform, false);
            wall.transform.localPosition = localCentre;
            wall.AddComponent<BoxCollider>().size = size;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(new Vector3(0f, Size.y * 0.5f, 0f), Size);
        }
    }
}

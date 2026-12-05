using UnityEngine;

namespace FiftyFifty.Board.Grinds
{
    /// <summary>
    /// Marks a grind line as the coping on the lip of a ramp, and remembers which way the ramp
    /// face below it points. Leaving a coping grind cleanly, the board tips to that angle and
    /// drops back in lined up with the face, instead of falling onto a steep face flat and
    /// sticking.
    ///
    /// Sits next to the coping's GrindRail. Placed by 50-50 > Make Quarter Pipe Copings Grindable.
    /// </summary>
    [RequireComponent(typeof(GrindRail))]
    public class RampCoping : MonoBehaviour
    {
        [Tooltip("The ramp face's up direction just below the lip, in this object's local space. " +
                 "Points out of the face, into the bowl.")]
        public Vector3 LocalFaceUp = Vector3.up;

        /// <summary>The ramp face's up direction just below the lip, in world space.</summary>
        public Vector3 FaceUp => transform.TransformDirection(LocalFaceUp).normalized;
    }
}

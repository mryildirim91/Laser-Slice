using UnityEngine;

namespace LaserSlice.Gameplay
{
    // On the root of a level prefab. The toys and hardware are its children, and the level's rules are here.
    public class Level : MonoBehaviour
    {
        [SerializeField, Min(1)] private int _moves = 3;
        [Tooltip("Share of the starting area that has to be collected. 1 is all of it.")]
        [SerializeField, Range(0.01f, 1f)] private float _target = 1f;

        public int Moves => _moves;
        public float Target => _target;
    }
}

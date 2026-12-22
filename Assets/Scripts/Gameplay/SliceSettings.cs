using UnityEngine;

namespace LaserSlice.Gameplay
{
    [CreateAssetMenu(fileName = "SliceSettings", menuName = "Laser Slice/Slice Settings")]
    public class SliceSettings : ScriptableObject
    {
        [Header("Cut guards")]
        [SerializeField, Min(0f)] private float _minimumFragmentArea = 0.08f;
        [SerializeField, Min(0f)] private float _minimumFragmentWidth = 0.18f;
        [SerializeField, Min(1)] private int _livePieceBudget = 48;
        [Tooltip("Shorter drags are ignored. Fraction of the screen width.")]
        [SerializeField, Range(0f, 0.2f)] private float _minimumDragScreenFraction = 0.03f;

        [Header("Pieces")]
        [Tooltip("Cream on the left half of its texture, the dark cut line on the right.")]
        [SerializeField] private Material _cutEdgeMaterial;
        [SerializeField, Min(0f)] private float _cutEdgeBandWidth = 0.08f;
        [SerializeField] private PhysicsMaterial _pieceMaterial;
        [SerializeField, Min(0.1f)] private float _maximumPushOutSpeed = 1f;
        [Tooltip("A piece with less energy than this falls asleep. Unity's 0.005 leaves piles of fragments creeping.")]
        [SerializeField, Min(0f)] private float _sleepThreshold = 0.05f;

        [Header("Settling")]
        [Tooltip("Physics runs for this long after a level loads before input is accepted.")]
        [SerializeField, Min(0f)] private float _readySettleSeconds = 0.5f;
        [SerializeField, Min(0f)] private float _restLinearSpeed = 0.05f;
        [Tooltip("Degrees per second.")]
        [SerializeField, Min(0f)] private float _restAngularSpeed = 5f;
        [Tooltip("The pile must stay at rest, with nothing collected, for this long.")]
        [SerializeField, Min(0f)] private float _restSeconds = 1f;
        [Tooltip("The level ends after this long even if the pile never comes to rest.")]
        [SerializeField, Min(0f)] private float _settleTimeoutSeconds = 12f;

        public float MinimumFragmentArea => _minimumFragmentArea;
        public float MinimumFragmentWidth => _minimumFragmentWidth;
        public int LivePieceBudget => _livePieceBudget;
        public float MinimumDragScreenFraction => _minimumDragScreenFraction;
        public Material CutEdgeMaterial => _cutEdgeMaterial;
        public float CutEdgeBandWidth => _cutEdgeBandWidth;
        public PhysicsMaterial PieceMaterial => _pieceMaterial;
        public float MaximumPushOutSpeed => _maximumPushOutSpeed;
        public float SleepThreshold => _sleepThreshold;
        public float ReadySettleSeconds => _readySettleSeconds;
        public float RestLinearSpeed => _restLinearSpeed;
        public float RestAngularSpeed => _restAngularSpeed;
        public float RestSeconds => _restSeconds;
        public float SettleTimeoutSeconds => _settleTimeoutSeconds;
    }
}

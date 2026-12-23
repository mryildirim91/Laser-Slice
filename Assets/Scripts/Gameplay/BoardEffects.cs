using System.Collections.Generic;
using PrimeTween;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // Sparks where the laser cuts, and the collector's answer to what lands in it. The game reads without them.
    public class BoardEffects : MonoBehaviour
    {
        // In front of the toys, which keep their full depth.
        private const float PARTICLE_Z = -3f;

        [Tooltip("Emitted from code: emission off, world simulation space.")]
        [SerializeField] private ParticleSystem _cutSparks;
        [Tooltip("Emitted from code: emission off, world simulation space.")]
        [SerializeField] private ParticleSystem _collectBurst;
        [Tooltip("A bright bar over the collection slot, scaled as the slot should look at its strongest.")]
        [SerializeField] private Transform _collectorGlow;
        [SerializeField, Min(1)] private int _sparksPerCut = 14;
        [SerializeField, Min(1)] private int _particlesPerPiece = 10;
        [Tooltip("A piece landing this soon after the last one makes a stronger response.")]
        [SerializeField, Min(0f)] private float _landingWindowSeconds = 0.35f;
        [Tooltip("This many landings in a row give the strongest response.")]
        [SerializeField, Min(1)] private int _strongestLandingCount = 4;
        [SerializeField, Min(0.01f)] private float _glowSeconds = 0.35f;
        [Tooltip("Bursts spread along the slot when a level is won.")]
        [SerializeField, Min(1)] private int _successBursts = 5;

        private Vector3 _glowScale;
        private Tween _glow;
        private int _landingCount;
        private float _lastLandingTime = float.NegativeInfinity;

        private void Awake()
        {
            if (_cutSparks == null || _collectBurst == null || _collectorGlow == null)
            {
                Debug.LogError($"{name}: Cut Sparks, Collect Burst and Collector Glow must be assigned.", this);
                enabled = false;
                return;
            }

            _glowScale = _collectorGlow.localScale;
            _collectorGlow.gameObject.SetActive(false);
        }

        private void OnDestroy() => _glow.Stop();

        public void Sparks(List<Vector2> points)
        {
            foreach (var point in points)
            {
                Emit(_cutSparks, point, _sparksPerCut);
            }
        }

        // One point for each piece that has just crossed the collection line.
        public void Land(List<Vector2> points)
        {
            foreach (var point in points)
            {
                _landingCount = Time.time - _lastLandingTime <= _landingWindowSeconds ? _landingCount + 1 : 1;
                _lastLandingTime = Time.time;
                var strength = Mathf.Min(_landingCount, _strongestLandingCount);
                Emit(_collectBurst, point, _particlesPerPiece * strength);
                Glow((float)strength / _strongestLandingCount);
            }
        }

        public void Celebrate()
        {
            Glow(1f);
            // The board sets the glow's width to suit the screen.
            var slotWidth = _collectorGlow.localScale.x;
            var left = _collectorGlow.position.x - slotWidth * 0.5f;
            for (var i = 0; i < _successBursts; i++)
            {
                var x = left + slotWidth * (i + 0.5f) / _successBursts;
                Emit(_collectBurst, new Vector2(x, 0f), _particlesPerPiece * 2);
            }
        }

        // For a new level: nothing of the last one is left on the board.
        public void Clear()
        {
            _glow.Stop();
            _collectorGlow.gameObject.SetActive(false);
            _cutSparks.Clear();
            _collectBurst.Clear();
            _lastLandingTime = float.NegativeInfinity;
        }

        private static void Emit(ParticleSystem system, Vector2 point, int count)
        {
            var parameters = new ParticleSystem.EmitParams
            {
                position = new Vector3(point.x, point.y, PARTICLE_Z),
                // The system's shape still spreads them, around this point.
                applyShapeToPosition = true
            };
            system.Emit(parameters, count);
        }

        // The whole slot lights up, then closes to a line. A weaker landing lights less of its height.
        private void Glow(float strength)
        {
            _glow.Stop();
            _collectorGlow.gameObject.SetActive(true);
            var from = _glowScale.y * Mathf.Lerp(0.4f, 1f, strength);
            _collectorGlow.localScale = new Vector3(_collectorGlow.localScale.x, from, _glowScale.z);
            _glow = Tween.ScaleY(_collectorGlow, from, 0f, _glowSeconds)
                .OnComplete(_collectorGlow, glow => glow.gameObject.SetActive(false));
        }
    }
}

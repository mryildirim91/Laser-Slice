using System.Collections.Generic;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // Sparks where the laser cuts, and a burst where a piece reaches the collector. The game reads without them.
    public class BoardEffects : MonoBehaviour
    {
        // In front of the toys, which keep their full depth.
        private const float PARTICLE_Z = -3f;
        // Added to the landing effect's sorting orders, to put them all below the fire's 0, so it draws over them.
        private const int BEHIND_FIRE_ORDER = -20;

        [Tooltip("Emitted from code: emission off, world simulation space.")]
        [SerializeField] private ParticleSystem _cutSparks;
        [Tooltip("A one-shot effect prefab, played where each piece reaches the collector.")]
        [SerializeField] private ParticleSystem _landingEffect;
        [SerializeField, Min(1)] private int _sparksPerCut = 14;

        // Copies of the landing effect, each used again once it has finished.
        private readonly List<ParticleSystem> _landings = new();

        private void Awake()
        {
            if (_cutSparks == null || _landingEffect == null)
            {
                Debug.LogError($"{name}: Cut Sparks and Landing Effect must be assigned.", this);
                enabled = false;
            }
        }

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
                var position = new Vector3(point.x, point.y, PARTICLE_Z);
                var landing = FindFinishedLanding();
                if (landing == null)
                {
                    // Plays on its own when it is made.
                    _landings.Add(CreateLanding(position));
                    continue;
                }

                landing.transform.position = position;
                landing.Play(true);
            }
        }

        // For a new level: nothing of the last one is left on the board.
        public void Clear()
        {
            _cutSparks.Clear();
            foreach (var landing in _landings)
            {
                landing.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private ParticleSystem CreateLanding(Vector3 position)
        {
            var landing = Instantiate(_landingEffect, position, Quaternion.identity, transform);
            foreach (var layer in landing.GetComponentsInChildren<ParticleSystemRenderer>())
            {
                layer.sortingOrder += BEHIND_FIRE_ORDER;
            }

            return landing;
        }

        private ParticleSystem FindFinishedLanding()
        {
            foreach (var landing in _landings)
            {
                if (!landing.IsAlive(true))
                {
                    return landing;
                }
            }

            return null;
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
    }
}

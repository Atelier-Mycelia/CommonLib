using System.Reflection;
using AtMycelia.Events;
using NUnit.Framework;
using UnityEngine;

namespace AtMycelia.Tests
{
    public class PhysicsEventNotifierTests
    {
        private GameObject _holder;

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_holder);
        }

        [Test]
        public void ParticleMessages_RaiseTheirEvents()
        {
            _holder = new GameObject("PhysicsEventNotifierTests");
            var notifier = _holder.AddComponent<PhysicsEventNotifier>();
            GameObject hit = null;
            int triggers = 0;
            notifier.ParticleCollision += other => hit = other;
            notifier.ParticleTrigger += () => triggers++;

            // Unity only sends these in play mode, so they're called directly
            Call(notifier, "OnParticleCollision", _holder);
            Call(notifier, "OnParticleTrigger");

            Assert.AreSame(_holder, hit);
            Assert.AreEqual(1, triggers);
        }

        private static void Call(PhysicsEventNotifier notifier, string method, params object[] args)
        {
            typeof(PhysicsEventNotifier)
                .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(notifier, args);
        }
    }
}

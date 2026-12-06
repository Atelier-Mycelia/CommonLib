using System.Reflection;
using AtMycelia.Events;
using NUnit.Framework;
using UnityEngine;

namespace AtMycelia.Tests
{
    public class AnimatorEventNotifierTests
    {
        private GameObject _holder;

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_holder);
        }

        [Test]
        public void AnimatorMessages_RaiseTheirEvents()
        {
            _holder = new GameObject("AnimatorEventNotifierTests");
            var notifier = _holder.AddComponent<AnimatorEventNotifier>();
            int lastLayer = -1;
            int moves = 0;
            notifier.AnimatorIK += layer => lastLayer = layer;
            notifier.AnimatorMove += () => moves++;

            // Unity only sends these in play mode, so they're called directly. There's no
            // Animator, as applying its root motion outside Unity's own message is an error.
            Call(notifier, "OnAnimatorIK", 2);
            Call(notifier, "OnAnimatorMove");

            Assert.AreEqual(2, lastLayer);
            Assert.AreEqual(1, moves);
        }

        private static void Call(AnimatorEventNotifier notifier, string method, params object[] args)
        {
            typeof(AnimatorEventNotifier)
                .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(notifier, args);
        }
    }
}

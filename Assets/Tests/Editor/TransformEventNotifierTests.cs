using System.Reflection;
using AtMycelia.Events;
using NUnit.Framework;
using UnityEngine;

namespace AtMycelia.Tests
{
    public class TransformEventNotifierTests
    {
        private GameObject _holder;

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_holder);
        }

        [Test]
        public void TransformMessages_RaiseTheirEvents()
        {
            _holder = new GameObject("TransformEventNotifierTests");
            var notifier = _holder.AddComponent<TransformEventNotifier>();
            int parentChanges = 0;
            int childrenChanges = 0;
            notifier.ParentChanged += () => parentChanges++;
            notifier.ChildrenChanged += () => childrenChanges++;

            // Unity only sends these in play mode, so they're called directly
            Call(notifier, "OnTransformParentChanged");
            Call(notifier, "OnTransformChildrenChanged");
            Call(notifier, "OnTransformChildrenChanged");

            Assert.AreEqual(1, parentChanges);
            Assert.AreEqual(2, childrenChanges);
        }

        private static void Call(TransformEventNotifier notifier, string method)
        {
            typeof(TransformEventNotifier)
                .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(notifier, null);
        }
    }
}

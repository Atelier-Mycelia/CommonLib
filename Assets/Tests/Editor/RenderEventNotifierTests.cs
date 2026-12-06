using System.Collections.Generic;
using System.Reflection;
using AtMycelia.Events;
using NUnit.Framework;
using UnityEngine;

namespace AtMycelia.Tests
{
    public class RenderEventNotifierTests
    {
        private GameObject _holder;

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_holder);
        }

        [Test]
        public void RenderMessages_RaiseTheirEvents()
        {
            _holder = new GameObject("RenderEventNotifierTests");
            var notifier = _holder.AddComponent<RenderEventNotifier>();
            var received = new List<string>();
            notifier.BecameVisible += () => received.Add("Visible");
            notifier.BecameInvisible += () => received.Add("Invisible");
            notifier.WillRenderObject += () => received.Add("Will");
            notifier.RenderObject += () => received.Add("Render");

            // Unity only sends these in play mode, so they're called directly
            foreach (string message in new[] { "OnBecameVisible", "OnBecameInvisible",
                "OnWillRenderObject", "OnRenderObject" })
            {
                typeof(RenderEventNotifier)
                    .GetMethod(message, BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(notifier, null);
            }

            CollectionAssert.AreEqual(new[] { "Visible", "Invisible", "Will", "Render" }, received);
        }
    }
}

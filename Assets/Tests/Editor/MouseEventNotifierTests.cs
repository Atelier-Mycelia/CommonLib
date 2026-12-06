using System.Collections.Generic;
using System.Reflection;
using AtMycelia.Events;
using NUnit.Framework;
using UnityEngine;

namespace AtMycelia.Tests
{
    public class MouseEventNotifierTests
    {
        private GameObject _holder;

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_holder);
        }

        [Test]
        public void MouseMessages_RaiseTheirEvents()
        {
            _holder = new GameObject("MouseEventNotifierTests");
            var notifier = _holder.AddComponent<MouseEventNotifier>();
            var received = new List<string>();
            notifier.MouseDown += () => received.Add("Down");
            notifier.MouseDrag += () => received.Add("Drag");
            notifier.MouseEnter += () => received.Add("Enter");
            notifier.MouseExit += () => received.Add("Exit");
            notifier.MouseOver += () => received.Add("Over");
            notifier.MouseUp += () => received.Add("Up");
            notifier.MouseUpAsButton += () => received.Add("UpAsButton");

            // Unity only sends these in play mode (and SendMessage asserts on a component that isn't
            // running), so they're called directly
            foreach (string message in new[] { "OnMouseDown", "OnMouseDrag", "OnMouseEnter",
                "OnMouseExit", "OnMouseOver", "OnMouseUp", "OnMouseUpAsButton" })
            {
                typeof(MouseEventNotifier).GetMethod(message,
                    BindingFlags.Instance | BindingFlags.NonPublic).Invoke(notifier, null);
            }

            CollectionAssert.AreEqual(
                new[] { "Down", "Drag", "Enter", "Exit", "Over", "Up", "UpAsButton" }, received);
        }
    }
}

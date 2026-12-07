using NUnit.Framework;
using UnityEngine;
using UnityObj = UnityEngine.Object;

namespace AtMycelia.Tests
{
    /// <summary>
    /// UnityNull has to see destroyed Unity objects as null even when they're held through
    /// an interface or object, where C#'s own null check (and `is`) says they're there.
    /// </summary>
    public class UnityNullTests
    {
        private GameObject _holder;

        [SetUp]
        public void SetUp()
        {
            _holder = new GameObject("UnityNullTests_Holder");
            _holder.hideFlags = HideFlags.HideAndDontSave;
        }

        [TearDown]
        public void TearDown()
        {
            if (_holder != null)
            {
                UnityObj.DestroyImmediate(_holder);
            }

            _holder = null;
        }

        [Test]
        public void IsNullOrDestroyed_DestroyedObjectHeldThroughInterface_IsTrue()
        {
            IHasResettableUniqueID held = _holder.AddComponent<DummyUidBehaviour>();
            UnityObj.DestroyImmediate(_holder);

            Assert.IsFalse(held == null, "C#'s own check should still see the destroyed component");
            Assert.IsTrue(held is IHasResettableUniqueID, "`is` should still pass for it too");
            Assert.IsTrue(UnityNull.IsNullOrDestroyed(held));
            Assert.IsFalse(UnityNull.IsAlive(held));
        }

        [Test]
        public void IsNullOrDestroyed_LiveObjectHeldThroughInterface_IsFalse()
        {
            IHasResettableUniqueID held = _holder.AddComponent<DummyUidBehaviour>();

            Assert.IsFalse(UnityNull.IsNullOrDestroyed(held));
            Assert.IsTrue(UnityNull.IsAlive(held));
        }

        [Test]
        public void IsNullOrDestroyed_RealNull_IsTrue()
        {
            Assert.IsTrue(UnityNull.IsNullOrDestroyed(null));
        }

        [Test]
        public void IsNullOrDestroyed_NonUnityObject_IsFalse()
        {
            Assert.IsFalse(UnityNull.IsNullOrDestroyed(new object()));
        }
    }
}

using UnityEngine;
using UnityEngine.Events;

namespace AtMycelia.Events
{
    /// <summary>
    /// Relays the OnTransformParentChanged and OnTransformChildrenChanged messages Unity sends
    /// to the GameObject it's on, so that things which aren't components can respond to them.
    /// </summary>
    [AddComponentMenu("")]
    public class TransformEventNotifier : MonoBehaviour
    {
        protected virtual void OnTransformParentChanged() => ParentChanged();

        public event UnityAction ParentChanged = delegate { };

        protected virtual void OnTransformChildrenChanged() => ChildrenChanged();

        public event UnityAction ChildrenChanged = delegate { };
    }
}

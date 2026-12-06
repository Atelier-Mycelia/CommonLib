using UnityEngine;
using UnityEngine.Events;

namespace AtMycelia.Events
{
    /// <summary>
    /// Relays the rendering messages Unity sends to the GameObject it's on (it needs a Renderer
    /// for them), so that things which aren't components can respond to them. Leaves out the
    /// OnPreCull, OnPreRender and OnPostRender messages, which Unity only sends to Cameras in
    /// the Built-in render pipeline.
    /// </summary>
    [AddComponentMenu("")]
    public class RenderEventNotifier : MonoBehaviour
    {
        protected virtual void OnBecameVisible() => BecameVisible();

        public event UnityAction BecameVisible = delegate { };

        protected virtual void OnBecameInvisible() => BecameInvisible();

        public event UnityAction BecameInvisible = delegate { };

        protected virtual void OnWillRenderObject() => WillRenderObject();

        public event UnityAction WillRenderObject = delegate { };

        protected virtual void OnRenderObject() => RenderObject();

        public event UnityAction RenderObject = delegate { };
    }
}

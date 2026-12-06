using UnityEngine;
using UnityEngine.Events;

namespace AtMycelia.Events
{
    /// <summary>
    /// Relays the OnMouse* messages Unity sends to the GameObject it's on, so that things which
    /// aren't components can respond to them. Like Unity itself, it only gets them when the
    /// object has a Collider (or Collider2D) under the cursor.
    /// </summary>
    [AddComponentMenu("")]
    public class MouseEventNotifier : MonoBehaviour
    {
        protected virtual void OnMouseDown() => MouseDown();

        public event UnityAction MouseDown = delegate { };

        protected virtual void OnMouseDrag() => MouseDrag();

        public event UnityAction MouseDrag = delegate { };

        protected virtual void OnMouseEnter() => MouseEnter();

        public event UnityAction MouseEnter = delegate { };

        protected virtual void OnMouseExit() => MouseExit();

        public event UnityAction MouseExit = delegate { };

        protected virtual void OnMouseOver() => MouseOver();

        public event UnityAction MouseOver = delegate { };

        protected virtual void OnMouseUp() => MouseUp();

        public event UnityAction MouseUp = delegate { };

        protected virtual void OnMouseUpAsButton() => MouseUpAsButton();

        public event UnityAction MouseUpAsButton = delegate { };
    }
}

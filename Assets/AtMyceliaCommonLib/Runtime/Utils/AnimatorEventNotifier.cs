using UnityEngine;
using UnityEngine.Events;

namespace AtMycelia.Events
{
    /// <summary>
    /// Relays the OnAnimatorIK and OnAnimatorMove messages Unity sends to the GameObject it's
    /// on (it needs an Animator), so that things which aren't components can respond to them.
    /// OnAnimatorIK is only sent for layers that have IK Pass enabled.
    /// </summary>
    [AddComponentMenu("")]
    public class AnimatorEventNotifier : MonoBehaviour
    {
        [Tooltip("Having an OnAnimatorMove message turns off the Animator's own root motion, so " +
            "this applies it as usual before raising the event. Turn it off if something else " +
            "on the object moves it from OnAnimatorMove.")]
        [SerializeField] protected bool _applyBuiltinRootMotion = true;

        public bool ApplyBuiltinRootMotion
        {
            get => _applyBuiltinRootMotion;
            set => _applyBuiltinRootMotion = value;
        }

        protected virtual void OnAnimatorIK(int layerIndex) => AnimatorIK(layerIndex);

        public event UnityAction<int> AnimatorIK = delegate { };

        protected virtual void OnAnimatorMove()
        {
            if (_applyBuiltinRootMotion && TryGetComponent(out Animator animator))
            {
                animator.ApplyBuiltinRootMotion();
            }

            AnimatorMove();
        }

        public event UnityAction AnimatorMove = delegate { };
    }
}

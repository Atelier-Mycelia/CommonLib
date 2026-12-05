using UnityEngine;

namespace AtMycelia
{
    [AddComponentMenu("")]
    public sealed class CommonLibManager : MonoBehaviour
    {
        private void Awake()
        {
            gameObject.AddComponent<Ticker>();
            gameObject.AddComponent<ApplicationRelay>();
        }
    }
}
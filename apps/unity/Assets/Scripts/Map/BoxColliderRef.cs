using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Gắn trên từng GameObject va chạm của hộp để tra ngược chỉ số hộp trong MapPlacements.boxes.
    /// </summary>
    public sealed class BoxColliderRef : MonoBehaviour
    {
        [SerializeField] private int boxIndex;

        public int BoxIndex => boxIndex;

        internal void Initialize(int index)
        {
            boxIndex = index;
        }
    }
}

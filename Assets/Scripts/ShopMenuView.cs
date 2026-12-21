using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Shop Menu View")]
    public sealed class ShopMenuView : MonoBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private GameObject panel;
        [SerializeField] private Text balance;
        [SerializeField] private Text feedback;
        [SerializeField] private Button leaveButton;
        [SerializeField] private GameObject emptyMessage;
        [SerializeField] private GameMenuShopRow rowTemplate;
        [SerializeField] private RectTransform content;
        [SerializeField] private ScrollRect scroll;

        public GameObject Root => root;
        public GameObject Panel => panel;
        public Text Balance => balance;
        public Text Feedback => feedback;
        public Button LeaveButton => leaveButton;
        public GameObject EmptyMessage => emptyMessage;
        public GameMenuShopRow RowTemplate => rowTemplate;
        public RectTransform Content => content;
        public ScrollRect Scroll => scroll;

        private void Awake() => SetVisible(false);

        public List<GameMenuShopRow> GetRows()
        {
            List<GameMenuShopRow> rows = new List<GameMenuShopRow>();
            if (content != null)
                foreach (GameMenuShopRow row in content.GetComponentsInChildren<GameMenuShopRow>(true))
                    if (row != rowTemplate)
                        rows.Add(row);
            return rows;
        }

        public void SetVisible(bool visible)
        {
            if (root != null)
                root.SetActive(visible);
        }
    }
}

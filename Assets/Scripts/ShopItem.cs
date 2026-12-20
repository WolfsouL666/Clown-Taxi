using UnityEngine;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Shop Item")]
    public sealed class ShopItem : MonoBehaviour
    {
        public enum InstallationAnchor
        {
            None,
            Interior,
            Taxi,
            RearSeatTop,
            DashboardTop,
            RearViewMirror
        }

        [SerializeField] private string displayName = "Shop Item";
        [SerializeField, TextArea] private string description;
        [SerializeField, Min(0f)] private float price;
        [Header("Upgrades")]
        [SerializeField, Min(0f)] private float speedMultiplier = 1f;
        [SerializeField, Min(0f)] private float accelerationMultiplier = 1f;
        [SerializeField] private int comfortBonus;
        [SerializeField, Min(0f)] private float collisionPenaltyMultiplier = 1f;
        [SerializeField] private float rideQualityBonus;

        [SerializeField] private int FavorPoints = 1; //eilaf added
        //[SerializeField, Min(0f)] private float Energypoints = 0f; //eilaf added
        [SerializeField] private FavorManager favor; //eilaf added
        //adding energy here

        [Header("Installation")]
        [SerializeField] private InstallationAnchor installationAnchor = InstallationAnchor.Interior;
        [SerializeField] private Vector3 localPosition;
        [SerializeField] private Vector3 localEulerAngles;
        [SerializeField] private Vector3 localScale = Vector3.one;

        public string DisplayName => displayName;
        public int FavorAddition => FavorPoints; // eilaf added
        public string Description => description;
        public decimal Price => float.IsNaN(price) || float.IsInfinity(price) ? 0m : decimal.Round((decimal)Mathf.Clamp(price, 0f, 1e12f), 2);
        public float SpeedMultiplier => speedMultiplier;
        public float AccelerationMultiplier => accelerationMultiplier;
        public int ComfortBonus => comfortBonus;
        public float CollisionPenaltyMultiplier => collisionPenaltyMultiplier;
        public float RideQualityBonus => rideQualityBonus;

        public GameObject Install(TaxiController taxi)
        {
            if (installationAnchor == InstallationAnchor.None || taxi == null)
                return null;
            Transform parent = installationAnchor == InstallationAnchor.Taxi ? taxi.transform :
                taxi.InteriorRoot != null ? taxi.InteriorRoot.transform : null;
            if (parent == null)
                return null;
            Vector3 anchor = Vector3.zero;
            Transform target = null;
            switch (installationAnchor)
            {
                case InstallationAnchor.RearSeatTop:
                    target = parent.Find("Seats/Rear Bench Base");
                    anchor = target != null ? parent.InverseTransformPoint(target.TransformPoint(Vector3.up * 0.5f)) : new Vector3(0f, 0.76f, -1.15f);
                    break;
                case InstallationAnchor.DashboardTop:
                    target = parent.Find("Front/Dashboard Top");
                    anchor = target != null ? parent.InverseTransformPoint(target.TransformPoint(Vector3.up * 0.5f)) : new Vector3(0f, 1.27f, 1.48f);
                    break;
                case InstallationAnchor.RearViewMirror:
                    target = parent.Find("Front/Rear View Mirror");
                    anchor = target != null ? parent.InverseTransformPoint(target.position) : new Vector3(0.3f, 1.8f, 1.42f);
                    break;
            }
            ShopItem installed = Instantiate(this, parent, false);
            installed.name = displayName;
            installed.transform.localPosition = anchor + localPosition;
            installed.transform.localRotation = Quaternion.Euler(localEulerAngles);
            installed.transform.localScale = localScale;
            return installed.gameObject;
        }
    }
}

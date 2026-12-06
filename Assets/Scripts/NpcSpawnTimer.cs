using UnityEngine;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/NPC Spawn Timer")]
    [DefaultExecutionOrder(-100)]
    public sealed class NpcSpawnTimer : MonoBehaviour
    {
        [Tooltip("Requires a separate, active external host GameObject. The scene target cannot be this host or an ancestor of it. Assign a scene target OR a prefab and spawn point.")]
        [SerializeField] private PassengerNpc target;
        [Tooltip("Used only when no scene target is assigned. One instance is spawned at a time, without a parent.")]
        [SerializeField] private PassengerNpc prefab;
        [SerializeField] private Transform spawnPoint;
        [Tooltip("Inclusive start hour. A start later than the end wraps over midnight; equal hours mean all day.")]
        [SerializeField, Range(0f, 24f)] private float startHour = 20f;
        [Tooltip("Exclusive end hour.")]
        [SerializeField, Range(0f, 24f)] private float endHour = 24f;
        [SerializeField] private bool onlyAtNight;

        private PassengerNpc spawnedNpc;
        private bool loggedInvalidTarget;
        public bool IsAvailable { get; private set; }

        private void OnValidate()
        {
            startHour = Mathf.Clamp(startHour, 0f, 24f);
            endHour = Mathf.Clamp(endHour, 0f, 24f);
            ValidateTarget();
        }

        private bool ValidateTarget()
        {
            if (target == null)
                return true;
            if (target.gameObject.scene.IsValid() && !transform.IsChildOf(target.transform))
                return true;
            if (!loggedInvalidTarget)
            {
                Debug.LogError("NpcSpawnTimer requires a scene PassengerNpc target that is not its host GameObject or an ancestor of its host. Place the timer on a separate active external GameObject.", this);
                loggedInvalidTarget = true;
            }
            return false;
        }

        private void Start()
        {
            UpdateAvailability();
        }

        public void RefreshAvailability()
        {
            if (isActiveAndEnabled)
                UpdateAvailability();
        }

        private void Update()
        {
            if (!GameMenu.IsPlaying)
                return;
            UpdateAvailability();
        }

        private void UpdateAvailability()
        {
            if (!ValidateTarget())
                return;

            DayNightSystem clock = DayNightSystem.Instance;
            bool available = false;
            if (GameMenu.IsPlaying && clock != null && clock.HasStarted && !DayNightSystem.IsResting)
            {
                float hour = clock.CurrentHour;
                available = startHour == endHour || (startHour < endHour
                    ? hour >= startHour && hour < endHour
                    : hour >= startHour || hour < endHour);
                available = available && (!onlyAtNight || clock.IsNight);
            }

            PassengerNpc npc = target != null ? target : spawnedNpc;
            IsAvailable = available;
            if (npc != null)
            {
                if (!npc.BindSpawnTimer(this))
                    return;
                if (npc.IsCollected)
                    return;
                if (npc.IsAfterDelivery)
                {
                    bool active = available || npc.IsInsideBuilding;
                    if (npc.gameObject.activeSelf != active)
                        npc.gameObject.SetActive(active);
                    return;
                }
                NpcInteraction interaction = npc.GetComponentInChildren<NpcInteraction>(true);
                if (interaction != null && interaction.IsInteracting)
                    return;

                if (target != null)
                {
                    if (target.gameObject.activeSelf != available)
                        target.gameObject.SetActive(available);
                    return;
                }

                if (!available)
                {
                    Destroy(spawnedNpc.gameObject);
                    spawnedNpc = null;
                }
                else if (!spawnedNpc.gameObject.activeSelf)
                    spawnedNpc.gameObject.SetActive(true);
                return;
            }

            if (available && target == null && prefab != null && spawnPoint != null)
            {
                spawnedNpc = Instantiate(prefab, spawnPoint.position, spawnPoint.rotation, null);
                spawnedNpc.BindSpawnTimer(this);
                spawnedNpc.gameObject.SetActive(true);
            }
        }

        private void OnDestroy()
        {
            if (spawnedNpc == null || spawnedNpc.IsCollected)
                return;
            NpcInteraction interaction = spawnedNpc.GetComponentInChildren<NpcInteraction>(true);
            if (interaction == null || !interaction.IsInteracting)
                Destroy(spawnedNpc.gameObject);
        }
    }
}

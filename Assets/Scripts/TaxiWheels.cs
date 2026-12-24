using UnityEngine;

namespace ClownTaxi.Runtime
{
    /// <summary>Rolls the taxi's wheels with the distance driven and turns the front pair with the car.</summary>
    public sealed class TaxiWheels : MonoBehaviour
    {
        [SerializeField] private Transform[] frontWheels;
        [SerializeField] private Transform[] rearWheels;
        [SerializeField, Min(0.05f)] private float wheelRadius = 0.32f;
        [SerializeField, Min(0.1f)] private float wheelbase = 1.74f;
        [SerializeField, Range(0f, 45f)] private float maxSteerAngle = 28f;

        private Vector3 lastPosition;
        private float lastHeading;
        private float roll;
        private float steer;

        private void OnEnable()
        {
            lastPosition = transform.position;
            lastHeading = transform.eulerAngles.y;
        }

        private void LateUpdate()
        {
            float distance = Vector3.Dot(transform.position - lastPosition, transform.forward);
            float turn = Mathf.DeltaAngle(lastHeading, transform.eulerAngles.y);
            lastPosition = transform.position;
            lastHeading = transform.eulerAngles.y;
            if (Mathf.Abs(distance) > 5f || Time.deltaTime <= 0f)
                return;

            roll = Mathf.Repeat(roll + distance / wheelRadius * Mathf.Rad2Deg, 360f);
            float target = Mathf.Abs(distance) < 0.0005f ? steer
                : Mathf.Clamp(Mathf.Atan(turn * Mathf.Deg2Rad * wheelbase / distance) * Mathf.Rad2Deg, -maxSteerAngle, maxSteerAngle);
            steer = Mathf.Lerp(steer, target, 1f - Mathf.Exp(-10f * Time.deltaTime));

            Apply(frontWheels, Quaternion.Euler(0f, steer, 0f) * Quaternion.Euler(roll, 0f, 0f));
            Apply(rearWheels, Quaternion.Euler(roll, 0f, 0f));
        }

        private static void Apply(Transform[] wheels, Quaternion rotation)
        {
            if (wheels == null)
                return;
            foreach (Transform wheel in wheels)
                if (wheel != null)
                    wheel.localRotation = rotation;
        }
    }
}

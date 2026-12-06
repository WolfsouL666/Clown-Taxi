using UnityEngine;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Passenger Dialogue")]
    public sealed class PassengerDialogue : MonoBehaviour
    {
        [SerializeField, TextArea(2, 6)] private string[] lines = { "place holder" };
        [SerializeField, Min(0f)] private float startDelay = 1f;
        [SerializeField, Min(0.1f)] private float lineDuration = 5f;
        [SerializeField, Min(0f)] private float pauseBetweenLines = 4f;
        [SerializeField] private bool loop;

        private int nextLine;
        private float remainingTime;
        private bool playing;

        public string CurrentLine { get; private set; }

        public void BeginRide()
        {
            nextLine = 0;
            remainingTime = Mathf.Max(0f, startDelay);
            CurrentLine = null;
            playing = true;
        }

        public void EndRide()
        {
            playing = false;
            CurrentLine = null;
        }

        public void Tick(float deltaTime)
        {
            if (!playing || !isActiveAndEnabled)
                return;

            remainingTime -= deltaTime;
            if (remainingTime > 0f)
                return;

            if (CurrentLine != null)
            {
                CurrentLine = null;
                remainingTime = Mathf.Max(0f, pauseBetweenLines);
                return;
            }

            if (lines != null)
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    if (nextLine >= lines.Length)
                    {
                        if (!loop)
                            break;
                        nextLine = 0;
                    }

                    string line = lines[nextLine++];
                    if (string.IsNullOrWhiteSpace(line))
                        continue;

                    CurrentLine = line;
                    remainingTime = Mathf.Max(0.1f, lineDuration);
                    return;
                }
            }

            EndRide();
        }

        private void OnDisable()
        {
            EndRide();
        }
    }
}

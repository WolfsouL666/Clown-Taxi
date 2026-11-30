using UnityEngine;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Passenger Dialogue")]
    public sealed class PassengerDialogue : MonoBehaviour
    {
        [SerializeField, TextArea(2, 6)] private string[] lines = { "place holder" };
        [SerializeField, TextArea(2, 6)] private string[] linesAtFavor25;
        [SerializeField, TextArea(2, 6)] private string[] linesAtFavor50;
        [SerializeField, TextArea(2, 6)] private string[] linesAtFavor100;
        [SerializeField, Min(0f)] private float startDelay = 1f;
        [SerializeField, Min(0.1f)] private float lineDuration = 5f;
        [SerializeField, Min(0f)] private float pauseBetweenLines = 4f;
        [SerializeField] private bool loop;

        private int nextLine;
        private float remainingTime;
        private bool playing;
        private string[] activeLines;

        public string CurrentLine { get; private set; }

        private static bool HasAnyLine(string[] set)
        {
            if (set == null)
                return false;
            foreach (string line in set)
            {
                if (!string.IsNullOrWhiteSpace(line))
                    return true;
            }
            return false;
        }

        private string[] SelectLines()
        {
            int favor = FavorManager.Instance != null ? FavorManager.Instance.CurrentFavor : 0;
            if (favor >= 100 && HasAnyLine(linesAtFavor100))
                return linesAtFavor100;
            if (favor >= 50 && HasAnyLine(linesAtFavor50))
                return linesAtFavor50;
            if (favor >= 25 && HasAnyLine(linesAtFavor25))
                return linesAtFavor25;
            return lines;
        }

        public void BeginRide()
        {
            activeLines = SelectLines();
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

            if (activeLines != null)
            {
                for (int i = 0; i < activeLines.Length; i++)
                {
                    if (nextLine >= activeLines.Length)
                    {
                        if (!loop)
                            break;
                        nextLine = 0;
                    }

                    string line = activeLines[nextLine++];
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

using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AshenPaw.TestStage
{
    public sealed class MovementCourse : MonoBehaviour
    {
        [SerializeField] private PlayerMovement player;
        [SerializeField] private float startX;
        [SerializeField] private Vector2 startHeights = new Vector2(-10f, 30f);
        [SerializeField] private float finishX = 100f;
        [SerializeField] private Vector2 finishHeights = new Vector2(-10f, 30f);
        [SerializeField] private Vector3[] checkpoints = Array.Empty<Vector3>();

        private Rigidbody2D body;
        private PlayerHealth health;
        private string recordKey;
        private int lastMilliseconds = -1, bestMilliseconds = -1;
        private int nextCheckpoint;
        private bool hasSample, finished;
        private Vector2 previousPosition;
        private double previousTime, startedAt;
        private GUIStyle captionStyle, clockStyle, recordStyle;

        public bool IsRunning { get; private set; }
        public double ElapsedSeconds => IsRunning
            ? Math.Max(0, Time.timeAsDouble - startedAt)
            : finished ? LastSeconds : 0;
        public double LastSeconds => lastMilliseconds < 0 ? -1 : lastMilliseconds / 1000.0;
        public double BestSeconds => bestMilliseconds < 0 ? -1 : bestMilliseconds / 1000.0;

        public void Configure(PlayerMovement player, float startX, float finishX, Vector2 startHeights,
            Vector2 finishHeights, params Vector3[] checkpoints)
        {
            this.player = player;
            this.startX = startX;
            this.finishX = finishX;
            this.startHeights = startHeights;
            this.finishHeights = finishHeights;
            this.checkpoints = checkpoints;
        }

        private void Start()
        {
            if (player == null)
            {
                foreach (var candidate in FindObjectsByType<PlayerMovement>())
                {
                    if (candidate.gameObject.scene != gameObject.scene) continue;
                    player = candidate;
                    break;
                }
            }
            if (player != null)
            {
                player.TryGetComponent(out body);
                player.TryGetComponent(out health);
            }

            recordKey = "MovementCourse.v8." + gameObject.scene.name;
            lastMilliseconds = PlayerPrefs.GetInt(recordKey + ".Last", -1);
            bestMilliseconds = PlayerPrefs.GetInt(recordKey + ".Best", -1);
        }

        public static void ResetFor(PlayerMovement player)
        {
            foreach (var enemy in FindObjectsByType<TestEnemy>())
            {
                if (enemy.gameObject.scene == player.gameObject.scene && enemy.LevelsUp)
                    enemy.ResetAfterPlayerDeath();
            }
            foreach (var course in FindObjectsByType<MovementCourse>())
            {
                if (course.gameObject.scene != player.gameObject.scene) continue;
                if (course.player == null || course.player == player)
                {
                    course.ResetRun();
                    foreach (var enemy in course.GetComponentsInChildren<TestEnemy>())
                        enemy.ResetAfterPlayerDeath();
                }
            }
        }

        public void ResetRun()
        {
            IsRunning = false;
            finished = false;
            hasSample = false;
            nextCheckpoint = 0;
        }

        private void Update()
        {
            if ((!IsRunning && !finished) || body == null || body.position.x < startX
                || PauseMenu.BlocksGameplayInput || (health != null && health.BlocksActions)) return;
            if (Keyboard.current?.rKey.wasPressedThisFrame == true)
                player.Respawn();
        }

        private void FixedUpdate()
        {
            if (body == null || finishX <= startX) return;
            if (health != null && health.BlocksActions)
            {
                hasSample = false;
                return;
            }

            Vector2 position = body.position;
            if (position.x < startX && (IsRunning || finished))
                ResetRun();

            double time = Time.fixedTimeAsDouble;
            if (hasSample && position.x > previousPosition.x)
            {
                if (CrossesGate(previousPosition, position, startX, startHeights, out float start))
                {
                    startedAt = previousTime + (time - previousTime) * start;
                    IsRunning = true;
                    finished = false;
                    nextCheckpoint = 0;
                }
                if (IsRunning)
                {
                    while (nextCheckpoint < checkpoints.Length)
                    {
                        Vector3 gate = checkpoints[nextCheckpoint];
                        if (!CrossesGate(previousPosition, position, gate.x, new Vector2(gate.y, gate.z), out _)) break;
                        nextCheckpoint++;
                    }
                    if (nextCheckpoint == checkpoints.Length
                        && CrossesGate(previousPosition, position, finishX, finishHeights, out float finish))
                        RecordFinish(previousTime + (time - previousTime) * finish);
                }
            }

            previousPosition = position;
            previousTime = time;
            hasSample = true;
        }

        private static bool CrossesGate(Vector2 from, Vector2 to, float x, Vector2 heights, out float progress)
        {
            progress = 0f;
            if (from.x >= x || to.x < x) return false;

            progress = (x - from.x) / (to.x - from.x);
            float y = Mathf.Lerp(from.y, to.y, progress);
            return y >= heights.x && y <= heights.y;
        }

        private void RecordFinish(double time)
        {
            int milliseconds = ToMilliseconds(time - startedAt);
            lastMilliseconds = milliseconds;
            if (bestMilliseconds < 0 || milliseconds < bestMilliseconds)
                bestMilliseconds = milliseconds;

            PlayerPrefs.SetInt(recordKey + ".Last", lastMilliseconds);
            PlayerPrefs.SetInt(recordKey + ".Best", bestMilliseconds);
            PlayerPrefs.Save();

            IsRunning = false;
            finished = true;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || body == null || PauseMenu.BlocksGameplayInput
                || health != null && health.BlocksActions || !IsRunning && !finished && body.position.x < startX - 10f)
                return;

            if (clockStyle == null)
            {
                captionStyle = new GUIStyle(GUIStyle.none)
                {
                    font = UiTheme.HudFont, fontSize = 14, alignment = TextAnchor.MiddleCenter
                };
                captionStyle.normal.textColor = UiTheme.Gold;
                clockStyle = new GUIStyle(captionStyle) { font = UiTheme.DebugFont, fontSize = 28 };
                clockStyle.normal.textColor = UiTheme.Ivory;
                recordStyle = new GUIStyle(captionStyle) { fontSize = 16 };
                recordStyle.normal.textColor = UiTheme.Ivory;
            }

            float scale = PlayerDebug.ScaleFor(Screen.width, Screen.height);
            var matrix = GUI.matrix;
            var color = GUI.color;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, Vector3.one * scale);

            const float width = 286f;
            var panel = new Rect(Screen.width / scale - width - 16f, 16f, width, 86f);
            GUI.color = new Color(UiTheme.Surface.r, UiTheme.Surface.g, UiTheme.Surface.b, 0.92f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = UiTheme.Gold;
            GUI.DrawTexture(new Rect(panel.x, panel.y, width, 1f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(panel.x, panel.y + 5f, width, 20f), "COURSE", captionStyle);
            GUI.Label(new Rect(panel.x, panel.y + 23f, width, 36f), FormatTime(ToMilliseconds(ElapsedSeconds)), clockStyle);
            GUI.Label(new Rect(panel.x, panel.y + 60f, width * 0.5f, 20f), "Last  " + FormatTime(lastMilliseconds), recordStyle);
            GUI.Label(new Rect(panel.center.x, panel.y + 60f, width * 0.5f, 20f), "Best  " + FormatTime(bestMilliseconds), recordStyle);

            GUI.matrix = matrix;
            GUI.color = color;
        }

        private static int ToMilliseconds(double seconds)
            => (int)Math.Clamp(Math.Round(seconds * 1000), 0, int.MaxValue);

        private static string FormatTime(int milliseconds)
            => milliseconds < 0 ? "--:--.---" : $"{milliseconds / 60000:00}:{milliseconds / 1000 % 60:00}.{milliseconds % 1000:000}";
    }
}

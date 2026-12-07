using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.AI
{
    /// <summary>
    /// Debug view of what monsters are doing about the player, drawn in the Game view:
    ///   - red line from each monster that is tracking the player to the player, with the distance;
    ///   - yellow line from each monster that has lost the player (searching, or in the grace period before it
    ///     searches) to the point it is investigating, with the distance to that point.
    /// Under the distance: the monster's state, and "waiting for path" while its NavMeshAgent has no path yet.
    /// Wandering and dead monsters draw nothing. Put it on any object in the scene (e.g. Level Setup); the
    /// toggle key turns it on and off while playing.
    /// </summary>
    public class MonsterDebugLines : MonoBehaviour
    {
        [Tooltip("Draw the lines and distances.")]
        [SerializeField] private bool show = true;
        [Tooltip("Key that turns the lines on and off while playing.")]
        [SerializeField] private Key toggleKey = Key.F3;
        [SerializeField] private Color trackingColor = new Color(1f, 0.15f, 0.1f);
        [SerializeField] private Color investigatingColor = new Color(1f, 0.85f, 0.1f);
        [Tooltip("Line width (m).")]
        [SerializeField, Min(0.005f)] private float lineWidth = 0.05f;
        [Tooltip("Height above the feet the lines are drawn at (m).")]
        [SerializeField] private float lineHeight = 1.2f;
        [SerializeField, Min(6)] private int fontSize = 14;
        [Tooltip("How often the list of monsters is refreshed (s), to pick up newly spawned ones.")]
        [SerializeField, Min(0.1f)] private float rescanInterval = 1f;

        private struct Label
        {
            public Vector3 worldPosition;
            public string text;
            public Color color;
        }

        private readonly List<MonsterAI> monsters = new List<MonsterAI>();
        private readonly List<LineRenderer> linePool = new List<LineRenderer>();
        private readonly List<Label> labels = new List<Label>();
        private Material lineMaterial;
        private GUIStyle labelStyle;
        private float nextRescanTime;

        private void OnDisable()
        {
            HideLinesFrom(0);
            labels.Clear();
        }

        private void OnDestroy()
        {
            foreach (LineRenderer line in linePool)
            {
                if (line != null)
                {
                    Destroy(line.gameObject);
                }
            }
            if (lineMaterial != null)
            {
                Destroy(lineMaterial);
            }
        }

        private void LateUpdate()
        {
            if (Keyboard.current != null && toggleKey != Key.None && Keyboard.current[toggleKey].wasPressedThisFrame)
            {
                show = !show;
            }

            labels.Clear();
            if (!show)
            {
                HideLinesFrom(0);
                return;
            }

            if (Time.time >= nextRescanTime)
            {
                nextRescanTime = Time.time + rescanInterval;
                monsters.Clear();
                monsters.AddRange(FindObjectsByType<MonsterAI>(FindObjectsInactive.Exclude));
            }

            int used = 0;
            Vector3 lift = Vector3.up * lineHeight;
            foreach (MonsterAI monster in monsters)
            {
                if (monster == null || !monster.isActiveAndEnabled || monster.Player == null)
                {
                    continue;
                }

                MonsterState state = monster.CurrentState;
                if (state == MonsterState.Wander || state == MonsterState.Dead)
                {
                    continue;
                }

                Vector3 from = monster.transform.position;
                Vector3 to;
                Color color;
                if (monster.IsTrackingPlayer)
                {
                    to = monster.Player.position;
                    color = trackingColor;
                }
                else
                {
                    to = monster.InvestigationPoint;
                    color = investigatingColor;
                }

                LineRenderer line = GetLine(used++);
                line.startColor = color;
                line.endColor = color;
                line.startWidth = lineWidth;
                line.endWidth = lineWidth;
                line.SetPosition(0, from + lift);
                line.SetPosition(1, to + lift);

                labels.Add(new Label
                {
                    worldPosition = Vector3.Lerp(from, to, 0.5f) + lift,
                    text = Vector3.Distance(from, to).ToString("0.0") + " m\n" + state
                           + (monster.IsWaitingForPath ? ", waiting for path" : ""),
                    color = color,
                });
            }

            HideLinesFrom(used);
        }

        private void OnGUI()
        {
            Camera cam = Camera.main;
            if (!show || cam == null || labels.Count == 0)
            {
                return;
            }

            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            }
            labelStyle.fontSize = fontSize;

            foreach (Label label in labels)
            {
                Vector3 screen = cam.WorldToScreenPoint(label.worldPosition);
                if (screen.z <= 0f)
                {
                    continue; // behind the camera
                }

                var rect = new Rect(screen.x - 110f, Screen.height - screen.y - 22f, 220f, 44f);
                // A dark copy behind the text keeps it readable on any background.
                labelStyle.normal.textColor = Color.black;
                GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), label.text, labelStyle);
                labelStyle.normal.textColor = label.color;
                GUI.Label(rect, label.text, labelStyle);
            }
        }

        private LineRenderer GetLine(int index)
        {
            while (linePool.Count <= index)
            {
                if (lineMaterial == null)
                {
                    lineMaterial = new Material(Shader.Find("Sprites/Default"));
                }

                var go = new GameObject($"Monster Debug Line {linePool.Count}");
                go.transform.SetParent(transform, false);
                var line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = lineMaterial;
                line.positionCount = 2;
                line.useWorldSpace = true;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.numCapVertices = 2;
                linePool.Add(line);
            }

            LineRenderer result = linePool[index];
            if (!result.gameObject.activeSelf)
            {
                result.gameObject.SetActive(true);
            }
            return result;
        }

        private void HideLinesFrom(int index)
        {
            for (int i = index; i < linePool.Count; i++)
            {
                if (linePool[i] != null && linePool[i].gameObject.activeSelf)
                {
                    linePool[i].gameObject.SetActive(false);
                }
            }
        }
    }
}

namespace Utils.InGameDebug
{
    using UnityEngine;

    public class DebugWorldPosWindow : MonoBehaviour
    {
        public Transform target;

        private Rect windowRect = new (10, 10, 260, 120);
        private readonly GUIContent coordinates = new();
        private GUI.WindowFunction drawWindow;
        private float nextRefresh;

        private void Awake()
        {
            useGUILayout = false;
            drawWindow = DrawWindow;
        }

        void OnGUI()
        {
            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 0.1f;
                if (target)
                {
                    Vector3 p = target.position;
                    coordinates.text = $"World Pos:\nX: {p.x:F2}\nY: {p.y:F2}\nZ: {p.z:F2}";
                }
                else
                    coordinates.text = "No target assigned";
            }

            windowRect = GUI.Window(10, windowRect, drawWindow, "Debug");
        }

        void DrawWindow(int id)
        {
            GUI.Label(new Rect(10, 22, 240, 90), coordinates);
            GUI.DragWindow();
        }
    }
}

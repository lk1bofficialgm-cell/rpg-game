using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Embervale
{
    /// <summary>
    /// One place for every control. Works with the new Input System, the old Input Manager, or both,
    /// so the project runs whichever one Unity has switched on. Keyboard + mouse and gamepad.
    /// </summary>
    public static class GameInput
    {
        public static float MouseSensitivity = 0.11f;   // degrees per pixel
        public static float StickSensitivity = 170f;    // degrees per second
        public static bool UsingGamepad { get; private set; }
        public static bool InvertY;

#if ENABLE_INPUT_SYSTEM
        static Keyboard K => Keyboard.current;
        static Mouse M => Mouse.current;
        static Gamepad G => Gamepad.current;
        static bool KDown(Key k) => K != null && K[k].wasPressedThisFrame;
        static bool KHeld(Key k) => K != null && K[k].isPressed;
#endif

        /// <summary>movement, x = right, y = forward, length 0..1</summary>
        public static Vector2 Move
        {
            get
            {
                Vector2 v = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
                if (K != null)
                {
                    if (KHeld(Key.W) || KHeld(Key.UpArrow)) v.y += 1;
                    if (KHeld(Key.S) || KHeld(Key.DownArrow)) v.y -= 1;
                    if (KHeld(Key.D) || KHeld(Key.RightArrow)) v.x += 1;
                    if (KHeld(Key.A) || KHeld(Key.LeftArrow)) v.x -= 1;
                }
                if (G != null)
                {
                    Vector2 s = G.leftStick.ReadValue();
                    if (s.sqrMagnitude > 0.04f) { v = s; UsingGamepad = true; }
                }
#elif ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) v.y += 1;
                if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) v.y -= 1;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) v.x += 1;
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) v.x -= 1;
#endif
                return Vector2.ClampMagnitude(v, 1f);
            }
        }

        /// <summary>camera turn this frame in degrees (x = yaw, y = pitch)</summary>
        public static Vector2 Look
        {
            get
            {
                Vector2 v = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
                if (M != null) v += M.delta.ReadValue() * MouseSensitivity;
                if (G != null)
                {
                    Vector2 s = G.rightStick.ReadValue();
                    if (s.sqrMagnitude > 0.02f) { v += s * StickSensitivity * Time.unscaledDeltaTime; UsingGamepad = true; }
                }
#elif ENABLE_LEGACY_INPUT_MANAGER
                v += new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * MouseSensitivity * 10f;
#endif
                if (InvertY) v.y = -v.y;
                return v;
            }
        }

        public static float Zoom
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                if (M == null) return 0f;
                float y = M.scroll.ReadValue().y;
                return Mathf.Abs(y) > 10f ? y / 120f : y;   // older Input System gives 120 per notch, newer gives 1
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.mouseScrollDelta.y;
#else
                return 0f;
#endif
            }
        }

#if ENABLE_INPUT_SYSTEM
        static bool Pad(System.Func<Gamepad, bool> f) { if (G != null && f(G)) { UsingGamepad = true; return true; } return false; }
        static bool MouseDown(int b)
        {
            if (M == null) return false;
            bool d = b == 0 ? M.leftButton.wasPressedThisFrame : b == 1 ? M.rightButton.wasPressedThisFrame : M.middleButton.wasPressedThisFrame;
            if (d) UsingGamepad = false;
            return d;
        }
        public static bool Light => MouseDown(0) || KDown(Key.J) || Pad(g => g.rightShoulder.wasPressedThisFrame);
        public static bool Heavy => MouseDown(1) || KDown(Key.K) || Pad(g => g.rightTrigger.wasPressedThisFrame);
        public static bool Special => KDown(Key.F) || Pad(g => g.buttonNorth.wasPressedThisFrame);
        public static bool Roll => KDown(Key.Space) || Pad(g => g.buttonEast.wasPressedThisFrame);
        public static bool Interact => KDown(Key.E) || Pad(g => g.buttonSouth.wasPressedThisFrame);
        public static bool Flask => KDown(Key.R) || Pad(g => g.buttonWest.wasPressedThisFrame);
        public static bool LockOn => KDown(Key.Tab) || MouseDown(2) || KDown(Key.Q) || Pad(g => g.rightStickButton.wasPressedThisFrame);
        public static bool Pause => KDown(Key.Escape) || Pad(g => g.startButton.wasPressedThisFrame);
        public static bool Back => KDown(Key.Escape) || KDown(Key.E) || Pad(g => g.buttonEast.wasPressedThisFrame || g.buttonSouth.wasPressedThisFrame);
        public static bool Help => KDown(Key.F1) || Pad(g => g.selectButton.wasPressedThisFrame);
        public static bool BlockHeld => KHeld(Key.LeftCtrl) || KHeld(Key.C) || (G != null && G.leftShoulder.isPressed);
        public static bool SprintHeld => KHeld(Key.LeftShift) || (G != null && (G.leftStickButton.isPressed || G.leftTrigger.isPressed));
        public static int Choice
        {
            get
            {
                if (KDown(Key.Digit1) || KDown(Key.Numpad1) || Pad(g => g.dpad.up.wasPressedThisFrame)) return 1;
                if (KDown(Key.Digit2) || KDown(Key.Numpad2) || Pad(g => g.dpad.right.wasPressedThisFrame)) return 2;
                if (KDown(Key.Digit3) || KDown(Key.Numpad3) || Pad(g => g.dpad.down.wasPressedThisFrame)) return 3;
                return 0;
            }
        }
        /// <summary>menu steps this frame: -1, 0 or +1 (x = left/right, y = up/down with up = -1)</summary>
        public static int NavX => (KDown(Key.RightArrow) || KDown(Key.D) || Pad(g => g.dpad.right.wasPressedThisFrame) ? 1 : 0)
                                - (KDown(Key.LeftArrow) || KDown(Key.A) || Pad(g => g.dpad.left.wasPressedThisFrame) ? 1 : 0);
        public static int NavY => (KDown(Key.DownArrow) || KDown(Key.S) || Pad(g => g.dpad.down.wasPressedThisFrame) ? 1 : 0)
                                - (KDown(Key.UpArrow) || KDown(Key.W) || Pad(g => g.dpad.up.wasPressedThisFrame) ? 1 : 0);
        /// <summary>on the title screen: wipe the save and start over</summary>
        public static bool NewGame => KDown(Key.Delete) || KDown(Key.Backspace) || KDown(Key.N) || Pad(g => g.buttonNorth.wasPressedThisFrame);
        public static bool AnyKey
        {
            get
            {
                if (K != null && K.anyKey.wasPressedThisFrame) return true;
                if (M != null && (M.leftButton.wasPressedThisFrame || M.rightButton.wasPressedThisFrame)) return true;
                if (G != null && (G.buttonSouth.wasPressedThisFrame || G.startButton.wasPressedThisFrame)) { UsingGamepad = true; return true; }
                return false;
            }
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        public static bool Light => Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.J);
        public static bool Heavy => Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.K);
        public static bool Special => Input.GetKeyDown(KeyCode.F);
        public static bool Roll => Input.GetKeyDown(KeyCode.Space);
        public static bool Interact => Input.GetKeyDown(KeyCode.E);
        public static bool Flask => Input.GetKeyDown(KeyCode.R);
        public static bool LockOn => Input.GetKeyDown(KeyCode.Tab) || Input.GetMouseButtonDown(2) || Input.GetKeyDown(KeyCode.Q);
        public static bool Pause => Input.GetKeyDown(KeyCode.Escape);
        public static bool Back => Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.E);
        public static bool Help => Input.GetKeyDown(KeyCode.F1);
        public static bool BlockHeld => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
        public static bool SprintHeld => Input.GetKey(KeyCode.LeftShift);
        public static int Choice => Input.GetKeyDown(KeyCode.Alpha1) ? 1 : Input.GetKeyDown(KeyCode.Alpha2) ? 2 : Input.GetKeyDown(KeyCode.Alpha3) ? 3 : 0;
        public static int NavX => (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D) ? 1 : 0) - (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A) ? 1 : 0);
        public static int NavY => (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S) ? 1 : 0) - (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W) ? 1 : 0);
        public static bool NewGame => Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace) || Input.GetKeyDown(KeyCode.N);
        public static bool AnyKey => Input.anyKeyDown;
#else
        public static bool Light => false; public static bool Heavy => false; public static bool Special => false;
        public static bool Roll => false; public static bool Interact => false; public static bool Flask => false;
        public static bool LockOn => false; public static bool Pause => false; public static bool Back => false; public static bool Help => false;
        public static bool BlockHeld => false; public static bool SprintHeld => false;
        public static int Choice => 0; public static bool AnyKey => true;
        public static int NavX => 0; public static int NavY => 0; public static bool NewGame => false;
#endif

        public static string Label(string action)
        {
            if (UsingGamepad)
            {
                switch (action)
                {
                    case "interact": return "A";
                    case "light": return "RB";
                    case "heavy": return "RT";
                    case "special": return "Y";
                    case "roll": return "B";
                    case "flask": return "X";
                    case "block": return "LB";
                    case "lock": return "R3";
                    case "back": return "B";
                    case "new": return "Y";
                }
            }
            switch (action)
            {
                case "interact": return "E";
                case "light": return "LMB";
                case "heavy": return "RMB";
                case "special": return "F";
                case "roll": return "Space";
                case "flask": return "R";
                case "block": return "Ctrl";
                case "lock": return "Tab";
                case "back": return "Esc";
                case "new": return "N";
            }
            return action;
        }
    }
}

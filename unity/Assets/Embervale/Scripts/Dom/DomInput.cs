// Unity input → DOM events.
//  - Pointers (mouse, touch, pen) and the wheel come from UI Toolkit's own events, caught at the panel root on the
//    way down: UI Toolkit has already done the hit test, so `event.target` is the element under the pointer (the
//    full-screen <canvas id="c"> when it is over the open 3D view).
//  - Keys are polled from UnityEngine.Input every frame (reliable on desktop and WebGL whether or not anything has
//    focus). If the project is set to the new Input System only, polling throws: one warning is logged and keys
//    are taken from UI Toolkit's KeyDown/KeyUp events instead.
// Unity only.
using System;
using System.Collections.Generic;
using UE = UnityEngine;
using UIE = UnityEngine.UIElements;

namespace Embervale
{
    public static class DomInput
    {
        static UIE.VisualElement root;
        static bool legacyKeys = true, warned;
        /// <summary>True while the last thing the player used was the keyboard (focus rings show only then).</summary>
        static bool keyboardMode;

        internal static void attach(UIE.VisualElement panelRoot)
        {
            root = panelRoot;
            if (root == null) return;
            root.RegisterCallback<UIE.PointerDownEvent>(onDown, UIE.TrickleDown.TrickleDown);
            root.RegisterCallback<UIE.PointerMoveEvent>(onMove, UIE.TrickleDown.TrickleDown);
            root.RegisterCallback<UIE.PointerUpEvent>(onUp, UIE.TrickleDown.TrickleDown);
            root.RegisterCallback<UIE.PointerCancelEvent>(onCancel, UIE.TrickleDown.TrickleDown);
            root.RegisterCallback<UIE.WheelEvent>(onWheel, UIE.TrickleDown.TrickleDown);
            root.RegisterCallback<UIE.FocusInEvent>(onFocusIn, UIE.TrickleDown.TrickleDown);
            root.RegisterCallback<UIE.FocusOutEvent>(onFocusOut, UIE.TrickleDown.TrickleDown);
            root.RegisterCallback<UIE.KeyDownEvent>(onKeyDownEvent, UIE.TrickleDown.TrickleDown);
            root.RegisterCallback<UIE.KeyUpEvent>(onKeyUpEvent, UIE.TrickleDown.TrickleDown);
            root.RegisterCallback<UIE.NavigationMoveEvent>(onNavMove, UIE.TrickleDown.TrickleDown);
        }

        // =============================================================== pointers
        static readonly Dictionary<int, HTMLElement> downOn = new Dictionary<int, HTMLElement>();
        static readonly List<HTMLElement> activeChain = new List<HTMLElement>();
        static readonly PointerEvent moveEvent = new PointerEvent("pointermove");

        static PointerEvent fill(PointerEvent e, UIE.IPointerEvent p)
        {
            e.clientX = p.position.x; e.clientY = p.position.y;
            e.movementX = p.deltaPosition.x; e.movementY = p.deltaPosition.y;
            e.pointerId = p.pointerId;
            e.button = p.button; e.buttons = p.pressedButtons;
            e.pointerType = p.pointerType ?? "mouse";
            e.isPrimary = p.isPrimary; e.pressure = p.pressure;
            e.shiftKey = p.shiftKey; e.ctrlKey = p.ctrlKey; e.altKey = p.altKey; e.metaKey = p.commandKey;
            return e;
        }
        static void setActive(HTMLElement target)
        {
            clearActive();
            for (var n = target; n != null; n = n.parentElement) { n.ve.AddToClassList("is-active"); activeChain.Add(n); }
        }
        static void clearActive()
        {
            for (int i = 0; i < activeChain.Count; i++) activeChain[i].ve.RemoveFromClassList("is-active");
            activeChain.Clear();
        }
        static bool anyDisabled(HTMLElement e)
        {
            for (var n = e; n != null; n = n.parentElement) if (n.disabled) return true;
            return false;
        }

        static void onDown(UIE.PointerDownEvent ev)
        {
            keyboardMode = false;
            var tv = ev.target as UIE.VisualElement;
            if (SelectControl.isOpen && !SelectControl.owns(tv))
            {
                var keep = HTMLElement.of(tv);
                if (keep == null || keep != SelectControl.openFor) SelectControl.close();
            }
            var hit = HTMLElement.of(tv);
            if (hit == null) return;
            if (ev.button == 0) setActive(hit);
            downOn[ev.pointerId] = hit;
            var e = fill(new PointerEvent("pointerdown"), ev);
            DomEvents.dispatch(hit, e);
            // the browser gives a touch to the element it started on until the finger lifts
            if (e.pointerType != "mouse" && DomPointers.capturedBy(e.pointerId) == null && hit.isConnected) DomPointers.capture(hit, e.pointerId);
        }
        static void onMove(UIE.PointerMoveEvent ev)
        {
            var cap = DomPointers.capturedBy(ev.pointerId);
            var target = cap ?? HTMLElement.of(ev.target as UIE.VisualElement);
            if (target == null) return;
            var e = fill(moveEvent, ev);
            e.type = "pointermove"; e.button = -1;
            e.defaultPrevented = false; e.stopped = false; e.stoppedNow = false; e.timeStamp = JS.now();
            DomEvents.dispatch(target, e);
        }
        static void onUp(UIE.PointerUpEvent ev)
        {
            var hit = HTMLElement.of(ev.target as UIE.VisualElement);
            var cap = DomPointers.capturedBy(ev.pointerId);
            var target = cap ?? hit;
            HTMLElement down;
            downOn.TryGetValue(ev.pointerId, out down);
            if (ev.button == 0) { clearActive(); downOn.Remove(ev.pointerId); }
            if (target == null) { DomPointers.end(ev.pointerId); return; }
            var e = fill(new PointerEvent("pointerup"), ev);
            DomEvents.dispatch(target, e);
            DomPointers.end(ev.pointerId);
            if (ev.button == 0 && down != null && hit != null)
            {
                // click goes to the innermost element that holds both the press and the release
                HTMLElement common = null;
                for (var n = down; n != null && common == null; n = n.parentElement) if (n.contains(hit)) common = n;
                if (common != null && common.isConnected && !anyDisabled(common))
                {
                    var c = fill(new PointerEvent("click"), ev);
                    c.button = 0;
                    DomEvents.dispatch(common, c);
                    if (!c.defaultPrevented) clickDefault(common);
                }
            }
            else if (ev.button == 1 || ev.button == 2)
            {
                if (ev.button == 2 && hit != null) DomEvents.dispatch(hit, fill(new PointerEvent("contextmenu"), ev));
            }
        }
        static void onCancel(UIE.PointerCancelEvent ev)
        {
            clearActive(); downOn.Remove(ev.pointerId);
            var target = DomPointers.capturedBy(ev.pointerId) ?? HTMLElement.of(ev.target as UIE.VisualElement);
            if (target != null) DomEvents.dispatch(target, fill(new PointerEvent("pointercancel"), ev));
            DomPointers.end(ev.pointerId);
        }
        /// <summary>What a click does by itself: open a select, send a label's click to its control.</summary>
        static void clickDefault(HTMLElement target)
        {
            for (var n = target; n != null; n = n.parentElement)
            {
                if (n.localName == "select") { SelectControl.toggle(n); return; }
                if (n.localName == "label")
                {
                    string f = n.getAttribute("for");
                    var c = !string.IsNullOrEmpty(f) ? document.getElementById(f) : n.querySelector("input, select, button");
                    if (c != null && !c.contains(target)) c.focus();
                    return;
                }
                if (n.localName == "button" || n.localName == "input") return;
            }
        }
        static void onWheel(UIE.WheelEvent ev)
        {
            var hit = HTMLElement.of(ev.target as UIE.VisualElement);
            if (hit == null) return;
            var e = new WheelEvent("wheel");
            e.clientX = ev.mousePosition.x; e.clientY = ev.mousePosition.y;
            e.shiftKey = ev.shiftKey; e.ctrlKey = ev.ctrlKey; e.altKey = ev.altKey; e.metaKey = ev.commandKey;
            e.deltaX = notch(ev.delta.x); e.deltaY = notch(ev.delta.y);
            DomEvents.dispatch(hit, e);
        }
        /// <summary>
        /// Unity reports one wheel notch as 1 or 3 "lines" depending on version and platform, browsers as about 100
        /// pixels. Bring it to the browser's scale (the game multiplies deltaY by 0.01 per zoom step).
        /// </summary>
        static double notch(double d)
        {
            double a = System.Math.Abs(d);
            if (a < 1e-6) return 0;
            double per = a <= 1.5 ? 1 : a < 10 ? 3 : 100;
            double v = d / per * 100;
            return v > 400 ? 400 : v < -400 ? -400 : v;
        }

        // =============================================================== focus
        static readonly List<HTMLElement> focusChain = new List<HTMLElement>();
        static void onFocusIn(UIE.FocusInEvent ev) { setFocused(HTMLElement.of(ev.target as UIE.VisualElement)); }
        static void onFocusOut(UIE.FocusOutEvent ev)
        {
            var e = HTMLElement.of(ev.target as UIE.VisualElement);
            if (e != null && e == document.focused) setFocused(null);
        }
        static void setFocused(HTMLElement now)
        {
            var old = document.focused;
            if (old == now) return;
            for (int i = 0; i < focusChain.Count; i++) { focusChain[i].ve.RemoveFromClassList("focus-within"); focusChain[i].ve.RemoveFromClassList("focus-visible"); }
            focusChain.Clear();
            document.focused = now;
            if (old != null) DomEvents.dispatch(old, new Event("blur") { bubbles = false, cancelable = false });
            if (now == null) return;
            for (var n = now; n != null; n = n.parentElement) { n.ve.AddToClassList("focus-within"); focusChain.Add(n); }
            if (keyboardMode || now.localName == "input") now.ve.AddToClassList("focus-visible");
            DomEvents.dispatch(now, new Event("focus") { bubbles = false, cancelable = false });
        }

        // =============================================================== keyboard
        sealed class Key
        {
            public UE.KeyCode kc; public string code, key, shifted; public bool held;
            public Key(UE.KeyCode kc, string code, string key, string shifted = null) { this.kc = kc; this.code = code; this.key = key; this.shifted = shifted ?? key; }
        }
        static Key[] keys; static Dictionary<UE.KeyCode, Key> byCode;
        static int heldCount; static Key repeatKey; static double repeatAt; static int blockTabFrame = -10;

        static void buildKeys()
        {
            var l = new List<Key>();
            for (int i = 0; i < 26; i++)
            {
                char c = (char)('a' + i);
                l.Add(new Key(UE.KeyCode.A + i, "Key" + char.ToUpperInvariant(c), c.ToString(), char.ToUpperInvariant(c).ToString()));
            }
            string sym = ")!@#$%^&*(";
            for (int i = 0; i < 10; i++)
            {
                l.Add(new Key(UE.KeyCode.Alpha0 + i, "Digit" + i, i.ToString(), sym[i].ToString()));
                l.Add(new Key(UE.KeyCode.Keypad0 + i, "Numpad" + i, i.ToString()));
            }
            for (int i = 0; i < 12; i++) l.Add(new Key(UE.KeyCode.F1 + i, "F" + (i + 1), "F" + (i + 1)));
            l.Add(new Key(UE.KeyCode.Space, "Space", " "));
            l.Add(new Key(UE.KeyCode.Return, "Enter", "Enter"));
            l.Add(new Key(UE.KeyCode.KeypadEnter, "NumpadEnter", "Enter"));
            l.Add(new Key(UE.KeyCode.Escape, "Escape", "Escape"));
            l.Add(new Key(UE.KeyCode.Tab, "Tab", "Tab"));
            l.Add(new Key(UE.KeyCode.Backspace, "Backspace", "Backspace"));
            l.Add(new Key(UE.KeyCode.Delete, "Delete", "Delete"));
            l.Add(new Key(UE.KeyCode.Insert, "Insert", "Insert"));
            l.Add(new Key(UE.KeyCode.Home, "Home", "Home"));
            l.Add(new Key(UE.KeyCode.End, "End", "End"));
            l.Add(new Key(UE.KeyCode.PageUp, "PageUp", "PageUp"));
            l.Add(new Key(UE.KeyCode.PageDown, "PageDown", "PageDown"));
            l.Add(new Key(UE.KeyCode.UpArrow, "ArrowUp", "ArrowUp"));
            l.Add(new Key(UE.KeyCode.DownArrow, "ArrowDown", "ArrowDown"));
            l.Add(new Key(UE.KeyCode.LeftArrow, "ArrowLeft", "ArrowLeft"));
            l.Add(new Key(UE.KeyCode.RightArrow, "ArrowRight", "ArrowRight"));
            l.Add(new Key(UE.KeyCode.LeftShift, "ShiftLeft", "Shift"));
            l.Add(new Key(UE.KeyCode.RightShift, "ShiftRight", "Shift"));
            l.Add(new Key(UE.KeyCode.LeftControl, "ControlLeft", "Control"));
            l.Add(new Key(UE.KeyCode.RightControl, "ControlRight", "Control"));
            l.Add(new Key(UE.KeyCode.LeftAlt, "AltLeft", "Alt"));
            l.Add(new Key(UE.KeyCode.RightAlt, "AltRight", "Alt"));
            l.Add(new Key(UE.KeyCode.LeftCommand, "MetaLeft", "Meta"));
            l.Add(new Key(UE.KeyCode.RightCommand, "MetaRight", "Meta"));
            l.Add(new Key(UE.KeyCode.CapsLock, "CapsLock", "CapsLock"));
            l.Add(new Key(UE.KeyCode.Minus, "Minus", "-", "_"));
            l.Add(new Key(UE.KeyCode.Equals, "Equal", "=", "+"));
            l.Add(new Key(UE.KeyCode.LeftBracket, "BracketLeft", "[", "{"));
            l.Add(new Key(UE.KeyCode.RightBracket, "BracketRight", "]", "}"));
            l.Add(new Key(UE.KeyCode.Backslash, "Backslash", "\\", "|"));
            l.Add(new Key(UE.KeyCode.Semicolon, "Semicolon", ";", ":"));
            l.Add(new Key(UE.KeyCode.Quote, "Quote", "'", "\""));
            l.Add(new Key(UE.KeyCode.BackQuote, "Backquote", "`", "~"));
            l.Add(new Key(UE.KeyCode.Comma, "Comma", ",", "<"));
            l.Add(new Key(UE.KeyCode.Period, "Period", ".", ">"));
            l.Add(new Key(UE.KeyCode.Slash, "Slash", "/", "?"));
            l.Add(new Key(UE.KeyCode.KeypadPlus, "NumpadAdd", "+"));
            l.Add(new Key(UE.KeyCode.KeypadMinus, "NumpadSubtract", "-"));
            l.Add(new Key(UE.KeyCode.KeypadMultiply, "NumpadMultiply", "*"));
            l.Add(new Key(UE.KeyCode.KeypadDivide, "NumpadDivide", "/"));
            l.Add(new Key(UE.KeyCode.KeypadPeriod, "NumpadDecimal", "."));
            keys = l.ToArray();
            byCode = new Dictionary<UE.KeyCode, Key>();
            foreach (var k in keys) byCode[k.kc] = k;
        }
        static bool held(UE.KeyCode a, UE.KeyCode b) { Key x, y; return (byCode.TryGetValue(a, out x) && x.held) || (byCode.TryGetValue(b, out y) && y.held); }

        /// <summary>Once per frame, before the game's frame callbacks.</summary>
        internal static void update()
        {
            if (keys == null) buildKeys();
            if (!legacyKeys) { repeat(); return; }
            try
            {
                if (UE.Input.anyKeyDown || heldCount > 0)
                {
                    for (int i = 0; i < keys.Length; i++)
                    {
                        var k = keys[i];
                        if (UE.Input.GetKeyDown(k.kc)) keyDown(k, false);
                        if (k.held && !UE.Input.GetKey(k.kc)) keyUp(k);
                    }
                }
            }
            catch (InvalidOperationException)
            {
                legacyKeys = false;
                if (!warned)
                {
                    warned = true;
                    UE.Debug.LogWarning("Embervale: UnityEngine.Input is switched off (Project Settings > Player > Active Input Handling is 'Input System Package (New)'). " +
                        "Keys now come from UI Toolkit events, which only arrive while the game window's UI has keyboard focus. Set Active Input Handling to 'Both' for reliable keys.");
                }
            }
            repeat();
        }
        static void repeat()
        {
            if (repeatKey == null) return;
            if (!repeatKey.held) { repeatKey = null; return; }
            double now = JS.now();
            if (now < repeatAt) return;
            repeatAt = now + 33;
            fireKey("keydown", repeatKey, true);
        }

        static void keyDown(Key k, bool isRepeat)
        {
            keyboardMode = true;
            if (!k.held) { k.held = true; heldCount++; }
            else isRepeat = true;
            if (!isRepeat) { repeatKey = k; repeatAt = JS.now() + 500; }
            fireKey("keydown", k, isRepeat);
        }
        static void keyUp(Key k)
        {
            if (!k.held) return;
            k.held = false; heldCount--;
            if (repeatKey == k) repeatKey = null;
            fireKey("keyup", k, false);
        }
        static void fireKey(string type, Key k, bool isRepeat)
        {
            bool shift = held(UE.KeyCode.LeftShift, UE.KeyCode.RightShift);
            var e = new KeyboardEvent(type)
            {
                code = k.code, key = shift ? k.shifted : k.key, repeat = isRepeat, shiftKey = shift,
                ctrlKey = held(UE.KeyCode.LeftControl, UE.KeyCode.RightControl),
                altKey = held(UE.KeyCode.LeftAlt, UE.KeyCode.RightAlt),
                metaKey = held(UE.KeyCode.LeftCommand, UE.KeyCode.RightCommand),
            };
            var target = document.activeElement;
            DomEvents.dispatch(target, e);
            if (type != "keydown") return;
            if (k.code == "Tab") { if (e.defaultPrevented) blockTabFrame = UE.Time.frameCount; return; }
            if (e.defaultPrevented) return;
            if (SelectControl.isOpen && k.code == "Escape") { SelectControl.close(); return; }
            target = document.activeElement; // a handler may have moved focus
            if (target == null || target.disabled) return;
            if (target.localName == "select")
            {
                int step = k.code == "ArrowDown" || k.code == "ArrowRight" ? 1 : k.code == "ArrowUp" || k.code == "ArrowLeft" ? -1 : 0;
                if (step != 0) { int n = target.options.Count, i = target.selectedIndex + step; if (i >= 0 && i < n) SelectControl.choose(target, i); }
                else if (!isRepeat && (k.code == "Enter" || k.code == "Space")) SelectControl.toggle(target);
                return;
            }
            // Enter or Space presses the focused button
            if (!isRepeat && (k.code == "Enter" || k.code == "NumpadEnter" || k.code == "Space") && (target.localName == "button" || target.getAttribute("role") == "button")) target.click();
        }
        /// <summary>The window lost focus: every key goes up without events (the game clears its own set on `blur`).</summary>
        internal static void releaseAll()
        {
            if (keys != null) foreach (var k in keys) k.held = false;
            heldCount = 0; repeatKey = null;
            clearActive(); downOn.Clear();
        }

        // ---- UI Toolkit key events: the fallback source of keys, and where a prevented Tab is kept from moving focus
        static void onKeyDownEvent(UIE.KeyDownEvent ev)
        {
            if (keys == null) buildKeys();
            if ((ev.keyCode == UE.KeyCode.Tab || ev.character == '\t') && UE.Time.frameCount - blockTabFrame <= 1) ignore(ev);
            if (legacyKeys) return;
            Key k;
            if (ev.keyCode == UE.KeyCode.None || !byCode.TryGetValue(ev.keyCode, out k)) return;
            keyDown(k, k.held);
            if (ev.keyCode == UE.KeyCode.Tab && UE.Time.frameCount - blockTabFrame <= 1) ignore(ev);
        }
        static void onKeyUpEvent(UIE.KeyUpEvent ev)
        {
            if (legacyKeys || keys == null) return;
            Key k;
            if (byCode.TryGetValue(ev.keyCode, out k)) keyUp(k);
        }
        static void onNavMove(UIE.NavigationMoveEvent ev)
        {
            // newer Unity versions move focus on Tab through this event
            if (UE.Time.frameCount - blockTabFrame <= 1 && ev.direction != UIE.NavigationMoveEvent.Direction.Left && ev.direction != UIE.NavigationMoveEvent.Direction.Right
                && ev.direction != UIE.NavigationMoveEvent.Direction.Up && ev.direction != UIE.NavigationMoveEvent.Direction.Down) ignore(ev);
        }
        static void ignore(UIE.EventBase ev)
        {
            ev.StopPropagation();
            try { if (root != null && root.focusController != null) root.focusController.IgnoreEvent(ev); } catch (Exception) { }
        }
    }
}

// DOM events for the ported UI code: one Event class that carries every field main.ts reads (pointer, keyboard,
// wheel), listeners with browser names, and bubbling from the target element up to `document` and `window`.
// Pure C# (no UnityEngine): DomInput.cs turns Unity input into these events.
using System;
using System.Collections.Generic;

namespace Embervale
{
    /// <summary>
    /// Every DOM event. All fields live here so handlers can be typed `Action&lt;Event&gt;` and still read
    /// `e.key`, `e.clientX`, `e.deltaY`… The subclasses (PointerEvent, KeyboardEvent, WheelEvent) add nothing;
    /// they exist so `e is KeyboardEvent` works and old type names still compile.
    /// </summary>
    public class Event
    {
        public string type;
        /// <summary>The element the event happened on (null for window-only events such as resize and blur).</summary>
        public HTMLElement target;
        /// <summary>The element whose listener is running right now (null while window/document listeners run).</summary>
        public HTMLElement currentTarget;
        public bool bubbles = true, cancelable = true, defaultPrevented;
        public double timeStamp;
        internal bool stopped, stoppedNow;

        // pointer / mouse (CSS pixels, origin top-left of the page)
        public double clientX, clientY, movementX, movementY;
        public double pageX { get { return clientX; } }
        public double pageY { get { return clientY; } }
        public double offsetX, offsetY;
        public int pointerId;
        /// <summary>0 left, 1 middle, 2 right (-1 for moves without a button change).</summary>
        public int button;
        /// <summary>Bit mask of held buttons: 1 left, 2 right, 4 middle.</summary>
        public int buttons;
        /// <summary>"mouse", "touch" or "pen".</summary>
        public string pointerType = "mouse";
        public bool isPrimary = true;
        public double pressure;

        // keyboard
        /// <summary>Browser key value: "a", "A", " ", "Enter", "Escape", "ArrowLeft", "Shift"…</summary>
        public string key = "";
        /// <summary>Physical key: "KeyW", "Space", "Digit2", "ShiftLeft"…</summary>
        public string code = "";
        public bool repeat, ctrlKey, shiftKey, altKey, metaKey;

        // wheel (deltaY is about 100 per notch, positive when scrolling down, like Chrome)
        public double deltaX, deltaY, deltaZ;
        public int deltaMode;

        public Event(string type) { this.type = type; timeStamp = JS.now(); }
        public void preventDefault() { if (cancelable) defaultPrevented = true; }
        public void stopPropagation() { stopped = true; }
        public void stopImmediatePropagation() { stopped = true; stoppedNow = true; }
    }
    public class MouseEvent : Event { public MouseEvent(string type) : base(type) { } }
    public class PointerEvent : MouseEvent { public PointerEvent(string type) : base(type) { } }
    public class WheelEvent : MouseEvent { public WheelEvent(string type) : base(type) { } }
    public class KeyboardEvent : Event { public KeyboardEvent(string type) : base(type) { } }

    /// <summary>addEventListener / removeEventListener / dispatchEvent. HTMLElement, document and window are targets.</summary>
    public class EventTarget
    {
        class Listener { public string type; public Action<Event> fn; public Delegate key; public bool dead; }
        List<Listener> listeners;

        public void addEventListener(string type, Action<Event> fn)
        {
            if (fn == null) return;
            if (listeners == null) listeners = new List<Listener>();
            foreach (var l in listeners) if (!l.dead && l.type == type && Equals(l.key, fn)) return; // the browser ignores a second add of the same function
            listeners.Add(new Listener { type = type, fn = fn, key = fn });
        }
        /// <summary>For handlers that do not look at the event: `addEventListener("resize", resize)`.</summary>
        public void addEventListener(string type, Action fn)
        {
            if (fn == null) return;
            if (listeners == null) listeners = new List<Listener>();
            foreach (var l in listeners) if (!l.dead && l.type == type && Equals(l.key, fn)) return;
            listeners.Add(new Listener { type = type, fn = (e) => fn(), key = fn });
        }
        public void removeEventListener(string type, Action<Event> fn) { removeKey(type, fn); }
        public void removeEventListener(string type, Action fn) { removeKey(type, fn); }
        void removeKey(string type, Delegate key)
        {
            if (listeners == null || key == null) return;
            for (int i = 0; i < listeners.Count; i++)
            {
                var l = listeners[i];
                if (l.type == type && Equals(l.key, key)) { l.dead = true; listeners.RemoveAt(i); return; }
            }
        }
        internal bool hasListener(string type)
        {
            if (listeners != null) foreach (var l in listeners) if (l.type == type) return true;
            return handlerProperty(type) != null;
        }
        /// <summary>The `onclick`-style property for this event type, if the target has one set.</summary>
        internal virtual Action<Event> handlerProperty(string type) { return null; }

        /// <summary>Run this target's own handlers for the event (no bubbling).</summary>
        internal void fire(Event e)
        {
            var prop = handlerProperty(e.type);
            if (prop != null) { try { prop(e); } catch (Exception ex) { Engine.onError(ex); } }
            if (listeners == null || e.stoppedNow) return;
            // listeners may add or remove listeners: walk a snapshot
            int n = listeners.Count;
            Listener[] snap = null;
            for (int i = 0; i < n; i++)
            {
                if (listeners[i].type != e.type) continue;
                if (snap == null) snap = listeners.ToArray();
                break;
            }
            if (snap == null) return;
            foreach (var l in snap)
            {
                if (l.dead || l.type != e.type) continue;
                try { l.fn(e); } catch (Exception ex) { Engine.onError(ex); }
                if (e.stoppedNow) break;
            }
        }
    }

    public static class DomEvents
    {
        /// <summary>Listeners registered with document.addEventListener / window.addEventListener.</summary>
        internal static readonly EventTarget documentTarget = new EventTarget();
        internal static readonly EventTarget windowTarget = new EventTarget();
        static readonly List<List<HTMLElement>> pathPool = new List<List<HTMLElement>>();
        static int depth;

        /// <summary>
        /// Dispatch like the browser: the target's handlers, then each ancestor's, then document, then window
        /// (unless the event does not bubble or a handler calls stopPropagation). `target` may be null for
        /// events that only exist on document/window. Returns false when a handler called preventDefault.
        /// </summary>
        public static bool dispatch(HTMLElement target, Event e)
        {
            if (e == null) return true;
            e.target = target;
            if (depth >= pathPool.Count) pathPool.Add(new List<HTMLElement>());
            var path = pathPool[depth];
            depth++;
            try
            {
                path.Clear();
                for (var n = target; n != null; n = n.parentElement) path.Add(n);
                for (int i = 0; i < path.Count; i++)
                {
                    e.currentTarget = path[i];
                    path[i].fire(e);
                    if (e.stopped || !e.bubbles) break;
                }
                e.currentTarget = null;
                bool up = target == null || (e.bubbles && !e.stopped);
                if (up) { documentTarget.fire(e); if (!e.stopped) windowTarget.fire(e); }
            }
            finally { path.Clear(); depth--; }
            return !e.defaultPrevented;
        }
    }
}

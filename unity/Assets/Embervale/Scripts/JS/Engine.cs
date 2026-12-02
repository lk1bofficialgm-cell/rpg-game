// The browser's frame loop, timers and promises, for ported code.
// Pure C#. The Unity side calls Engine.pump() once per frame from EmbervaleBoot.Update().
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Embervale
{
    public static class Engine
    {
        class Timer { public int id; public double at; public double every; public Action fn; public bool dead; }
        static readonly List<Timer> timers = new List<Timer>();
        static List<Action<double>> raf = new List<Action<double>>(), rafNext = new List<Action<double>>();
        static readonly List<Action> micro = new List<Action>();
        static List<Action> nextFrame = new List<Action>(), nextFrameSwap = new List<Action>();
        static int nextId = 1;
        /// <summary>Called every frame before the animation-frame callbacks (input polling and the like).</summary>
        public static readonly List<Action> onUpdate = new List<Action>();
        /// <summary>Called every frame after the animation-frame callbacks.</summary>
        public static readonly List<Action> onLateUpdate = new List<Action>();
        /// <summary>Uncaught errors from callbacks end up here instead of stopping the loop.</summary>
        public static Action<Exception> onError = (e) => JS.warn(e.ToString());

        /// <summary>window.requestAnimationFrame: `fn` runs once on the next frame with the time in milliseconds.</summary>
        public static int requestAnimationFrame(Action<double> fn) { rafNext.Add(fn); return nextId++; }
        /// <summary>window.setTimeout. Returns an id for clearTimeout.</summary>
        public static int setTimeout(Action fn, double ms = 0)
        {
            var t = new Timer { id = nextId++, at = JS.now() + ms, fn = fn }; timers.Add(t); return t.id;
        }
        public static int setInterval(Action fn, double ms)
        {
            var t = new Timer { id = nextId++, at = JS.now() + ms, every = System.Math.Max(1, ms), fn = fn }; timers.Add(t); return t.id;
        }
        public static void clearTimeout(int id) { foreach (var t in timers) if (t.id == id) t.dead = true; }
        public static void clearInterval(int id) { clearTimeout(id); }
        /// <summary>queueMicrotask: runs right after the current callback batch.</summary>
        public static void queueMicrotask(Action fn) { micro.Add(fn); }

        static void run(Action fn) { try { fn(); } catch (Exception e) { onError(e); } }
        static void drainMicro()
        {
            for (int guard = 0; micro.Count > 0 && guard < 1000; guard++)
            {
                var batch = micro.ToArray(); micro.Clear();
                foreach (var m in batch) run(m);
            }
        }

        /// <summary>Run one browser "frame": timers that are due, then update hooks, then animation-frame callbacks.</summary>
        public static void pump()
        {
            double now = JS.now();
            // code waiting on `await Engine.NextFrame()`
            var nf = nextFrame; nextFrame = nextFrameSwap; nextFrameSwap = nf;
            foreach (var a in nf) run(a);
            nf.Clear();
            drainMicro();
            // timers
            for (int i = 0; i < timers.Count; i++)
            {
                var t = timers[i];
                if (t.dead || t.at > now) continue;
                if (t.every > 0) t.at = now + t.every; else t.dead = true;
                run(t.fn);
            }
            timers.RemoveAll(t => t.dead);
            drainMicro();
            for (int i = 0; i < onUpdate.Count; i++) run(onUpdate[i]);
            drainMicro();
            var r = rafNext; rafNext = raf; raf = r;
            foreach (var f in r) { try { f(now); } catch (Exception e) { onError(e); } }
            r.Clear();
            drainMicro();
            for (int i = 0; i < onLateUpdate.Count; i++) run(onLateUpdate[i]);
            drainMicro();
        }

        // ---- awaitables: `await Engine.NextFrame();`  `await Engine.Delay(250);` ----
        public struct FrameAwaitable { public FrameAwaiter GetAwaiter() { return new FrameAwaiter(); } }
        public struct FrameAwaiter : INotifyCompletion
        {
            public bool IsCompleted { get { return false; } }
            public void OnCompleted(Action continuation) { nextFrame.Add(continuation); }
            public void GetResult() { }
        }
        /// <summary>Wait until the next frame. Use it inside long loading code so the screen keeps drawing.</summary>
        public static FrameAwaitable NextFrame() { return new FrameAwaitable(); }
        /// <summary>A promise that resolves after `ms` milliseconds (works on WebGL, unlike Task.Delay).</summary>
        public static Task Delay(double ms)
        {
            var tcs = new TaskCompletionSource<bool>();
            setTimeout(() => tcs.TrySetResult(true), ms);
            return tcs.Task;
        }
        /// <summary>Fire-and-forget an async call (JS `void promise`), reporting errors instead of losing them.</summary>
        public static void fire(Task t)
        {
            if (t == null) return;
            t.ContinueWith(x => { if (x.Exception != null) queueMicrotask(() => onError(x.Exception.InnerException ?? x.Exception)); }, TaskContinuationOptions.ExecuteSynchronously);
        }
    }
}

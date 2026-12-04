// The form controls of the page: <input> (text, password), <input type="range">, <select>.
// A control lives inside the element's own VisualElement (which carries the id and classes, so the style sheet
// still styles `.tin`, `.setting input[type='range']`, `.pick select`). Unity only.
using System;
using System.Collections.Generic;
using UE = UnityEngine;
using UIE = UnityEngine.UIElements;

namespace Embervale
{
    public abstract class DomControl
    {
        public HTMLElement owner;
        public string kind;
        public UIE.VisualElement root;
        /// <summary>A second child of the element (placeholder text), or null.</summary>
        public UIE.VisualElement extra;
        public virtual UIE.VisualElement focusTarget { get { return root; } }
        /// <summary>Copy the element's attributes and value into the control.</summary>
        public abstract void pull();
        protected void fire(string type)
        {
            DomEvents.dispatch(owner, new Event(type));
        }
    }

    sealed class TextControl : DomControl
    {
        readonly UIE.TextField tf;
        readonly UIE.TextElement ph;
        bool dirty;
        public TextControl(HTMLElement owner)
        {
            this.owner = owner; kind = "text";
            tf = new UIE.TextField();
            tf.AddToClassList("dom-text");
            tf.RegisterCallback<UIE.ChangeEvent<string>>(onChange);
            tf.RegisterCallback<UIE.FocusOutEvent>((e) => { if (dirty) { dirty = false; fire("change"); } });
            root = tf;
            ph = new UIE.TextElement();
            ph.ClearClassList(); ph.AddToClassList("placeholder");
            ph.pickingMode = UIE.PickingMode.Ignore;
            ph.enableRichText = false;
            extra = ph;
        }
        void onChange(UIE.ChangeEvent<string> e)
        {
            if (e.target != tf) return;
            string v = e.newValue ?? "";
            if (owner.effTT == 1)
            {
                // text-transform: uppercase on a text box (the party code): really make it upper case
                string up = v.ToUpperInvariant();
                if (up != v) { v = up; tf.SetValueWithoutNotify(v); }
            }
            if (owner.value == v) return;
            owner.userValue(v);
            dirty = true;
            ph.style.display = v.Length == 0 ? UIE.DisplayStyle.Flex : UIE.DisplayStyle.None;
            fire("input");
        }
        public override void pull()
        {
            string v = owner.value;
            if (tf.value != v) tf.SetValueWithoutNotify(v);
            bool pw = owner.type == "password";
            if (tf.isPasswordField != pw) tf.isPasswordField = pw;
            int max = (int)owner.attrNumber("maxlength", -1);
            if (tf.maxLength != max) tf.maxLength = max;
            tf.SetEnabled(!owner.disabled);
            string p = owner.placeholder;
            if (ph.text != p) ph.text = p;
            ph.style.display = v.Length == 0 && p.Length > 0 ? UIE.DisplayStyle.Flex : UIE.DisplayStyle.None;
        }
    }

    sealed class RangeControl : DomControl
    {
        readonly UIE.Slider slider;
        bool dirty;
        public RangeControl(HTMLElement owner)
        {
            this.owner = owner; kind = "range";
            slider = new UIE.Slider(0, 100);
            slider.AddToClassList("dom-range");
            slider.RegisterCallback<UIE.ChangeEvent<float>>(onChange);
            slider.RegisterCallback<UIE.PointerCaptureOutEvent>((e) => done(), UIE.TrickleDown.TrickleDown);
            slider.RegisterCallback<UIE.FocusOutEvent>((e) => done());
            root = slider;
        }
        void done() { if (dirty) { dirty = false; fire("change"); } }
        double snap(double v)
        {
            double lo = owner.attrNumber("min", 0), hi = owner.attrNumber("max", 100), step = owner.attrNumber("step", 1);
            if (step > 0) v = System.Math.Round((v - lo) / step) * step + lo;
            if (v < lo) v = lo; if (v > hi) v = hi;
            return System.Math.Round(v * 1e6) / 1e6;
        }
        void onChange(UIE.ChangeEvent<float> e)
        {
            if (e.target != slider) return;
            string s = JS.str(snap(e.newValue));
            if (owner.value == s) return;
            owner.userValue(s);
            dirty = true;
            fire("input");
        }
        public override void pull()
        {
            float lo = (float)owner.attrNumber("min", 0), hi = (float)owner.attrNumber("max", 100);
            if (slider.lowValue != lo) slider.lowValue = lo;
            if (slider.highValue != hi) slider.highValue = hi;
            double v = JS.parseFloat(owner.value);
            if (double.IsNaN(v)) v = lo;
            if (System.Math.Abs(slider.value - (float)v) > 1e-6) slider.SetValueWithoutNotify((float)v);
            slider.SetEnabled(!owner.disabled);
        }
    }

    /// <summary>A select: the chosen option's text; a click opens a list of the options under it.</summary>
    sealed class SelectControl : DomControl
    {
        readonly UIE.TextElement label;
        public SelectControl(HTMLElement owner)
        {
            this.owner = owner; kind = "select";
            label = new UIE.TextElement();
            label.ClearClassList(); label.AddToClassList("tx");
            label.pickingMode = UIE.PickingMode.Ignore;
            label.enableRichText = false;
            root = label;
        }
        public override UIE.VisualElement focusTarget { get { return owner.ve; } }
        public override void pull()
        {
            var o = owner.selectedOption;
            string t = o != null ? o.textContent : "";
            if (label.text != t) label.text = t;
        }

        // ---- the open list (one at a time) ----
        static UIE.VisualElement pop; static HTMLElement popOwner;
        public static bool isOpen { get { return pop != null; } }
        public static HTMLElement openFor { get { return popOwner; } }
        public static void close()
        {
            if (pop != null) pop.RemoveFromHierarchy();
            pop = null; popOwner = null;
        }
        public static void toggle(HTMLElement sel)
        {
            if (popOwner == sel) { close(); return; }
            close();
            if (sel.disabled || Dom.root == null) return;
            var opts = sel.options;
            if (opts.Count == 0) return;
            pop = new UIE.VisualElement();
            pop.AddToClassList("select-pop");
            int cur = sel.selectedIndex;
            for (int i = 0; i < opts.Count; i++)
            {
                int index = i;
                var row = new UIE.VisualElement();
                row.AddToClassList("select-opt");
                if (i == cur) row.AddToClassList("sel");
                var t = new UIE.TextElement();
                t.ClearClassList(); t.AddToClassList("tx"); t.pickingMode = UIE.PickingMode.Ignore; t.enableRichText = false;
                t.text = opts[i].textContent;
                row.Add(t);
                row.RegisterCallback<UIE.PointerDownEvent>((e) => { e.StopPropagation(); choose(sel, index); });
                pop.Add(row);
            }
            var b = sel.ve.worldBound;
            float rowH = 32, h = rowH * opts.Count + 4;
            float top = b.yMax + h > window.height && b.y - h > 0 ? b.y - h : b.yMax;
            pop.style.position = UIE.Position.Absolute;
            pop.style.left = b.x; pop.style.top = top; pop.style.minWidth = b.width;
            Dom.root.Add(pop);
            popOwner = sel;
        }
        /// <summary>Pick option `index` as the player would: updates the select and fires input + change.</summary>
        public static void choose(HTMLElement sel, int index)
        {
            close();
            var opts = sel.options;
            if (index < 0 || index >= opts.Count || index == sel.selectedIndex) return;
            sel.selectedIndex = index;
            sel.touch();
            DomEvents.dispatch(sel, new Event("input"));
            DomEvents.dispatch(sel, new Event("change"));
        }
        /// <summary>True when `v` is the open list or inside it.</summary>
        public static bool owns(UIE.VisualElement v)
        {
            for (; v != null; v = v.hierarchy.parent) if (v == pop) return true;
            return false;
        }
    }

    public partial class HTMLElement
    {
        /// <summary>vSync for input / select: the children are the control, not DOM nodes.</summary>
        void syncControl()
        {
            string kind = localName == "select" ? "select" : type == "range" ? "range" : "text";
            if (control == null || control.kind != kind)
            {
                ve.hierarchy.Clear();
                control = kind == "select" ? (DomControl)new SelectControl(this) : kind == "range" ? (DomControl)new RangeControl(this) : new TextControl(this);
                ve.hierarchy.Add(control.root);
                if (control.extra != null) ve.hierarchy.Add(control.extra);
                if (kind != "select") ve.focusable = false;
                string t = getAttribute("tabindex"); int ti;
                if (t != null && int.TryParse(t, out ti)) control.focusTarget.tabIndex = ti;
            }
            if (vAfter != null && vAfter.hierarchy.parent != ve) ve.hierarchy.Add(vAfter);
            control.pull();
        }
        partial void vValue() { if (control != null) control.pull(); }
    }
}

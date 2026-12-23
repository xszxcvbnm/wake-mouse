using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WakeMouse
{
    internal abstract class ScaledControl : Control
    {
        private float _layoutScale = 1f;

        protected ScaledControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public float LayoutScale
        {
            get { return _layoutScale; }
            set
            {
                if (value <= 0f) value = 1f;
                _layoutScale = value;
                Invalidate();
            }
        }
    }

    internal sealed class SliderBar : ScaledControl
    {
        private double _minimum = 0.0;
        private double _maximum = 100.0;
        private double _value = 0.0;
        private double _step = 1.0;
        private bool _dragging;
        private bool _hover;

        public event EventHandler ValueChanged;

        public SliderBar()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = ThemeManager.Current.Surface;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.Slider;
        }

        public double Minimum
        {
            get { return _minimum; }
            set { _minimum = value; if (_maximum < _minimum) _maximum = _minimum; SetValue(_value, false); Invalidate(); }
        }

        public double Maximum
        {
            get { return _maximum; }
            set { _maximum = value; if (_maximum < _minimum) _minimum = _maximum; SetValue(_value, false); Invalidate(); }
        }

        public double Step
        {
            get { return _step; }
            set { _step = value > 0.0 ? value : 1.0; SetValue(_value, false); Invalidate(); }
        }

        public double Value
        {
            get { return _value; }
            set { SetValue(value, true); }
        }

        public void SetValueSilently(double value)
        {
            SetValue(value, false);
        }

        private void SetValue(double raw, bool raiseEvent)
        {
            double snapped = Snap(raw);
            if (Math.Abs(snapped - _value) < 0.0000001) return;
            _value = snapped;
            Invalidate();
            if (raiseEvent)
            {
                EventHandler handler = ValueChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        private double Snap(double raw)
        {
            if (double.IsNaN(raw) || double.IsInfinity(raw)) raw = _minimum;
            if (raw < _minimum) raw = _minimum;
            if (raw > _maximum) raw = _maximum;
            double steps = Math.Round((raw - _minimum) / _step, MidpointRounding.AwayFromZero);
            double snapped = _minimum + steps * _step;
            if (snapped < _minimum) snapped = _minimum;
            if (snapped > _maximum) snapped = _maximum;
            return Math.Round(snapped, 6);
        }

        private void SetFromMouseX(int x)
        {
            float s = LayoutScale;
            float left = 10f * s;
            float right = Math.Max(left + 1f, ClientSize.Width - 10f * s);
            double fraction = (x - left) / (right - left);
            if (fraction < 0.0) fraction = 0.0;
            if (fraction > 1.0) fraction = 1.0;
            SetValue(_minimum + (_maximum - _minimum) * fraction, true);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                _dragging = true;
                Capture = true;
                SetFromMouseX(e.X);
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging && Enabled) SetFromMouseX(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _dragging)
            {
                _dragging = false;
                Capture = false;
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (Enabled)
            {
                if (e.Delta > 0) SetValue(_value + _step, true);
                else if (e.Delta < 0) SetValue(_value - _step, true);
            }
            base.OnMouseWheel(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            bool handled = true;
            if (Enabled)
            {
                switch (e.KeyCode)
                {
                    case Keys.Left:
                    case Keys.Down: SetValue(_value - _step, true); break;
                    case Keys.Right:
                    case Keys.Up: SetValue(_value + _step, true); break;
                    case Keys.PageDown: SetValue(_value - _step * 5.0, true); break;
                    case Keys.PageUp: SetValue(_value + _step * 5.0, true); break;
                    case Keys.Home: SetValue(_minimum, true); break;
                    case Keys.End: SetValue(_maximum, true); break;
                    default: handled = false; break;
                }
            }
            else handled = false;
            e.Handled = handled;
            if (!handled) base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            UiDrawing.ConfigureQuality(g);
            float s = LayoutScale;
            float padding = 10f * s;
            float trackHeight = 6.0f * s;
            float centerY = ClientSize.Height / 2f;
            float left = padding;
            float right = Math.Max(left + 1f, ClientSize.Width - padding);
            double range = _maximum - _minimum;
            double fraction = range <= 0.0 ? 0.0 : (_value - _minimum) / range;
            if (fraction < 0.0) fraction = 0.0;
            if (fraction > 1.0) fraction = 1.0;
            float thumbX = left + (right - left) * (float)fraction;
            float thumbRadius = 8.0f * s;
            RectangleF trackRect = new RectangleF(left, centerY - trackHeight / 2f, right - left, trackHeight);
            Color trackColor = Enabled ? p.SoftFill : UiDrawing.WithAlpha(p.Border, 110);

            using (GraphicsPath trackPath = UiDrawing.RoundedRect(trackRect, trackHeight / 2f))
            using (SolidBrush trackBrush = new SolidBrush(trackColor))
            {
                g.FillPath(trackBrush, trackPath);
                if (Enabled)
                {
                    GraphicsState state = g.Save();
                    g.SetClip(trackPath, CombineMode.Intersect);
                    float filledWidth = Math.Max(0f, thumbX - left);
                    if (filledWidth > 0.01f)
                    {
                        using (LinearGradientBrush fillBrush = new LinearGradientBrush(
                            new RectangleF(left, centerY - trackHeight / 2f, Math.Max(1f, right - left), trackHeight),
                            p.Accent, p.AccentBright, 0f))
                        {
                            g.FillRectangle(fillBrush, left, centerY - trackHeight / 2f, filledWidth, trackHeight);
                        }
                    }
                    g.Restore(state);
                }
            }

            if (Focused && Enabled)
            {
                float focusRadius = thumbRadius + 3.5f * s;
                using (Pen focusPen = new Pen(UiDrawing.WithAlpha(p.AccentDeep, 170), 1.5f * s))
                {
                    g.DrawEllipse(focusPen, thumbX - focusRadius, centerY - focusRadius, focusRadius * 2f, focusRadius * 2f);
                }
            }

            if (Enabled)
            {
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(26, 10, 30, 35)))
                {
                    g.FillEllipse(shadow, thumbX - thumbRadius, centerY - thumbRadius + 1.5f * s,
                        thumbRadius * 2f, thumbRadius * 2f);
                }
            }
            using (SolidBrush thumbBrush = new SolidBrush(Enabled ? p.Surface : p.SurfaceAlt))
            using (Pen thumbBorder = new Pen(Enabled ? p.SelectedBorder : p.Border, Math.Max(1f, 1f * s)))
            {
                g.FillEllipse(thumbBrush, thumbX - thumbRadius, centerY - thumbRadius, thumbRadius * 2f, thumbRadius * 2f);
                g.DrawEllipse(thumbBorder, thumbX - thumbRadius, centerY - thumbRadius, thumbRadius * 2f, thumbRadius * 2f);
            }
            if (Enabled && (_hover || _dragging || Focused))
            {
                float dotRadius = 2.8f * s;
                using (SolidBrush dotBrush = new SolidBrush(p.AccentDeep))
                {
                    g.FillEllipse(dotBrush, thumbX - dotRadius, centerY - dotRadius, dotRadius * 2f, dotRadius * 2f);
                }
            }
        }
    }

    internal sealed class ToggleSwitch : ScaledControl
    {
        private bool _checked;
        private bool _hover;

        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = ThemeManager.Current.Surface;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.CheckButton;
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                EventHandler handler = CheckedChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        public void SetCheckedSilently(bool value)
        {
            _checked = value;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                Checked = !Checked;
            }
            base.OnMouseDown(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                Checked = !Checked;
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            UiDrawing.ConfigureQuality(g);
            float s = LayoutScale;
            float height = Math.Min(22f * s, ClientSize.Height - 2f * s);
            float width = Math.Min(44f * s, ClientSize.Width - 2f * s);
            RectangleF pill = new RectangleF((ClientSize.Width - width) / 2f, (ClientSize.Height - height) / 2f, width, height);
            using (GraphicsPath path = UiDrawing.RoundedRect(pill, height / 2f))
            {
                Color fill = _checked ? (Enabled ? p.Accent : UiDrawing.WithAlpha(p.Accent, 110)) : p.SoftFill;
                using (SolidBrush brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (!_checked)
                {
                    using (Pen border = new Pen(Enabled ? p.Border : UiDrawing.WithAlpha(p.Border, 100), Math.Max(1f, s)))
                    {
                        g.DrawPath(border, path);
                    }
                }
                else if (_hover && Enabled)
                {
                    using (Pen sheen = new Pen(UiDrawing.WithAlpha(Color.White, 95), Math.Max(1f, s))) g.DrawPath(sheen, path);
                }
            }
            float knob = height - 6f * s;
            float knobX = _checked ? pill.Right - knob - 3f * s : pill.Left + 3f * s;
            float knobY = pill.Top + 3f * s;
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(32, 0, 0, 0)))
            {
                g.FillEllipse(shadow, knobX, knobY + 1.2f * s, knob, knob);
            }
            using (SolidBrush knobBrush = new SolidBrush(Enabled ? Color.White : Color.FromArgb(220, 230, 235, 240)))
            {
                g.FillEllipse(knobBrush, knobX, knobY, knob, knob);
            }
            if (Focused && Enabled)
            {
                RectangleF ring = RectangleF.Inflate(pill, 2.3f * s, 2.3f * s);
                using (Pen focusPen = new Pen(UiDrawing.WithAlpha(p.AccentDeep, 190), 1.4f * s))
                using (GraphicsPath ringPath = UiDrawing.RoundedRect(ring, ring.Height / 2f))
                {
                    g.DrawPath(focusPen, ringPath);
                }
            }
        }
    }

    internal sealed class SegmentedControl : ScaledControl
    {
        private string[] _items = new string[0];
        private int _selectedIndex = -1;

        public event EventHandler SelectedIndexChanged;

        public SegmentedControl()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = ThemeManager.Current.Surface;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.RadioButton;
        }

        public string[] Items
        {
            get { return _items; }
            set
            {
                _items = value ?? new string[0];
                if (_selectedIndex >= _items.Length) _selectedIndex = _items.Length - 1;
                Invalidate();
            }
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                int clamped = _items.Length == 0 ? -1 : Math.Max(0, Math.Min(_items.Length - 1, value));
                if (clamped == _selectedIndex) return;
                _selectedIndex = clamped;
                Invalidate();
                EventHandler handler = SelectedIndexChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        public void SetSelectedSilently(int index)
        {
            if (_items.Length == 0) { _selectedIndex = -1; Invalidate(); return; }
            _selectedIndex = Math.Max(0, Math.Min(_items.Length - 1, index));
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled && _items.Length > 0)
            {
                Focus();
                int index = (int)(e.X / (ClientSize.Width / (float)_items.Length));
                if (index < 0) index = 0;
                if (index >= _items.Length) index = _items.Length - 1;
                SelectedIndex = index;
            }
            base.OnMouseDown(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && _items.Length > 0)
            {
                int next = _selectedIndex;
                if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Up) next--;
                else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Down) next++;
                else if (e.KeyCode == Keys.Home) next = 0;
                else if (e.KeyCode == Keys.End) next = _items.Length - 1;
                if (next != _selectedIndex)
                {
                    SelectedIndex = Math.Max(0, Math.Min(_items.Length - 1, next));
                    e.Handled = true;
                    return;
                }
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            UiDrawing.ConfigureQuality(g);
            float s = LayoutScale;
            RectangleF outer = new RectangleF(0.8f * s, 0.8f * s, ClientSize.Width - 1.6f * s, ClientSize.Height - 1.6f * s);
            float radius = outer.Height / 2f;
            using (GraphicsPath outerPath = UiDrawing.RoundedRect(outer, radius))
            using (SolidBrush bg = new SolidBrush(Enabled ? p.SoftFill : UiDrawing.WithAlpha(p.SoftFill, 110)))
            {
                g.FillPath(bg, outerPath);
            }
            if (_items.Length == 0) return;
            float pad = 3f * s;
            float itemWidth = (outer.Width - pad * 2f) / _items.Length;
            float fontSize = Math.Min(12.6f * s, outer.Height * 0.48f);
            using (StringFormat centered = UiDrawing.TypographicFormat(StringAlignment.Center, StringAlignment.Center))
            {
                for (int i = 0; i < _items.Length; i++)
                {
                    RectangleF item = new RectangleF(outer.X + pad + i * itemWidth, outer.Y + pad, itemWidth, outer.Height - pad * 2f);
                    bool selected = i == _selectedIndex;
                    if (selected)
                    {
                        using (GraphicsPath selectedPath = UiDrawing.RoundedRect(item, item.Height / 2f))
                        using (SolidBrush selectedFill = new SolidBrush(p.SelectedFill))
                        using (Pen selectedBorder = new Pen(p.SelectedBorder, Math.Max(1f, 1f * s)))
                        {
                            g.FillPath(selectedFill, selectedPath);
                            g.DrawPath(selectedBorder, selectedPath);
                        }
                    }
                    Color textColor = selected ? (Enabled ? p.Ink : p.Faint) : (Enabled ? p.Muted : p.Faint);
                    using (SolidBrush textBrush = new SolidBrush(textColor))
                    {
                        Font font = UiDrawing.Font(fontSize, selected ? FontStyle.Bold : FontStyle.Regular);
                        g.DrawString(_items[i], font, textBrush, item, centered);
                    }
                }
            }
            if (Focused && Enabled)
            {
                using (GraphicsPath focusPath = UiDrawing.RoundedRect(outer, radius))
                using (Pen focusPen = new Pen(UiDrawing.WithAlpha(p.AccentDeep, 190), 1.4f * s))
                {
                    g.DrawPath(focusPen, focusPath);
                }
            }
        }
    }

    internal sealed class ChoiceGrid : ScaledControl
    {
        private string[] _items = new string[0];
        private int _columns = 3;
        private int _selectedIndex = 0;

        public event EventHandler SelectedIndexChanged;

        public ChoiceGrid()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = ThemeManager.Current.Surface;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.RadioButton;
        }

        public string[] Items { get { return _items; } set { _items = value ?? new string[0]; Invalidate(); } }
        public int Columns { get { return _columns; } set { _columns = Math.Max(1, value); Invalidate(); } }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                int clamped = _items.Length == 0 ? 0 : Math.Max(0, Math.Min(_items.Length - 1, value));
                if (clamped == _selectedIndex) return;
                _selectedIndex = clamped;
                Invalidate();
                EventHandler handler = SelectedIndexChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        public void SetSelectedSilently(int index)
        {
            _selectedIndex = _items.Length == 0 ? 0 : Math.Max(0, Math.Min(_items.Length - 1, index));
            Invalidate();
        }

        private RectangleF CellRect(int index)
        {
            float s = LayoutScale;
            int rows = (_items.Length + _columns - 1) / _columns;
            if (rows <= 0) rows = 1;
            float gap = 5f * s;
            float cellW = (ClientSize.Width - gap * (_columns - 1)) / _columns;
            float cellH = (ClientSize.Height - gap * (rows - 1)) / rows;
            int row = index / _columns;
            int column = index % _columns;
            return new RectangleF(column * (cellW + gap), row * (cellH + gap), cellW, cellH);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                for (int i = 0; i < _items.Length; i++)
                {
                    if (CellRect(i).Contains(e.Location)) { SelectedIndex = i; break; }
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && _items.Length > 0)
            {
                int next = _selectedIndex;
                int rows = (_items.Length + _columns - 1) / _columns;
                if (e.KeyCode == Keys.Left) next--;
                else if (e.KeyCode == Keys.Right) next++;
                else if (e.KeyCode == Keys.Up) next -= _columns;
                else if (e.KeyCode == Keys.Down) next += _columns;
                else if (e.KeyCode == Keys.Home) next = 0;
                else if (e.KeyCode == Keys.End) next = _items.Length - 1;
                if (next >= 0 && next < _items.Length && next != _selectedIndex)
                {
                    SelectedIndex = next;
                    e.Handled = true;
                    return;
                }
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            UiDrawing.ConfigureQuality(g);
            float s = LayoutScale;
            using (StringFormat centered = UiDrawing.TypographicFormat(StringAlignment.Center, StringAlignment.Center))
            {
                for (int i = 0; i < _items.Length; i++)
                {
                    RectangleF cell = CellRect(i);
                    bool selected = i == _selectedIndex;
                    using (GraphicsPath path = UiDrawing.RoundedRect(cell, 9f * s))
                    using (SolidBrush fill = new SolidBrush(selected ? p.AccentSoft : (Enabled ? p.SoftFill : UiDrawing.WithAlpha(p.SoftFill, 110))))
                    {
                        g.FillPath(fill, path);
                        if (selected)
                        {
                            using (Pen selectedPen = new Pen(Enabled ? p.AccentDeep : p.Faint, Math.Max(1f, 1.3f * s)))
                            {
                                g.DrawPath(selectedPen, path);
                            }
                        }
                    }
                    Color textColor = selected ? (Enabled ? p.AccentDeep : p.Faint) : (Enabled ? p.Muted : p.Faint);
                    using (SolidBrush textBrush = new SolidBrush(textColor))
                    {
                        Font font = UiDrawing.Font(Math.Min(11.6f * s, cell.Height * 0.48f), selected ? FontStyle.Bold : FontStyle.Regular);
                        g.DrawString(_items[i], font, textBrush, cell, centered);
                    }
                }
            }
            if (Focused && Enabled)
            {
                RectangleF ring = new RectangleF(1f * s, 1f * s, ClientSize.Width - 2f * s, ClientSize.Height - 2f * s);
                using (Pen focusPen = new Pen(UiDrawing.WithAlpha(p.AccentDeep, 190), 1.4f * s))
                using (GraphicsPath path = UiDrawing.RoundedRect(ring, 11f * s))
                {
                    g.DrawPath(focusPen, path);
                }
            }
        }
    }

    internal enum PillStyle
    {
        Primary,
        Secondary,
        Ghost,
        Danger
    }

    internal sealed class PillButton : Button
    {
        private readonly PillStyle _style;
        private bool _hover;
        private bool _pressed;
        private float _layoutScale = 1f;

        public PillButton(PillStyle style)
        {
            _style = style;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            BackColor = ThemeManager.Current.Window;
            UseMnemonic = false;
            TabStop = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public float LayoutScale
        {
            get { return _layoutScale; }
            set { if (value > 0f) _layoutScale = value; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent) { _pressed = true; Invalidate(); base.OnMouseDown(mevent); }
        protected override void OnMouseUp(MouseEventArgs mevent) { _pressed = false; Invalidate(); base.OnMouseUp(mevent); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            ThemePalette p = ThemeManager.Current;
            Graphics g = pevent.Graphics;
            g.Clear(BackColor);
            UiDrawing.ConfigureQuality(g);
            float s = _layoutScale;
            float inset = (_style == PillStyle.Ghost ? 2f : 0.5f) * s;
            RectangleF rect = new RectangleF(inset, inset, ClientSize.Width - inset * 2f, ClientSize.Height - inset * 2f);
            float radius = rect.Height / 2f;
            Color textColor;
            using (GraphicsPath path = UiDrawing.RoundedRect(rect, radius))
            {
                if (_style == PillStyle.Primary)
                {
                    Color a = p.Accent;
                    Color b = p.AccentBright;
                    if (_hover) { a = UiDrawing.Mix(a, Color.White, 0.16f); b = UiDrawing.Mix(b, Color.White, 0.18f); }
                    if (_pressed) { a = UiDrawing.Mix(a, Color.Black, 0.16f); b = UiDrawing.Mix(b, Color.Black, 0.10f); }
                    if (!Enabled) { a = UiDrawing.Mix(p.Accent, p.Surface, 0.62f); b = UiDrawing.Mix(p.AccentBright, p.Surface, 0.62f); }
                    using (LinearGradientBrush brush = new LinearGradientBrush(rect, a, b, 0f))
                    {
                        g.FillPath(brush, path);
                    }
                    using (Pen sheen = new Pen(Color.FromArgb(60, 255, 255, 255), Math.Max(1f, s)))
                    {
                        g.DrawPath(sheen, path);
                    }
                    textColor = Color.FromArgb(12, 42, 43);
                    if (!Enabled) textColor = UiDrawing.WithAlpha(textColor, 120);
                }
                else if (_style == PillStyle.Secondary)
                {
                    Color fillColor = p.Surface;
                    if (_hover) fillColor = p.SurfaceAlt;
                    if (_pressed) fillColor = UiDrawing.Mix(p.SurfaceAlt, p.Accent, 0.15f);
                    if (!Enabled) fillColor = p.SurfaceAlt;
                    using (SolidBrush fill = new SolidBrush(fillColor)) g.FillPath(fill, path);
                    using (Pen border = new Pen(Enabled ? p.Border : UiDrawing.WithAlpha(p.Border, 100), Math.Max(1f, s)))
                    {
                        g.DrawPath(border, path);
                    }
                    textColor = Enabled ? p.Ink : p.Faint;
                }
                else if (_style == PillStyle.Danger)
                {
                    Color fillColor = _hover ? p.DangerSoft : UiDrawing.Mix(p.DangerSoft, p.Surface, 0.25f);
                    if (_pressed) fillColor = UiDrawing.Mix(p.DangerSoft, p.Danger, 0.15f);
                    using (SolidBrush fill = new SolidBrush(fillColor)) g.FillPath(fill, path);
                    using (Pen border = new Pen(UiDrawing.WithAlpha(p.Danger, 95), Math.Max(1f, s))) g.DrawPath(border, path);
                    textColor = Enabled ? p.Danger : p.Faint;
                }
                else
                {
                    if (Enabled && (_hover || _pressed))
                    {
                        Color fillColor = _pressed ? UiDrawing.Mix(p.AccentSoft, p.Accent, 0.12f) : p.AccentSoft;
                        using (SolidBrush fill = new SolidBrush(fillColor)) g.FillPath(fill, path);
                    }
                    textColor = Enabled ? p.AccentDeep : p.Faint;
                }
                if (Focused && Enabled)
                {
                    RectangleF focusRect = RectangleF.Inflate(rect, -3.0f * s, -3.0f * s);
                    using (GraphicsPath focusPath = UiDrawing.RoundedRect(focusRect, focusRect.Height / 2f))
                    using (Pen focusPen = new Pen(_style == PillStyle.Primary
                        ? Color.FromArgb(110, 12, 42, 43)
                        : UiDrawing.WithAlpha(p.AccentDeep, 190), 1.4f * s))
                    {
                        g.DrawPath(focusPen, focusPath);
                    }
                }
            }
            using (SolidBrush textBrush = new SolidBrush(textColor))
            using (StringFormat centered = UiDrawing.TypographicFormat(StringAlignment.Center, StringAlignment.Center))
            {
                RectangleF textRect = new RectangleF(0f, -0.5f * s, ClientSize.Width, ClientSize.Height);
                g.DrawString(Text, Font, textBrush, textRect, centered);
            }
        }
    }

    internal sealed class ToggleChip : Button
    {
        private bool _checked;
        private bool _hover;
        private float _layoutScale = 1f;

        public event EventHandler CheckedChanged;

        public ToggleChip()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            BackColor = ThemeManager.Current.Surface;
            UseMnemonic = false;
            TabStop = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                EventHandler handler = CheckedChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        public void SetCheckedSilently(bool value)
        {
            _checked = value;
            Invalidate();
        }

        public float LayoutScale
        {
            get { return _layoutScale; }
            set { if (value > 0f) _layoutScale = value; Invalidate(); }
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            ThemePalette p = ThemeManager.Current;
            Graphics g = pevent.Graphics;
            g.Clear(BackColor);
            UiDrawing.ConfigureQuality(g);
            float s = _layoutScale;
            RectangleF rect = new RectangleF(0.7f * s, 0.7f * s, ClientSize.Width - 1.4f * s, ClientSize.Height - 1.4f * s);
            float radius = rect.Height / 2f;
            using (GraphicsPath path = UiDrawing.RoundedRect(rect, radius))
            {
                using (SolidBrush fill = new SolidBrush(_checked ? p.AccentSoft : p.Surface))
                {
                    g.FillPath(fill, path);
                }
                Color borderColor = _checked ? p.AccentDeep : (_hover ? p.Accent : p.Border);
                using (Pen border = new Pen(UiDrawing.WithAlpha(borderColor, _checked ? 215 : 255), Math.Max(1f, (_checked ? 1.3f : 1f) * s)))
                {
                    g.DrawPath(border, path);
                }
                if (Focused)
                {
                    RectangleF focus = RectangleF.Inflate(rect, -2.5f * s, -2.5f * s);
                    using (GraphicsPath fp = UiDrawing.RoundedRect(focus, focus.Height / 2f))
                    using (Pen pen = new Pen(UiDrawing.WithAlpha(p.AccentDeep, 150), 1.2f * s))
                    {
                        g.DrawPath(pen, fp);
                    }
                }
            }
            using (SolidBrush textBrush = new SolidBrush(_checked ? p.AccentDeep : p.Muted))
            using (StringFormat centered = UiDrawing.TypographicFormat(StringAlignment.Center, StringAlignment.Center))
            {
                RectangleF textRect = new RectangleF(0f, -0.5f * s, ClientSize.Width, ClientSize.Height);
                Font font = UiDrawing.Font(Math.Min(11.7f * s, ClientSize.Height * 0.47f), _checked ? FontStyle.Bold : FontStyle.Regular);
                g.DrawString(Text, font, textBrush, textRect, centered);
            }
        }
    }

    internal sealed class KeyChipList : ScaledControl
    {
        private List<KeyBinding> _bindings;
        private readonly List<RectangleF> _hitRects = new List<RectangleF>();

        public event EventHandler Changed;

        public KeyChipList()
        {
            BackColor = ThemeManager.Current.Surface;
            TabStop = false;
            AccessibleName = "已指定的退出按键，点击按键可移除";
        }

        public void SetBindings(List<KeyBinding> bindings)
        {
            _bindings = bindings;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _bindings != null)
            {
                for (int i = 0; i < _hitRects.Count && i < _bindings.Count; i++)
                {
                    if (_hitRects[i].Contains(e.Location))
                    {
                        _bindings.RemoveAt(i);
                        Invalidate();
                        EventHandler handler = Changed;
                        if (handler != null) handler(this, EventArgs.Empty);
                        break;
                    }
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            UiDrawing.ConfigureQuality(g);
            float s = LayoutScale;
            _hitRects.Clear();
            if (_bindings == null || _bindings.Count == 0)
            {
                using (SolidBrush muted = new SolidBrush(p.Faint))
                using (StringFormat left = UiDrawing.TypographicFormat(StringAlignment.Near, StringAlignment.Center))
                {
                    Font font = UiDrawing.Font(11.5f * s, FontStyle.Regular);
                    g.DrawString("尚未指定按键，点右侧「录制按键」添加", font, muted,
                        new RectangleF(2f * s, 0f, ClientSize.Width - 4f * s, ClientSize.Height), left);
                }
                return;
            }
            float x = 2f * s;
            float y = 3f * s;
            float height = 24f * s;
            float gap = 5f * s;
            float availRight = ClientSize.Width - 2f * s;
            using (StringFormat centered = UiDrawing.TypographicFormat(StringAlignment.Center, StringAlignment.Center))
            {
                Font font = UiDrawing.Font(11.4f * s, FontStyle.Regular);
                for (int i = 0; i < _bindings.Count; i++)
                {
                    string label = _bindings[i].ToString();
                    SizeF measured = g.MeasureString(label, font, 1000, StringFormat.GenericTypographic);
                    float width = Math.Max(36f * s, measured.Width + 19f * s);
                    if (x + width > availRight && x > 2f * s)
                    {
                        x = 2f * s;
                        y += height + gap;
                    }
                    if (y + height > ClientSize.Height + 1f * s) break;
                    RectangleF chip = new RectangleF(x, y, width, height);
                    _hitRects.Add(chip);
                    using (GraphicsPath path = UiDrawing.RoundedRect(chip, height / 2f))
                    using (SolidBrush fill = new SolidBrush(p.SurfaceAlt))
                    using (Pen border = new Pen(p.Border, Math.Max(1f, s)))
                    {
                        g.FillPath(fill, path);
                        g.DrawPath(border, path);
                    }
                    using (SolidBrush textBrush = new SolidBrush(p.Ink))
                    {
                        g.DrawString(label, font, textBrush, chip, centered);
                    }
                    x += width + gap;
                }
            }
        }
    }

    internal sealed class HintBox : ScaledControl
    {
        public HintBox()
        {
            BackColor = ThemeManager.Current.Surface;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            UiDrawing.ConfigureQuality(g);
            float s = LayoutScale;
            RectangleF rect = new RectangleF(0.5f * s, 0.5f * s, ClientSize.Width - 1f * s, ClientSize.Height - 1f * s);
            using (GraphicsPath path = UiDrawing.RoundedRect(rect, 14f * s))
            using (SolidBrush fill = new SolidBrush(p.AccentSoft))
            {
                g.FillPath(fill, path);
            }
            RectangleF textRect = new RectangleF(15f * s, 9f * s, ClientSize.Width - 30f * s, ClientSize.Height - 16f * s);
            using (SolidBrush brush = new SolidBrush(p.Ink))
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            {
                Font font = UiDrawing.Font(11.4f * s, FontStyle.Regular);
                format.Alignment = StringAlignment.Near;
                format.LineAlignment = StringAlignment.Near;
                format.Trimming = StringTrimming.None;
                g.DrawString(Text, font, brush, textRect, format);
            }
        }
    }

    internal sealed class CardPanel : Panel
    {
        public float LayoutScale = 1f;

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = ThemeManager.Current.Surface;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            float s = LayoutScale;
            g.Clear(p.Window);
            UiDrawing.ConfigureQuality(g);
            RectangleF rect = new RectangleF(0.5f * s, 0.5f * s, ClientSize.Width - 1f * s, ClientSize.Height - 1f * s);
            using (GraphicsPath path = UiDrawing.RoundedRect(rect, 18f * s))
            using (SolidBrush fill = new SolidBrush(p.Surface))
            using (Pen border = new Pen(p.Border, Math.Max(1f, s)))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            float s = LayoutScale > 0 ? LayoutScale : 1f;
            using (GraphicsPath path = UiDrawing.RoundedRect(
                new RectangleF(0, 0, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height)), 18f * s))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }
    }

    internal sealed class BoxedTextBox : Control
    {
        private readonly TextBox _inner;
        private float _layoutScale = 1f;

        public event EventHandler ValueChanged;

        public BoxedTextBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = ThemeManager.Current.Surface;
            _inner = new TextBox();
            _inner.BorderStyle = BorderStyle.None;
            _inner.BackColor = ThemeManager.Current.SurfaceAlt;
            _inner.ForeColor = ThemeManager.Current.Ink;
            _inner.TextChanged += delegate
            {
                EventHandler handler = ValueChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            };
            _inner.GotFocus += delegate { Invalidate(); };
            _inner.LostFocus += delegate { Invalidate(); };
            Controls.Add(_inner);
            Cursor = Cursors.IBeam;
        }

        public float LayoutScale
        {
            get { return _layoutScale; }
            set
            {
                _layoutScale = value > 0f ? value : 1f;
                _inner.Font = UiDrawing.Font(13f * _layoutScale, FontStyle.Regular);
                LayoutInner();
                Invalidate();
            }
        }

        public string Value
        {
            get { return _inner.Text; }
            set { _inner.Text = value ?? ""; }
        }

        public int MaxLength
        {
            get { return _inner.MaxLength; }
            set { _inner.MaxLength = value; }
        }

        public void FocusInner()
        {
            _inner.Focus();
        }

        private void LayoutInner()
        {
            float s = _layoutScale;
            int padX = (int)Math.Round(13f * s);
            int innerHeight = _inner.PreferredHeight;
            _inner.SetBounds(padX, Math.Max(0, (ClientSize.Height - innerHeight) / 2), Math.Max(1, ClientSize.Width - padX * 2), innerHeight);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutInner();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _inner.Focus();
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            UiDrawing.ConfigureQuality(g);
            float s = _layoutScale;
            RectangleF rect = new RectangleF(1.5f * s, 1.5f * s, ClientSize.Width - 3f * s, ClientSize.Height - 3f * s);
            using (GraphicsPath path = UiDrawing.RoundedRect(rect, 10f * s))
            using (SolidBrush fill = new SolidBrush(p.SurfaceAlt))
            using (Pen border = new Pen(_inner.Focused ? p.AccentDeep : p.Border, Math.Max(1f, (_inner.Focused ? 1.5f : 1f) * s)))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }
        }
    }
}

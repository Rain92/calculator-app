using Calculator.Core.Editing;
using Calculator.Core.Layout;
using Font = Microsoft.Maui.Graphics.Font;

namespace Calculator.Controls;

public enum MathVerticalAlignment { Top, Center }
public enum MathHorizontalAlignment { Left, Center, Right }

/// <summary>
/// Draws a <see cref="MathRow"/> as real two-dimensional mathematics (stacked fractions,
/// radicals with a vinculum, raised exponents, stretched brackets) using the layout engine in
/// Calculator.Core and a GraphicsView canvas. Optionally shows a caret and reports taps as the
/// nearest cursor position. The canvas itself supplies the font metrics, so the layout always
/// matches what is drawn.
/// </summary>
public class MathView : GraphicsView
{
    private readonly MathDrawable _drawable;
    private MathRow? _content;
    private double _fontSize = 26;
    private Cursor? _caret;
    private bool _caretVisible;
    private MathHorizontalAlignment _horizontalContentAlignment = MathHorizontalAlignment.Left;
    private bool _shrinkToFit;
    private MathVerticalAlignment _verticalContentAlignment = MathVerticalAlignment.Top;
    private Color _inkColor = Color.FromArgb("#2A2A2A");
    private Color _placeholderColor = Color.FromArgb("#9AA8A0");
    private Color _scrollHintBackground = Colors.Transparent;
    private Thickness _contentPadding = new(6, 4);

    /// <summary>How long a finger has to stay down before <see cref="LongPressed"/> fires.</summary>
    private const int LongPressMilliseconds = 500;

    /// <summary>Movement tolerated during a long press, in device-independent units.</summary>
    private const double LongPressSlop = 16;

    private IDispatcherTimer? _longPressTimer;
    private PointF _pressOrigin;
    private bool _dragging;
    private double _scrollAtPress;

    public MathView()
    {
        _drawable = new MathDrawable(this);
        Drawable = _drawable;
        StartInteraction += OnStartInteraction;
        DragInteraction += OnDragInteraction;
        EndInteraction += OnEndInteraction;
        CancelInteraction += OnCancelInteraction;
    }

    /// <summary>Raised when the user taps the view, with the cursor position closest to the touch.</summary>
    public event EventHandler<Cursor>? CaretRequested;

    /// <summary>
    /// Raised when the user holds a finger still on the view for <see cref="LongPressMilliseconds"/>.
    /// MAUI has no long-press gesture recogniser, and GraphicsView consumes the touch stream
    /// itself, so the press is timed from the interaction events the canvas already reports.
    /// </summary>
    public event EventHandler? LongPressed;

    public MathRow? Content
    {
        get => _content;
        set
        {
            if (!ReferenceEquals(_content, value) && Caret is null) _drawable.ScrollX = 0;   // read it from the start
            _content = value;
            Invalidate();
        }
    }
    public double FontSize { get => _fontSize; set { _fontSize = value; Invalidate(); } }
    public Cursor? Caret { get => _caret; set { _caret = value; Invalidate(); } }
    public bool CaretVisible { get => _caretVisible; set { if (_caretVisible != value) { _caretVisible = value; Invalidate(); } } }
    public MathHorizontalAlignment HorizontalContentAlignment { get => _horizontalContentAlignment; set { _horizontalContentAlignment = value; Invalidate(); } }
    /// <summary>Scale the content down to fit the width as well as the height (result view) instead of scrolling (input view).</summary>
    public bool ShrinkToFit { get => _shrinkToFit; set { _shrinkToFit = value; Invalidate(); } }
    public MathVerticalAlignment VerticalContentAlignment { get => _verticalContentAlignment; set { _verticalContentAlignment = value; Invalidate(); } }
    public Color InkColor { get => _inkColor; set { _inkColor = value; Invalidate(); } }
    public Color PlaceholderColor { get => _placeholderColor; set { _placeholderColor = value; Invalidate(); } }
    /// <summary>Backing colour behind the ◀ ▶ scroll hints (normally the display panel colour).</summary>
    public Color ScrollHintBackground { get => _scrollHintBackground; set { _scrollHintBackground = value; Invalidate(); } }
    public Thickness ContentPadding { get => _contentPadding; set { _contentPadding = value; Invalidate(); } }

    private void OnStartInteraction(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length == 0) return;
        var p = e.Touches[0];
        if (_drawable.HitTest(p.X, p.Y) is { } cursor)
            CaretRequested?.Invoke(this, cursor);
        _pressOrigin = p;
        _dragging = false;
        BeginLongPress();
    }

    private void OnDragInteraction(object? sender, TouchEventArgs e)
    {
        // A finger that travels is a drag, not a press — and on a small target the touch point
        // jitters by a pixel or two while held, which is why this has a tolerance rather than
        // cancelling on any movement at all.
        if (e.Touches.Length == 0) return;
        var p = e.Touches[0];
        if (!_dragging && (Math.Abs(p.X - _pressOrigin.X) > LongPressSlop || Math.Abs(p.Y - _pressOrigin.Y) > LongPressSlop))
        {
            CancelLongPress();
            _dragging = true;
            _pressOrigin = p;   // so that the content does not jump by the tolerance
            _scrollAtPress = _drawable.ScrollX;
        }
        // With a caret the content follows the caret; without one nothing else would move it.
        if (!_dragging || Caret is not null) return;
        _drawable.ScrollX = _scrollAtPress + _pressOrigin.X - p.X;
        Invalidate();
    }

    private void OnEndInteraction(object? sender, TouchEventArgs e) => CancelLongPress();
    private void OnCancelInteraction(object? sender, EventArgs e) => CancelLongPress();

    private void BeginLongPress()
    {
        if (LongPressed is null) return;
        _longPressTimer ??= CreateLongPressTimer();
        _longPressTimer.Stop();
        _longPressTimer.Start();
    }

    private void CancelLongPress() => _longPressTimer?.Stop();

    private IDispatcherTimer CreateLongPressTimer()
    {
        var timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(LongPressMilliseconds);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            LongPressed?.Invoke(this, EventArgs.Empty);
        };
        return timer;
    }

    private sealed class MathDrawable : IDrawable, ITextMeasurer
    {
        private static readonly Font TextFont = Font.Default;

        private readonly MathView _view;
        private readonly Dictionary<(string Text, int Size), double> _widths = new();
        private ICanvas? _canvas;

        // Geometry of the last frame, for hit testing and for keeping the caret in view.
        private LayoutResult? _layout;
        private double _originX, _originY;

        /// <summary>How far the content is scrolled to the left; kept within its limits when it is drawn.</summary>
        public double ScrollX { get; set; }

        public MathDrawable(MathView view) => _view = view;

        public void Draw(ICanvas canvas, RectF rect)
        {
            _canvas = canvas;
            var content = _view.Content;
            if (content is null)
            {
                _layout = null;
                return;
            }

            var pad = _view.ContentPadding;
            double availW = Math.Max(1, rect.Width - pad.HorizontalThickness);
            double availH = Math.Max(1, rect.Height - pad.VerticalThickness);

            // Never overflow vertically; overflow horizontally only when scrolling is allowed.
            double maxWidth = _view.ShrinkToFit ? availW : double.PositiveInfinity;
            var (layout, fontSize) = MathLayout.LayoutToFit(content, _view.FontSize, maxWidth, availH, this);

            double originX = layout.Width > availW ? rect.Left + pad.Left : _view.HorizontalContentAlignment switch
            {
                MathHorizontalAlignment.Right => rect.Right - pad.Right - layout.Width,
                MathHorizontalAlignment.Center => rect.Left + pad.Left + (availW - layout.Width) / 2,
                _ => rect.Left + pad.Left,
            };
            double originY = _view.VerticalContentAlignment == MathVerticalAlignment.Center
                ? rect.Top + pad.Top + (availH - layout.Height) / 2
                : rect.Top + pad.Top;

            // Horizontal scrolling: keep the caret inside the visible area.
            double scrollX = 0;
            if (layout.Width > availW)
            {
                double maxScroll = layout.Width - availW;
                scrollX = Math.Clamp(ScrollX, 0, maxScroll);
                if (_view.Caret is { } caret && layout.FindCaret(caret) is { } slot)
                {
                    double margin = fontSize * 0.6;
                    if (slot.X - scrollX > availW - margin) scrollX = slot.X - availW + margin;
                    if (slot.X - scrollX < margin) scrollX = slot.X - margin;
                    scrollX = Math.Clamp(scrollX, 0, maxScroll);
                }
            }

            ScrollX = scrollX;
            _layout = layout;
            _originX = originX - scrollX;
            _originY = originY;

            bool emptyDocument = content.IsEmpty;

            canvas.SaveState();
            canvas.ClipRectangle(rect);
            canvas.Antialias = true;
            canvas.Font = TextFont;

            foreach (var command in layout.Commands)
            {
                // An empty input line shows just the blinking caret, not a placeholder box.
                if (emptyDocument && command is RectCommand) continue;
                Execute(canvas, command, _originX, _originY);
            }

            if (_view.CaretVisible && _view.Caret is { } c && layout.FindCaret(c) is { } s)
            {
                canvas.StrokeColor = _view.InkColor;
                canvas.StrokeSize = 2f;
                canvas.StrokeLineCap = LineCap.Butt;
                float x = (float)(s.X + _originX);
                canvas.DrawLine(x, (float)(s.Top + _originY), x, (float)(s.Bottom + _originY));
            }

            // Scroll hints: a small arrow at each edge that has content hidden behind it — unless that
            // is a sliver narrower than the padding, where the arrow would hide more than the edge does.
            if (layout.Width > availW)
            {
                double hintY = originY + layout.Baseline - 0.36 * fontSize;
                double sliver = Math.Min(pad.Left, pad.Right);
                if (scrollX > sliver)
                    DrawScrollHint(canvas, rect.Left, originY, layout.Height, hintY, fontSize, pointsLeft: true);
                if (layout.Width - scrollX > availW + sliver)
                    DrawScrollHint(canvas, rect.Right, originY, layout.Height, hintY, fontSize, pointsLeft: false);
            }

            canvas.RestoreState();
        }

        private void DrawScrollHint(ICanvas canvas, double edgeX, double top, double height, double centreY, double fontSize, bool pointsLeft)
        {
            float w = (float)(fontSize * 0.55);
            float dir = pointsLeft ? 1 : -1;               // +1: box extends right from the left edge
            float x0 = (float)edgeX;                       // the view edge
            float boxLeft = pointsLeft ? x0 : x0 - w;

            // Backing patch so the arrow stays legible over scrolled-under glyphs.
            var backing = _view.ScrollHintBackground;
            if (backing.Alpha > 0)
            {
                canvas.FillColor = backing.WithAlpha(0.88f);
                canvas.FillRectangle(boxLeft, (float)top, w, (float)height);
            }

            float a = (float)(fontSize * 0.22);            // half height of the arrow
            float tipX = x0 + dir * w * 0.25f;
            float baseX = x0 + dir * w * 0.75f;
            var arrow = new PathF();
            arrow.MoveTo(tipX, (float)centreY);
            arrow.LineTo(baseX, (float)centreY - a);
            arrow.LineTo(baseX, (float)centreY + a);
            arrow.Close();
            canvas.FillColor = _view.InkColor.WithAlpha(0.65f);
            canvas.FillPath(arrow);
        }

        private void Execute(ICanvas canvas, DrawCommand command, double ox, double oy)
        {
            switch (command)
            {
                case TextCommand t:
                    canvas.FontColor = t.Dim ? _view.PlaceholderColor : _view.InkColor;
                    canvas.FontSize = (float)t.FontSize;
                    canvas.DrawString(t.Text, (float)(t.X + ox), (float)(t.Baseline + oy), HorizontalAlignment.Left);
                    break;

                case LineCommand l:
                    canvas.StrokeColor = _view.InkColor;
                    canvas.StrokeSize = (float)l.Thickness;
                    canvas.StrokeLineCap = LineCap.Butt;
                    canvas.DrawLine((float)(l.X1 + ox), (float)(l.Y1 + oy), (float)(l.X2 + ox), (float)(l.Y2 + oy));
                    break;

                case PolylineCommand p:
                {
                    var path = new PathF();
                    path.MoveTo((float)(p.Points[0].X + ox), (float)(p.Points[0].Y + oy));
                    for (int i = 1; i < p.Points.Count; i++)
                        path.LineTo((float)(p.Points[i].X + ox), (float)(p.Points[i].Y + oy));
                    canvas.StrokeColor = _view.InkColor;
                    canvas.StrokeSize = (float)p.Thickness;
                    canvas.StrokeLineCap = LineCap.Round;
                    canvas.StrokeLineJoin = LineJoin.Round;
                    canvas.DrawPath(path);
                    break;
                }

                case RectCommand r:
                    canvas.StrokeColor = r.Dim ? _view.PlaceholderColor : _view.InkColor;
                    canvas.StrokeSize = (float)r.Thickness;
                    canvas.StrokeLineCap = LineCap.Butt;
                    canvas.DrawRectangle((float)(r.X + ox), (float)(r.Y + oy), (float)r.Width, (float)r.Height);
                    break;

                case IntegralSignCommand s:
                {
                    // A straight stem with a hook curling right at the top and left at the bottom.
                    float x = (float)(s.X + ox), w = (float)s.Width;
                    float top = (float)(s.Top + oy), bottom = (float)(s.Top + s.Height + oy), h = (float)s.Height;
                    float cx = x + 0.5f * w;
                    var path = new PathF();
                    path.MoveTo(x, bottom - 0.12f * h);
                    path.CurveTo(cx - 0.35f * w, bottom + 0.03f * h, cx, bottom - 0.02f * h, cx, bottom - 0.22f * h);
                    path.LineTo(cx, top + 0.22f * h);
                    path.CurveTo(cx, top + 0.02f * h, cx + 0.35f * w, top - 0.03f * h, x + w, top + 0.12f * h);
                    canvas.StrokeColor = _view.InkColor;
                    canvas.StrokeSize = (float)s.Thickness;
                    canvas.StrokeLineCap = LineCap.Round;
                    canvas.StrokeLineJoin = LineJoin.Round;
                    canvas.DrawPath(path);
                    break;
                }

                case SumSignCommand s:
                {
                    // Σ as a Z-shaped stroke; Π as two legs under a bar.
                    float x = (float)(s.X + ox), w = (float)s.Width;
                    float top = (float)(s.Top + oy), bottom = (float)(s.Top + s.Height + oy);
                    var path = new PathF();
                    if (s.IsProduct)
                    {
                        float inset = 0.1f * w;
                        path.MoveTo(x + inset, bottom);
                        path.LineTo(x + inset, top);
                        path.LineTo(x + w - inset, top);
                        path.LineTo(x + w - inset, bottom);
                    }
                    else
                    {
                        float mid = (top + bottom) / 2;
                        path.MoveTo(x + w, top);
                        path.LineTo(x, top);
                        path.LineTo(x + 0.55f * w, mid);
                        path.LineTo(x, bottom);
                        path.LineTo(x + w, bottom);
                    }
                    canvas.StrokeColor = _view.InkColor;
                    canvas.StrokeSize = (float)s.Thickness;
                    canvas.StrokeLineCap = LineCap.Butt;
                    canvas.StrokeLineJoin = LineJoin.Miter;
                    canvas.DrawPath(path);
                    break;
                }

                case ParenCommand p:
                {
                    // One quadratic curve per bracket; the control point sits far enough out that
                    // the curve's midpoint touches the outer edge of the bracket's box.
                    float top = (float)(p.Top + oy), bottom = (float)(p.Top + p.Height + oy), mid = (float)(p.Top + p.Height / 2 + oy);
                    float x = (float)(p.X + ox), w = (float)p.Width;
                    var path = new PathF();
                    if (p.IsOpen)
                    {
                        path.MoveTo(x + w, top);
                        path.QuadTo(x - w, mid, x + w, bottom);
                    }
                    else
                    {
                        path.MoveTo(x, top);
                        path.QuadTo(x + 2 * w, mid, x, bottom);
                    }
                    canvas.StrokeColor = _view.InkColor;
                    canvas.StrokeSize = (float)p.Thickness;
                    canvas.StrokeLineCap = LineCap.Round;
                    canvas.DrawPath(path);
                    break;
                }
            }
        }

        double ITextMeasurer.MeasureWidth(string text, double fontSize)
        {
            if (_canvas is null) return text.Length * fontSize * 0.55;
            var key = (text, (int)Math.Round(fontSize * 4));
            if (_widths.TryGetValue(key, out double width)) return width;
            width = _canvas.GetStringSize(text, TextFont, (float)fontSize).Width;
            _widths[key] = width;
            return width;
        }

        public Cursor? HitTest(double x, double y)
            => _layout?.NearestCaret(x - _originX, y - _originY)?.Cursor;
    }
}

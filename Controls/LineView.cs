using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Aurora.IO.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;

namespace Aurora.Avalonia.Controls
{
    /// <summary>
    /// Shows a text of any size, only the visible lines are read. Text can be selected with the mouse, a finger scrolls.
    /// The scroll bars are not part of the control, they use <see cref="FirstLine"/> and <see cref="HorizontalOffset"/>.
    /// </summary>
    public class LineView : Control
    {
        public static readonly StyledProperty<FontFamily> FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner<LineView>();
        public static readonly StyledProperty<double> FontSizeProperty = TextElement.FontSizeProperty.AddOwner<LineView>();
        public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<LineView>();
        public static readonly StyledProperty<IBrush?> SelectionBrushProperty = AvaloniaProperty.Register<LineView, IBrush?>(nameof(SelectionBrush), new SolidColorBrush(Color.FromArgb(0x80, 0x33, 0x99, 0xFF)));
        public static readonly StyledProperty<bool> IsWrappingProperty = AvaloniaProperty.Register<LineView, bool>(nameof(IsWrapping));

        private const double c_Margin = 6;
        private const int c_WheelLines = 3;
        private const int c_TouchInterval = 16;
        // share of the speed that is left after each interval, and the speed that is no movement any more
        private const double c_TouchFriction = 0.96;
        private const double c_TouchMinimum = 0.03;
        // a tap is never completely without a movement
        private const double c_TapMovement = 8;

        private readonly Dictionary<long, TextLayout> m_Layouts = new Dictionary<long, TextLayout>();
        private readonly DispatcherTimer m_SelectionTimer;
        private ILineSource? m_Source;
        private long m_FirstLine;
        // wrapped lines: number of rows of the first line above the visible area
        private int m_FirstRow;
        private double m_HorizontalOffset;
        private double m_RowHeight;
        private double m_ContentWidth;
        private TextPosition m_Anchor;
        private TextPosition m_Caret;
        private bool m_IsSelecting;
        private Point m_Mouse;
        // a finger moves the text continuously: hidden part of the first row
        private double m_Pixels;
        private bool m_IsTouching;
        private bool m_IsDoubleTap;
        private double m_TouchLength;
        private Point m_Touch;
        private long m_TouchTime;
        private Vector m_Speed;
        private readonly DispatcherTimer m_TouchTimer;

        static LineView()
        {
            FocusableProperty.OverrideDefaultValue<LineView>(true);
            ClipToBoundsProperty.OverrideDefaultValue<LineView>(true);
            CursorProperty.OverrideDefaultValue<LineView>(new Cursor(StandardCursorType.Ibeam));
        }

        public LineView()
        {
            // the mouse is outside while text is selected
            m_SelectionTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Input, (_, _) => SelectToMouse());
            m_SelectionTimer.Stop();
            m_TouchTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(c_TouchInterval), DispatcherPriority.Render, (_, _) => ContinueTouch());
            m_TouchTimer.Stop();
        }

        #region Properties
        public FontFamily FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
        public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
        public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
        public IBrush? SelectionBrush { get => GetValue(SelectionBrushProperty); set => SetValue(SelectionBrushProperty, value); }
        /// <summary>long lines continue in the next row</summary>
        public bool IsWrapping { get => GetValue(IsWrappingProperty); set => SetValue(IsWrappingProperty, value); }

        /// <summary>position, size or content changed: the scroll bars have to be updated</summary>
        public event Action? ScrollChanged;

        /// <summary>the text; it is not disposed by the control</summary>
        public ILineSource? Source
        {
            get => m_Source;
            set
            {
                m_Source = value;
                m_FirstLine = 0;
                m_FirstRow = 0;
                m_HorizontalOffset = 0;
                m_Pixels = 0;
                m_TouchTimer.Stop();
                m_Anchor = m_Caret = default;
                Reset();
            }
        }

        /// <summary>first visible line</summary>
        public long FirstLine
        {
            get => m_FirstLine;
            set
            {
                if (value == m_FirstLine)
                    return;
                m_FirstLine = Math.Max(0, value);
                m_FirstRow = 0;
                m_Pixels = 0;
                Update();
            }
        }

        public double HorizontalOffset
        {
            get => m_HorizontalOffset;
            set
            {
                m_HorizontalOffset = IsWrapping ? 0 : Math.Max(0, Math.Min(value, ContentWidth - ViewportWidth));
                Update();
            }
        }

        /// <summary>width of the widest line shown so far</summary>
        public double ContentWidth => m_ContentWidth;
        public double ViewportWidth => Math.Max(0, Bounds.Width - 2 * c_Margin);
        /// <summary>number of rows that are completely visible</summary>
        public int VisibleRows => Math.Max(1, (int)(Bounds.Height / RowHeight));
        /// <summary>largest useful value of <see cref="FirstLine"/></summary>
        public long LastFirstLine => GetEnd().Line;
        public bool HasSelection => m_Anchor != m_Caret;

        private double RowHeight
        {
            get
            {
                if (m_RowHeight <= 0)
                    m_RowHeight = Math.Ceiling(CreateLayout("Xg", double.PositiveInfinity, double.NaN).Height);
                return m_RowHeight;
            }
        }
        #endregion
        #region Public Methods
        /// <summary>more lines are known now</summary>
        public void Refresh()
        {
            // the last lines may have been incomplete
            ClearLayouts();
            Update();
        }

        /// <summary>selects a part of a line and scrolls to it</summary>
        public void Select(long line, int column, int length)
        {
            m_Anchor = new TextPosition(line, column);
            m_Caret = new TextPosition(line, column + length);
            m_Pixels = 0;
            if (line < m_FirstLine || line >= m_FirstLine + VisibleRows - 1 || IsWrapping)
            {
                m_FirstLine = Math.Max(0, line - VisibleRows / 3);
                m_FirstRow = 0;
            }
            if (!IsWrapping)
            {
                Rect bounds = GetLayout(line).HitTestTextRange(column, length).FirstOrDefault();
                if (bounds.Left < m_HorizontalOffset || bounds.Right > m_HorizontalOffset + ViewportWidth)
                    m_HorizontalOffset = Math.Max(0, bounds.Left - ViewportWidth / 3);
            }
            Update();
        }

        public void SelectAll()
        {
            if (m_Source == null || m_Source.Count == 0)
                return;
            long last = m_Source.Count - 1;
            m_Anchor = default;
            m_Caret = new TextPosition(last, m_Source.GetLine(last).Length);
            InvalidateVisual();
        }

        /// <summary>beginning of the selection, or the first visible line without one</summary>
        public (long Line, int Column) GetSearchStart() => HasSelection ? (Min(m_Anchor, m_Caret).Line, Min(m_Anchor, m_Caret).Column) : (m_FirstLine, 0);

        /// <param name="maxLength">the text ends after this number of characters</param>
        public string GetSelectedText(int maxLength = 50_000_000)
        {
            if (m_Source == null || !HasSelection)
                return string.Empty;
            TextPosition start = Min(m_Anchor, m_Caret);
            TextPosition end = start == m_Anchor ? m_Caret : m_Anchor;
            StringBuilder text = new StringBuilder();
            for (long line = start.Line; line <= end.Line && text.Length < maxLength; line++)
            {
                string content = m_Source.GetLine(line);
                int first = line == start.Line ? Math.Min(start.Column, content.Length) : 0;
                int last = line == end.Line ? Math.Min(end.Column, content.Length) : content.Length;
                if (line > start.Line)
                    text.Append(Environment.NewLine);
                text.Append(content, first, Math.Max(0, last - first));
            }
            return text.ToString();
        }

        /// <summary>moves the visible area</summary>
        public void ScrollRows(long rows)
        {
            if (m_Source == null)
                return;
            if (!IsWrapping)
                m_FirstLine = Math.Max(0, Math.Min(m_FirstLine + rows, m_Source.Count));
            else
            {
                TextPosition position = MoveRows(new TextPosition(m_FirstLine, m_FirstRow), rows);
                m_FirstLine = position.Line;
                m_FirstRow = position.Column;
            }
            Update();
        }

        /// <summary>moves the visible area continuously</summary>
        /// <param name="pixels">positive: towards the end of the text</param>
        public void ScrollPixels(double pixels)
        {
            if (m_Source == null)
                return;
            m_Pixels += pixels;
            long rows = (long)Math.Floor(m_Pixels / RowHeight);
            m_Pixels -= rows * RowHeight;
            TextPosition first = new TextPosition(m_FirstLine, m_FirstRow);
            bool isBeforeStart = rows < 0 && MoveRows(first, rows) == default && first < MoveRows(default, -rows);
            ScrollRows(rows);
            // nothing is hidden at the beginning and at the end
            if (isBeforeStart || !(new TextPosition(m_FirstLine, m_FirstRow) < GetEnd()))
            {
                m_Pixels = 0;
                m_Speed = default;
            }
        }
        #endregion
        #region Layout
        private TextLayout CreateLayout(string text, double width, double lineHeight)
        {
            return new TextLayout(text, new Typeface(FontFamily), FontSize, Foreground, TextAlignment.Left,
                                  double.IsInfinity(width) ? TextWrapping.NoWrap : TextWrapping.Wrap, maxWidth: width, lineHeight: lineHeight);
        }

        private TextLayout GetLayout(long line)
        {
            if (m_Layouts.TryGetValue(line, out TextLayout? layout))
                return layout;
            // control characters would change the layout, the number of characters stays the same
            char[] text = (m_Source?.GetLine(line) ?? string.Empty).ToCharArray();
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '\t' && (char.IsControl(text[i]) || text[i] == '\u2028' || text[i] == '\u2029'))
                    text[i] = '·';
            }
            layout = CreateLayout(new string(text), IsWrapping ? Math.Max(50, ViewportWidth) : double.PositiveInfinity, RowHeight);
            m_Layouts[line] = layout;
            return layout;
        }

        private int GetRows(long line) => IsWrapping ? Math.Max(1, GetLayout(line).TextLines.Count) : 1;

        /// <summary>the column of the position is the row inside the line here</summary>
        private TextPosition MoveRows(TextPosition position, long rows)
        {
            long line = position.Line;
            long row = position.Column + rows;
            while (row < 0 && line > 0)
                row += GetRows(--line);
            while (row >= GetRows(line) && line < (m_Source?.Count ?? 0) - 1)
                row -= GetRows(line++);
            return new TextPosition(line, (int)Math.Max(0, Math.Min(row, GetRows(line) - 1)));
        }

        /// <summary>first line and row if the end of the text is visible</summary>
        private TextPosition GetEnd()
        {
            long count = m_Source?.Count ?? 0;
            if (count == 0)
                return default;
            if (!IsWrapping)
                return new TextPosition(Math.Max(0, count - VisibleRows), 0);
            return MoveRows(new TextPosition(count - 1, GetRows(count - 1) - 1), 1 - VisibleRows);
        }

        private void Update()
        {
            TextPosition end = GetEnd();
            if (end < new TextPosition(m_FirstLine, m_FirstRow))
            {
                m_FirstLine = end.Line;
                m_FirstRow = end.Column;
            }
            // only the visible lines are kept
            if (m_Layouts.Count > 4 * VisibleRows + 100)
                ClearLayouts();
            InvalidateVisual();
            ScrollChanged?.Invoke();
        }

        private void Reset()
        {
            ClearLayouts();
            m_RowHeight = 0;
            m_ContentWidth = 0;
            Update();
        }

        private void ClearLayouts()
        {
            foreach (TextLayout layout in m_Layouts.Values)
                layout.Dispose();
            m_Layouts.Clear();
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == FontFamilyProperty || change.Property == FontSizeProperty || change.Property == ForegroundProperty || change.Property == IsWrappingProperty)
            {
                m_FirstRow = 0;
                if (IsWrapping)
                    m_HorizontalOffset = 0;
                Reset();
            }
            else if (change.Property == BoundsProperty)
            {
                if (IsWrapping)
                    ClearLayouts();
                Update();
            }
        }

        public override void Render(DrawingContext context)
        {
            // the whole area reacts to the mouse
            context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
            if (m_Source == null)
                return;
            TextPosition start = Min(m_Anchor, m_Caret);
            TextPosition end = start == m_Anchor ? m_Caret : m_Anchor;
            double y = -m_FirstRow * RowHeight - m_Pixels;
            double width = m_ContentWidth;
            for (long line = m_FirstLine; line < m_Source.Count && y < Bounds.Height; line++)
            {
                TextLayout layout = GetLayout(line);
                Point origin = new Point(c_Margin - m_HorizontalOffset, y);
                if (HasSelection && line >= start.Line && line <= end.Line)
                {
                    int length = m_Source.GetLine(line).Length;
                    int first = line == start.Line ? Math.Min(start.Column, length) : 0;
                    int last = line == end.Line ? Math.Min(end.Column, length) : length;
                    foreach (Rect part in layout.HitTestTextRange(first, last - first))
                        context.FillRectangle(SelectionBrush ?? Brushes.LightBlue, new Rect(origin.X + part.X, y + part.Y, part.Width, RowHeight));
                    // the line break is selected too
                    if (line < end.Line)
                        context.FillRectangle(SelectionBrush ?? Brushes.LightBlue, new Rect(origin.X + layout.HitTestTextPosition(length).X, y + (GetRows(line) - 1) * RowHeight, 5, RowHeight));
                }
                layout.Draw(context, origin);
                width = Math.Max(width, layout.WidthIncludingTrailingWhitespace);
                y += GetRows(line) * RowHeight;
            }
            if (width > m_ContentWidth && !IsWrapping)
            {
                m_ContentWidth = width;
                Dispatcher.UIThread.Post(() => ScrollChanged?.Invoke());
            }
        }
        #endregion
        #region Input
        private TextPosition GetPosition(Point point)
        {
            long count = m_Source?.Count ?? 0;
            if (count == 0)
                return default;
            double y = -m_FirstRow * RowHeight - m_Pixels;
            for (long line = m_FirstLine; line < count; line++)
            {
                double height = GetRows(line) * RowHeight;
                if (point.Y < y + height || line == count - 1)
                {
                    TextHitTestResult hit = GetLayout(line).HitTestPoint(new Point(Math.Max(0, point.X - c_Margin + m_HorizontalOffset), Math.Max(0, Math.Min(point.Y - y, height - 1))));
                    int column = hit.TextPosition + (hit.IsTrailing ? 1 : 0);
                    return new TextPosition(line, Math.Min(column, m_Source!.GetLine(line).Length));
                }
                y += height;
            }
            return default;
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                return;
            if (e.Pointer.Type == PointerType.Touch)
            {
                m_TouchTimer.Stop();
                // the second swipe of two quick ones looks like a double tap: decided when the finger is lifted
                m_IsDoubleTap = e.ClickCount == 2;
                m_TouchLength = 0;
                m_IsTouching = true;
                m_Touch = e.GetPosition(this);
                m_TouchTime = Environment.TickCount64;
                m_Speed = default;
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }
            Focus();
            m_Mouse = e.GetPosition(this);
            m_Caret = GetPosition(m_Mouse);
            if (e.ClickCount == 2)
                SelectWord();
            else
            {
                if (!e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                    m_Anchor = m_Caret;
                m_IsSelecting = true;
                e.Pointer.Capture(this);
            }
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (m_IsTouching)
            {
                MoveTouch(e.GetPosition(this));
                return;
            }
            if (!m_IsSelecting)
                return;
            m_Mouse = e.GetPosition(this);
            if (new Rect(Bounds.Size).Contains(m_Mouse))
                m_SelectionTimer.Stop();
            else
                m_SelectionTimer.Start();
            SelectToMouse();
        }

        private void MoveTouch(Point position)
        {
            Vector moved = m_Touch - position;
            m_TouchLength += moved.Length;
            long time = Environment.TickCount64;
            double elapsed = Math.Max(1, time - m_TouchTime);
            m_Touch = position;
            m_TouchTime = time;
            // the last movements count more
            m_Speed = m_Speed * 0.4 + moved / elapsed * 0.6;
            ScrollPixels(moved.Y);
            if (!IsWrapping)
                HorizontalOffset += moved.X;
        }

        private void EndTouch()
        {
            if (!m_IsTouching)
                return;
            m_IsTouching = false;
            if (m_TouchLength < c_TapMovement)
            {
                m_Anchor = m_Caret = GetPosition(m_Touch);
                if (m_IsDoubleTap)
                    SelectWord();
                InvalidateVisual();
                return;
            }
            // the finger rested at the end: no momentum
            if (Environment.TickCount64 - m_TouchTime < 60 && m_Speed.Length > c_TouchMinimum)
                m_TouchTimer.Start();
        }

        /// <summary>the text continues to move after the finger was lifted</summary>
        private void ContinueTouch()
        {
            Vector speed = m_Speed;
            ScrollPixels(speed.Y * c_TouchInterval);
            if (!IsWrapping)
                HorizontalOffset += speed.X * c_TouchInterval;
            // zero: the end was reached
            m_Speed = m_Speed == default ? default : speed * c_TouchFriction;
            if (m_Speed.Length < c_TouchMinimum)
                m_TouchTimer.Stop();
        }

        private void SelectToMouse()
        {
            if (m_Mouse.Y < 0)
                ScrollRows(-1);
            else if (m_Mouse.Y > Bounds.Height)
                ScrollRows(1);
            if (m_Mouse.X < 0)
                HorizontalOffset -= FontSize * 2;
            else if (m_Mouse.X > Bounds.Width)
                HorizontalOffset += FontSize * 2;
            m_Caret = GetPosition(new Point(m_Mouse.X, Math.Max(0, Math.Min(m_Mouse.Y, Bounds.Height - 1))));
            InvalidateVisual();
        }

        private void SelectWord()
        {
            string text = m_Source?.GetLine(m_Caret.Line) ?? string.Empty;
            int start = Math.Min(m_Caret.Column, text.Length);
            int end = start;
            while (start > 0 && IsWord(text[start - 1]))
                start--;
            while (end < text.Length && IsWord(text[end]))
                end++;
            m_Anchor = new TextPosition(m_Caret.Line, start);
            m_Caret = new TextPosition(m_Caret.Line, end);
        }

        private static bool IsWord(char character) => char.IsLetterOrDigit(character) || character == '_' || char.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark;

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            EndTouch();
            EndSelecting();
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            EndTouch();
            EndSelecting();
        }

        private void EndSelecting()
        {
            m_IsSelecting = false;
            m_SelectionTimer.Stop();
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            if (e.Delta.X != 0 || e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                HorizontalOffset -= (e.Delta.X != 0 ? e.Delta.X : e.Delta.Y) * FontSize * 4;
            else
                ScrollRows((long)Math.Round(-e.Delta.Y * c_WheelLines));
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            bool isControl = e.KeyModifiers == KeyModifiers.Control;
            if (e.Handled || !isControl && e.KeyModifiers != KeyModifiers.None)
                return;
            e.Handled = true;
            switch (e.Key)
            {
                case Key.Up:
                    ScrollRows(-1);
                    break;
                case Key.Down:
                    ScrollRows(1);
                    break;
                case Key.PageUp:
                    ScrollRows(1 - VisibleRows);
                    break;
                case Key.PageDown or Key.Space:
                    ScrollRows(VisibleRows - 1);
                    break;
                case Key.Home:
                    m_HorizontalOffset = 0;
                    m_FirstRow = 0;
                    m_FirstLine = 0;
                    Update();
                    break;
                case Key.End:
                    TextPosition end = GetEnd();
                    m_FirstLine = end.Line;
                    m_FirstRow = end.Column;
                    Update();
                    break;
                case Key.Left:
                    HorizontalOffset -= FontSize * 4;
                    break;
                case Key.Right:
                    HorizontalOffset += FontSize * 4;
                    break;
                case Key.A when isControl:
                    SelectAll();
                    break;
                default:
                    e.Handled = false;
                    break;
            }
        }
        #endregion

        private static TextPosition Min(TextPosition a, TextPosition b) => b < a ? b : a;

        private readonly record struct TextPosition(long Line, int Column)
        {
            public static bool operator <(TextPosition a, TextPosition b) => a.Line < b.Line || a.Line == b.Line && a.Column < b.Column;
            public static bool operator >(TextPosition a, TextPosition b) => b < a;
        }
    }
}

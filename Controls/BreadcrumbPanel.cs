using System;
using Avalonia;
using Avalonia.Controls;

namespace Aurora.Avalonia.Controls
{
    /// <summary>
    /// Arranges its children in one line. If there is not enough space, the children at the beginning are left out.
    /// The first child is the placeholder for them (e.g. "..."), it is only visible in this case.
    /// </summary>
    public class BreadcrumbPanel : Panel
    {
        public BreadcrumbPanel()
        {
            // children without space are arranged outside
            ClipToBounds = true;
        }

        /// <summary>index of the first visible child, not counting the placeholder</summary>
        public int FirstVisible { get; private set; } = 1;

        protected override Size MeasureOverride(Size availableSize)
        {
            double width = 0;
            double height = 0;
            for (int i = 0; i < Children.Count; i++)
            {
                Children[i].Measure(new Size(double.PositiveInfinity, availableSize.Height));
                height = Math.Max(height, Children[i].DesiredSize.Height);
                if (i > 0)
                    width += Children[i].DesiredSize.Width;
            }
            return new Size(Math.Min(width, availableSize.Width), height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (Children.Count == 0)
                return finalSize;
            FirstVisible = GetFirstVisible(finalSize.Width);
            double left = 0;
            for (int i = 0; i < Children.Count; i++)
            {
                Control child = Children[i];
                bool visible = i == 0 ? FirstVisible > 1 : i >= FirstVisible;
                if (!visible)
                {
                    child.Arrange(new Rect(new Point(-100000, 0), child.DesiredSize));
                    continue;
                }
                // the last one may be larger than the whole panel
                double width = Math.Min(child.DesiredSize.Width, Math.Max(0, finalSize.Width - left));
                child.Arrange(new Rect(left, 0, width, finalSize.Height));
                left += width;
            }
            return finalSize;
        }

        private int GetFirstVisible(double available)
        {
            double total = 0;
            for (int i = 1; i < Children.Count; i++)
                total += Children[i].DesiredSize.Width;
            // rounding of the layout
            if (total <= available + 0.5)
                return 1;
            available -= Children[0].DesiredSize.Width;
            int first = 1;
            while (first < Children.Count - 1 && total > available)
                total -= Children[first++].DesiredSize.Width;
            return first;
        }
    }
}

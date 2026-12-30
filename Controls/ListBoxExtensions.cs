using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Aurora.Avalonia.Controls
{
    public static class ListBoxExtensions
    {
        /// <summary>
        /// Scrolls to the selected item and gives it the keyboard focus. Without it the arrow keys start at the first item
        /// after the content of the list was replaced.
        /// </summary>
        public static void FocusSelectedItem(this ListBox list)
        {
            // the containers of new items are created by the next layout
            Dispatcher.UIThread.Post(() =>
                                     {
                                         int index = list.SelectedIndex;
                                         if (index >= 0)
                                             list.ScrollIntoView(index);
                                         list.UpdateLayout();
                                         if (index < 0 || list.ContainerFromIndex(index) is not { } container || !container.Focus(NavigationMethod.Directional))
                                             list.Focus();
                                     }, DispatcherPriority.Loaded);
        }
    }
}

using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace Aurora.Avalonia.Dialogs
{
    /// <summary>
    /// shows a message with any number of buttons
    /// </summary>
    public partial class MessageDialog : Window
    {
        /// <summary>result if the dialog is closed without a button</summary>
        public const int NoButton = -1;

        /// <summary>for the designer</summary>
        public MessageDialog() : this(string.Empty, string.Empty, new[] { "OK" }, 0, null)
        {
        }

        private MessageDialog(string title, string message, IReadOnlyList<string> buttons, int defaultButton, string? option)
        {
            InitializeComponent();
            Title = title;
            MessageText.Text = message;
            OptionBox.Content = option;
            OptionBox.IsVisible = option != null;
            for (int i = 0; i < buttons.Count; i++)
            {
                int index = i;
                Button button = new Button
                                {
                                    Content = buttons[i], MinWidth = 80, Margin = new Thickness(8, 0, 0, 0),
                                    HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = i == defaultButton
                                };
                button.Click += (_, _) => Close(new MessageResult(index, OptionBox.IsChecked == true));
                ButtonPanel.Children.Add(button);
                if (i == defaultButton)
                    Opened += (_, _) => button.Focus(NavigationMethod.Tab);
            }
            KeyDown += (_, e) => e.Handled = e.KeyModifiers == KeyModifiers.None && HandleKey(e.Key, defaultButton);
        }

        private bool HandleKey(Key key, int defaultButton)
        {
            switch (key)
            {
                case Key.Escape:
                    Close();
                    return true;
                case Key.Left:
                case Key.Up:
                    MoveFocus(-1, defaultButton);
                    return true;
                case Key.Right:
                case Key.Down:
                    MoveFocus(1, defaultButton);
                    return true;
                // the text itself cannot get the focus with the keyboard
                case Key.PageUp:
                    MessageScroller.PageUp();
                    return true;
                case Key.PageDown:
                    MessageScroller.PageDown();
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>the arrow keys go from button to button, after the last one the first one follows</summary>
        private void MoveFocus(int offset, int defaultButton)
        {
            int count = ButtonPanel.Children.Count;
            if (count == 0)
                return;
            int focused = -1;
            for (int i = 0; i < count; i++)
            {
                if (ButtonPanel.Children[i].IsFocused)
                    focused = i;
            }
            // from the check box or the text to the buttons
            int next = focused < 0 ? System.Math.Max(0, System.Math.Min(defaultButton, count - 1)) : (focused + offset + count) % count;
            ButtonPanel.Children[next].Focus(NavigationMethod.Directional);
        }

        /// <summary>
        /// shows the dialog and waits for the answer
        /// </summary>
        /// <param name="defaultButton">index of the button with the focus</param>
        /// <param name="option">text of an additional check box, null: none</param>
        public static async Task<MessageResult> ShowAsync(Window owner, string title, string message, IReadOnlyList<string> buttons, int defaultButton = 0, string? option = null)
        {
            MessageDialog dialog = new MessageDialog(title, message, buttons, defaultButton, option);
            return await dialog.ShowDialog<MessageResult?>(owner) ?? new MessageResult(NoButton, false);
        }

        /// <summary>
        /// asks a question, the safe answer "Cancel" is the default
        /// </summary>
        /// <returns>false if it was cancelled or closed</returns>
        public static async Task<bool> ConfirmAsync(Window owner, string title, string message, string acceptText)
        {
            return (await ShowAsync(owner, title, message, new[] { acceptText, "Cancel" }, 1)).Button == 0;
        }
    }

    public class MessageResult
    {
        public MessageResult(int button, bool isOptionChecked)
        {
            Button = button;
            IsOptionChecked = isOptionChecked;
        }

        /// <summary>index of the button, <see cref="MessageDialog.NoButton"/> if there was none</summary>
        public int Button { get; }
        public bool IsOptionChecked { get; }
    }
}

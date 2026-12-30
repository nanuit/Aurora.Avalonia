using System;
using System.Threading.Tasks;
using Avalonia.Controls;

namespace Aurora.Avalonia.Dialogs
{
    /// <summary>
    /// asks for a text
    /// </summary>
    public partial class InputDialog : Window
    {
        /// <summary>for the designer</summary>
        public InputDialog() : this(string.Empty, string.Empty, string.Empty, "OK", null)
        {
        }

        private InputDialog(string title, string label, string value, string acceptText, int? selectionLength)
        {
            InitializeComponent();
            Title = title;
            LabelText.Text = label;
            InputBox.Text = value;
            AcceptButton.Content = acceptText;
            AcceptButton.Click += (_, _) => Close(InputBox.Text ?? string.Empty);
            CancelButton.Click += (_, _) => Close();
            Opened += (_, _) =>
                      {
                          InputBox.Focus();
                          InputBox.SelectionStart = 0;
                          InputBox.SelectionEnd = Math.Min(selectionLength ?? value.Length, value.Length);
                      };
        }

        /// <summary>
        /// shows the dialog and waits for the input
        /// </summary>
        /// <param name="selectionLength">number of characters selected at the beginning, null: everything</param>
        /// <returns>null if it was cancelled</returns>
        public static Task<string?> ShowAsync(Window owner, string title, string label, string value, string acceptText = "OK", int? selectionLength = null)
        {
            return new InputDialog(title, label, value, acceptText, selectionLength).ShowDialog<string?>(owner);
        }
    }
}

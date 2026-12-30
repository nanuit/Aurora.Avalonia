# Aurora.Avalonia

General classes for Avalonia applications, the counterpart of Aurora.Wpf for Windows, Linux, macOS and Android.

| Class | Purpose |
|---|---|
| `Behaviors.WindowPlacement` | stores position, size and state of a window and restores them (desktop) |
| `Dialogs.MessageDialog` | shows a message or asks a question with any number of buttons (desktop) |
| `Dialogs.InputDialog` | asks for a text (desktop) |
| `Controls.BreadcrumbPanel` | one line of elements, the first ones are replaced by a placeholder if there is not enough space |
| `Controls.LineView` | shows texts of any size, only the visible lines are read (`Aurora.IO.Text.ILineSource`) |
| `Controls.ListBoxExtensions` | gives the keyboard focus to the selected item of a list |

Android has no windows: the classes marked with "desktop" cannot be used there.

```csharp
WindowPlacement.Manage(window, "MyApplication", "MainWindow");

string? name = await InputDialog.ShowAsync(window, "Rename", "New name", "file.txt", "Rename", selectionLength: 4);

bool delete = await MessageDialog.ConfirmAsync(window, "Delete", "Delete the file?", "Delete");
```

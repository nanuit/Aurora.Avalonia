# Aurora.Avalonia

Dialogs, controls and window placement for Avalonia applications, the counterpart of [Aurora.Wpf](https://github.com/nanuit/Aurora.Wpf) for Windows, Linux, macOS and Android.

```
dotnet add package Aurora.Avalonia
```

Target: .NET 10 with Avalonia 12. License: GPL-3.0-or-later.

## Contents

- [Overview](#overview)
- [Window placement](#window-placement)
- [Messages and questions](#messages-and-questions)
- [Asking for a text](#asking-for-a-text)
- [Breadcrumbs](#breadcrumbs)
- [Texts of any size](#texts-of-any-size)
- [Focus in lists](#focus-in-lists)
- [Known limitations](#known-limitations)

## Overview

| Class | Purpose | Android |
|---|---|---|
| `Behaviors.WindowPlacement` | stores position, size and state of a window and restores them | no |
| `Behaviors.StoredWindowState` | the stored values | no |
| `Dialogs.MessageDialog`, `Dialogs.MessageResult` | shows a message or asks a question with any number of buttons | no |
| `Dialogs.InputDialog` | asks for a text | no |
| `Controls.BreadcrumbPanel` | one line of elements, the first ones are replaced by a placeholder if there is not enough space | yes |
| `Controls.LineView` | shows texts of any size, only the visible lines are read | yes |
| `Controls.ListBoxExtensions` | gives the keyboard focus to the selected item of a list | yes |

Android has no windows: the classes marked with "no" cannot be used there.

In XAML:

```xml
xmlns:controls="using:Aurora.Avalonia.Controls"
```

## Window placement

Call `Manage` before the window is shown, for example in its constructor:

```csharp
WindowPlacement.Manage(window, "MyApplication", "MainWindow");
```

The values are read when the window opens and written when it is closed, on Windows to `%LOCALAPPDATA%\MyApplication\MainWindow`. Every window needs its own name.

- The window stays on a visible screen, even if the screen it was on is gone.
- For a maximized window the normal size is kept. A minimized window opens in its normal size.
- Errors while restoring are written to the log with NLog, the window opens at its default position then.

## Messages and questions

```csharp
bool delete = await MessageDialog.ConfirmAsync(window, "Delete", "Delete the file?", "Delete");
```

`ConfirmAsync` has the given button and "Cancel". "Cancel" is the default, so that the Enter key does no harm. The result is `false` if the dialog is closed or left with Escape.

`ShowAsync` has any number of buttons and an optional check box:

```csharp
MessageResult result = await MessageDialog.ShowAsync(window, "Copy", "The file exists.",
    new[] { "Overwrite", "Skip", "Cancel" }, defaultButton: 1, option: "For all files");

if (result.Button == 0 && result.IsOptionChecked)
    Console.WriteLine("overwrite everything");
if (result.Button == MessageDialog.NoButton)
    Console.WriteLine("closed without an answer");
```

`Button` is the index of the button.

Keys: the arrow keys and Tab change the button, Enter executes the one with the focus, Esc closes the dialog, Page Up and Page Down scroll a
long message. The text can be selected with the mouse, it is no tab stop.

## Asking for a text

```csharp
string? name = await InputDialog.ShowAsync(window, "Rename", "New name", "file.txt", "Rename", selectionLength: 4);
```

The result is `null` if it was cancelled and can be an empty text otherwise. `selectionLength` is the number of characters selected at the beginning, here `file` without the extension. Without it the whole text is selected. With `isPassword: true` the input is not readable.

## Breadcrumbs

The first child of a `BreadcrumbPanel` is the placeholder. It is only visible if there is not enough space for all other children. Then the ones at the beginning are left out, the last one is always visible:

```xml
<controls:BreadcrumbPanel>
  <Button Content="…" />
  <Button Content="C:" />
  <Button Content="projects" />
  <Button Content="aurora" />
</controls:BreadcrumbPanel>
```

`FirstVisible` is the index of the first visible child, not counting the placeholder. Use it to offer the missing ones, for example in a menu of the placeholder.

## Texts of any size

`LineView` shows an `ILineSource` of [Aurora.IO](https://github.com/nanuit/Aurora.IO), for example an `IndexedTextFile` or a `HexFile`. Only the visible lines are read, so the size of the file does not matter.

```xml
<controls:LineView FontFamily="Consolas" FontSize="13" IsWrapping="False" />
```

```csharp
view.Source = source;
view.ScrollChanged += () => scrollBar.Value = view.FirstLine;

view.Select(line: 120, column: 4, length: 10);
string text = view.GetSelectedText();
```

| Member | Purpose |
|---|---|
| `Source` | the text; the control does not dispose it |
| `Refresh()` | to be called when the source knows more lines |
| `FirstLine`, `LastFirstLine` | first visible line and its largest useful value, for a vertical scroll bar |
| `HorizontalOffset`, `ContentWidth`, `ViewportWidth` | the same for a horizontal scroll bar; `ContentWidth` is the widest line shown so far |
| `VisibleRows`, `ScrollRows(rows)`, `ScrollPixels(pixels)` | number of visible rows, moves the text by rows or continuously |
| `ScrollChanged` | position, size or content has changed |
| `IsWrapping` | long lines continue in the next row |
| `Select`, `SelectAll`, `HasSelection`, `GetSelectedText(maxLength)` | selection; the text ends after `maxLength` characters (50 million by default) |
| `GetSearchStart()` | line and column where a search should begin |
| `FontFamily`, `FontSize`, `Foreground`, `SelectionBrush` | appearance |

| Input | Action |
|---|---|
| arrow keys, Page Up, Page Down, Space, Home, End | scroll |
| mouse wheel, with Shift | scroll vertically, horizontally |
| drag, Shift+click, double click | select, extend the selection, select a word |
| a finger, a double tap | scroll with momentum, select a word |
| Ctrl+A | select everything |

The control has no scroll bars and does not copy to the clipboard: the application adds both with the members above.

## Focus in lists

After the content of a `ListBox` was replaced, the arrow keys start at the first item, even if another one is selected. This gives the focus to the selected item and scrolls to it:

```csharp
list.FocusSelectedItem();
```

It works after the next layout, so it can be called directly after the items were changed. Without a selected item the list gets the focus.

## Known limitations

- "Cancel" in `ConfirmAsync` and `InputDialog` cannot be translated.
- On macOS `Ctrl+A` is used instead of `Cmd+A` in `LineView`.

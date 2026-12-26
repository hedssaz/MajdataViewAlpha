// Gives every linked source the names its WPF usings used to provide. A using alias inside a file
// beats an imported namespace, so the System.Drawing files keep their own Color, Pen and Brush.
// A global alias beats two clashing namespaces, but must not repeat an alias some file declares.
global using System;
global using System.Collections.Generic;
global using System.Linq;
global using System.Threading;
global using System.Threading.Tasks;
global using Avalonia;
global using Avalonia.Controls;
global using Avalonia.Controls.Documents;
global using Avalonia.Controls.Presenters;
global using Avalonia.Controls.Primitives;
global using Avalonia.Controls.Templates;
global using Avalonia.Data;
global using Avalonia.Input;
global using Avalonia.Interactivity;
global using Avalonia.Layout;
global using Avalonia.Media;
global using Avalonia.Media.Imaging;
global using AvaloniaEdit;
global using AvaloniaEdit.CodeCompletion;
global using AvaloniaEdit.Document;
global using AvaloniaEdit.Editing;
global using AvaloniaEdit.Rendering;
global using MajdataMac;
global using MajdataMac.Compat;

// WPF's Control has Background, Template and Padding; Avalonia keeps those on TemplatedControl.
global using Control = Avalonia.Controls.Primitives.TemplatedControl;
global using FrameworkElement = Avalonia.Controls.Control;
global using UIElement = Avalonia.Controls.Control;
global using DependencyObject = Avalonia.AvaloniaObject;
global using ContentElement = Avalonia.AvaloniaObject;
global using DependencyProperty = Avalonia.AvaloniaProperty;
global using Window = System.Windows.Window;
global using UserControl = System.Windows.Controls.UserControl;
global using MouseButton = System.Windows.Input.MouseButton;

global using ImageSource = Avalonia.Media.IImage;
global using BitmapSource = Avalonia.Media.Imaging.Bitmap;
global using FontFamily = Avalonia.Media.FontFamily;
global using FormattedText = System.Windows.Media.FormattedText;
global using Typeface = Avalonia.Media.Typeface;
global using Brushes = System.Windows.Media.Brushes;
global using BrushConverter = System.Windows.Media.BrushConverter;
global using ContextMenu = System.Windows.Controls.ContextMenu;
global using ToolTip = System.Windows.Controls.ToolTip;
global using DataFormats = System.Windows.DataFormats;
global using RenderTargetBitmap = System.Windows.Media.Imaging.RenderTargetBitmap;
global using CroppedBitmap = System.Windows.Media.Imaging.CroppedBitmap;

global using RoutedEventHandler = System.EventHandler<Avalonia.Interactivity.RoutedEventArgs>;
global using SelectionChangedEventHandler = System.EventHandler<Avalonia.Controls.SelectionChangedEventArgs>;
global using TextChangedEventHandler = System.EventHandler<Avalonia.Controls.TextChangedEventArgs>;
global using KeyGesture = System.Windows.Input.KeyGesture;
global using InputGesture = System.Windows.Input.KeyGesture;
global using TextCompositionEventArgs = Avalonia.Input.TextInputEventArgs;
global using KeyboardFocusChangedEventArgs = Avalonia.Input.FocusChangedEventArgs;
global using TextElement = Avalonia.Controls.Documents.TextElement;
global using UniformGrid = Avalonia.Controls.Primitives.UniformGrid;
global using ScrollBar = Avalonia.Controls.Primitives.ScrollBar;
global using Binding = Avalonia.Data.Binding;
global using TextEditor = ICSharpCode.AvalonEdit.TextEditor;
global using VisualYPosition = AvaloniaEdit.Rendering.VisualYPosition;

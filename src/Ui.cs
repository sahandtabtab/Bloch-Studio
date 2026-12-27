using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Bloch
{
    static class Ui
    {
        public static Grid Load(string name)
        {
            using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                return (Grid)XamlReader.Load(resource);
        }

        public static void Apply(FrameworkElement root, Palette p)
        {
            var r = root.Resources;
            r["Paper"] = Palette.Brush(p.Paper);
            r["Panel"] = Palette.Brush(p.Panel);
            r["Rule"] = Palette.Brush(p.Rule);
            r["Hover"] = Palette.Brush(p.Hover);
            r["Ink"] = Palette.Brush(p.Ink);
            r["Muted"] = Palette.Brush(p.Muted);
            r["Accent"] = Palette.Brush(p.Accent);
            r["Gold"] = Palette.Brush(p.Colors[1]);
        }

        static readonly Dictionary<string, string> Icons = new Dictionary<string, string> {
            { "Undo", "M 7,3 L 2,8 7,13 M 2,8 H 11 Q 16,8 16,13 V 15" },
            { "Redo", "M 11,3 L 16,8 11,13 M 16,8 H 7 Q 2,8 2,13 V 15" },
            { "Moon", "M 8,1.8 A 7.3,7.3 0 1 0 16.2,10 A 6.5,6.5 0 0 1 8,1.8 Z" },
            { "Sun", "M 9,5 A 4,4 0 1 0 9.01,5 M9,1 V2 M9,16 V17 M1,9 H2 M16,9 H17 M3,3 L4,4 M14,14 L15,15 M3,15 L4,14 M14,4 L15,3" },
            { "Open", "M 1,14 V 3 H 7 L 9,5 H 15 V 7 M 1,15 L 3,8 H 17 L 15,15 Z" },
            { "Save", "M2,2 H13 L16,5 V16 H2 Z M6,2 V7 H12 V2 M5,16 V11 H13 V16" },
            { "Export", "M9,1 V12 M5,8 L9,12 13,8 M2,12 V16 H16 V12" },
            { "Plus", "M 2.5,9 H 15.5 M 9,2.5 V 15.5" },
            { "Minus", "M 3,9 H 15" },
            { "Home", "M 9,3 A6,6 0 1 0 9.01,3 M9,0.5 V5 M9,13 V17.5 M.5,9 H5 M13,9 H17.5" },
            { "Focus", "M 2,6 V2 H6 M12,2 H16 V6 M16,12 V16 H12 M6,16 H2 V12" },
            { "Play", "M 4,2 L 15,9 4,16 Z" },
            { "Pause", "M 4,3 H 7 V15 H4 Z M 11,3 H14 V15 H11 Z" },
            { "Prev", "M3,3 V15 M 14,3 L 6,9 14,15 Z" },
            { "Next", "M15,3 V15 M 4,3 L 12,9 4,15 Z" },
            { "Loop", "M2,9 V7 Q2,4 5,4 H15 M12,1 L15,4 12,7 M16,9 V11 Q16,14 13,14 H3 M6,11 L3,14 6,17" },
            { "Visible", "M1,9 Q9,-3 17,9 Q9,21 1,9 Z M9,6.5 A2.5,2.5 0 1 0 9.01,6.5" },
            { "Hidden", "M 2,2 L16,16 M 6,4 Q12,1 17,9 L15,11 M 3,7 L1,9 Q6,16 12,14" },
            { "Reload", "M2,8 A7,7 0 1 1 3,13 M2,3 V8 H7" },
            { "Duplicate", "M6,6 H16 V16 H6 Z M 2,12 V2 H12" },
            { "Remove", "M2,4 H16 M6,4 V2 H12 V4 M4,4 L5,16 H13 L14,4 M7.5,7 V13 M10.5,7 V13" },
            { "Down", "M 5,7 L 9,11 13,7" },
            { "Camera", "M 9,1.5 L16.5,9 9,16.5 1.5,9 Z" }
        };

        public static Grid Icon(string id)
        {
            var grid = new Grid { Width = 18, Height = 18 };
            var path = new Path { Data = Geometry.Parse(Icons[id]), StrokeLineJoin = PenLineJoin.Round,
                StrokeThickness = 1.45, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            var binding = new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1) };
            path.SetBinding(Shape.StrokeProperty, binding);
            if (id == "Play" || id == "Pause") path.SetBinding(Shape.FillProperty, binding);
            grid.Children.Add(path);
            return grid;
        }

        public static void ButtonText(Button button, string icon, string label = null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Icon(icon));
            if (label != null)
                row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 0) });
            button.Content = row;
            System.Windows.Automation.AutomationProperties.SetName(button, label ?? icon);
        }

        public static void SelectText(Button button, string value)
        {
            var row = new DockPanel();
            var arrow = Icon("Down");
            DockPanel.SetDock(arrow, Dock.Right);
            arrow.Margin = new Thickness(5, 0, 0, 0);
            row.Children.Add(arrow);
            var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            if (value.Length == 1 && "XYZ".Contains(value))
            {
                label.Inlines.Add(new System.Windows.Documents.Run("M") { FontStyle = FontStyles.Italic });
                label.Inlines.Add(new System.Windows.Documents.Run(value.ToLowerInvariant()) {
                    BaselineAlignment = BaselineAlignment.Subscript, FontSize = 12, FontStyle = FontStyles.Italic
                });
            }
            else label.Text = value;
            row.Children.Add(label);
            button.Content = row;
            System.Windows.Automation.AutomationProperties.SetName(button, value);
        }

        public static ContextMenu Menu(Button target)
        {
            return new ContextMenu {
                PlacementTarget = target, Placement = PlacementMode.Bottom,
                MinWidth = Math.Max(135, target.ActualWidth), FontFamily = target.FontFamily, FontSize = 15,
                Background = (Brush)target.FindResource("Panel"), Foreground = (Brush)target.FindResource("Ink"),
                BorderBrush = (Brush)target.FindResource("Rule")
            };
        }

        public static void Options(Button target, string[] names, int selected, Action<int> choose)
        {
            var menu = Menu(target);
            target.ContextMenu = menu;
            menu.Closed += delegate { if (target.ContextMenu == menu) target.ContextMenu = null; };
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                var item = new MenuItem { Header = names[i], IsChecked = i == selected, Padding = new Thickness(8, 5, 12, 5) };
                item.Click += delegate { choose(index); };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }
    }
}

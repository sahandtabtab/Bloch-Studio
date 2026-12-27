using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Bloch
{
    static partial class Tests
    {
        static void Capture(Grid root, int width, int height, string file)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                root.Measure(new Size(width, height));
                root.Arrange(new Rect(0, 0, width, height));
                root.UpdateLayout();
            }
            Project.WriteFile(Path.GetFullPath("out/" + file + ".png"), s => Export.WriteBitmap(root, width, height, s));
        }

        static partial void EditorChecks()
        {
            var editor = new Editor(null, Bloch.Example.Create());
            var root = editor.Root;
            Action<string> click = name => ((Button)root.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Capture(root, 1400, 880, "editor");
            click("Theme");
            editor.Edit(f => { f.Orbit(); f.Seek(6.8); });
            Capture(root, 1180, 700, "dark");
            var plot = (Grid)root.FindName("Plot");
            Check(plot.ActualHeight <= 96 && plot.ActualHeight >= 84, "short window graph reflow");
            Check(editor.Scene.Dark, "theme");
            click("Undo");
            click("Next");
            Near(editor.Scene.Time, 409.0 / 60, "step forward");
            click("Prev");
            Near(editor.Scene.Time, 6.8, "step back");
            click("Top");
            Near(editor.Scene.View.Pitch, Math.PI / 2, "top camera");
            click("Duplicate");
            Check(editor.Scene.Layers.Count == 3 && editor.Scene.Selected == 2, "duplicate and select");
            click("Undo");
            Check(editor.Scene.Layers.Count == 2 && editor.Scene.Selected == 0, "undo");
            click("Redo");
            click("Remove");
            Check(editor.Scene.Layers.Count == 2, "redo and remove");
            var track = Read("0,0,0,1\n1,0,0,-1");
            editor.ImportTrack(track, "Trial", Sampling.Linear, false);
            editor.Seek(.5);
            Check(editor.Scene.Layers.Count == 1 && !editor.Scene.Demo, "replace demo");
            Near(editor.Scene.Active.Value(editor.Scene.Time).Length, 0, "crossing origin");
            editor.ImportTrack(track, "Reference", Sampling.Hold, false);
            editor.Edit(f => { f.Active.Stroke = Stroke.Dashed; f.Channel = Channel.Separation; });
            editor.ImportTrack(Read("1,0,0"), "Updated", Sampling.Hold, true);
            Check(editor.Scene.Active.Stroke == Stroke.Dashed && editor.Scene.Active.Name == "Reference", "reload retains style");
            var before = editor.Scene;
            Invalid(() => editor.Edit(f => f.Active.Scale = -1));
            Check(editor.Scene == before, "failure preserves previous figure");
            click("Theme");
            root.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, new System.Windows.Media.FontFamily("Cambria"));
            Capture(root, 980, 620, "compact");
            click("Focus");
            Check(((Border)root.FindName("Timeline")).Visibility == Visibility.Collapsed, "presentation");
            click("Focus");
            editor.ImportTrack(Read("0,0,0"), "Zero", Sampling.Hold, true);
            click("Remove");
            editor.ImportTrack(Read("0,0,0"), "Zero", Sampling.Hold, true);
            Check(!((Button)root.FindName("Play")).IsEnabled, "still disables playback");
        }
    }
}

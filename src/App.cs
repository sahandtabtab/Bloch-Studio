using System;
using System.Windows;
using System.Reflection;

[assembly: AssemblyTitle("Bloch Studio")]
[assembly: AssemblyProduct("Bloch Studio")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Bloch Studio contributors")]
[assembly: AssemblyVersion("0.1.0.0")]

namespace Bloch
{
    static class App
    {
        [STAThread]
        public static void Main()
        {
            var app = new Application();
            var work = SystemParameters.WorkArea;
            var window = new Window {
                Title = "Bloch Studio", WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Width = Math.Min(1440, work.Width * .94), Height = Math.Min(930, work.Height * .94),
                MinWidth = Math.Min(980, work.Width), MinHeight = Math.Min(620, work.Height),
                Background = Palette.Brush(new Palette(false).Paper),
                WindowState = work.Width < 1400 || work.Height < 850 ? WindowState.Maximized : WindowState.Normal
            };
            new Editor(window, Example.Create(), AppDomain.CurrentDomain.BaseDirectory);
            app.Run(window);
        }
    }
}

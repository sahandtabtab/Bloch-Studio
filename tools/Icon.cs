using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class Icon
{
    // Original mark drawn at build time. The finished app needs no loose icon files.
    [System.STAThread]
    public static void Main()
    {
        var image = new DrawingVisual();
        using (var dc = image.RenderOpen())
        {
            var blue = new SolidColorBrush(Color.FromRgb(7, 95, 164));
            var paper = new SolidColorBrush(Color.FromRgb(255, 254, 250));
            var gold = new SolidColorBrush(Color.FromRgb(255, 189, 86));
            var c = new Point(128, 128);
            dc.DrawRoundedRectangle(blue, null, new Rect(4, 4, 248, 248), 54, 54);
            dc.DrawEllipse(null, new Pen(paper, 10), c, 92, 92);
            dc.PushTransform(new RotateTransform(-16, 128, 128));
            dc.DrawEllipse(null, new Pen(paper, 6), c, 92, 32);
            dc.Pop();
            dc.DrawLine(new Pen(gold, 15), c, new Point(177, 58));
            dc.DrawGeometry(gold, null, Geometry.Parse("M 191,37 L 183,87 147,62 Z"));
            dc.DrawEllipse(gold, null, c, 15, 15);
        }
        var bitmap = new RenderTargetBitmap(256, 256, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(image);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var bytes = new MemoryStream())
        using (var output = new BinaryWriter(File.Create("out/Studio.ico")))
        {
            encoder.Save(bytes);
            output.Write(new byte[] { 0, 0, 1, 0, 1, 0, 0, 0, 0, 0, 1, 0, 32, 0 });
            output.Write((int)bytes.Length);
            output.Write(22);
            output.Write(bytes.ToArray());
        }
    }
}

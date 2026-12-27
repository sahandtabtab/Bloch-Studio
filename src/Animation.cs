using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloch
{
    // A fixed-rate clip includes its first frame and excludes its right boundary.
    sealed class Animation
    {
        readonly Figure scene;
        readonly double start;
        readonly int pixels, fps;
        readonly bool gif, transparent, includePlots;
        public readonly int Count;

        public Animation(Figure source, int pixels, int fps, bool gif, bool transparent, bool includePlots = false)
        {
            if (source.Duration <= 0) throw new InvalidDataException("Import multiple samples to export an animation.");
            scene = source.Copy();
            this.pixels = pixels;
            this.fps = fps;
            this.gif = gif;
            this.transparent = transparent && !gif;
            this.includePlots = includePlots;
            Numbers.Range(fps, 1, gif ? 50 : 120, "Frames per second");
            if (gif && 100 % fps != 0)
                throw new InvalidDataException("Choose a GIF rate of 1, 2, 4, 5, 10, 20, 25 or 50 fps for exact frame delays.");
            Numbers.Range(pixels, 64, gif ? 1600 : 4096, "Animation width");
            start = source.Start;
            double frames = source.Duration / source.Speed * fps;
            // Round off binary noise at whole-frame boundaries before rounding a partial frame up.
            Count = (int)Numbers.Range(Math.Max(1, Math.Ceiling(frames - 1e-9)), 1, 100000, "Frame count");
        }

        public double Time(int index) { return start + index * scene.Speed / fps; }

        public void Write(Stream output, Action<int> progress)
        {
            var page = new ExportPage(scene, transparent, includePlots);
            if (gif)
            {
                var stream = new GifStream(output, pixels, page.PixelHeight(pixels), 100 / fps, scene.Loop, new Palette(scene.Dark));
                for (int i = 0; i < Count; i++)
                {
                    scene.Seek(Time(i));
                    stream.Frame(Export.Render(page, pixels));
                    progress(i + 1);
                }
                stream.End();
            }
            else
            {
                using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    for (int i = 0; i < Count; i++)
                    {
                        scene.Seek(Time(i));
                        var file = zip.CreateEntry("frame_" + i.ToString("D6", Numbers.Invariant) + ".png", CompressionLevel.NoCompression);
                        // The Windows PNG encoder seeks while writing. ZIP entry streams are forward-only.
                        using (var png = new MemoryStream())
                        {
                            Export.Png(page, png, pixels);
                            using (var frame = file.Open()) png.WriteTo(frame);
                        }
                        progress(i + 1);
                    }
                }
            }
        }
    }

    // Windows encodes each image. Stream the resulting LZW blocks with their own palettes,
    // without retaining an animation's worth of bitmaps in memory.
    sealed class GifStream
    {
        readonly BinaryWriter writer;
        readonly ushort delay;
        readonly BitmapPalette palette;
        readonly Dictionary<int, byte> index = new Dictionary<int, byte>();
        readonly int[] pixels;
        readonly byte[] indices;

        public GifStream(Stream output, int width, int height, int delay, bool loop, Palette inks)
        {
            // Preserve exact flat backgrounds and use the same shades across all frames.
            // Quantizing each frame independently makes stationary paper and axes shimmer.
            var colors = new List<Color> { Palette.Rgb(inks.Paper), Palette.Rgb(inks.Shell) };
            foreach (string color in inks.Colors)
                for (int i = 1; i <= 32; ++i) colors.Add(Palette.Rgb(inks.Tone(color, i / 32.0)));
            for (int i = 1; i <= 62; ++i) colors.Add(Palette.Rgb(inks.Tone(inks.Ink, i / 62.0)));
            palette = new BitmapPalette(colors);
            pixels = new int[width * height];
            indices = new byte[pixels.Length];
            writer = new BinaryWriter(output, Encoding.ASCII, true);
            this.delay = (ushort)delay;
            writer.Write(Encoding.ASCII.GetBytes("GIF89a"));
            writer.Write((ushort)width);
            writer.Write((ushort)height);
            writer.Write(new byte[] { 0x70, 0, 0 });
            if (loop)
            {
                writer.Write(new byte[] { 0x21, 0xff, 11 });
                writer.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
                writer.Write(new byte[] { 3, 1, 0, 0, 0 });
            }
        }

        byte Nearest(int rgb)
        {
            int distance = int.MaxValue;
            byte best = 0;
            int red = (rgb >> 16) & 255, green = (rgb >> 8) & 255, blue = rgb & 255;
            for (int i = 0; i < palette.Colors.Count; ++i)
            {
                var c = palette.Colors[i];
                int r = red - c.R, g = green - c.G, b = blue - c.B;
                int d = r * r + g * g + b * b;
                if (d < distance) { distance = d; best = (byte)i; }
                if (d == 0) break;
            }
            index[rgb] = best;
            return best;
        }

        static int TableSize(byte flags) { return (flags & 128) == 0 ? 0 : 6 << (flags & 7); }

        static int AfterBlocks(byte[] bytes, int offset)
        {
            while (bytes[offset] != 0) offset += 1 + bytes[offset];
            return offset + 1;
        }

        public void Frame(BitmapSource bitmap)
        {
            var encoded = new GifBitmapEncoder();
            bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
            byte current = Nearest(pixels[0]);
            for (int i = 0; i < pixels.Length; i++)
            {
                if (i > 0 && pixels[i] != pixels[i - 1] && !index.TryGetValue(pixels[i], out current))
                    current = Nearest(pixels[i]);
                indices[i] = current;
            }
            var indexed = BitmapSource.Create(bitmap.PixelWidth, bitmap.PixelHeight, 96, 96,
                PixelFormats.Indexed8, palette, indices, bitmap.PixelWidth);
            encoded.Frames.Add(BitmapFrame.Create(indexed));
            using (var buffer = new MemoryStream())
            {
                encoded.Save(buffer);
                var data = buffer.GetBuffer();
                byte flags = data[10];
                int table = 13, descriptor = table + TableSize(flags);
                while (data[descriptor] == 0x21) descriptor = AfterBlocks(data, descriptor + 2);
                if (data[descriptor] != 0x2c) throw new InvalidDataException("Missing GIF image descriptor.");
                byte imageFlags = data[descriptor + 9];
                int raster = descriptor + 10;
                if (TableSize(imageFlags) != 0)
                {
                    flags = imageFlags;
                    table = raster;
                    raster += TableSize(flags);
                }
                if (TableSize(flags) == 0) throw new InvalidDataException("Missing GIF color table.");
                writer.Write(new byte[] { 0x21, 0xf9, 4, 4 });
                writer.Write(delay);
                writer.Write((ushort)0);
                writer.Write(data, descriptor, 9);
                writer.Write((byte)(0x80 | (imageFlags & 0x40) | (flags & 7)));
                writer.Write(data, table, TableSize(flags));
                writer.Write(data, raster, AfterBlocks(data, raster + 1) - raster);
            }
        }

        public void End() { writer.Write((byte)0x3b); writer.Flush(); }
    }
}

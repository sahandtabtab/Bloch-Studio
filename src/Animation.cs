using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloch
{
    sealed class Animation
    {
        readonly Figure scene;
        readonly double start, span;
        readonly int pixels, videoHeight;
        readonly bool transparent, includePlots;
        readonly FramePlan plan;
        public int Count { get { return plan.Count; } }

        public Animation(Figure source, int pixels, FramePlan plan, bool transparent,
            bool includePlots = false, bool interpolate = true)
        {
            if (source.Duration <= 0) throw new InvalidDataException("Import multiple samples to export an animation.");
            scene = source.Copy();
            this.plan = plan;
            this.pixels = pixels;
            this.transparent = transparent && plan.Format == MovieFormat.PngSequence;
            this.includePlots = includePlots;
            Numbers.Range(pixels, 64, plan.Format == MovieFormat.Gif ? 1600 : 4096, "Animation width");
            if (plan.Format == MovieFormat.Mp4)
            {
                if (pixels % 2 != 0) throw new InvalidDataException("Enter an even pixel width for MP4.");
                double height = ExportPage.PageHeight(includePlots ? scene.Plots.Count : 0, scene.WavePlacement);
                videoHeight = FramePlan.VideoHeight(pixels * height / Projection.Size);
                if (videoHeight > 4096) throw new InvalidDataException("Reduce the width or hide panels to keep MP4 height within 4096 pixels.");
            }
            start = source.Start;
            span = source.Duration;
            // Only the render copy is resampled. Keep point-only measurements discrete.
            if (interpolate)
                foreach (var layer in scene.Layers)
                    if (layer.Arrow || layer.Tip || layer.Stroke != Stroke.Points) layer.Sampling = Sampling.Linear;
            scene.Validate();
        }

        public double Time(int index) { return start + span * plan.Fraction(index); }

        internal Figure Sample(int index)
        {
            scene.Seek(Time(index));
            return scene;
        }

        public void WriteFile(string path, Action<int> progress)
        {
            if (plan.Format != MovieFormat.Mp4)
            {
                Project.WriteFile(path, output => Write(output, progress));
                return;
            }
            Project.WritePath(path, ".mp4", tmp => {
                var page = new ExportPage(scene, false, includePlots);
                using (var writer = new VideoWriter(tmp, pixels, videoHeight, plan))
                {
                    for (int i = 0; i < Count; i++)
                    {
                        Sample(i);
                        long startTime = plan.Ticks(i);
                        writer.Frame(Export.Render(page, pixels, videoHeight), startTime, plan.Ticks(i + 1) - startTime);
                        progress(i + 1);
                    }
                    writer.Finish();
                }
            });
        }

        public void Write(Stream output, Action<int> progress)
        {
            if (plan.Format == MovieFormat.Mp4) throw new InvalidOperationException("MP4 requires a file path.");
            var page = new ExportPage(scene, transparent, includePlots);
            if (plan.Format == MovieFormat.Gif)
            {
                bool ensemble = scene.Layers.Exists(l => l.Visible && l.Run != null && l.Run.Members.Length > 1);
                var stream = new GifStream(output, pixels, page.PixelHeight(pixels), scene.Loop, new Palette(scene), ensemble);
                for (int i = 0; i < Count; i++)
                {
                    Sample(i);
                    ushort delay = checked((ushort)((plan.Ticks(i + 1) - plan.Ticks(i)) / 100000));
                    stream.Frame(Export.Render(page, pixels), delay);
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
                        Sample(i);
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
        readonly BitmapPalette palette;
        readonly Dictionary<int, byte> index = new Dictionary<int, byte>();
        readonly int[] pixels;
        readonly byte[] indices;

        public GifStream(Stream output, int width, int height, bool loop, Palette inks, bool ensemble)
        {
            // Preserve exact flat backgrounds and use the same shades across all frames.
            // Quantizing each frame independently makes stationary paper and axes shimmer.
            var colors = new List<Color> { Palette.Rgb(inks.Paper), Palette.Rgb(inks.Shell) };
            int shades = ensemble ? 26 : 32;
            foreach (string color in inks.Colors)
                for (int i = 1; i <= shades; ++i) colors.Add(Palette.Rgb(inks.Tone(color, (double)i / shades)));
            if (ensemble)
                for (int i = 0; i <= 32; ++i) colors.Add(Palette.Rgb(inks.Ramp(i / 32.0)));
            for (int i = 1; i <= 62; ++i) colors.Add(Palette.Rgb(inks.Tone(inks.Ink, i / 62.0)));
            palette = new BitmapPalette(colors);
            pixels = new int[width * height];
            indices = new byte[pixels.Length];
            writer = new BinaryWriter(output, Encoding.ASCII, true);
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

        public void Frame(BitmapSource bitmap, ushort delay)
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

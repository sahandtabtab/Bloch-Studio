using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    static class Project
    {
        static XAttribute Attr(string name, object value)
        {
            return new XAttribute(name, value is double ? Numbers.Exact((double)value) : value);
        }

        public static void Save(Figure f, Stream output)
        {
            f.Validate();
            // Older v1 readers expect a multiplier. New readers use the explicit runtime.
            double legacyRate = f.Duration > 0 ? Numbers.Clamp(f.Duration / f.PlaybackSeconds, .001, 10000) : 1;
            var root = new XElement("bloch", Attr("version", 1), Attr("time", f.Time), Attr("selected", f.Selected),
                Attr("speed", legacyRate), Attr("loop", f.Loop), Attr("channel", f.Plots.Count > 0 ? f.Plots[0] : Channel.Z),
                Attr("plots", string.Join(",", f.Plots)),
                Attr("dark", f.Dark), Attr("minimal", f.Minimal), Attr("axes", f.Axes), Attr("labels", f.Labels), Attr("equator", f.Equator),
                Attr("grid", f.Grid), Attr("projection", f.Projection), Attr("angles", f.Angles),
                Attr("yaw", f.View.Yaw), Attr("pitch", f.View.Pitch), Attr("zoom", f.View.Zoom), Attr("ease", f.Ease));
            if (f.RunSeconds.HasValue) root.Add(Attr("playSeconds", f.RunSeconds.Value));
            foreach (var key in f.Keys)
                root.Add(new XElement("camera", Attr("time", key.Key), Attr("yaw", key.Value.Yaw),
                    Attr("pitch", key.Value.Pitch), Attr("zoom", key.Value.Zoom)));
            foreach (var l in f.Layers)
            {
                var csv = new StringBuilder();
                for (int i = 0; i < l.Data.Count; i++)
                {
                    V v = l.Data.At(i);
                    csv.Append(Numbers.Exact(l.Data.Time(i))).Append(',').Append(Numbers.Exact(v.X)).Append(',')
                       .Append(Numbers.Exact(v.Y)).Append(',').Append(Numbers.Exact(v.Z)).Append('\n');
                }
                root.Add(new XElement("layer", Attr("name", l.Name), Attr("color", l.Color), Attr("offset", l.Offset),
                    Attr("sampling", l.Sampling), Attr("stroke", l.Stroke), Attr("trail", l.Trail), Attr("width", l.Width),
                    Attr("visible", l.Visible), Attr("arrow", l.Arrow), Attr("tip", l.Tip), Attr("scale", l.Scale),
                    new XElement("samples", csv.ToString())));
            }
            using (var writer = XmlWriter.Create(output, new XmlWriterSettings { Indent = true, NewLineChars = "\n" }))
                root.Save(writer);
        }

        static string Get(XElement e, string key)
        {
            var attr = e.Attribute(key);
            if (attr == null) throw new InvalidDataException("Missing " + key + " in project.");
            return attr.Value;
        }
        static double Number(XElement e, string key) { return Numbers.Read(Get(e, key), key); }
        static bool Bool(XElement e, string key) { return bool.Parse(Get(e, key)); }
        static int Integer(XElement e, string key) { return int.Parse(Get(e, key), Numbers.Invariant); }
        static T Choice<T>(XElement e, string key) where T : struct
        {
            string value = Get(e, key);
            if (!Enum.IsDefined(typeof(T), value)) throw new InvalidDataException("Unknown " + key + ".");
            return (T)Enum.Parse(typeof(T), value);
        }

        public static Figure Load(Stream input)
        {
            XElement root;
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using (var reader = XmlReader.Create(input, settings)) root = XDocument.Load(reader).Root;
            if (root.Name != "bloch" || Get(root, "version") != "1")
                throw new InvalidDataException("Expected a version 1 Bloch Studio project.");

            var f = new Figure {
                Time = Number(root, "time"), Selected = Integer(root, "selected"),
                Loop = Bool(root, "loop"), Dark = Bool(root, "dark"),
                Minimal = root.Attribute("minimal") != null && Bool(root, "minimal"),
                Ease = root.Attribute("ease") == null || Bool(root, "ease"),
                Axes = Bool(root, "axes"), Labels = Bool(root, "labels"), Equator = Bool(root, "equator"),
                Grid = Bool(root, "grid"), Projection = Bool(root, "projection"),
                Angles = root.Attribute("angles") != null && Bool(root, "angles"),
                View = new Camera(Number(root, "yaw"), Number(root, "pitch"), Number(root, "zoom"))
            };
            // Earlier v1 projects always showed their one selected channel.
            var plots = root.Attribute("plots");
            if (plots == null) f.Plots.Add(Choice<Channel>(root, "channel"));
            else if (plots.Value.Length != 0)
                foreach (var token in plots.Value.Split(','))
                {
                    if (!Enum.IsDefined(typeof(Channel), token)) throw new InvalidDataException("Unknown plot in project.");
                    f.Plots.Add((Channel)Enum.Parse(typeof(Channel), token));
                }
            foreach (var node in root.Elements())
            {
                if (node.Name == "camera")
                {
                    f.Keys.Add(Number(node, "time"), new Camera(Number(node, "yaw"), Number(node, "pitch"), Number(node, "zoom")));
                    continue;
                }
                var samples = node.Element("samples");
                if (node.Name != "layer" || samples == null || f.Layers.Count >= Figure.MaxLayers)
                    throw new InvalidDataException("Unexpected project content or too many layers.");
                var data = new CsvTable(new StringReader(samples.Value));
                if (data.First.Length != 4) throw new InvalidDataException("Expected time and XYZ samples.");
                f.Layers.Add(new Layer {
                    Name = Get(node, "name"), Color = Integer(node, "color"), Offset = Number(node, "offset"),
                    Sampling = Choice<Sampling>(node, "sampling"), Stroke = Choice<Stroke>(node, "stroke"),
                    Trail = Choice<Trail>(node, "trail"), Width = Number(node, "width"), Visible = Bool(node, "visible"),
                    Arrow = Bool(node, "arrow"), Tip = Bool(node, "tip"), Scale = Number(node, "scale"),
                    Data = data.Map(false, new[] { 0, 1, 2, 3 }, 0)
                });
            }
            if (root.Attribute("playSeconds") != null) f.RunSeconds = Number(root, "playSeconds");
            else
            {
                double speed = Numbers.Range(Number(root, "speed"), .001, 10000, "Speed");
                if (speed != 1 && f.Layers.Count > 0 && f.Duration > 0) f.RunSeconds = f.Duration / speed;
            }
            f.Validate();
            return f;
        }

        public static void WriteFile(string path, Action<Stream> write)
        {
            WriteTemporary(path, "", write);
        }

        public static void WritePath(string path, string extension, Action<string> write)
        {
            WriteTemporary(path, extension, stream => {
                string temporaryPath = stream.Name;
                stream.Close();
                write(temporaryPath);
            });
        }

        static void WriteTemporary(string path, string extension, Action<FileStream> write)
        {
            // Media Foundation needs a filename with an extension. Commit only after
            // encoding and closing the temporary file, even when replacing a movie.
            string tmp = Path.Combine(Path.GetDirectoryName(path), Path.GetRandomFileName() + extension);
            bool created = false;
            try
            {
                using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write))
                {
                    created = true;
                    write(stream);
                }
                if (File.Exists(path)) Replace(tmp, path);
                else File.Move(tmp, path);
            }
            finally
            {
                if (created && File.Exists(tmp)) File.Delete(tmp);
            }
        }

        static void Replace(string tmp, string path)
        {
            // Indexing and sync services can briefly lock a file during an overwrite.
            // Retry only a sharing violation, lock violation or failed replace (1175).
            for (int delay = 25; ; delay *= 2)
            {
                try { File.Replace(tmp, path, null); return; }
                catch (IOException ex)
                {
                    int code = ex.HResult & 0xffff;
                    if (delay > 200 || (code != 32 && code != 33 && code != 1175) ||
                        !File.Exists(tmp) || !File.Exists(path)) throw;
                    System.Threading.Thread.Sleep(delay);
                }
            }
        }
    }
}

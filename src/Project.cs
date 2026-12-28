using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Linq;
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
            bool version3 = f.Frame.Lab || f.Frame.Hz != 1 || f.Layers.Any(l => l.Run != null);
            bool version4 = f.Layers.Any(l => l.Run != null) || f.Plots.Contains(Channel.XYZ);
            bool version5 = f.Layers.Any(l => l.Run != null) || f.Plots.Contains(Channel.RwaAngle);
            var root = new XElement("bloch", Attr("version", version5 ? 5 : version4 ? 4 : version3 ? 3 : 1), Attr("time", f.Time), Attr("selected", f.Selected),
                Attr("speed", legacyRate), Attr("loop", f.Loop), Attr("channel", f.Plots.Count > 0 ? f.Plots[0] : Channel.Z),
                Attr("plots", string.Join(",", f.Plots)),
                Attr("dark", f.Dark), Attr("minimal", f.Minimal), Attr("axes", f.Axes), Attr("labels", f.Labels), Attr("equator", f.Equator),
                Attr("grid", f.Grid), Attr("projection", f.Projection), Attr("angles", f.Angles),
                Attr("yaw", f.View.Yaw), Attr("pitch", f.View.Pitch), Attr("zoom", f.View.Zoom), Attr("ease", f.Ease));
            if (version3 || version4 || version5) root.Add(Attr("labFrame", f.Frame.Lab), Attr("larmorHz", f.Frame.Hz));
            if (f.RunSeconds.HasValue) root.Add(Attr("playSeconds", f.RunSeconds.Value));
            foreach (var key in f.Keys)
                root.Add(new XElement("camera", Attr("time", key.Key), Attr("yaw", key.Value.Yaw),
                    Attr("pitch", key.Value.Pitch), Attr("zoom", key.Value.Zoom)));
            foreach (var l in f.Layers)
            {
                root.Add(new XElement("layer", Attr("name", l.Name), Attr("color", l.Color), Attr("offset", l.Offset),
                    Attr("sampling", l.Sampling), Attr("stroke", l.Stroke), Attr("trail", l.Trail), Attr("width", l.Width),
                    Attr("visible", l.Visible), Attr("arrow", l.Arrow), Attr("tip", l.Tip), Attr("scale", l.Scale),
                    l.Run == null ? new XElement("samples", Rows(l.Data)) : SaveControls(l)));
            }
            using (var writer = XmlWriter.Create(output, new XmlWriterSettings { Indent = true, NewLineChars = "\n" }))
                root.Save(writer);
        }

        public static string Rows(Track data)
        {
            var csv = new StringBuilder();
            for (int i = 0; i < data.Count; i++)
            {
                V v = data.At(i);
                csv.Append(Numbers.Exact(data.Time(i))).Append(',').Append(Numbers.Exact(v.X)).Append(',')
                   .Append(Numbers.Exact(v.Y)).Append(',').Append(Numbers.Exact(v.Z)).Append('\n');
            }
            return csv.ToString();
        }

        static XElement SaveControls(Layer l)
        {
            var s = l.Run.Sequence;
            var element = new XElement("sequence", Attr("normalized", s.Normalized), Attr("linked", s.Linked),
                Attr("positiveHamiltonian", s.PositiveHamiltonian),
                Attr("drive", s.Drive), Attr("resonant", s.Resonant), Attr("carrierHz", s.CarrierHz),
                Attr("phaseDegrees", s.PhaseDegrees), Attr("accuracy", s.Accuracy),
                Attr("idealPi", s.IdealPi), Attr("showRwa", l.ShowRwa),
                Attr("separateY", s.SeparateY), Attr("y", s.Y), Attr("hertz", s.Hertz),
                Attr("muted", s.Muted), Attr("hidden", s.Hidden), Attr("globalGain", s.GlobalGain),
                Attr("probe", s.Probe), Attr("inspect", l.Inspect), Attr("forecast", l.Forecast),
                Attr("fieldArrow", l.FieldArrow), Attr("axisGuide", l.AxisGuide),
                Attr("xy", s.XY), Attr("z", s.Z), Attr("offset", s.Detuning), Attr("range", s.Limit), Attr("mode", s.Mode),
                Attr("mx", s.Initial.X), Attr("my", s.Initial.Y), Attr("mz", s.Initial.Z), Attr("sweep", s.Sweep),
                Attr("count", s.Count), Attr("gaussian", s.Gaussian), Attr("minGain", s.MinGain), Attr("maxGain", s.MaxGain),
                Attr("minOffset", s.MinOffset), Attr("maxOffset", s.MaxOffset), Attr("members", l.Members),
                Attr("gradient", l.Gradient), Attr("pin", l.PinFinal), new XElement("controls", Rows(s.Input)));
            if (s.Sweep == Sweep.Custom)
                foreach (var m in s.Custom)
                    element.Add(new XElement("spin", Attr("gain", m.X), Attr("offset", m.Y), Attr("weight", m.Z)));
            if (l.Pin != null)
                element.Add(new XElement("reference", SaveControls(new Layer { Run = l.Pin })));
            return element;
        }

        static Track Samples(XElement samples)
        {
            if (samples == null) throw new InvalidDataException("Missing samples.");
            var data = new CsvTable(new StringReader(samples.Value));
            if (data.First.Length != 4) throw new InvalidDataException("Expected time and XYZ samples.");
            return data.Map(false, new[] { 0, 1, 2, 3 }, 0);
        }

        static void ReadControls(XElement e, Layer layer, string version, double hz, bool pinned = false)
        {
            var s = new Sequence {
                PositiveHamiltonian = version == "2" || Bool(e, "positiveHamiltonian"),
                Input = Samples(e.Element("controls")), Normalized = Bool(e, "normalized"), Linked = Bool(e, "linked"),
                XY = Number(e, "xy"), Z = Number(e, "z"), Detuning = Number(e, "offset"), Limit = Number(e, "range"),
                Mode = Choice<Sampling>(e, "mode"), Initial = new V(Number(e,"mx"), Number(e,"my"), Number(e,"mz")),
                Sweep = Choice<Sweep>(e, "sweep"), Count = Integer(e, "count"), Gaussian = Bool(e, "gaussian"),
                MinGain = Number(e, "minGain"), MaxGain = Number(e, "maxGain"),
                MinOffset = Number(e, "minOffset"), MaxOffset = Number(e, "maxOffset")
            };
            if (version == "5")
            {
                s.Drive = Choice<DriveModel>(e,"drive");
                s.Resonant = Bool(e,"resonant");
                s.CarrierHz = Number(e,"carrierHz");
                s.PhaseDegrees = Number(e,"phaseDegrees");
                s.Accuracy = Choice<Integration>(e,"accuracy");
                s.IdealPi = Bool(e,"idealPi");
                layer.ShowRwa = Bool(e,"showRwa");
            }
            if (e.Attribute("separateY") != null)
            {
                s.SeparateY = Bool(e,"separateY");
                s.Y = Number(e,"y");
                s.Hertz = Bool(e,"hertz");
                s.Muted = Integer(e,"muted");
                s.Hidden = Integer(e,"hidden");
                s.GlobalGain = Bool(e,"globalGain");
                s.Probe = Integer(e,"probe");
                layer.Inspect = Integer(e,"inspect");
                layer.Forecast = Bool(e,"forecast");
                layer.FieldArrow = Bool(e,"fieldArrow");
                layer.AxisGuide = Bool(e,"axisGuide");
            }
            if (e.Element("reference") != null)
            {
                if (pinned) throw new InvalidDataException("A pinned pulse cannot have its own reference.");
                var reference = new Layer();
                ReadControls(e.Element("reference").Element("sequence"), reference, version, hz, true);
                layer.Pin = reference.Run;
            }
            if (s.Sweep == Sweep.Custom)
                s.Custom = e.Elements("spin").Take(1025).Select(m =>
                    new V(Number(m,"gain"), Number(m,"offset"), Number(m,"weight"))).ToArray();
            layer.Members = Choice<SpinStyle>(e, "members");
            layer.Gradient = Choice<Gradient>(e, "gradient");
            layer.PinFinal = e.Attribute("pin") != null && Bool(e, "pin");
            layer.SetRun(new SpinRun(s, larmorHz: hz));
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
            string version = Get(root, "version");
            if (root.Name != "bloch" || (version != "1" && version != "2" && version != "3" && version != "4" && version != "5"))
                throw new InvalidDataException("Expected a version 1 through 5 Bloch Studio project.");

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
            if (version == "3" || version == "4" || version == "5")
                f.Frame = new ReferenceFrame(Bool(root, "labFrame"), Number(root, "larmorHz"));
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
                if (node.Name != "layer" || f.Layers.Count >= Figure.MaxLayers)
                    throw new InvalidDataException("Unexpected project content or too many layers.");
                var layer = new Layer {
                    Name = Get(node, "name"), Color = Integer(node, "color"), Offset = Number(node, "offset"),
                    Sampling = Choice<Sampling>(node, "sampling"), Stroke = Choice<Stroke>(node, "stroke"),
                    Trail = Choice<Trail>(node, "trail"), Width = Number(node, "width"), Visible = Bool(node, "visible"),
                    Arrow = Bool(node, "arrow"), Tip = Bool(node, "tip"), Scale = Number(node, "scale")
                };
                var sequence = node.Element("sequence");
                if (version != "1" && sequence != null) ReadControls(sequence, layer, version, f.Frame.Hz);
                else layer.Data = Samples(node.Element("samples"));
                f.Layers.Add(layer);
            }
            if (version == "2" && f.Layers.Count > 0 && f.Duration > 0 && f.Duration <= .01)
                f.Frame = new ReferenceFrame(false, 3000);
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

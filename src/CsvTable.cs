using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using V = System.Windows.Media.Media3D.Vector3D;

namespace Bloch
{
    // Mapping is confirmed in the import dialog, including the header and inferred time column.
    sealed class CsvTable
    {
        readonly List<string[]> rows = new List<string[]>();
        readonly List<int> lines = new List<int>();
        public string[] First { get { return rows[0]; } }
        public int Count { get { return rows.Count; } }
        public bool Header { get; private set; }
        public int[] Columns { get; private set; } // time (-1 for duration), x, y, z

        static string[] Fields(string line, int number)
        {
            var fields = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false, closed = false;
            foreach (char c in line)
            {
                if (quoted)
                {
                    if (c == '"') { closed = true; quoted = false; }
                    else cell.Append(c);
                }
                else if (c == ',')
                {
                    fields.Add(cell.ToString().Trim());
                    cell.Clear();
                    closed = false;
                }
                else if (c == '"' && (closed || cell.Length == 0))
                {
                    if (closed) cell.Append('"');
                    quoted = true;
                    closed = false;
                }
                else if (closed && !char.IsWhiteSpace(c) || c == '"')
                    throw new InvalidDataException("Unexpected quote or text on line " + number + ".");
                else if (!closed) cell.Append(c);
            }
            if (quoted) throw new InvalidDataException("Unclosed quote on line " + number + ".");
            fields.Add(cell.ToString().Trim());
            return fields.ToArray();
        }

        public CsvTable(TextReader file)
        {
            string line;
            int lineNumber = 0;
            while ((line = file.ReadLine()) != null)
            {
                lineNumber++;
                if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("#")) continue;
                var values = Fields(line, lineNumber);
                if (values.Length < 3 || values.Length > 256 || (Count > 0 && values.Length != First.Length))
                    throw new InvalidDataException("Check column count on line " + lineNumber + ". Expected a rectangular CSV with at least 3 columns.");
                rows.Add(values);
                lines.Add(lineNumber);
                if (Count > Track.Limit + 1) throw new InvalidDataException("Too many samples. Maximum " + Track.Limit + ".");
            }
            if (Count == 0) throw new InvalidDataException("No data rows found.");

            int offset = First.Length == 4 ? 1 : 0;
            Columns = new[] { offset - 1, offset, offset + 1, offset + 2 };
            string[] names = First.Select(x => x.ToLowerInvariant().Replace("_", "")).ToArray();
            int xCol = Array.FindIndex(names, x => x == "x" || x == "mx" || x == "bx" || x == "ux");
            int yCol = Array.FindIndex(names, x => x == "y" || x == "my" || x == "by" || x == "uy");
            int zCol = Array.FindIndex(names, x => x == "z" || x == "mz" || x == "bz" || x == "uz");
            if (Math.Min(xCol, Math.Min(yCol, zCol)) >= 0)
            {
                Header = true;
                Columns = new[] { Array.FindIndex(names, x => x == "t" || x == "time" || x == "time(s)" || x == "time [s]"), xCol, yCol, zCol };
            }
        }

        public Track Map(bool header, int[] columns, double duration)
        {
            int first = header ? 1 : 0, n = Count - first;
            if (n == 0) throw new InvalidDataException("No samples after the header.");
            if (columns.Length != 4 || columns.Distinct().Count() != 4 || columns[0] < -1 ||
                columns.Skip(1).Min() < 0 || columns.Max() >= First.Length)
                throw new InvalidDataException("Choose a different column for each quantity.");
            if (columns[0] < 0 && n > 1) Numbers.Range(duration, 1e-15, 1e15, "Duration");
            var times = new double[n];
            var samples = new V[n];
            for (int i = 0; i < n; i++)
            {
                int row = i + first;
                string label = "Line " + lines[row] + ", ";
                times[i] = columns[0] < 0 ? (n == 1 ? 0 : duration * ((double)i / (n - 1))) :
                    Numbers.Read(rows[row][columns[0]], label + "time");
                samples[i] = new V(Numbers.Read(rows[row][columns[1]], label + "X"),
                    Numbers.Read(rows[row][columns[2]], label + "Y"),
                    Numbers.Read(rows[row][columns[3]], label + "Z"));
            }
            return new Track(times, samples);
        }
    }
}

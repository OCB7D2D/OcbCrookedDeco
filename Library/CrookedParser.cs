using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace OCB
{
    class CrookedParser
    {
        static bool IsToppledUp(int rotation)
        {
            switch (rotation)
            {
                case 8: case 10: case 13: case 15:
                case 16: case 18: case 21: case 23:
                    return true;
                default:
                    return false;
            }
        }

        static bool IsToppledFlat(int rotation)
        {
            switch (rotation)
            {
                case 9: case 11: case 12: case 14:
                case 17: case 19: case 20: case 22:
                    return true;
                default:
                    return false;
            }
        }

        private static readonly Regex StripWS = new Regex(@"\s+");
        private static readonly Dictionary<string, Regex> MappingRegexes =
            new Dictionary<string, Regex>();

        public static void ParseMapping(string path)
        {
            bool debug = false;
            // Log.Warning("Reading crooked mappings at {0}", path);
            foreach (string line in System.IO.File.ReadLines(path))
            {
                string parsing = StripWS.Replace(line, "");
                if (string.IsNullOrWhiteSpace(parsing)) continue;
                if (parsing[0] == '#') continue;
                int pos = parsing.IndexOf(':');
                if (pos == 0) throw new Exception("Invalid config");
                if (pos == -1) throw new Exception("Invalid config");
                string name = line.Substring(0, pos);
                if (name == "DEBUG")
                {
                    debug = bool.Parse(parsing.Substring(pos + 1));
                    continue;
                }
                if (name != "MAP") continue;
                string[] ops = parsing.Substring(pos + 1).Split(':');
                if (ops.Length < 2) throw new Exception("Not enough arguments for mapping");
                for (int i = 1; i < ops.Length; i += 1)
                {
                    // An empty pattern would match every block
                    if (ops[i].Length == 0)
                    {
                        Log.Warning("[OcbCrookedDeco] Skipping empty mapping pattern in {0}: {1}", path, line);
                        continue;
                    }
                    if (!MappingRegexes.TryGetValue(ops[i], out Regex search))
                    {
                        search = new Regex(ops[i]);
                        MappingRegexes[ops[i]] = search;
                    }
                    foreach (Block block in Block.list)
                    {
                        if (block == null) continue;
                        string blk = block.GetBlockName();
                        blk = blk.Split(':').Last();
                        if (search.Match(blk).Success)
                        {
                            if (debug) Log.Warning("[OcbCrookedDeco] Map {0} to {1}", ops[0], block);
                            block.Properties.Values["DynamicTransform"] = ops[0];
                        }
                    }
                }
            }
        }

        // Offset along the given axes, taking one min/max pair for all
        // of them, or one pair per axis
        private static ICrookedVector ParseOffset(string name,
            List<float> numbers, bool x, bool y, bool z)
        {
            int axes = (x ? 1 : 0) + (y ? 1 : 0) + (z ? 1 : 0);
            if (numbers.Count != 2 && numbers.Count != 2 * axes)
                throw new Exception("Invalid number of arguments for " + name);
            int next = 0;
            CrookedAxis Axis(bool used)
            {
                if (!used) return new CrookedAxis(0f, 0f);
                int at = numbers.Count == 2 ? 0 : 2 * next++;
                return new CrookedAxis(numbers[at], numbers[at + 1]);
            }
            var axisX = Axis(x);
            var axisY = Axis(y);
            var axisZ = Axis(z);
            return new CrookedVector3(axisX, axisY, axisZ);
        }

        public static void ParseConfig(string path,
            ref Dictionary<string, CrookedConfig> Config)
        {
            bool debug = false;
            // Log.Out("Reading crooked settings at {0}", path);
            foreach (string line in System.IO.File.ReadLines(path))
            {
                string parsing = StripWS.Replace(line, "");
                if (string.IsNullOrWhiteSpace(parsing)) continue;
                if (parsing[0] == '#') continue;
                int pos = parsing.IndexOf(':');
                if (pos == 0) throw new Exception("Invalid config");
                if (pos == -1) throw new Exception("Invalid config");
                string name = line.Substring(0, pos);
                if (name == "DEBUG")
                {
                    debug = bool.Parse(parsing.Substring(pos + 1));
                    continue;
                }
                if (name == "MAP") continue;
                string[] ops = parsing.Substring(pos + 1).Split(';');
                if (ops.Length == 0) throw new Exception("Pass must be defined");
                Config.TryGetValue(name, out CrookedConfig config);
                if (config == null) config = new CrookedConfig(0, null, null);
                if (!int.TryParse(ops[0], NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out int pass))
                {
                    throw new Exception("Invalid pass value: " + ops[0]);
                }
                config.Pass = pass;
                for (int i = 1; i < ops.Length; i += 1)
                {
                    string cfg = ops[i];
                    if (cfg == "IsToppledUp")
                    {
                        config.FnToppled = IsToppledUp;
                    }
                    else if (cfg == "IsToppledFlat")
                    {
                        config.FnToppled = IsToppledFlat;
                    }
                    else if (cfg == "" || cfg == "NONE") { }
                    else
                    {
                        pos = cfg.IndexOf('(');
                        if (pos == -1) throw new Exception("Opening parentheses not found: " + cfg);
                        if (cfg.Last() != ')') throw new Exception("Closing parentheses not found" + cfg);
                        var numbers = cfg.Substring(pos + 1, cfg.Length - pos - 2)
                            .Split(',').Select(value =>
                            {
                                if (!float.TryParse(value, NumberStyles.Float,
                                    CultureInfo.InvariantCulture, out float number))
                                {
                                    throw new Exception("Invalid numeric value: " + value);
                                }
                                return number;
                            }).ToList();
                        switch (cfg.Substring(0, pos))
                        {
                            case "SCL":
                                switch (numbers.Count)
                                {
                                    case 2:
                                        config.Scale = new CrookedVector(
                                            numbers[0], numbers[1]);
                                        break;
                                    case 6:
                                        config.Scale = new CrookedVector3(
                                            numbers[0], numbers[1],
                                            numbers[2], numbers[3],
                                            numbers[4], numbers[5]);
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for SCL");
                                }
                                break;
                            case "SCLXY":
                                switch (numbers.Count)
                                {
                                    case 2:
                                        config.Scale = new CrookedVector3(
                                            numbers[0], numbers[1],
                                            numbers[0], numbers[1],
                                            1f, 1f);
                                        break;
                                    case 4:
                                        config.Scale = new CrookedVector3(
                                            numbers[0], numbers[1],
                                            numbers[2], numbers[3],
                                            1f, 1f);
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for SCLXY");
                                }
                                break;
                            case "SCLXZ":
                                switch (numbers.Count)
                                {
                                    case 2:
                                        config.Scale = new CrookedVector3(
                                            numbers[0], numbers[1],
                                            1f, 1f,
                                            numbers[0], numbers[1]);
                                        break;
                                    case 4:
                                        config.Scale = new CrookedVector3(
                                            numbers[0], numbers[1],
                                            1f, 1f,
                                            numbers[2], numbers[3]);
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for SCLXZ");
                                }
                                break;
                            case "SCLYZ":
                                switch (numbers.Count)
                                {
                                    case 2:
                                        config.Scale = new CrookedVector3(
                                            1f, 1f,
                                            numbers[0], numbers[1],
                                            numbers[0], numbers[1]);
                                        break;
                                    case 4:
                                        config.Scale = new CrookedVector3(
                                            1f, 1f,
                                            numbers[0], numbers[1],
                                            numbers[2], numbers[3]);
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for SCLXZ");
                                }
                                break;
                            case "SCLX":
                                switch (numbers.Count)
                                {
                                    case 2:
                                        config.Scale = new CrookedVector3(
                                            numbers[0], numbers[1],
                                            1f, 1f,
                                            1f, 1f);
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for SCLXZ");
                                }
                                break;
                            case "SCLY":
                                switch (numbers.Count)
                                {
                                    case 2:
                                        config.Scale = new CrookedVector3(
                                            1f, 1f,
                                            numbers[0], numbers[1],
                                            1f, 1f);
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for SCLXZ");
                                }
                                break;
                            case "SCLZ":
                                switch (numbers.Count)
                                {
                                    case 2:
                                        config.Scale = new CrookedVector3(
                                            1f, 1f,
                                            1f, 1f,
                                            numbers[0], numbers[1]);
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for SCLXZ");
                                }
                                break;
                            // Offsets, unused axes are not moved
                            case "OFF":
                                switch (numbers.Count)
                                {
                                    case 2:
                                        config.Offset = new CrookedVector(
                                            numbers[0], numbers[1]);
                                        break;
                                    case 6:
                                        config.Offset = new CrookedVector3(
                                            numbers[0], numbers[1],
                                            numbers[2], numbers[3],
                                            numbers[4], numbers[5]);
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for OFF");
                                }
                                break;
                            case "OFFXY":
                                config.Offset = ParseOffset("OFFXY", numbers, true, true, false);
                                break;
                            case "OFFXZ":
                                config.Offset = ParseOffset("OFFXZ", numbers, true, false, true);
                                break;
                            case "OFFYZ":
                                config.Offset = ParseOffset("OFFYZ", numbers, false, true, true);
                                break;
                            case "OFFX":
                                config.Offset = ParseOffset("OFFX", numbers, true, false, false);
                                break;
                            case "OFFY":
                                config.Offset = ParseOffset("OFFY", numbers, false, true, false);
                                break;
                            case "OFFZ":
                                config.Offset = ParseOffset("OFFZ", numbers, false, false, true);
                                break;
                            case "RX1":
                                switch (numbers.Count)
                                {
                                    case 2:
                                        config.Rotation = new CrookedVector3(
                                            new CrookedAxis(numbers[0], numbers[1], StaticRandom.Range),
                                            new CrookedAxis(0, 0, StaticRandom.Range),
                                            new CrookedAxis(0, 0, StaticRandom.Range));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for RX1");
                                }
                                break;
                            case "RY1":
                                switch (numbers.Count)
                                {
                                    case 2:
                                        config.Rotation = new CrookedVector3(
                                            new CrookedAxis(0, 0, StaticRandom.Range),
                                            new CrookedAxis(numbers[0], numbers[1], StaticRandom.Range),
                                            new CrookedAxis(0, 0, StaticRandom.Range));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for RY1");
                                }
                                break;
                            case "RZ1":
                                switch (numbers.Count)
                                {
                                    case 2:
                                        config.Rotation = new CrookedVector3(
                                            new CrookedAxis(0, 0, StaticRandom.Range),
                                            new CrookedAxis(0, 0, StaticRandom.Range),
                                            new CrookedAxis(numbers[0], numbers[1], StaticRandom.Range));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for RZ1");
                                }
                                break;
                            case "RX1Y1Z1":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.Rotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.Range));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for RX1Y1Z1");
                                }
                                break;
                            case "RX1Y2Z2":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.Rotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.RangeSquare));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for RX1Y2Z2");
                                }
                                break;
                            case "RX2Y1Z2":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.Rotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.RangeSquare));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for RX2Y1Z2");
                                }
                                break;
                            case "RX2Y2Z1":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.Rotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.Range));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for RX2Y2Z1");
                                }
                                break;
                            case "RX2Y1Z1":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.Rotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.Range));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for RX2Y1Z1");
                                }
                                break;
                            case "RX1Y2Z1":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.Rotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.Range));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for RX1Y2Z1");
                                }
                                break;
                            case "RX1Y1Z2":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.Rotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.RangeSquare));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for RX1Y1Z2");
                                }
                                break;
                            case "RX2Y2Z2":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.Rotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.RangeSquare));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for RX2Y2Z2");
                                }
                                break;
                            case "ARX1Y1Z1":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.AltRotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.Range));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for ARX1Y1Z1");
                                }
                                break;
                            case "ARX1Y2Z2":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.AltRotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.RangeSquare));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for ARX1Y2Z2");
                                }
                                break;
                            case "ARX2Y1Z2":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.AltRotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.RangeSquare));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for ARX2Y1Z2");
                                }
                                break;
                            case "ARX2Y2Z1":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.AltRotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.Range));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for ARX2Y2Z1");
                                }
                                break;
                            case "ARX2Y1Z1":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.AltRotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.Range));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for ARX2Y1Z1");
                                }
                                break;
                            case "ARX1Y2Z1":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.AltRotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.Range));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for ARX1Y2Z1");
                                }
                                break;
                            case "ARX1Y1Z2":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.AltRotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.Range),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.RangeSquare));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for ARX1Y1Z2");
                                }
                                break;
                            case "ARX2Y2Z2":
                                switch (numbers.Count)
                                {
                                    case 3:
                                        config.AltRotation = new CrookedVector3(
                                            new CrookedAxis(-numbers[0] / 2, numbers[0] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[1] / 2, numbers[1] / 2, StaticRandom.RangeSquare),
                                            new CrookedAxis(-numbers[2] / 2, numbers[2] / 2, StaticRandom.RangeSquare));
                                        break;
                                    default:
                                        throw new Exception("Invalid number of arguments for ARX2Y2Z2");
                                }
                                break;
                            default:
                                Log.Out("[OcbCrookedDeco] Unknown {0}", cfg);
                                break;
                        }
                    }
                }
                // Only for debugging purposes
                if (debug) Log.Out("[OcbCrookedDeco] Parsed: {0} => {1}", name, config);
                // Set or update config
                Config[name] = config;
            }
        }
    }
}
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace KKAutoFit
{
    // Local-machine auto-cache of cleanly calibrated shoes that had no prior
    // Stiletto or BSS preset. Keyed by base64 shoe+accessory-sole fingerprint,
    // storing footScale-normalized Height and intrinsic (pre-ABMX) Angle.
    // Never touches character cards, zipmods, or Stiletto files.
    internal sealed class ShoeCache
    {
        internal struct Entry
        {
            internal Pose Pose;
            internal bool Normalized;
            internal bool MakerVerified;
            internal int FloorMm;
            internal bool Flat,Revised;
            internal bool Paired;
            internal string Label;
        }

        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        string filePath = "";
        bool loaded;

        internal int Count { get { return entries.Count; } }

        internal void Init(string path)
        {
            filePath = path ?? "";
            entries.Clear();
            loaded = true;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;
            try
            {
                string[] lines = File.ReadAllLines(filePath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line) || line[0] == '#') continue;
                    string[] cols = line.Split('\t');
                    if (cols.Length < 3) continue;
                    string key = cols[0].Trim();
                    if (key.Length == 0) continue;
                    Pose pose;
                    ShoeTrim unusedTrim;
                    bool normalized;
                    if (!ShoeTrim.Read(cols[1].Trim(), out pose, out unusedTrim, out normalized)) continue;
                    string tier = cols[2].Trim();
                    bool maker = string.Equals(tier, "M", StringComparison.OrdinalIgnoreCase);
                    int floorMm = 40;
                    if (!maker)
                    {
                        if (tier.Length < 2 || (tier[0] != 'V' && tier[0] != 'v')) continue;
                        if (!int.TryParse(tier.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out floorMm)) continue;
                    }
                    string flags = cols.Length >= 4 ? cols[3].Trim() : "";
                    string label = cols.Length >= 5 ? cols[4].Trim() : "";
                    entries[key] = new Entry
                    {
                        Pose = pose,
                        Normalized = normalized,
                        MakerVerified = maker,
                        FloorMm = floorMm,
                        Flat = flags.IndexOf('F') >= 0,
                        // C marks the separated heel/ball contact solver.
                        Revised = flags.IndexOf('C') >= 0,
                        Paired = flags.IndexOf('P') >= 0,
                        Label = label
                    };
                }
            }
            catch (Exception) { }
        }

        // Apply the same limits to serialized, scale-normalized poses in both
        // directions. An unusual angle may work on one rig without being
        // safe to share as a preset across characters.
        internal static bool Reusable(Pose pose,bool flat)
        {
            return pose.Valid && (flat || (pose.Angle>=-4f &&
                (pose.Angle<18f || pose.Height>=.00055f*pose.Angle)));
        }
        internal bool TryGet(string key, int currentFloorMm, out Entry entry)
        {
            entry = new Entry();
            if (!loaded || string.IsNullOrEmpty(key)) return false;
            Entry e;
            if (!entries.TryGetValue(key, out e)) return false;
            if (!e.Revised || !Reusable(e.Pose,e.Flat)) return false;
            // Virtual-only entries depend on FloorMm; Maker-calibrated entries are floor-independent.
            if (!e.MakerVerified && e.FloorMm != currentFloorMm) return false;
            entry = e;
            return true;
        }

        internal bool Store(string key, Pose rawPose, float footScale, bool makerVerified, int floorMm,
                            bool flat, bool paired, string label)
        {
            if (!loaded || string.IsNullOrEmpty(key) || !rawPose.Valid) return false;
            Entry existing;
            if (entries.TryGetValue(key, out existing))
            {
                // Never downgrade a Maker-verified entry with a virtual-only estimate.
                if (existing.Revised && existing.MakerVerified && !makerVerified &&
                    Reusable(existing.Pose,existing.Flat)) return false;
            }
            string serialized = ShoeTrim.StoreProfile(rawPose, new ShoeTrim(), footScale);
            Pose storedPose;
            ShoeTrim unusedTrim;
            bool normalized;
            if (!ShoeTrim.Read(serialized, out storedPose, out unusedTrim, out normalized)) return false;
            if (!Reusable(storedPose,flat)) return false;
            string cleanLabel = SanitizeLabel(label);
            Entry next = new Entry
            {
                Pose = storedPose,
                Normalized = normalized,
                MakerVerified = makerVerified,
                FloorMm = floorMm,
                Flat = flat,
                Revised = true,
                Paired = paired,
                Label = cleanLabel
            };
            if (entries.TryGetValue(key, out existing) &&
                existing.Revised && Reusable(existing.Pose,existing.Flat) &&
                existing.MakerVerified == next.MakerVerified &&
                (makerVerified || existing.FloorMm == floorMm) &&
                existing.Flat == next.Flat &&
                existing.Paired == next.Paired &&
                existing.Normalized == next.Normalized &&
                existing.Pose.Close(next.Pose))
                return false;

            entries[key] = next;
            SaveToDisk();
            return true;
        }

        internal bool Remove(string key)
        {
            if (!loaded || string.IsNullOrEmpty(key)) return false;
            if (!entries.Remove(key)) return false;
            SaveToDisk();
            return true;
        }

        internal void ClearAll()
        {
            entries.Clear();
            if (!string.IsNullOrEmpty(filePath))
            {
                try { if (File.Exists(filePath)) File.Delete(filePath); }
                catch (Exception) { }
            }
        }

        static string SanitizeLabel(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length && sb.Length < 60; i++)
            {
                char ch = s[i];
                if (ch == '\t' || ch == '\r' || ch == '\n') sb.Append(' ');
                else sb.Append(ch);
            }
            return sb.ToString().Trim();
        }

        void SaveToDisk()
        {
            if (string.IsNullOrEmpty(filePath)) return;
            try
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var sb = new StringBuilder(entries.Count * 96 + 128);
                sb.AppendLine("# KK AutoFit local shoe auto-cache (safe to delete; does not modify cards or Stiletto)");
                foreach (var kv in entries)
                {
                    Entry e = kv.Value;
                    string stored = e.Pose.Store() + (e.Normalized ? "@s" : "");
                    string tier = e.MakerVerified ? "M" : ("V" + e.FloorMm.ToString(CultureInfo.InvariantCulture));
                    string flags = (e.Flat ? "F" : "") + (e.Paired ? "P" : "") + (e.Revised ? "C" : "");
                    if (flags.Length == 0) flags = "-";
                    sb.Append(kv.Key).Append('\t')
                      .Append(stored).Append('\t')
                      .Append(tier).Append('\t')
                      .Append(flags).Append('\t')
                      .AppendLine(e.Label ?? "");
                }
                string tmp = filePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Utf8);
                try
                {
                    if (File.Exists(filePath)) File.Delete(filePath);
                    File.Move(tmp, filePath);
                }
                catch (Exception)
                {
                    File.WriteAllText(filePath, sb.ToString(), Utf8);
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
                }
            }
            catch (Exception) { }
        }
    }
}

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Files7734;

/// <summary>Où les logiciels d'enregistrement rangent les clips, et comment les compresser avec ffmpeg.</summary>
public static partial class ClipCompressor
{
    /// <summary>Encodeurs essayés dans l'ordre : ceux de la carte graphique (rapides) puis le processeur.</summary>
    public static readonly string[] Encoders = { "h264_nvenc", "h264_amf", "h264_qsv", "libx264" };

    /// <summary>Le clip compressé doit faire au plus 80 % de l'original, sinon on garde l'original.</summary>
    public const double MaxRatio = 0.8;

    public static bool WorthKeeping(long original, long compressed) => compressed > 0 && compressed <= original * MaxRatio;

    /// <summary>Fichier temporaire écrit à côté du clip pendant la compression.</summary>
    public static string TempOutput(string input) =>
        Path.Combine(Path.GetDirectoryName(input)!, Path.GetFileNameWithoutExtension(input) + ".7734-compression.mp4");

    /// <summary>Nom final : même nom en .mp4 (le clip d'origine part à la corbeille).</summary>
    public static string FinalOutput(string input) => Path.ChangeExtension(input, ".mp4");

    public static bool IsTempOutput(string file) => file.EndsWith(".7734-compression.mp4", StringComparison.OrdinalIgnoreCase);

    /// <summary>Arguments de ffmpeg : vidéo H.264 de bonne qualité, toutes les pistes audio gardées, progression sur la sortie standard.</summary>
    public static List<string> Args(string input, string output, string encoder)
    {
        var a = new List<string> { "-hide_banner", "-nostdin", "-y", "-i", input, "-map", "0:v:0", "-map", "0:a?" };
        a.AddRange(encoder switch
        {
            "h264_nvenc" => new[] { "-c:v", "h264_nvenc", "-preset", "p5", "-rc", "vbr", "-cq", "26", "-b:v", "0", "-pix_fmt", "yuv420p" },
            "h264_amf" => new[] { "-c:v", "h264_amf", "-quality", "quality", "-rc", "cqp", "-qp_i", "24", "-qp_p", "26" },
            "h264_qsv" => new[] { "-c:v", "h264_qsv", "-preset", "slower", "-global_quality", "26" },
            _ => new[] { "-c:v", "libx264", "-preset", "faster", "-crf", "24", "-pix_fmt", "yuv420p" },
        });
        a.AddRange(new[] { "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", "-progress", "pipe:1", "-nostats", output });
        return a;
    }

    [GeneratedRegex(@"Duration:\s*(\d+):(\d{2}):(\d{2}(?:\.\d+)?)")]
    private static partial Regex DurationRx();

    /// <summary>Durée du clip en secondes, lue dans la sortie d'erreur de ffmpeg (« Duration: 00:01:23.45 »).</summary>
    public static double? ParseDuration(string line)
    {
        var m = DurationRx().Match(line);
        if (!m.Success) return null;
        return int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>Position atteinte en secondes, lue dans la progression de ffmpeg (« out_time_us=12345678 »).</summary>
    public static double? ParseProgress(string line)
    {
        foreach (var key in new[] { "out_time_us=", "out_time_ms=" }) // out_time_ms est aussi en microsecondes chez ffmpeg
            if (line.StartsWith(key) && long.TryParse(line[key.Length..], out long us) && us >= 0) return us / 1_000_000.0;
        return null;
    }

    /// <summary>Dossiers d'enregistrement d'OBS lus dans un basic.ini de profil.</summary>
    public static List<string> ObsFolders(string basicIni)
    {
        var result = new List<string>();
        foreach (var raw in basicIni.Replace("\r", "").Split('\n'))
        {
            string line = raw.Trim();
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string key = line[..eq];
            if (key is "FilePath" or "RecFilePath" or "FFFilePath")
            {
                string v = line[(eq + 1)..].Trim().Replace('/', '\\');
                if (v.Length > 2 && !result.Contains(v, StringComparer.OrdinalIgnoreCase)) result.Add(v);
            }
        }
        return result;
    }

    /// <summary>Chemin stocké par NVIDIA (valeur binaire UTF-16 terminée par des zéros).</summary>
    public static string? DecodeUtf16Path(byte[]? value)
    {
        if (value == null || value.Length < 4) return null;
        string s = Encoding.Unicode.GetString(value, 0, value.Length - value.Length % 2).TrimEnd('\0').Trim();
        int nul = s.IndexOf('\0');
        if (nul >= 0) s = s[..nul];
        return s.Length > 2 ? s : null;
    }

    /// <summary>Logiciel qui a probablement créé ce clip, d'après son dossier.</summary>
    public static string SourceOf(string path)
    {
        string p = path.ToLowerInvariant();
        string name = p[(p.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];
        if (p.Contains("\\medal")) return "Medal";
        if (p.Contains("gamerecordings") || p.Contains("\\userdata\\")) return "Steam";
        if (p.Contains("\\obs") || name.StartsWith("replay ")) return "OBS";
        if (p.Contains("\\captures\\")) return "Xbox Game Bar";
        if (Regex.IsMatch(name, @"\d{4}\.\d{2}\.\d{2} - \d{2}\.\d{2}\.\d{2}")) return "NVIDIA";
        return "";
    }
}

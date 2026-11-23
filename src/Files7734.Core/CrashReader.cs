using System.Text.RegularExpressions;

namespace Files7734;

/// <summary>Ce que l'app comprend d'un plantage de FiveM, expliqué simplement.</summary>
public sealed class CrashReport
{
    /// <summary>Titre court, ex. « Mémoire vidéo pleine ».</summary>
    public string Title { get; init; } = "";
    /// <summary>Cause probable, en une ou deux phrases.</summary>
    public string Cause { get; init; } = "";
    /// <summary>Ce qu'il faut faire, dans l'ordre.</summary>
    public List<string> Fixes { get; init; } = new();
    /// <summary>Codes d'erreur du jeu trouvés (ERR_GFX_…).</summary>
    public List<string> Codes { get; init; } = new();
    /// <summary>Fichiers (.dll, .asi, .exe) cités dans le plantage, hors jeu et FiveM.</summary>
    public List<string> Modules { get; init; } = new();
    /// <summary>Nom du plantage donné par FiveM (ex. « kilo-hydrogen-nebraska »), à chercher sur le forum de FiveM.</summary>
    public string? Signature { get; init; }
    public CrashKind Kind { get; init; }
    /// <summary>Lignes du journal autour du plantage (sans les préfixes), pour qui veut les lire.</summary>
    public string Excerpt { get; init; } = "";
}

public enum CrashKind { Graphics, Memory, GameFiles, Mod, Network, Unknown }

public static partial class CrashReader
{
    [GeneratedRegex(@"\bERR_[A-Z0-9_]{3,}\b")]
    private static partial Regex CodeRx();
    [GeneratedRegex(@"([A-Za-z0-9_.\-]+\.(?:dll|asi|exe))(?:!|\+|\s*\(| )", RegexOptions.IgnoreCase)]
    private static partial Regex ModuleRx();
    [GeneratedRegex(@"(?:signature|crash id|crash hash|hash)\W{0,6}([a-z]+-[a-z]+-[a-z]+)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SignatureRx();
    [GeneratedRegex(@"^\[\s*\d+\]\s*(?:\[[^\]]*\]\s*)?(?:[^/\s]+/\s?)?")]
    private static partial Regex PrefixRx();

    private static readonly string[] CrashMarkers =
    {
        "process crash captured", "crash dialog content", "caused fivem to stop working", "fatal error", "fatalerror", "game crashed", "unhandled exception",
    };

    /// <summary>Fichiers du jeu, de FiveM ou de Windows : leur présence dans un plantage ne désigne pas de coupable.</summary>
    private static bool IsCoreModule(string m)
    {
        string n = m.ToLowerInvariant();
        return n.StartsWith("gta5") || n.StartsWith("fivem") || n.StartsWith("citizen") || n.StartsWith("cfx") || n.StartsWith("rage") || n.StartsWith("gta-")
               || n is "ntdll.dll" or "kernel32.dll" or "kernelbase.dll" or "ucrtbase.dll" or "user32.dll" or "msvcrt.dll" or "vcruntime140.dll" or "vcruntime140_1.dll"
                   or "msvcp140.dll" or "combase.dll" or "win32u.dll" or "gdi32.dll" or "d3d11.dll" or "dxgi.dll" or "steam_api64.dll" or "socialclub.dll"
               || n.StartsWith("api-ms-win") || n.StartsWith("conhost") || n.StartsWith("adhesive") || n.StartsWith("botan") || n.StartsWith("libcef");
    }

    private static bool IsGpuDriver(string m)
    {
        string n = m.ToLowerInvariant();
        return n.StartsWith("nvwgf2um") || n.StartsWith("nvlddmkm") || n.StartsWith("nvoglv") || n.StartsWith("atidxx") || n.StartsWith("amdxx") || n.StartsWith("aticfx")
               || n.StartsWith("igd10") || n.StartsWith("igdumd") || n.StartsWith("igc64");
    }

    private static bool IsGraphicsMod(string m)
    {
        string n = m.ToLowerInvariant();
        // d3d11.dll et dxgi.dll ne sont pas comptés : Windows a les mêmes noms, on ne peut pas savoir lequel a planté.
        return n.Contains("enb") || n.Contains("reshade");
    }

    /// <summary>
    /// Analyse un journal de FiveM (CitizenFX_log_….log) : renvoie null s'il n'y a pas de plantage dedans,
    /// sinon le dernier plantage expliqué.
    /// </summary>
    public static CrashReport? Analyze(string log)
    {
        var lines = log.Replace("\r", "").Split('\n');
        int at = -1;
        for (int i = lines.Length - 1; i >= 0 && at < 0; i--)
        {
            string l = lines[i].ToLowerInvariant();
            if (CrashMarkers.Any(l.Contains)) at = i;
        }
        if (at < 0) return null;
        // Le début du plantage : on remonte un peu pour attraper le code d'erreur écrit juste avant.
        int from = Math.Max(0, at - 15), to = Math.Min(lines.Length, at + 60);
        var section = lines[from..to].Select(l => PrefixRx().Replace(l, "").TrimEnd()).Where(l => l.Length > 0).ToList();
        string text = string.Join("\n", section);
        return Explain(text);
    }

    [GeneratedRegex(@"([A-Za-z]:[\\/]+Users[\\/]+)[^\\/\r\n""']+", RegexOptions.IgnoreCase)]
    private static partial Regex UserPathRx();

    /// <summary>Retire le nom du compte Windows des chemins (avant de partager un journal sur Discord).</summary>
    public static string Anonymize(string text) => UserPathRx().Replace(text, "$1…");

    /// <summary>Explique le texte d'un plantage (journal ou fenêtre d'erreur de FiveM copiée).</summary>
    public static CrashReport Explain(string text)
    {
        var codes = CodeRx().Matches(text).Select(m => m.Value).Distinct().ToList();
        var allModules = ModuleRx().Matches(text).Select(m => m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var modules = allModules.Where(m => !IsCoreModule(m) || IsGraphicsMod(m)).ToList();
        string? signature = SignatureRx().Match(text) is { Success: true } s ? s.Groups[1].Value.ToLowerInvariant() : null;
        string lower = text.ToLowerInvariant();
        string excerpt = string.Join("\n", text.Split('\n').Take(40));

        CrashReport Make(CrashKind kind, string title, string cause, params string[] fixes) => new()
        {
            Kind = kind, Title = title, Cause = cause, Fixes = fixes.ToList(), Codes = codes, Modules = modules, Signature = signature, Excerpt = excerpt,
        };

        bool Has(params string[] keys) => keys.Any(k => codes.Any(c => c.StartsWith(k, StringComparison.Ordinal)) || lower.Contains(k.ToLowerInvariant()));

        if (Has("ERR_GFX_D3D_DEFERRED_MEM", "ERR_GFX_D3D_NOVIDEOMEM", "out of video memory", "E_OUTOFMEMORY"))
            return Make(CrashKind.Graphics, "Mémoire vidéo pleine",
                "La carte graphique n'a plus assez de mémoire pour les textures du jeu et du pack.",
                "Baisse « Qualité des textures » sur Normale ou Haute dans FiveM > Réglages graphiques.",
                "Ferme les autres jeux, navigateurs et logiciels de streaming avant de lancer FiveM.",
                "Si ça continue, passe sur le préréglage « Performance ».");

        if (Has("ERR_GFX_D3D_INIT", "ERR_GFX_STATE", "ERR_GFX_", "DXGI_ERROR_DEVICE_REMOVED", "DXGI_ERROR_DEVICE_HUNG", "device removed", "device hung", "TDR")
            || modules.Any(IsGpuDriver))
            return Make(CrashKind.Graphics, "Problème de carte graphique",
                "Le pilote de la carte graphique a planté ou n'a pas pu démarrer le rendu du jeu.",
                "Mets à jour le pilote de ta carte graphique (NVIDIA App, AMD Adrenalin ou Intel).",
                "Désactive l'overclocking de la carte graphique s'il y en a un (MSI Afterburner…).",
                "Si ça a commencé avec un pack, retire-le puis réinstalle-le.");

        var mod = modules.FirstOrDefault(m => m.EndsWith(".asi", StringComparison.OrdinalIgnoreCase) || IsGraphicsMod(m))
                  ?? modules.FirstOrDefault(m => m.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
        if (mod != null && !Has("ERR_MEM_"))
            return Make(CrashKind.Mod, $"Plantage causé par « {mod} »",
                IsGraphicsMod(mod)
                    ? $"Le plantage vient de « {mod} », un fichier de l'ENB ou de ReShade (mis par un pack graphique)."
                    : $"Le plantage vient de « {mod} », un fichier qui ne fait partie ni du jeu ni de FiveM (mod, plugin ou logiciel qui s'injecte dans le jeu).",
                IsGraphicsMod(mod)
                    ? "Retire le pack installé, relance FiveM pour voir si ça règle le souci, puis réinstalle-le."
                    : $"Retire « {mod} » du dossier plugins de FiveM, ou ferme le logiciel qui l'ajoute (overlay, enregistreur…).",
                "Vide le cache de FiveM.",
                "Si le plantage continue, envoie ce rapport sur le Discord.");

        if (Has("ERR_MEM_", "out of memory", "not enough memory", "ERR_SYS_MINIMUM"))
            return Make(CrashKind.Memory, "Plus assez de mémoire",
                "Le PC a manqué de mémoire vive (RAM) pendant la partie.",
                "Ferme Chrome, Discord en vidéo et les autres jeux avant de jouer.",
                "Laisse Windows gérer le fichier d'échange (Paramètres système > Performances > Mémoire virtuelle > Gestion automatique).",
                "Garde au moins 20 Go de libre sur le disque où est Windows.");

        if (Has("ERR_FIL_", "ERR_STR_", ".rpf", "corrupt"))
            return Make(CrashKind.GameFiles, "Fichier du jeu ou du pack abîmé",
                "Un fichier de GTA V ou d'un mod n'a pas pu être lu (fichier abîmé ou mal placé).",
                "Vide le cache de FiveM.",
                "Retire le pack, puis réinstalle-le depuis l'app.",
                "Si ça continue, vérifie les fichiers de GTA V avec ton lanceur (bouton plus bas).");

        if (Has("ERR_NET_", "disconnected from server", "connection timed out"))
            return Make(CrashKind.Network, "Coupure avec le serveur",
                "La connexion avec le serveur a été perdue pendant le chargement ou la partie.",
                "Vérifie ta connexion (câble plutôt que Wi-Fi si possible).",
                "Vide le cache de FiveM puis reconnecte-toi au serveur.");

        return Make(CrashKind.Unknown, "Plantage sans cause claire",
            "FiveM n'a pas laissé d'indice précis sur la cause.",
            "Vide le cache de FiveM et relance.",
            "Si ça a commencé avec un pack ou une mise à jour QuantV, retire le pack pour tester.",
            signature != null ? $"Cherche « {signature} » sur le forum de FiveM : c'est le nom de ce plantage." : "Si ça continue, envoie ce rapport sur le Discord.");
    }
}

using Files7734;
using Xunit;

namespace Files7734.Tests;

public class CrashTests
{
    private const string Prefix = "[   1234567] [   FiveM_b3095_DumpServer]   Thread 0x1a2b/ ";

    private static string Log(params string[] crashLines) =>
        "[      100] [b3095_GTAProcess]             MainThrd/ Loading game\n" +
        string.Join("\n", crashLines.Select(l => Prefix + l));

    [Fact]
    public void NoCrashGivesNothing() => Assert.Null(CrashReader.Analyze("[  10] [GTAProcess]  MainThrd/ Connecting to server\n[  20] [GTAProcess]  MainThrd/ Loaded"));

    [Fact]
    public void VideoMemory()
    {
        var r = CrashReader.Analyze(Log("Process crash captured. Crash dialog content:", "ERR_GFX_D3D_DEFERRED_MEM", "Crash signature: kilo-hydrogen-nebraska"))!;
        Assert.Equal(CrashKind.Graphics, r.Kind);
        Assert.Equal("Mémoire vidéo pleine", r.Title);
        Assert.Contains("ERR_GFX_D3D_DEFERRED_MEM", r.Codes);
        Assert.Equal("kilo-hydrogen-nebraska", r.Signature);
        Assert.DoesNotContain("DumpServer", r.Excerpt);
    }

    [Fact]
    public void BlamesAPlugin()
    {
        var r = CrashReader.Analyze(Log("Process crash captured. Crash dialog content:", "An error at SuperMod.asi+1F3A caused FiveM to stop working.", "GTA5_b3095.exe!sub_14055 (0x51)", "ntdll.dll!RtlUserThreadStart"))!;
        Assert.Equal(CrashKind.Mod, r.Kind);
        Assert.Equal(new[] { "SuperMod.asi" }, r.Modules);
        Assert.Contains("SuperMod.asi", r.Title);
    }

    [Fact]
    public void GpuDriver()
    {
        var r = CrashReader.Analyze(Log("Process crash captured.", "nvwgf2umx.dll!OpenAdapter12 (0x1234)"))!;
        Assert.Equal(CrashKind.Graphics, r.Kind);
        Assert.Equal("Problème de carte graphique", r.Title);
    }

    [Fact]
    public void MemoryWinsOverModules()
    {
        var r = CrashReader.Explain("ERR_MEM_EMBEDDEDALLOC_ALLOC\nfoo.dll!bar");
        Assert.Equal(CrashKind.Memory, r.Kind);
    }

    [Fact]
    public void GameCoreModulesAreNotBlamed()
    {
        var r = CrashReader.Explain("Process crash captured.\nGTA5_b3095.exe!sub_1 (0x5)\nCitizenGame.dll!x\nd3d11.dll!y");
        Assert.Empty(r.Modules);
        Assert.Equal(CrashKind.Unknown, r.Kind);
    }

    [Fact]
    public void UsesTheLastCrash()
    {
        var r = CrashReader.Analyze(Log("Process crash captured.", "ERR_MEM_MULTIALLOC_FREE") + "\n" + string.Join("\n", Enumerable.Range(0, 100).Select(i => Prefix + "noise " + i))
                                   + "\n" + Log("Process crash captured.", "ERR_FIL_PACK_1"))!;
        Assert.Equal(CrashKind.GameFiles, r.Kind);
    }

    [Fact]
    public void HidesTheWindowsUserName() =>
        Assert.Equal(@"at C:\Users\…\AppData\Local\FiveM\x.dll", CrashReader.Anonymize(@"at C:\Users\Joueur\AppData\Local\FiveM\x.dll"));
}

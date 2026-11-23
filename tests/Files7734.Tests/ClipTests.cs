using Files7734;
using Xunit;

namespace Files7734.Tests;

public class ClipTests
{
    [Fact]
    public void ReadsDurationAndProgress()
    {
        Assert.Equal(83.45, ClipCompressor.ParseDuration("  Duration: 00:01:23.45, start: 0.000000, bitrate: 50213 kb/s")!.Value, 3);
        Assert.Null(ClipCompressor.ParseDuration("Stream #0:0: Video: h264"));
        Assert.Equal(12.5, ClipCompressor.ParseProgress("out_time_us=12500000"));
        Assert.Equal(12.5, ClipCompressor.ParseProgress("out_time_ms=12500000"));
        Assert.Null(ClipCompressor.ParseProgress("out_time_us=N/A"));
        Assert.Null(ClipCompressor.ParseProgress("frame=12"));
    }

    [Fact]
    public void KeepsOnlyRealGains()
    {
        Assert.True(ClipCompressor.WorthKeeping(1000, 500));
        Assert.False(ClipCompressor.WorthKeeping(1000, 900));
        Assert.False(ClipCompressor.WorthKeeping(1000, 0));
    }

    [Fact]
    public void ArgsKeepAudioAndWriteProgress()
    {
        var a = ClipCompressor.Args(@"C:\v\a.mkv", @"C:\v\a.tmp.mp4", "libx264");
        Assert.Equal(@"C:\v\a.mkv", a[a.IndexOf("-i") + 1]);
        Assert.Contains("0:a?", a);
        Assert.Contains("libx264", a);
        Assert.Equal("pipe:1", a[a.IndexOf("-progress") + 1]);
        Assert.Equal(@"C:\v\a.tmp.mp4", a[^1]);
        Assert.Contains("h264_nvenc", ClipCompressor.Args("a", "b", "h264_nvenc"));
    }

    [Fact]
    public void OutputNames()
    {
        Assert.Equal(@"C:\v\clip.7734-compression.mp4", ClipCompressor.TempOutput(@"C:\v\clip.mkv"));
        Assert.Equal(@"C:\v\clip.mp4", ClipCompressor.FinalOutput(@"C:\v\clip.mkv"));
        Assert.True(ClipCompressor.IsTempOutput(@"C:\v\clip.7734-compression.mp4"));
    }

    [Fact]
    public void ReadsObsFolders()
    {
        var f = ClipCompressor.ObsFolders("[SimpleOutput]\r\nFilePath=D:/Clips\r\nRecFormat2=mkv\r\n[AdvOut]\r\nRecFilePath=D:\\Clips\r\nFFFilePath=E:/Obs\r\n");
        Assert.Equal(new[] { @"D:\Clips", @"E:\Obs" }, f);
    }

    [Fact]
    public void DecodesNvidiaPath()
    {
        var bytes = System.Text.Encoding.Unicode.GetBytes(@"D:\Videos\NVIDIA" + "\0\0");
        Assert.Equal(@"D:\Videos\NVIDIA", ClipCompressor.DecodeUtf16Path(bytes));
        Assert.Null(ClipCompressor.DecodeUtf16Path(null));
    }

    [Fact]
    public void GuessesTheSource()
    {
        Assert.Equal("Medal", ClipCompressor.SourceOf(@"C:\Medal\Clips\GTA\clip.mp4"));
        Assert.Equal("NVIDIA", ClipCompressor.SourceOf(@"D:\Videos\Grand Theft Auto V\Grand Theft Auto V 2026.11.20 - 21.05.33.02.mp4"));
        Assert.Equal("OBS", ClipCompressor.SourceOf(@"D:\Clips\Replay 2026-11-20 21-05-33.mkv"));
    }
}

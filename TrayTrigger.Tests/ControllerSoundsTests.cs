using System.Buffers.Binary;
using System.IO;
using System.Text;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>The controller's sounds: on by default, and three short files Windows can play as they are.</summary>
public class ControllerSoundsTests
{
    [Fact]
    public void TheyAreOn_UntilTurnedOff() => Assert.True(new AppSettings().ControllerSounds);

    [Theory]
    [InlineData(PadSound.Move)]
    [InlineData(PadSound.Select)]
    [InlineData(PadSound.Back)]
    public void EachSound_IsAShortPcmWav(PadSound sound)
    {
        byte[] wav = ControllerSounds.Load(sound);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVEfmt ", Encoding.ASCII.GetString(wav, 8, 8));
        Assert.Equal(wav.Length - 8, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(20))); // PCM, all PlaySound takes
        int bytesPerSecond = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(28));
        Assert.InRange((double)wav.Length / bytesPerSecond, 0.05, 0.3); // longer would still be playing at the next press
    }

    [Fact]
    public void EachPress_HasASoundOfItsOwn() =>
        Assert.Equal(3, Enum.GetValues<PadSound>().Select(ControllerSounds.FileOf).Distinct().Count());

    [Fact]
    public void TheNotices_CreditEachSound()
    {
        string notices = SourceTree.Read("THIRD-PARTY-NOTICES.md");
        foreach (var sound in Enum.GetValues<PadSound>())
            Assert.Contains(Path.GetFileNameWithoutExtension(ControllerSounds.FileOf(sound)), notices);
    }
}

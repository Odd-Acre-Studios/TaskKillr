using Microsoft.Win32;

namespace TaskKillr.Platform.Tests;

/// <summary>Start with Windows, in a registry key of the test's own. Never the real ones.</summary>
public sealed class RegistryTests : IDisposable
{
    private readonly string _key = @"Software\TaskKillr.Tests." + Guid.NewGuid().ToString("N");

    private string Approved => _key + @"\Approved";

    [Fact]
    public void StartWithWindowsTurnsOnAndOff()
    {
        AutoStart start = new(@"C:\Program Files\App\App.exe", _key, Approved);
        start.IsOn.Should().BeFalse();
        start.Turn(true);
        start.IsOn.Should().BeTrue();
        Value().Should().Be("\"C:\\Program Files\\App\\App.exe\"");
        start.Turn(false);
        start.Turn(false);
        start.IsOn.Should().BeFalse();
    }

    [Fact]
    public void OnlyAnEntryThatIsThereIsPointedAtTheProgramAgain()
    {
        AutoStart moved = new(@"D:\App.exe", _key, Approved);
        moved.KeepCurrent();
        moved.IsOn.Should().BeFalse("it is off until the user turns it on");

        new AutoStart(@"C:\App.exe", _key, Approved).Turn(true);
        moved.KeepCurrent();
        Value().Should().Be("\"D:\\App.exe\"");
    }

    /// <summary>Uninstalling an old copy, or testing the uninstall step, must not touch the copy that is in use.</summary>
    [Fact]
    public void UninstallingOnlyForgetsThisProgram()
    {
        AutoStart used = new(@"C:\Used\App.exe", _key, Approved);
        used.Turn(true);
        new AutoStart(@"C:\Other\App.exe", _key, Approved).Forget();
        used.IsOn.Should().BeTrue();
        used.Forget();
        used.IsOn.Should().BeFalse();
        used.Forget();
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void WhatWasTurnedOffInTaskManagerIsNoticed(byte state, bool blocked)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(Approved);
        key.SetValue("TaskKillr", new byte[] { state, 0, 0, 0 });

        new AutoStart(@"C:\App.exe", _key, Approved).IsBlockedByWindows.Should().Be(blocked);
    }

    private string? Value()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(_key);
        return key?.GetValue("TaskKillr") as string;
    }

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);
}

using TaskKillr.Core.Diagnostics;

namespace TaskKillr.Core.Tests;

public sealed class LogRedactorTests
{
    [Theory]
    [InlineData(@"can't open C:\Users\sam\file.txt", @"can't open %USERPROFILE%\file.txt")]
    [InlineData(@"can't open C:\Users\Sam Example\file.txt", @"can't open %USERPROFILE%\file.txt")]
    [InlineData(@"in C:\Users\sam now", "in %USERPROFILE% now")]
    [InlineData(@"C:\Users\Public\file.txt", @"C:\Users\Public\file.txt")]
    [InlineData("mail sam@example.com", "mail <email>")]
    [InlineData("at 192.168.1.20 and 127.0.0.1", "at <private-address> and 127.0.0.1")]
    [InlineData("password=hunter2 ok", "password=<secret> ok")]
    [InlineData("{\"token\": \"abc123\"}", "{\"token\": \"<secret>\"}")]
    [InlineData("Authorization: Bearer abc.def", "Authorization: Bearer <secret>")]
    [InlineData("sshPassword=hunter2 ok", "sshPassword=<secret> ok")]
    [InlineData("{\"PlexToken\":\"abc123\",\"port\":22}", "{\"PlexToken\":\"<secret>\",\"port\":22}")]
    [InlineData("X-Plex-Token: abc123", "X-Plex-Token: <secret>")]
    [InlineData("\"keyPassphrase\": \"two words, and more\" ok", "\"keyPassphrase\": \"<secret>\" ok")]
    [InlineData("the token was refused", "the token was refused")]
    [InlineData("version 1.2.3 started", "version 1.2.3 started")]
    public void PersonalDetailsAndSecretsAreMasked(string text, string expected) => LogRedactor.Redact(text).Should().Be(expected);

    [Fact]
    public void TextForTheUserLosesOnlyItsSecrets() =>
        LogRedactor.HideSecrets(@"C:\Users\sam\app.exe --host 192.168.1.20 --token=abc123").Should().Be(@"C:\Users\sam\app.exe --host 192.168.1.20 --token=<secret>");
}

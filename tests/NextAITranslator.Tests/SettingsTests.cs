using NextAITranslator.Interop;
using NextAITranslator.Storage;
using Xunit;

namespace NextAITranslator.Tests;

public sealed class SettingsTests
{
    [Theory]
    [InlineData("", "gemini-3.5-flash")]
    [InlineData("gemini-2.0-flash", "gemini-3.5-flash")]
    [InlineData("custom-model", "custom-model")]
    public void MigratesOnlyLegacyOrEmptyGeminiModels(string model, string expected)
    {
        var config = new AppConfig { Provider = "gemini" };
        config.Providers["gemini"] = new ProviderConfig { Model = model };

        Assert.Equal(expected, config.CurrentProvider().Model);
    }

    [Theory]
    [InlineData("Ctrl+Alt+Z", true)]
    [InlineData("Ctrl+A+B", false)]
    [InlineData("Ctrl+None", false)]
    [InlineData("Ctrl+LWin", false)]
    public void HotkeyRequiresOneNonModifierKey(string hotkey, bool expected)
    {
        Assert.Equal(expected, HotKeyManager.TryParse(hotkey, out _, out _));
    }
}

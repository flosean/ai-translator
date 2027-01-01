using System.Collections.Generic;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;

namespace NextAITranslator.Storage
{
    /// <summary>
    /// Per-provider settings (API key / base URL / model).
    /// </summary>
    public class ProviderConfig
    {
        public string ApiKey { get; set; } = "";
        public string BaseUrl { get; set; } = "";
        public string Model { get; set; } = "";
    }

    /// <summary>
    /// Plain-text JSON config stored under %APPDATA%\NextAITranslator\config.json.
    /// </summary>
    public class AppConfig
    {
        public string Provider { get; set; } = "gemini";
        public Dictionary<string, ProviderConfig> Providers { get; set; } = new();
        public string Hotkey { get; set; } = "Ctrl+Alt+Z";
        public bool AutoTranslate { get; set; } = false;
        public string LastTargetLang { get; set; } = "zh-Hant";

        /// <summary>UI zoom factor (1.0 = 100%). Clamped to [1.0, 2.0] on load.</summary>
        public double UiScale { get; set; } = 1.0;

        /// <summary>Font size (px) for the input/output translation text. Clamped to [12, 40] on load.</summary>
        public double ContentFontSize { get; set; } = 16.0;

        /// <summary>Input box's share of the input/output height (0.5 = equal). Clamped to [0.15, 0.85] on load.</summary>
        public double SplitRatio { get; set; } = 0.5;

        /// <summary>Main window size, saved on hide so the next open restores the last size.</summary>
        public double WindowWidth { get; set; } = 560;
        public double WindowHeight { get; set; } = 720;

        /// <summary>The default system prompt. Use {target} as a placeholder for the target language name.</summary>
        public const string DefaultPromptTemplate =
            "You are a professional translation engine. Translate the user's text into {target}. " +
            "Only output the translated text — no explanations, no notes, no commentary, " +
            "and no surrounding quotation marks. " +
            "Preserve the original formatting (line breaks, lists). " +
            "Match the tone and register of the source. " +
            "Keep brand names and technical terms in their original form unless a widely accepted translation exists. " +
            "If the text is already in {target}, output it unchanged.";

        /// <summary>Editable system prompt template. {target} is replaced with the target language.</summary>
        public string PromptTemplate { get; set; } = DefaultPromptTemplate;

        /// <summary>Output tone key: default / professional / friendly / formal / casual.</summary>
        public string Tone { get; set; } = "default";

        // ---- persistence ----

        private static readonly string Dir = Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
            "NextAITranslator");

        public static readonly string ConfigPath = Path.Combine(Dir, "config.json");

        private readonly string _configPath;
        private DispatcherTimer? _saveTimer;

        public AppConfig() : this(ConfigPath) { }

        // Allows persistence checks to use a temporary path without touching the user's settings.
        internal AppConfig(string configPath) => _configPath = configPath;

        [JsonIgnore]
        public string? LastSaveError { get; private set; }

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            // Keep '+', CJK, etc. literal so the file stays human-readable for manual edits.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        public static AppConfig Load()
        {
            AppConfig cfg;
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var json = File.ReadAllText(ConfigPath);
                    cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOpts) ?? new AppConfig();
                }
                else
                {
                    cfg = new AppConfig();
                }
            }
            catch
            {
                // Corrupt/unreadable config should never crash the app; fall back to defaults.
                cfg = new AppConfig();
            }

            cfg.EnsureDefaults();
            return cfg;
        }

        public void Save()
        {
            _saveTimer?.Stop();
            EnsureDefaults();
            var json = JsonSerializer.Serialize(this, JsonOpts);
            var directory = Path.GetDirectoryName(_configPath)!;
            Directory.CreateDirectory(directory);
            var temporaryPath = Path.Combine(directory, $".config-{System.Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllText(temporaryPath, json);
                // A same-directory rename replaces the old file only after the new JSON is complete.
                File.Move(temporaryPath, _configPath, overwrite: true);
                LastSaveError = null;
            }
            finally
            {
                try { File.Delete(temporaryPath); }
                catch (IOException) { }
                catch (System.UnauthorizedAccessException) { }
            }
        }

        public bool TrySave(out string? error)
        {
            try
            {
                Save();
                error = null;
                return true;
            }
            catch (System.Exception ex) when (ex is IOException or System.UnauthorizedAccessException)
            {
                error = LastSaveError = ex.Message;
                return false;
            }
        }

        /// <summary>Coalesce rapid UI changes. Call on the UI dispatcher, like all config edits.</summary>
        public void RequestSave()
        {
            if (_saveTimer == null)
            {
                _saveTimer = new DispatcherTimer { Interval = System.TimeSpan.FromMilliseconds(300) };
                _saveTimer.Tick += (_, _) => TrySave(out _);
            }
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        public bool FlushPendingSave(out string? error)
        {
            error = null;
            return _saveTimer?.IsEnabled != true || TrySave(out error);
        }

        /// <summary>Make sure the providers we ship always have an entry with sane defaults.</summary>
        public void EnsureDefaults()
        {
            Providers ??= new();
            foreach (var key in new List<string>(Providers.Keys))
            {
                var provider = Providers[key];
                if (provider == null)
                {
                    Providers.Remove(key);
                    continue;
                }
                provider.ApiKey ??= "";
                provider.BaseUrl ??= "";
                provider.Model ??= "";
            }

            if (!Providers.TryGetValue("openai", out var openai))
            {
                openai = new ProviderConfig();
                Providers["openai"] = openai;
            }
            if (string.IsNullOrWhiteSpace(openai.BaseUrl)) openai.BaseUrl = "https://api.openai.com/v1";
            if (string.IsNullOrWhiteSpace(openai.Model)) openai.Model = "gpt-4o-mini";

            if (!Providers.TryGetValue("gemini", out var gemini))
            {
                gemini = new ProviderConfig();
                Providers["gemini"] = gemini;
            }
            if (string.IsNullOrWhiteSpace(gemini.BaseUrl)) gemini.BaseUrl = "https://generativelanguage.googleapis.com/v1beta";
            if (string.IsNullOrWhiteSpace(gemini.Model) || gemini.Model == "gemini-2.0-flash")
                gemini.Model = "gemini-3.5-flash";

            // Keep configured custom providers (OpenAI-compatible), but never select an absent entry.
            if (string.IsNullOrWhiteSpace(Provider) || !Providers.ContainsKey(Provider)) Provider = "gemini";
            if (string.IsNullOrWhiteSpace(Hotkey)) Hotkey = "Ctrl+Alt+Z";
            if (LastTargetLang != "zh-Hant" && LastTargetLang != "en") LastTargetLang = "zh-Hant";

            if (double.IsNaN(UiScale) || UiScale < 1.0) UiScale = 1.0;
            if (UiScale > 2.0) UiScale = 2.0;

            if (double.IsNaN(ContentFontSize) || ContentFontSize < 12.0) ContentFontSize = 16.0;
            if (ContentFontSize > 40.0) ContentFontSize = 40.0;

            if (double.IsNaN(SplitRatio)) SplitRatio = 0.5;
            if (SplitRatio < 0.15) SplitRatio = 0.15;
            if (SplitRatio > 0.85) SplitRatio = 0.85;

            if (double.IsNaN(WindowWidth) || WindowWidth < 300) WindowWidth = 560;
            if (WindowWidth > 2000) WindowWidth = 2000;
            if (double.IsNaN(WindowHeight) || WindowHeight < 300) WindowHeight = 720;
            if (WindowHeight > 2000) WindowHeight = 2000;

            if (string.IsNullOrWhiteSpace(PromptTemplate)) PromptTemplate = DefaultPromptTemplate;
            if (string.IsNullOrWhiteSpace(Tone)) Tone = "default";
        }

        public ProviderConfig CurrentProvider()
        {
            EnsureDefaults();
            return Providers[Provider];
        }
    }
}

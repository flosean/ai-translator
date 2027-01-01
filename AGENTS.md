# AGENTS.md

This file provides guidance to Codex (Codex.ai/code) when working with code in this repository.

## Repository and branch workflow

**NextAI 翻譯** — minimal native Windows and macOS translation apps. Open a window, paste
text, pick a target language, translate. That is the whole scope, on purpose.

- `main` is the long-lived branch for both apps. Branch from `main` for changes and open
  PRs back to `main`, including platform-specific changes.
- `app/` is the Windows .NET 8 WPF app. `mac/` is the Apple Silicon SwiftUI/AppKit app
  for macOS 14 and later. Each uses its own native UI, system integration and settings.
- [Native CI](.github/workflows/ci.yml) runs on PRs to `main`, pushes to `main` and
  manual dispatch. Stable version tags also trigger packaging and release. Check both jobs
  before merging. Windows builds the WPF project through
  its test project's reference and runs xUnit. macOS builds with Xcode 26 and runs XCTest.
- Review both implementations when changing common behavior such as prompts, language
  options or streaming. Use platform-specific verification for UI and OS integrations.

## Commands

Run from the repo root:

- On Windows with .NET 8 SDK, build using `dotnet build app/NextAITranslator.csproj -c Debug`.
- Run the Windows regression suite with
  `dotnet test tests/NextAITranslator.Tests/NextAITranslator.Tests.csproj -c Release`.
  Streaming tests send canned responses over a loopback connection with a test key.
- `dotnet run --project app/NextAITranslator.csproj` — run (window shows). Pass
  `--silently` to start hidden in the tray.
- Publish the delivered single-file exe (framework-dependent; needs .NET 8 Desktop
  Runtime on the target machine):
  ```
  dotnet publish app/NextAITranslator.csproj -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -o dist-fd
  ```
  The deliverable is `dist-fd/NextAITranslator.exe` (~0.2 MB).

## macOS (`mac/`)

- Independent SwiftUI/AppKit app, Apple Silicon, macOS 14+, Swift 6; no third-party packages.
  Build with Xcode 26+ for native Liquid Glass APIs; availability checks preserve macOS 14/15 support.
- From the root, `swift build --package-path mac -c release` builds the executable,
  `swift test --package-path mac` runs XCTest, and `mac/package-app.sh`
  builds and ad-hoc signs `dist-mac/NextAI 翻譯.app`. Existing bundles need no Xcode to run.
- `NextAITranslatorMacApp.swift`: named translation window, menu bar, settings, local JSON API-key storage,
  isolated UserDefaults store, cancellable translation view model, draggable SwiftUI translation panes,
  and `SMAppService.mainApp` login-item control. Settings reflect actual system status.
- `GeminiService.swift`: Gemini-only networking and SSE decoding; UI callbacks are awaited
  on the main actor. Generation checks prevent cancelled requests from updating new output.
- `HotkeyManager.swift`: Carbon registration of Option+Command+letter, with visible errors.
- Tests must inject an empty/test API key and a temporary UserDefaults suite. Use temporary
  credential paths and mocked URLSession responses; never access the user's credentials or
  paid API just to run tests.
- macOS preferences and credentials are independent of Windows config. Its bundle version
  is in `mac/Info.plist`; the MinVer rules below apply to Windows.
- `dist-mac/` and Windows `.exe` files are ignored by Git. Pushing source does not ship binaries.
- Document macOS user-facing changes in `mac/README.md` and the relevant sections of
  the root README.

## Versioning

The exe/assembly version is **derived from git tags by MinVer** (build-time only,
`PrivateAssets=all` — not shipped in the exe). There is no `<Version>` in the `.csproj`.

- Tags are `v`-prefixed (`MinVerTagPrefix=v`), e.g. `v1.0.0`. `v1.0.0` is the baseline.
- To cut a stable release, set `CFBundleShortVersionString` to `X.Y.Z` in
  `mac/Info.plist` and increment `CFBundleVersion`. Merge the version change to `main`.
  Tag the release commit with `git tag vX.Y.Z`, then run `git push origin vX.Y.Z`.
- Native CI tests both apps, checks their packaged versions against the tag, and publishes
  the Windows x64 exe and macOS arm64 app ZIP to GitHub Releases after both jobs succeed.
- Between tags, builds get an auto-incremented pre-release (e.g. `1.0.1-alpha.0.4+<sha>`),
  so never hand-edit the version — move the tag instead.

## Architecture (`app/`)

- `App.xaml.cs` — startup: single-instance mutex, `--silently`, loads config, creates the
  main window + global hotkey + tray, global exception handler.
- `MainWindow.*` — the single translate window (input / language buttons + tone dropdown /
  clear / settings + model label / output / copy / translate). Streamed tokens are
  coalesced and flushed to the UI in batches (`OnDelta`/`FlushPending`). Two independent
  size systems: Ctrl+/-/0 scales the whole UI (1.0–2.0), Ctrl+wheel over the text boxes
  sets the translation content font size (12–40 px). The middle control bar doubles as a
  transparent GridSplitter: dragging its empty space adjusts the input/output row ratio
  (persisted as `SplitRatio`).
- `SettingsWindow.*` — provider, API key, base URL, model (editable ComboBox auto-filled
  from the provider's `/models` endpoint), hotkey, UI scale, content font size, prompt
  template editor (with reset-to-default), auto-translate toggle. Edits use working
  copies so Cancel never mutates the live config; the scale/font dropdowns only persist
  if touched, so a wheel-set custom font size isn't clobbered on Save.
- `Core/` — `IEngine` + `OpenAICompatibleEngine` (OpenAI and all compatible providers) +
  `GeminiEngine`; `Sse` (shared HttpClient + SSE reader); `Prompts` (builds the system
  prompt from the editable template — `{target}` is replaced with the target language,
  source language auto-detected by the model — then appends the tone instruction;
  non-default tones override the source's tone); `TranslateService`; `ModelService`.
- `Interop/` — `HotKeyManager` (Win32 RegisterHotKey + `Ctrl+Alt+Z`-style parsing),
  `DarkTitleBar` (dark OS title bar via DwmSetWindowAttribute).
- `Storage/AppConfig.cs` — plain-text JSON at `%APPDATA%\NextAITranslator\config.json`.
  Holds per-provider settings, hotkey, prompt template (`DefaultPromptTemplate` is the
  canonical default), tone, UI scale, content font size; `EnsureDefaults()` clamps and
  back-fills everything on load so a hand-edited config never crashes the app.
- `Tray/TrayManager.cs` — NotifyIcon, context menu, double-click to open.
- `Theme.xaml` — dark theme (merged in `App.xaml`). `Assets/app.ico` — app icon.

## Adding an LLM provider

Most providers are OpenAI-compatible: they need no new code, just a base URL + model
(point `OpenAICompatibleEngine` at them). Only genuinely different APIs (like Gemini) get
their own `IEngine`. If you add one, also handle it in `TranslateService` and
`ModelService`, and add it to the provider ComboBox in `SettingsWindow.xaml`.

## Conventions

- 4-space indent, file-scoped namespaces, nullable enabled.
- UI text is Traditional Chinese.
- Beware WinForms/WPF type clashes (`Application`, `Clipboard`, `MessageBox`,
  `KeyEventArgs`) — qualify with `System.Windows.*` when ambiguous.
- Never bind `CornerRadius` (or other struct properties) to a mismatched resource type —
  it throws at XAML load (crash code `0xE0434352`).
- Reflect Windows user-facing changes in `README.md` and `dist-fd/使用說明.txt` (the
  usage notes shipped beside the exe), both in Traditional Chinese.

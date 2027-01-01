# NextAI 翻譯

Windows 與 macOS 上的原生翻譯小工具。把文字貼進去、選個目標語言、按翻譯，結果就即時跑出來。以下先介紹 Windows 版，macOS 的安裝與操作請見下方專節。

Windows x64 執行檔與 macOS Apple Silicon App 壓縮檔可從 [GitHub Releases](https://github.com/flosean/ai-translator/releases) 下載。

本來是用 Tauri + WebView2 + React 做的，後來整個改用 .NET 8 WPF 重寫。現在沒有 Node、沒有 webview，除了 .NET 本身跟 WPF 以外幾乎不依賴別的東西。閒置時 CPU 基本上是 0，記憶體大概落在 70～110 MB。

## 能做什麼

目標語言支援繁體中文和 English，直接按按鈕快速切換；來源語言交給模型自己判斷，不用手動選。

翻譯是走 LLM 的，可以接 Gemini 或 OpenAI，其他 OpenAI 相容的端點也行——填好 base URL 跟模型名稱就能用。輸出用 SSE 串流，所以字是邊收邊顯示的。API Key 填好之後會自動去抓那家供應商有哪些模型給你挑，懶得記模型名稱也沒關係。

翻譯內容會分批更新，完成時立即顯示最後一段。若連線或等待下一段串流回應超過 100 秒，會顯示逾時提示；服務拒絕、輸出被截斷或連線中斷也會顯示原因，可以調整原文或設定後重試。重新按 `Ctrl+Enter` 開始翻譯時，前一次請求會取消。

語調有默認（自然）、專業、友善、正式、口語幾種，在主視窗直接切換。如果想更細地控制，送給模型的提示詞也能自己改，用 `{target}` 代表目標語言；改壞了按「還原預設」就回來了。

剩下一些雜項：

- 全域熱鍵叫出視窗，預設 `Ctrl+Alt+Z`，可以自己改。也能設成「一叫出來就自動拿剪貼簿的東西去翻」。
- 鍵盤就能走完整個流程：`Ctrl+Enter` 直接翻譯，`Esc` 把視窗收回系統匣。
- 輸入框和輸出框的高度比例可以調：按住中間那條控制列上下拖就行，調完會記住。
- 關視窗只是縮回系統匣，程式還活著；而且同時只會有一個在跑。
- 深色介面。
- 整個介面可以縮放（`Ctrl` 加 `+` / `-` / `0`）；翻譯文字本身的字級另外用 `Ctrl` + 滾輪調，在 4K 螢幕上看比較不吃力。
- 「翻譯」按鈕固定在中間控制列右側；底部的「設定」、目前模型與「複製」共用一排，減少占用高度。
- 視窗較窄時，中間控制列會換行，極窄時「翻譯」移到下一行右側；底部模型名稱過長會省略。放大後高度不足，可以捲動整個內容區，輸入與輸出框也保留各自的捲軸。

## 需要什麼

Windows 10 或 11，外加 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)。這是跑現成 exe 時需要的；如果自己 build 成 self-contained 版本就不用另外裝。

## 怎麼用

開起來之後會待在系統匣。按 `Ctrl+Alt+Z` 或雙擊系統匣圖示把視窗叫出來。第一次用先點左下角的「設定」，選供應商、貼上 API Key、從模型下拉挑一個，存檔。接著就是貼文字、按「繁體中文」或「English」切換目標語言、選語調、按翻譯。

設定檔放在 `%APPDATA%\NextAITranslator\config.json`，純文字，想直接手動編輯也可以。

字級、縮放等連續調整會在停止操作約 300 毫秒後合併儲存，關閉視窗時也會儲存。設定會先寫完再替換原檔，避免寫入失敗破壞原有內容；手動編輯的空值會補回預設。模型清單在連線設定未變時會重用本次設定視窗取得的結果，需要更新可按「重新整理」。

## 開發與測試

兩個平台共用 `main`。開發時從 `main` 建立工作分支，並以 PR 合回 `main`。
[Native CI](.github/workflows/ci.yml) 會在 PR 與推送到 `main` 時編譯和測試兩個平台，也可以手動執行。

Windows 開發需要 .NET 8 SDK。在專案根目錄執行：

```powershell
# 編譯與測試 WPF 版
dotnet build app/NextAITranslator.csproj -c Release
dotnet test tests/NextAITranslator.Tests/NextAITranslator.Tests.csproj -c Release

# 跑起來（除錯）
dotnet run --project app/NextAITranslator.csproj

# 打包成單一 exe（框架相依，目標機器要先有 .NET 8 Desktop Runtime）
dotnet publish app/NextAITranslator.csproj -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -o dist-fd
```

Windows 版本號由 MinVer 從 Git 標籤帶出，macOS 版使用 `mac/Info.plist`。
將 macOS 版本更新合回 `main` 後，推送對應的 `vX.Y.Z` 標籤即可觸發雙平台打包與發布。
維護方式與架構說明見 [AGENTS.md](AGENTS.md)。

## macOS（Apple Silicon）

`mac/` 是原生 SwiftUI 版本，限定 macOS 14 以上與 Apple Silicon。它保留完整輸入／輸出翻譯介面、Gemini SSE 串流、選單列常駐、`⌥⌘Z` 全域快捷鍵，以及剪貼簿自動翻譯；API Key 以明文存在本機設定檔 `~/Library/Application Support/NextAITranslator/credentials.json`（目錄權限 700、檔案權限 600）。

需要 Xcode 26 以上（編譯原生 Liquid Glass API）；App 仍可在 macOS 14 以上執行。最方便是用 Xcode 開啟 `mac/Package.swift` 後按 Run；也可在終端機執行：

```zsh
swift run --package-path mac
swift test --package-path mac
```

首次啟動後從選單列的「設定」填入 Gemini API Key，按「儲存 API Key」，模型使用 `gemini-3.5-flash` 或按「讀取模型」後選擇可用模型。模型與其他偏好會自動保存；API Key 則以明文保存在上述本機設定檔，僅目前帳號可讀寫。舊版的 `gemini-2.0-flash` 已被 Google 關閉，App 會自動改用 `gemini-3.5-flash`。

勾選「叫出時自動翻譯剪貼簿」後，按 `⌥⌘Z` 就會讀取剪貼簿並開始翻譯；快捷鍵的字母可在設定中改成另一個單一英文字母。

要建立可直接使用的 `.app`，在專案根目錄執行：

```zsh
mac/package-app.sh
```

成品在 `dist-mac/NextAI 翻譯.app`，拖進「應用程式」資料夾即可使用。

輸入與翻譯結果的高度可透過中間控制列下方的灰色把手調整：按住把手上下拖曳即可，兩區各保留最小可閱讀高度。

App 圖示採用低飽和淺灰底、石墨色對話框與 A／文翻譯符號。介面採用系統材質與圓角文字區，使用緊湊邊距與較大的文字可用空間，頂部集中目標語言與單層語調選單；複製按鈕位於譯文右上角，設定與翻譯按鈕位於底部。macOS 26 以上使用原生 Liquid Glass 按鈕與選單，macOS 14／15 使用相容的系統材質與按鈕；明暗模式隨系統切換，並配合「降低透明度」設定。 設定視窗改為緊湊的 560 × 440 欄位排列，金鑰儲存與模型讀取按鈕放在各自欄位旁，底部固定顯示「完成」按鈕，按下或按 Esc 即可關閉，不必捲動尋找。

安裝後，開啟 App「設定」→「操作」，勾選「登入時自動啟動」，之後登入 Mac 就會啟動翻譯器；取消勾選即可關閉。若顯示需要允許，按「開啟登入項目設定」到 macOS 系統設定中允許。此選項以系統的登入項目狀態為準，從系統設定修改後，回到 App 也會更新。請從已打包的 `.app` 設定此功能；使用現有成品不需要 Xcode。

關閉翻譯視窗後，仍可從選單列、Dock 或全域快捷鍵重新開啟。清除或開始新翻譯會取消舊請求，較晚抵達的舊結果不會混入新譯文；快捷鍵被其他程式占用時，設定頁會顯示提示。

## 穩定性修正

- 兩版均支援多行 SSE 回應，忽略 Gemini 思考與非文字片段；API 錯誤或沒有譯文時顯示錯誤訊息。
- macOS 會檢查 Gemini 的正常結束訊號；串流截斷、資料格式損壞、達到輸出上限或被安全機制中止時，會明確提示翻譯可能不完整，請重試。
- macOS 不再存取鑰匙圈；舊版使用者需重新輸入並儲存一次 API Key。清空後儲存會刪除本機金鑰檔。
- Windows 可復原設定檔中的空值及不存在的供應商，儲存時以完整新檔取代舊檔；預設 Gemini 模型及舊的 `gemini-2.0-flash` 設定改用 `gemini-3.5-flash`。
- Windows 修正串流錯誤後殘留文字、Esc 隱藏時未記住視窗大小，以及登入啟動登錄位置不存在時無法啟用的問題。

`dist-mac/` 與 `.exe` 是本機打包成品，正式版成品會上傳到 GitHub Releases。

## 授權

[AGPL-3.0](LICENSE)

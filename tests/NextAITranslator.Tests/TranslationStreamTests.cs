using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using NextAITranslator.Core;
using NextAITranslator.Storage;
using Xunit;

namespace NextAITranslator.Tests;

public sealed class TranslationStreamTests
{
    private const string OpenAIText = """{"choices":[{"delta":{"content":"譯文"}}]}""";
    private const string GeminiText = """{"candidates":[{"content":{"parts":[{"thought":true,"text":"hidden"},{"text":"譯文"}]}}]}""";
    private const string GeminiStop = """{"candidates":[{"finishReason":"STOP"}]}""";

    [Theory]
    [InlineData(true, "\n\n", "\n\n")]
    [InlineData(false, "\n\n", "\n\n")]
    [InlineData(true, "\n", "")]
    [InlineData(false, "\n", "")]
    public async Task AcceptsCompletedStreams(bool gemini, string separator, string suffix)
    {
        var response = $"data: {Text(gemini)}{separator}data: {Completion(gemini)}{suffix}";
        var output = new StringBuilder();

        await TranslateAsync(gemini, response, output);

        Assert.Equal("譯文", output.ToString());
    }

    [Fact]
    public async Task AcceptsMultilineJsonWithComments()
    {
        var response = ": keepalive\r\nevent: message\r\ndata: {\r\n"
            + "data: \"choices\":[{\"delta\":{\"content\":\"譯文\"}}]}\r\n\r\ndata: [DONE]\r\n\r\n";
        var output = new StringBuilder();

        await TranslateAsync(false, response, output);

        Assert.Equal("譯文", output.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RejectsStreamsWithoutCompletion(bool gemini)
    {
        var response = $"data: {Text(gemini)}\n\n";
        var output = new StringBuilder();

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => TranslateAsync(gemini, response, output));

        Assert.Contains("完成前中斷", error.Message);
        Assert.Equal("譯文", output.ToString());
    }

    [Theory]
    [InlineData(true, "\n\n", "data: ")]
    [InlineData(false, "\n\n", "data: ")]
    [InlineData(true, "\n", "data: {")]
    [InlineData(false, "\n", "data: {")]
    public async Task RejectsAnIncompleteFinalEvent(bool gemini, string separator, string tail)
    {
        var response = $"data: {Text(gemini)}{separator}{tail}";

        var error = await Assert.ThrowsAsync<InvalidDataException>(
            () => TranslateAsync(gemini, response, new StringBuilder()));

        Assert.Contains("事件尚未完整接收", error.Message);
    }

    [Theory]
    [InlineData(true, """{"candidates":[{"finishReason":"MAX_TOKENS"}]}""", "MAX_TOKENS")]
    [InlineData(false, """{"choices":[{"finish_reason":"length"}]}""", "輸出長度上限")]
    [InlineData(false, "{bad}", "無法解析")]
    public async Task RejectsInvalidOrAbnormalCompletion(bool gemini, string tail, string expected)
    {
        var response = $"data: {Text(gemini)}\n\ndata: {tail}\n\n";

        var error = await Assert.ThrowsAsync<InvalidDataException>(
            () => TranslateAsync(gemini, response, new StringBuilder()));

        Assert.Contains(expected, error.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportsProviderErrors(bool gemini)
    {
        const string response = "data: {\"error\":{\"message\":\"test quota error\"}}\n\n";

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => TranslateAsync(gemini, response, new StringBuilder()));

        Assert.Contains("test quota error", error.Message);
    }

    private static string Text(bool gemini) => gemini ? GeminiText : OpenAIText;

    private static string Completion(bool gemini) => gemini ? GeminiStop : "[DONE]";

    private static async Task TranslateAsync(bool gemini, string body, StringBuilder output)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var config = new ProviderConfig { BaseUrl = $"http://127.0.0.1:{port}", Model = "test", ApiKey = "test" };
        IEngine engine = gemini ? new GeminiEngine() : new OpenAICompatibleEngine();
        await Task.WhenAll(
            RespondAsync(listener, body, timeout.Token),
            engine.TranslateAsync("Translate", "Hello", config, delta => output.Append(delta), timeout.Token));
    }

    private static async Task RespondAsync(TcpListener listener, string body, CancellationToken ct)
    {
        using var client = await listener.AcceptTcpClientAsync(ct);
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        int requestLength = 0;
        while (await reader.ReadLineAsync(ct) is { Length: > 0 } line)
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                requestLength = int.Parse(line["Content-Length:".Length..]);
        }
        // The engines send UTF-8 JSON with non-ASCII characters escaped.
        await reader.ReadBlockAsync(new char[requestLength], ct);

        byte[] payload = Encoding.UTF8.GetBytes(body);
        string headers = $"HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\n"
            + $"Content-Length: {payload.Length}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(headers), ct);
        await stream.WriteAsync(payload, ct);
    }
}

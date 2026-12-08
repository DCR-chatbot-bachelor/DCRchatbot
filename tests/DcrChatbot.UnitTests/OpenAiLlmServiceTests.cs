using System.Net;
using System.Text;
using System.Text.Json;
using DcrChatbot.Core.Domain.Entities;
using DcrChatbot.Core.Options;
using DcrChatbot.Infrastructure.LlmProviders;

namespace DcrChatbot.UnitTests;

public sealed class OpenAiLlmServiceTests
{
    [Fact]
    public async Task ExtractValueAsync_SendsChatCompletionRequest_AndMapsStructuredJson()
    {
        var handler = new RecordingHandler(_ => OpenAiResponse(
            "{\"ExtractedValue\":\"ja\",\"Explanation\":\"\",\"InferredReplies\":{}}"));
        var service = CreateService(handler);

        var (result, usage) = await service.ExtractValueAsync(
            "Ja, jeg skal bruge minSU",
            new DcrEvent { Id = "minSU", Label = "minSU?", Description = "Intern note", DataType = "choice", ChoiceValues = "ja (ja), nej (nej)" },
            [],
            CreateOptions("gpt-4.1-mini"));

        Assert.Equal("ja", result.ExtractedValue);
        Assert.Equal(12, usage.PromptTokens);
        Assert.Equal(7, usage.CompletionTokens);

        Assert.Equal("/v1/chat/completions", handler.LastRequestUri!.AbsolutePath);
        Assert.Equal("Bearer openai-test-key", handler.LastAuthorization);
        using var body = JsonDocument.Parse(handler.LastBody!);
        var root = body.RootElement;
        Assert.Equal("gpt-4.1-mini", root.GetProperty("model").GetString());
        Assert.Equal("json_object", root.GetProperty("response_format").GetProperty("type").GetString());
        Assert.Equal(200, root.GetProperty("max_completion_tokens").GetInt32());
        Assert.Equal(0.0, root.GetProperty("temperature").GetDouble());
        var userPrompt = root.GetProperty("messages")[1].GetProperty("content").GetString();
        Assert.Contains("\"allowedValues\":[\"ja\",\"nej\"]", userPrompt);
        Assert.DoesNotContain("Intern note", handler.LastBody);
    }

    [Theory]
    [InlineData("gpt-5-mini")]
    [InlineData("o4-mini")]
    public async Task ExtractValueAsync_OmitsTemperature_ForReasoningModels(string modelId)
    {
        var handler = new RecordingHandler(_ => OpenAiResponse(
            "{\"ExtractedValue\":null,\"Explanation\":\"\",\"InferredReplies\":{}}"));
        var service = CreateService(handler);

        await service.ExtractValueAsync("hej", new DcrEvent { Id = "q", Label = "Spørgsmål?", DataType = "text" }, [], CreateOptions(modelId));

        using var body = JsonDocument.Parse(handler.LastBody!);
        Assert.False(body.RootElement.TryGetProperty("temperature", out _));
    }

    [Fact]
    public async Task ExtractValueAsync_SendsOtherOpenEvents_AndParsesInferredReplies()
    {
        var handler = new RecordingHandler(_ => OpenAiResponse(
            "{\"ExtractedValue\":18,\"Explanation\":\"Alder\",\"InferredReplies\":{\"Country\":\"Denmark\"}}"));
        var service = CreateService(handler);

        var (result, _) = await service.ExtractValueAsync(
            "Jeg er 18 og bor i Danmark",
            new DcrEvent { Id = "Age", Label = "Hvor gammel er du?", DataType = "int" },
            [new DcrEvent { Id = "Country", Label = "Hvilket land?", DataType = "choice", ChoiceValues = "Denmark (Denmark), Sweden (Sweden)" }],
            CreateOptions("gpt-4.1-mini"));

        Assert.Equal("18", result.ExtractedValue);
        Assert.Equal("Denmark", result.InferredReplies["Country"]);
        using var body = JsonDocument.Parse(handler.LastBody!);
        var userPrompt = body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString();
        Assert.Contains("Other events", userPrompt);
        Assert.Contains("\"id\":\"Country\"", userPrompt);
        // Teksten til hvert valg sendes med, så "danmark" kan kobles til "Denmark".
        Assert.Contains("\"choices\":[{\"label\":\"Denmark\",\"value\":\"Denmark\"}", userPrompt);
    }

    [Fact]
    public async Task ExtractValueAsync_ThrowsForInvalidJson()
    {
        var service = CreateService(new RecordingHandler(_ => OpenAiResponse("not-json")));

        var exception = await Assert.ThrowsAsync<LlmProviderException>(() =>
            service.ExtractValueAsync("hej", new DcrEvent { Id = "q", Label = "Spørgsmål?", DataType = "text" }, [], CreateOptions("gpt-4.1-mini")));

        Assert.Contains("OpenAI returned invalid structured JSON", exception.Message);
    }

    [Fact]
    public async Task ExtractValueAsync_ThrowsForProviderError()
    {
        var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("invalid key", Encoding.UTF8, "application/json")
        });
        var service = CreateService(handler);

        var exception = await Assert.ThrowsAsync<LlmProviderException>(() =>
            service.ExtractValueAsync("hej", new DcrEvent { Id = "q", Label = "Spørgsmål?", DataType = "text" }, [], CreateOptions("gpt-4.1-mini")));

        Assert.Contains("401", exception.Message);
    }

    [Fact]
    public async Task ExtractValueAsync_RequiresOpenAiApiKey()
    {
        var service = CreateService(new RecordingHandler(_ => OpenAiResponse("{}")));
        var options = CreateOptions("gpt-4.1-mini");
        options.OpenAi.ApiKey = "";

        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            service.ExtractValueAsync("hej", new DcrEvent { Id = "q", Label = "Spørgsmål?", DataType = "text" }, [], options));
    }

    private static OpenAiLlmService CreateService(RecordingHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://api.openai.com/") });

    private static LlmOptions CreateOptions(string modelId) => new()
    {
        Provider = LlmProvider.OpenAi,
        PromptVersion = "v1",
        Temperature = 0.0,
        MaxOutputTokens = 200,
        OpenAi = new OpenAiOptions { ApiKey = "openai-test-key", ModelId = modelId }
    };

    private static HttpResponseMessage OpenAiResponse(string content)
    {
        var response = new
        {
            choices = new[] { new { message = new { role = "assistant", content } } },
            usage = new { prompt_tokens = 12, completion_tokens = 7 }
        };

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(response), Encoding.UTF8, "application/json")
        };
    }

    private sealed class RecordingHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public string? LastBody { get; private set; }
        public Uri? LastRequestUri { get; private set; }
        public string? LastAuthorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri;
            LastAuthorization = request.Headers.Authorization?.ToString();
            LastBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return responder(request);
        }
    }
}

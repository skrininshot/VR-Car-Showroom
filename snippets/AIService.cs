// AIService.cs — Context-Aware AI with Client-Side History
//
// The backend server is intentionally stateless. The client owns the full
// conversation history, rebuilds the context payload on every request, and
// trims the rolling window to control token cost.
//
// Car switching automatically clears history — the assistant never confuses
// specs from a previously viewed vehicle.

public class AIService : IAIService
{
    private readonly AIServiceConfig    _aiConfig;
    private readonly string             _sessionId;      // device unique ID

    private readonly List<ChatMessage>  _chatHistory = new();
    private const int                   MaxHistoryLength = 10;

    private string _currentPartnerContext;   // dealership info (set once)
    private string _currentCarContext;       // active vehicle specs

    // ── Context management ────────────────────────────────────────────────────

    public void SetPartnerContext(string context) =>
        _currentPartnerContext = context;

    /// <summary>
    /// Called by CarController whenever the user switches vehicles.
    /// Clearing history prevents the AI from mixing up car specs mid-conversation.
    /// </summary>
    public void SetCarContext(string context, bool clearHistory = true)
    {
        _currentCarContext = context;
        if (clearHistory) _chatHistory.Clear();
    }

    // ── Message flow ──────────────────────────────────────────────────────────

    public async Task<string> SendMessageAsync(string userMessage)
    {
        _chatHistory.Add(new ChatMessage("user", userMessage));

        // Every request ships the full context: prompt + history + both contexts.
        // The server needs no session state; everything arrives in one payload.
        var payload = new AIRequest(
            systemPrompt:   _aiConfig.systemPrompt.text,
            messages:       _chatHistory.ToArray(),
            partnerContext: _currentPartnerContext,
            carContext:     _currentCarContext,
            sessionId:      _sessionId
        );

        string json   = await SendHttpPostAsync(_aiConfig.serverUrl, payload);
        string reply  = JsonUtility.FromJson<AIResponse>(json).message;

        _chatHistory.Add(new ChatMessage("assistant", reply));

        // Trim oldest messages to stay within the token budget.
        while (_chatHistory.Count > MaxHistoryLength)
            _chatHistory.RemoveAt(0);

        return reply;
    }

    // ── HTTP transport ────────────────────────────────────────────────────────

    private async Task<string> SendHttpPostAsync(string url, AIRequest payload)
    {
        using var request = new UnityWebRequest(url, "POST");
        byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));

        request.uploadHandler   = new UploadHandlerRaw(body);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.timeout = (int)_aiConfig.timeoutSeconds;

        var tcs = new TaskCompletionSource<string>();
        request.SendWebRequest().completed += _ =>
        {
            if (request.result == UnityWebRequest.Result.Success)
                tcs.SetResult(request.downloadHandler.text);
            else
                tcs.SetException(new Exception($"HTTP {request.responseCode}: {request.error}"));
        };

        return await tcs.Task;
    }
}

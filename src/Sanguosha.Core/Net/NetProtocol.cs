using System.Text.Json;

namespace Sanguosha.Core.Net;

/// <summary>One line of JSON on the wire: a type tag plus a JSON-encoded payload.</summary>
public sealed class NetEnvelope
{
    public string Type { get; set; } = string.Empty;
    public string Data { get; set; } = string.Empty;
}

public static class MessageTypes
{
    public const string Hello = "hello";
    public const string Welcome = "welcome";
    public const string StateView = "state_view";
    public const string DecisionRequest = "decision_request";
    public const string DecisionResponse = "decision_response";
    public const string Error = "error";
    public const string GameOver = "game_over";
    public const string Reconnect = "reconnect";
}

public static class NetProtocol
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static NetEnvelope Create<T>(string type, T payload) => new()
    {
        Type = type,
        Data = JsonSerializer.Serialize(payload, JsonOptions),
    };

    public static T? Read<T>(this NetEnvelope envelope) =>
        string.IsNullOrEmpty(envelope.Data)
            ? default
            : JsonSerializer.Deserialize<T>(envelope.Data, JsonOptions);

    public static string ToJson(this NetEnvelope envelope) =>
        JsonSerializer.Serialize(envelope, JsonOptions);

    public static NetEnvelope FromJson(string json) =>
        JsonSerializer.Deserialize<NetEnvelope>(json, JsonOptions)
        ?? throw new InvalidOperationException("Envelope JSON was null.");
}

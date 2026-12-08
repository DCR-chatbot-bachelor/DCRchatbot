using DcrChatbot.Core.Domain.Entities;
using DcrChatbot.Core.Domain.Enums;

namespace DcrChatbot.Core.Application.Dtos;

public class ChatResponse
{
    public string SessionId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public ExecutionMode Mode { get; set; }

    /// <summary>
    /// Aktuelt udkast i Draft-tilstand, der kræver borgerens bekræftelse jf. FR-HITL-1.
    /// </summary>
    public PendingAnswer? PendingDraft { get; set; }

    public bool RequiresConfirmation => PendingDraft != null;

    /// <summary>
    /// Svaret, der blev udført i denne forespørgsel, så det kan rettes senere (FR-HITL-2).
    /// </summary>
    public AnsweredQuestion? ConfirmedAnswer { get; set; }

    /// <summary>
    /// Emner fra grafen, som borgeren kan vælge imellem, når beskeden ikke
    /// matchede et event (FR-LLM-3). Tom i alle andre svar.
    /// </summary>
    public List<Suggestion> Suggestions { get; set; } = new();

    /// <summary>
    /// De gyldige svar på det choice-spørgsmål, botten venter på svar på
    /// (fx ja/nej). Tom, når der ikke er et åbent choice-spørgsmål.
    /// </summary>
    public List<AnswerOption> AnswerOptions { get; set; } = new();
    public List<DcrEvent> AvailableEvents { get; set; } = new();
    public List<DcrEvent> ExecutedEvents { get; set; } = new();
    public bool IsEnded { get; set; }
}

/// <summary>
/// Et svar, der netop er udført i DCR. Frontenden viser det som et svar-kort
/// med en Ret-knap (FR-HITL-2).
/// </summary>
public class AnsweredQuestion
{
    public string EventId { get; set; } = string.Empty;
    public string Question { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public bool IsAutoInferred { get; set; }
    public string? SourceMessageId { get; set; }
}

/// <summary>
/// Et emne, borgeren kan spørge om, taget direkte fra grafens events.
/// Vises som en knap, når botten ikke kan matche en besked (FR-LLM-3).
/// </summary>
public class Suggestion
{
    public string EventId { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}

/// <summary>
/// Et gyldigt svar på det choice-spørgsmål, botten lige har stillet, taget
/// fra grafens choiceValues. Vises som en knap, borgeren kan trykke på.
/// </summary>
public class AnswerOption
{
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

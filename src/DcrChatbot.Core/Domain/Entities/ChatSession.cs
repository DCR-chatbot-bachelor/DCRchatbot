using DcrChatbot.Core.Domain.Enums;

namespace DcrChatbot.Core.Domain.Entities;

public class ChatSession
{
    public string SessionId { get; set; } = Guid.NewGuid().ToString();
    public string GraphId { get; set; } = string.Empty;
    public ExecutionMode Mode { get; set; } = ExecutionMode.DcrStrict;
    public string? SimulationId { get; set; }
    public GraphState? CurrentGraphState { get; set; }
    public List<PendingAnswer> PendingAnswersQueue { get; set; } = new();

    /// <summary>
    /// Grafens FAQ og formularer som tekst, bygget ved samtalens start. Bruges
    /// kun af LlmOnly, så LLM'en har samme viden som grafen (FR-TEST-1).
    /// </summary>
    public string? GraphKnowledge { get; set; }

    /// <summary>
    /// Borgerens spørgsmål, mens samtalen endnu ikke har en graf, fordi det
    /// kunne handle om flere grafer. Når borgeren har valgt emne, besvares
    /// spørgsmålet, så det ikke skal gentages. Null ellers.
    /// </summary>
    public string? UnroutedQuestion { get; set; }

    /// <summary>
    /// Grafer, samtalen har talt om før det aktuelle emne. Vender borgeren
    /// tilbage til et af dem, genoptages grafens simulation og tilstand.
    /// </summary>
    public List<SuspendedGraph> SuspendedGraphs { get; set; } = new();

    /// <summary>
    /// Sat, når samtalen blev startet med et bestemt GraphId (fx af
    /// testbatteriet). Så bliver samtalen i den graf og skifter aldrig emne.
    /// </summary>
    public bool IsGraphFixed { get; set; }

    /// <summary>
    /// Sat, mens botten venter på svar på, om borgeren vil stoppe den
    /// formular, de er i gang med, for at tale om en anden graf. Null ellers.
    /// </summary>
    public PendingGraphSwitch? PendingGraphSwitch { get; set; }

    /// <summary>
    /// Afledte svar til felter, der endnu ikke kan udfyldes, fordi de venter
    /// på et tidligere felt (FR-DCR-2). De flyttes til køen, når feltet bliver
    /// enabled, så borgeren ikke skal gentage dem.
    /// </summary>
    public List<PendingAnswer> ParkedAnswers { get; set; } = new();

    /// <summary>
    /// Emner, grafen har anbefalet ved at gøre dem pending (fx "hjælp til at
    /// søge SU" efter svaret om første gang). De vises som forslag og stilles
    /// aldrig som spørgsmål, selvom de forbliver pending i DCR.
    /// </summary>
    public List<string> RecommendedTopicIds { get; set; } = new();

    /// <summary>
    /// Svar-labels der er vist for borgeren, men endnu ikke udført i DCR.
    /// Prøves igen ved næste bekræftelse, hvis udførslen fejlede.
    /// </summary>
    public List<string> AnswerLabelsToExecute { get; set; } = new();

    /// <summary>
    /// Sat når et event er udført i DCR, men grafens nye tilstand endnu ikke
    /// er hentet. Næste handling skal hente frisk tilstand, før den fortsætter.
    /// </summary>
    public bool IsGraphStateStale { get; set; }

    /// <summary>
    /// De labels der var pending, før det seneste choice-event blev udført.
    /// Gemmes, så svar-labels kan findes igen, hvis den nye tilstand ikke
    /// kunne hentes lige efter udførslen. Null når intet er i gang.
    /// </summary>
    public List<string>? PendingLabelsBeforeExecution { get; set; }

    /// <summary>
    /// De emner, borgeren kunne vælge, før det seneste event blev udført.
    /// Gemmes, så anbefalede emner kan findes, også hvis grafens nye
    /// tilstand først kan hentes ved næste handling. Null når intet er i gang.
    /// </summary>
    public List<string>? AvailableTopicsBeforeExecution { get; set; }
    public List<ChatMessage> History { get; set; } = new();
    public List<ExecutedEvent> ExecutedEvents { get; set; } = new();
    public List<ConversationCheckpoint> Checkpoints { get; set; } = new();
    public DateTime LastUpdatedAt { get; set; } = DateTime.UtcNow;
}

public class ChatMessage
{
    public const string User = "User";
    public const string Bot = "Bot";

    public string? MessageId { get; set; }

    /// <summary>ChatMessage.User eller ChatMessage.Bot.</summary>
    public string Sender { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
using System.Text.Json.Serialization;

namespace DcrChatbot.Core.Domain.Enums;

/// <summary>
/// Hvor langt en kladde er nået mod DCR (FR-HITL-1). Gemmes som tekst, så
/// sessioner gemt før enum'en fandtes, stadig kan læses.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ExecutionStatus
{
    /// <summary>Venter på borgerens bekræftelse.</summary>
    Pending,

    /// <summary>Sendt til DCR; svaret er endnu ikke kommet.</summary>
    Executing,

    /// <summary>Udført i DCR; kan hverken rettes eller udføres igen.</summary>
    Executed
}

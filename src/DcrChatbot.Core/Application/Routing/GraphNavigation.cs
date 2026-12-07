using DcrChatbot.Core.Application.DcrEngine;
using DcrChatbot.Core.Application.Dtos;
using DcrChatbot.Core.Application.Tracing;
using DcrChatbot.Core.Domain.Entities;
using DcrChatbot.Core.Domain.ValueObjects;
using DcrChatbot.Core.Interfaces;
using DcrChatbot.Core.Options;
using Microsoft.Extensions.Logging;
using static DcrChatbot.Core.Application.ChatResponses;

namespace DcrChatbot.Core.Application.Routing;

// Udfaldet af et forsøg på at skifte graf midt i samtalen.
internal enum GraphSwitch
{
    Stayed,
    Switched,

    // Borgeren er midt i en formular og bliver spurgt, om de vil stoppe
    // den, før der skiftes (se PendingGraphSwitch).
    Proposed
}

/// <summary>
/// Hvilken graf samtalen foregår i: den første besked routes til en graf,
/// og passer en senere besked ikke til grafen, kan der skiftes til en anden.
/// Klassen afgør og skifter graf, men behandler ikke selve beskeden; det
/// gør ChatService bagefter i den graf, der nu er aktiv.
/// </summary>
internal sealed class GraphNavigation(
    IDcrRepository dcrRepository,
    ILlmService llmService,
    LlmOptions llmOptions,
    SimulationSync simulation,
    GraphActivation graphActivation,
    GraphCatalog graphCatalog,
    TurnTrace trace,
    ILogger logger)
{
    public const string StopFormQuestion = "Du er i gang med at udfylde en formular. Vil du stoppe med den?";

    private readonly GraphRouter graphRouter = new(llmService, llmOptions);

    // Response er sat, når beskeden ikke kunne routes til én graf; så er
    // svaret til borgeren en liste over emner. Ellers har sessionen nu sin
    // graf, og Message er den besked, der skal behandles videre.
    public sealed record RoutingResult(string Message, ChatResponse? Response);

    // Borgerens svar på StopFormQuestion. Response er sat, når borgeren vil
    // fortsætte formularen. StoppedFor er sat, når formularen er stoppet og
    // den nye graf aktiv; så skal forslagets besked behandles dér. Er begge
    // null, var svaret hverken ja eller nej.
    public sealed record StopFormResult(ChatResponse? Response, PendingGraphSwitch? StoppedFor);

    public static bool HasGraph(ChatSession session) => !string.IsNullOrWhiteSpace(session.GraphId);

    // Emnerne er kun en hjælp; kan kataloget ikke hentes nu, kan borgeren
    // stadig skrive sit spørgsmål.
    public async Task<List<Suggestion>> GetGraphSuggestionsAsync(ChatSession session, CancellationToken cancellationToken)
    {
        try
        {
            return ToGraphSuggestions(await graphCatalog.GetEntriesAsync(dcrRepository, cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Kunne ikke hente grafkataloget ved start af session {SessionId}.", session.SessionId);
            return [];
        }
    }

    public async Task<RoutingResult> RouteFirstMessageAsync(
        ChatSession session, string message, CancellationToken cancellationToken)
    {
        // Kan kataloget ikke hentes (fx DCR.Repo er nede), får borgeren et
        // høfligt svar i stedet for en fejl. Sessionen har stadig ingen graf,
        // så næste besked prøver igen.
        IReadOnlyList<GraphCatalogEntry> catalog;
        try
        {
            catalog = await graphCatalog.GetEntriesAsync(dcrRepository, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Kunne ikke hente grafkataloget til routing i session {SessionId}.", session.SessionId);
            const string unavailable = "Jeg kan desværre ikke finde mine emner lige nu. Prøv igen om lidt.";
            trace.RecordRouting("catalog_unavailable", null, [], exception.GetType().Name);
            trace.RecordOutcome("catalog_unavailable");
            session.History.Add(new ChatMessage { Sender = ChatMessage.User, Content = message });
            session.History.Add(new ChatMessage { Sender = ChatMessage.Bot, Content = unavailable });
            return new RoutingResult(message, ToResponse(session, unavailable));
        }

        var decision = await graphRouter.RouteAsync(message, catalog, cancellationToken);
        var outcome = decision.Kind switch
        {
            GraphRoutingKind.Routed => "graph_routed",
            GraphRoutingKind.Ambiguous => "graph_ambiguous",
            _ => "graph_not_found"
        };
        trace.RecordRouting(
            outcome, decision.Graph?.GraphId, decision.Candidates.Select(g => g.GraphId), decision.Explanation);

        if (decision.Graph is null)
        {
            // Hellere en liste over, hvad chatbotten kan, end et gæt.
            // Ved flere mulige grafer huskes spørgsmålet, så borgeren ikke
            // skal gentage det efter at have valgt emne.
            var isAmbiguous = decision.Kind == GraphRoutingKind.Ambiguous;
            session.UnroutedQuestion = isAmbiguous ? message : null;
            var reply = isAmbiguous
                ? "Dit spørgsmål kan handle om flere emner. Hvilket af dem mener du?"
                : catalog.Count == 0
                    ? "Det kan jeg desværre ikke hjælpe med lige nu."
                    : "Det kan jeg desværre ikke hjælpe med. Jeg kan hjælpe dig med disse emner:";
            session.History.Add(new ChatMessage { Sender = ChatMessage.User, Content = message });
            session.History.Add(new ChatMessage { Sender = ChatMessage.Bot, Content = reply });
            trace.RecordOutcome(outcome);
            return new RoutingResult(
                message,
                ToResponse(session, reply, suggestions: ToGraphSuggestions(isAmbiguous ? decision.Candidates : catalog)));
        }

        // Har borgeren valgt emne efter et tvetydigt spørgsmål, er det
        // spørgsmålet, der skal besvares, ikke emnets titel.
        var question = session.UnroutedQuestion is not null && AnswerValues.IsSameText(decision.Graph.Title, message)
            ? session.UnroutedQuestion
            : message;
        session.UnroutedQuestion = null;

        // LlmOnly bruger samme routing og får kun den valgte grafs viden,
        // så den har præcis samme viden som DCR-tilstandene.
        await graphActivation.ActivateAsync(session, decision.Graph.GraphId, cancellationToken);
        trace.Attach(session);
        return new RoutingResult(question, null);
    }

    // Skift af emne midt i samtalen: beskeden passede ikke til den aktuelle
    // graf (ingen emne-match, intet svar på spørgsmålet, eller et LlmOnly-
    // afslag). Peger routing på en anden graf, skiftes der dertil, og
    // beskeden behandles der. Den gamle graf lægges til side, så borgeren
    // kan vende tilbage til den. Er en formular i gang (formIsOpen), skiftes
    // der ikke med det samme: borgeren spørges først, om formularen skal
    // stoppes, så et svar på formularen aldrig tages for et nyt emne.
    public async Task<GraphSwitch> TrySwitchAsync(
        ChatSession session, string message, string? messageId, bool formIsOpen, CancellationToken cancellationToken)
    {
        // Kladder i køen hører til den aktuelle graf og skal afgøres først.
        // En samtale startet på en bestemt graf (testbatteriet) bliver i den.
        if (session.IsGraphFixed || session.PendingAnswersQueue.Count > 0)
        {
            return GraphSwitch.Stayed;
        }

        IReadOnlyList<GraphCatalogEntry> catalog;
        try
        {
            catalog = await graphCatalog.GetEntriesAsync(dcrRepository, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Kunne ikke hente grafkataloget i session {SessionId}; bliver i grafen.", session.SessionId);
            return GraphSwitch.Stayed;
        }

        if (!catalog.Any(g => !string.Equals(g.GraphId, session.GraphId, StringComparison.OrdinalIgnoreCase)))
        {
            return GraphSwitch.Stayed;
        }

        var previousGraphId = session.GraphId;
        var decision = await graphRouter.RouteAsync(message, catalog, cancellationToken);
        var target = decision.Graph;
        var switches = target is not null &&
                       !string.Equals(target.GraphId, previousGraphId, StringComparison.OrdinalIgnoreCase);
        var outcome = switches
            ? formIsOpen ? "graph_switch_proposed" : "graph_switched"
            : decision.Kind switch
            {
                GraphRoutingKind.Routed => "graph_unchanged",
                GraphRoutingKind.Ambiguous => "graph_ambiguous",
                _ => "graph_not_found"
            };
        trace.RecordRouting(
            outcome, target?.GraphId, decision.Candidates.Select(g => g.GraphId), decision.Explanation, previousGraphId);
        if (!switches)
        {
            return GraphSwitch.Stayed;
        }

        // Tilbagegangspunktet for beskeden blev lavet i den gamle graf;
        // den nye graf laver sit eget, hvis beskeden bliver et svar der.
        if (!string.IsNullOrWhiteSpace(messageId))
        {
            session.Checkpoints.RemoveAll(c => c.MessageId == messageId);
        }

        if (formIsOpen)
        {
            session.PendingGraphSwitch = new PendingGraphSwitch
            {
                GraphId = target!.GraphId,
                Message = message,
                MessageId = messageId,
                Explanation = decision.Explanation
            };
            return GraphSwitch.Proposed;
        }

        await graphActivation.ActivateAsync(session, target!.GraphId, cancellationToken);
        trace.Attach(session);
        return GraphSwitch.Switched;
    }

    public ChatResponse ProposeStoppingForm(ChatSession session)
    {
        trace.RecordOutcome("graph_switch_proposed");
        session.History.Add(new ChatMessage { Sender = ChatMessage.Bot, Content = StopFormQuestion });
        return ToResponse(session, StopFormQuestion);
    }

    // Ja: formularen stoppes, dens svar gemmes ikke, og den nye graf
    // aktiveres. Nej: formularen fortsætter med sit åbne spørgsmål.
    public async Task<StopFormResult> ResolveStopFormAsync(
        ChatSession session, string message, CancellationToken cancellationToken)
    {
        var proposal = session.PendingGraphSwitch!;
        session.PendingGraphSwitch = null;

        var stop = AnswerValues.IsSameText("ja", message) ? true
            : AnswerValues.IsSameText("nej", message) ? false
            : (await llmService.ClassifyConfirmationAsync(
                message,
                new PendingAnswer { Question = StopFormQuestion, ProposedValue = "ja" },
                llmOptions,
                cancellationToken)).IsConfirmed;
        if (stop is null)
        {
            return new StopFormResult(null, null);
        }

        trace.RecordRouting(
            stop.Value ? "graph_switch_confirmed" : "graph_switch_declined",
            proposal.GraphId,
            [proposal.GraphId],
            proposal.Explanation,
            session.GraphId);

        if (!stop.Value)
        {
            await simulation.EnsureFreshStateAsync(session, cancellationToken);
            var openQuestion = FaqGraph.GetNextAnswerablePendingEvent(session.CurrentGraphState, session.RecommendedTopicIds);
            var reply = openQuestion is null
                ? "Okay, så fortsætter vi."
                : $"Okay, så fortsætter vi: {openQuestion.Label}";
            trace.RecordOutcome("graph_switch_declined");
            session.History.Add(new ChatMessage { Sender = ChatMessage.Bot, Content = reply });
            return new StopFormResult(ToResponse(session, reply), null);
        }

        // "Stoppe" betyder stoppe: formularens svar gemmes ikke, og vender
        // borgeren tilbage til emnet, starter grafen forfra.
        await graphActivation.ActivateAsync(session, proposal.GraphId, cancellationToken, keepCurrent: false);
        trace.Attach(session);
        return new StopFormResult(null, proposal);
    }

    private static List<Suggestion> ToGraphSuggestions(IEnumerable<GraphCatalogEntry> graphs) =>
        graphs.Select(g => new Suggestion { EventId = g.GraphId, Label = g.Title }).ToList();
}

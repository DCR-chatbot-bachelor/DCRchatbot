using DcrChatbot.Core.Application.DcrEngine;
using DcrChatbot.Core.Application.Drafts;
using DcrChatbot.Core.Application.Dtos;
using DcrChatbot.Core.Application.Modes;
using DcrChatbot.Core.Application.Routing;
using DcrChatbot.Core.Application.Tracing;
using DcrChatbot.Core.Domain.Entities;
using DcrChatbot.Core.Domain.Enums;
using DcrChatbot.Core.Domain.ValueObjects;
using DcrChatbot.Core.Interfaces;
using DcrChatbot.Core.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using static DcrChatbot.Core.Application.ChatResponses;

namespace DcrChatbot.Core.Application;

/// <summary>
/// Styrer samtalen: borgerens besked tolkes, bliver til en kladde, som
/// borgeren bekræfter (FR-HITL-1), og først derefter udføres den i DCR.
/// Opslag i grafen, kladdekøen og de tre tilstande ligger i egne klasser.
/// </summary>
public sealed class ChatService(
    IDcrRepository dcrRepository,
    ILlmService llmService,
    ISessionStore sessionStore,
    IOptions<LlmOptions> llmOptions,
    TurnTrace trace,
    GraphCatalog graphCatalog,
    ILogger<ChatService> logger) : IChatService
{
    private readonly LlmOptions llmOptions = llmOptions.Value;
    private readonly SimulationSync simulation = new(dcrRepository, sessionStore);
    private readonly LlmOnlyConversation llmOnly = new(llmService, llmOptions.Value, trace);
    private readonly GraphRouter graphRouter = new(llmService, llmOptions.Value);
    private readonly GraphActivation graphActivation = new(dcrRepository, sessionStore);
    private readonly IDcrReplyStrategy strictReplies = new StrictReplies();
    private readonly IDcrReplyStrategy guidedReplies = new GuidedReplies(llmService, llmOptions.Value, logger);

    public async Task<ChatResponse> StartAsync(
        ChatRequest request,
        CancellationToken cancellationToken = default)
    {
        // Uden GraphId er det den generelle chatbot: grafen findes ud fra
        // borgerens første besked. Med GraphId køres samtalen på én fast
        // graf, som testbatteriet gør.
        if (string.IsNullOrWhiteSpace(request.GraphId))
        {
            return await StartWithoutGraphAsync(request.Mode, cancellationToken);
        }

        var graphId = request.GraphId.Trim();

        // FR-TEST-1: LlmOnly har ingen DCR-kobling, kun grafens viden som
        // tekst. Den læses fra grafens definition, så intet udføres for at
        // bygge den, og der oprettes ingen simulation.
        if (request.Mode == ExecutionMode.LlmOnly)
        {
            var knowledge = GraphKnowledgeBuilder.Build(
                await dcrRepository.GetGraphDefinitionAsync(graphId, cancellationToken));
            var llmOnlySession = new ChatSession { GraphId = graphId, Mode = request.Mode, GraphKnowledge = knowledge, IsGraphFixed = true };
            await sessionStore.SaveSessionAsync(llmOnlySession, cancellationToken);
            return ToResponse(llmOnlySession, LlmOnlyConversation.Greeting);
        }

        var simulationId = await dcrRepository.CreateSimulationAsync(graphId, cancellationToken);
        var state = await dcrRepository.GetGraphStateAsync(graphId, simulationId, cancellationToken);
        var session = new ChatSession
        {
            GraphId = graphId,
            Mode = request.Mode,
            SimulationId = simulationId,
            CurrentGraphState = state,
            IsGraphFixed = true
        };

        await sessionStore.SaveSessionAsync(session, cancellationToken);
        trace.Attach(session);
        trace.RecordOutcome("started");

        // En formular starter med sit første spørgsmål; en FAQ-graf har intet
        // spørgsmål at stille, så den viser i stedet de emner, den dækker.
        var pendingEvent = FaqGraph.GetNextAnswerablePendingEvent(state, session.RecommendedTopicIds);
        if (pendingEvent is not null)
        {
            return ToResponse(session, pendingEvent.Label);
        }

        var suggestions = GetHelpSuggestions(state);
        return suggestions.Count == 0
            ? ToResponse(session, "Samtalen er startet.")
            : ToResponse(session, "Hej! Hvad vil du vide noget om?", suggestions: suggestions);
    }

    public async Task<ChatResponse> SendMessageAsync(
        string sessionId,
        ChatRequest request,
        CancellationToken cancellationToken = default)
    {
        var userMessage = RequireValue(request.Message, "Beskeden må ikke være tom.");
        return await sessionStore.ExecuteAsync(sessionId, async session =>
        {
            // NFR-4: alle LLM-kald herunder får SessionId og Mode på loglinjen.
            using var scope = BeginSessionScope(session);
            trace.Attach(session);

            var message = userMessage;

            // Er grafen netop valgt ud fra denne besked, routes der ikke
            // igen i samme tur.
            var mayRoute = HasGraph(session);
            if (!HasGraph(session))
            {
                var routing = await RouteToGraphAsync(session, message, cancellationToken);
                if (routing.Response is not null)
                {
                    return routing.Response;
                }

                message = routing.Message;
            }

            if (session.Mode == ExecutionMode.LlmOnly)
            {
                // LlmOnly har ingen emne-match; dens fast afslag svarer til
                // no_match og får derfor også lov at skifte graf.
                var reply = await llmOnly.GenerateReplyAsync(session, message, cancellationToken);
                if (mayRoute && LlmOnlyConversation.IsNoAnswer(reply) &&
                    await TrySwitchGraphAsync(session, message, null, formIsOpen: false, cancellationToken) == GraphSwitch.Switched)
                {
                    reply = await llmOnly.GenerateReplyAsync(session, message, cancellationToken);
                }

                return llmOnly.Complete(session, message, reply);
            }

            session.History.Add(new ChatMessage { MessageId = request.MessageId, Sender = "User", Content = message });
            if (session.PendingGraphSwitch is not null)
            {
                return await ResolveGraphSwitchAsync(session, message, request.MessageId, cancellationToken);
            }

            if (session.PendingAnswersQueue.Count > 0)
            {
                var answerResult = await llmService.ClassifyConfirmationAsync(
                    message,
                    session.PendingAnswersQueue[0],
                    llmOptions,
                    cancellationToken);
                var answer = answerResult.IsConfirmed;
                if (answer is null)
                {
                    throw new ChatConflictException(
                        "Kladde skal bekræftes, afvises eller rettes, før næste besked kan behandles.");
                }

                return await ResolveDraftCoreAsync(
                    session, session.PendingAnswersQueue[0], answer.Value, cancellationToken);
            }

            return await CreateDraftAsync(session, message, request.MessageId, cancellationToken, mayRoute);
        }, cancellationToken);
    }

    public Task<ChatResponse> ConfirmDraftAsync(
        string sessionId,
        string? pendingAnswerId,
        CancellationToken cancellationToken = default) =>
        ResolveDraftAsync(sessionId, pendingAnswerId, true, cancellationToken);

    public Task<ChatResponse> RejectDraftAsync(
        string sessionId,
        string? pendingAnswerId,
        CancellationToken cancellationToken = default) =>
        ResolveDraftAsync(sessionId, pendingAnswerId, false, cancellationToken);

    public async Task<ChatResponse> ReviseDraftAsync(
        string sessionId,
        ChatRequest request,
        CancellationToken cancellationToken = default)
    {
        var message = RequireValue(request.Message, "Den reviderede besked må ikke være tom.");
        return await sessionStore.ExecuteAsync(sessionId, async session =>
        {
            using var scope = BeginSessionScope(session);
            trace.Attach(session);

            var existingDraft = DraftQueue.FindDraft(session, request.TargetPendingAnswerId);
            if (existingDraft.ExecutionStatus is "Executing" or "Executed")
            {
                throw new ChatConflictException("Denne kladde er allerede sendt til DCR og kan ikke rettes.");
            }

            session.PendingAnswersQueue.Remove(existingDraft);
            session.History.Add(new ChatMessage { Sender = "User", Content = message });
            return await CreateDraftAsync(session, message, null, cancellationToken);
        }, cancellationToken);
    }

    public async Task<ChatResponse> EditAnswerAsync(
        string sessionId,
        ChatRequest request,
        CancellationToken cancellationToken = default)
    {
        var message = RequireValue(request.Message, "Det nye svar må ikke være tomt.");
        var eventId = RequireValue(request.EventId, "EventId er påkrævet for at rette et svar.");
        return await sessionStore.ExecuteAsync(sessionId, async session =>
        {
            using var scope = BeginSessionScope(session);
            trace.Attach(session);
            trace.RecordEvent(eventId, null);

            // Retter borgeren et svar, vil de blive i formularen.
            session.PendingGraphSwitch = null;
            session.History.Add(new ChatMessage { Sender = "User", Content = message });

            // FR-HITL-2: spørg DCR, ikke sessionens kopi, om svaret stadig kan rettes.
            session.IsGraphStateStale = true;
            await simulation.EnsureFreshStateAsync(session, cancellationToken);
            var dcrEvent = session.CurrentGraphState?.GetEvent(eventId);
            var refusal = AnswerRevision.GetEditRefusal(dcrEvent);
            if (refusal is not null)
            {
                trace.RecordOutcome("edit_refused");
                session.History.Add(new ChatMessage { Sender = "Bot", Content = refusal });
                return ToResponse(session, refusal);
            }

            var (extracted, _) = await llmService.ExtractValueAsync(
                message, dcrEvent!, [], llmOptions, cancellationToken);
            var value = string.IsNullOrWhiteSpace(extracted.ExtractedValue)
                ? null
                : AnswerValues.ToCanonicalValue(dcrEvent!, extracted.ExtractedValue);
            trace.RecordEvent(dcrEvent!.Id, value);
            var validation = value is null ? null : EventValidator.Validate(dcrEvent, value);
            if (validation is not null)
            {
                trace.RecordValidation(dcrEvent.Id, value!, validation, isInferred: false);
            }

            if (validation?.IsValid != true)
            {
                trace.RecordOutcome(value is null ? "no_value" : "validation_failed");
                return ToResponse(
                    session,
                    $"Jeg kunne ikke forstå det som et svar på '{dcrEvent.Label}'. Prøv at skrive det igen.");
            }

            var previousValue = AnswerValues.GetAnswerValue(dcrEvent);
            if (string.Equals(value, previousValue, StringComparison.OrdinalIgnoreCase))
            {
                trace.RecordOutcome("edit_unchanged");
                return ToResponse(session, $"Dit svar på '{dcrEvent.Label}' er allerede '{previousValue}'.");
            }

            AnswerRevision.QueueRevision(session, dcrEvent, value!, previousValue);
            trace.RecordOutcome("draft_created");
            return ToResponse(
                session,
                $"Vil du ændre dit svar på '{dcrEvent.Label}' fra '{previousValue}' til '{value}'?");
        }, cancellationToken);
    }

    public async Task<ChatResponse> ReturnToMessageAsync(
        string sessionId,
        ChatRequest request,
        CancellationToken cancellationToken = default)
    {
        var messageId = RequireValue(request.ReturnToMessageId, "MessageId er påkrævet for at gå tilbage.");
        return await sessionStore.ExecuteAsync(sessionId, async session =>
        {
            using var scope = BeginSessionScope(session);
            trace.Attach(session);
            var checkpoint = session.Checkpoints.FirstOrDefault(c => c.MessageId == messageId)
                ?? throw new ChatConflictException("Denne besked kan ikke længere bruges som tilbagegangspunkt.");

            session.PendingGraphSwitch = null;

            // Har samtalen skiftet emne siden, skiftes der tilbage til den
            // graf, svaret hørte til, før svarene udføres igen.
            if (!string.IsNullOrWhiteSpace(checkpoint.GraphId))
            {
                await graphActivation.ActivateAsync(session, checkpoint.GraphId, cancellationToken);
                trace.Attach(session);
            }

            await simulation.ReplayAsync(session, checkpoint.ExecutedEvents, cancellationToken);
            session.PendingAnswersQueue.Clear();
            session.ParkedAnswers.Clear();
            session.AnswerLabelsToExecute.Clear();
            session.PendingLabelsBeforeExecution = null;
            session.AvailableTopicsBeforeExecution = null;
            var checkpointIndex = session.Checkpoints.IndexOf(checkpoint);
            session.Checkpoints = session.Checkpoints.Take(checkpointIndex).ToList();
            session.History = session.History
                .TakeWhile(history => history.MessageId != messageId)
                .Concat(session.History.Where(history => history.MessageId == messageId).Take(1))
                .ToList();

            var nextQuestion = FaqGraph.GetNextAnswerablePendingEvent(session.CurrentGraphState, session.RecommendedTopicIds);
            var responseText = nextQuestion?.Label ?? "Okay, vi er gået tilbage hertil.";
            trace.RecordOutcome("returned_to_message");
            session.History.Add(new ChatMessage { Sender = "Bot", Content = responseText });
            return ToResponse(session, responseText);
        }, cancellationToken);
    }

    // ---- Generel chatbot: find grafen ud fra borgerens besked ----

    private const string GeneralGreeting = "Hej! Hvad kan jeg hjælpe dig med?";

    private static bool HasGraph(ChatSession session) => !string.IsNullOrWhiteSpace(session.GraphId);

    // Sessionen oprettes uden graf og simulation; de oprettes først, når
    // borgerens første besked er routet til en graf.
    private async Task<ChatResponse> StartWithoutGraphAsync(ExecutionMode mode, CancellationToken cancellationToken)
    {
        var session = new ChatSession { Mode = mode };
        await sessionStore.SaveSessionAsync(session, cancellationToken);
        trace.Attach(session);
        trace.RecordOutcome("started");

        // Emnerne er kun en hjælp; kan kataloget ikke hentes nu, kan
        // borgeren stadig skrive sit spørgsmål.
        List<Suggestion> suggestions;
        try
        {
            suggestions = ToGraphSuggestions(await graphCatalog.GetEntriesAsync(dcrRepository, cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Kunne ikke hente grafkataloget ved start af session {SessionId}.", session.SessionId);
            suggestions = [];
        }

        return ToResponse(session, GeneralGreeting, suggestions: suggestions);
    }

    // Response er sat, når beskeden ikke kunne routes til én graf; så er
    // svaret til borgeren en liste over emner. Ellers har sessionen nu sin
    // graf, og Message er den besked, der skal behandles videre.
    private sealed record RoutingResult(string Message, ChatResponse? Response);

    private async Task<RoutingResult> RouteToGraphAsync(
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
            session.History.Add(new ChatMessage { Sender = "User", Content = message });
            session.History.Add(new ChatMessage { Sender = "Bot", Content = unavailable });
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
            session.History.Add(new ChatMessage { Sender = "User", Content = message });
            session.History.Add(new ChatMessage { Sender = "Bot", Content = reply });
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

    // Udfaldet af et forsøg på at skifte graf midt i samtalen.
    private enum GraphSwitch
    {
        Stayed,
        Switched,

        // Borgeren er midt i en formular og bliver spurgt, om de vil stoppe
        // den, før der skiftes (se PendingGraphSwitch).
        Proposed
    }

    public const string StopFormQuestion = "Du er i gang med at udfylde en formular. Vil du stoppe med den?";

    // Skift af emne midt i samtalen: beskeden passede ikke til den aktuelle
    // graf (ingen emne-match, intet svar på spørgsmålet, eller et LlmOnly-
    // afslag). Peger routing på en anden graf, skiftes der dertil, og
    // beskeden behandles der. Den gamle graf lægges til side, så borgeren
    // kan vende tilbage til den. Er en formular i gang (formIsOpen), skiftes
    // der ikke med det samme: borgeren spørges først, om formularen skal
    // stoppes, så et svar på formularen aldrig tages for et nyt emne.
    private async Task<GraphSwitch> TrySwitchGraphAsync(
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

    private ChatResponse ProposeStoppingForm(ChatSession session)
    {
        trace.RecordOutcome("graph_switch_proposed");
        session.History.Add(new ChatMessage { Sender = "Bot", Content = StopFormQuestion });
        return ToResponse(session, StopFormQuestion);
    }

    // Borgerens svar på StopFormQuestion. Ja: formularen stoppes, dens svar
    // gemmes ikke, og spørgsmålet, der fik botten til at spørge, besvares i
    // den nye graf. Nej: formularen fortsætter med sit åbne spørgsmål. Et
    // svar, der hverken er ja eller nej, behandles som en almindelig besked.
    private async Task<ChatResponse> ResolveGraphSwitchAsync(
        ChatSession session, string message, string? messageId, CancellationToken cancellationToken)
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
            return await CreateDraftAsync(session, message, messageId, cancellationToken);
        }

        var previousGraphId = session.GraphId;
        trace.RecordRouting(
            stop.Value ? "graph_switch_confirmed" : "graph_switch_declined",
            proposal.GraphId,
            [proposal.GraphId],
            proposal.Explanation,
            previousGraphId);

        if (!stop.Value)
        {
            await simulation.EnsureFreshStateAsync(session, cancellationToken);
            var openQuestion = FaqGraph.GetNextAnswerablePendingEvent(session.CurrentGraphState, session.RecommendedTopicIds);
            var reply = openQuestion is null
                ? "Okay, så fortsætter vi."
                : $"Okay, så fortsætter vi: {openQuestion.Label}";
            trace.RecordOutcome("graph_switch_declined");
            session.History.Add(new ChatMessage { Sender = "Bot", Content = reply });
            return ToResponse(session, reply);
        }

        // "Stoppe" betyder stoppe: formularens svar gemmes ikke, og vender
        // borgeren tilbage til emnet, starter grafen forfra.
        await graphActivation.ActivateAsync(session, proposal.GraphId, cancellationToken, keepCurrent: false);
        trace.Attach(session);
        var response = await CreateDraftAsync(
            session, proposal.Message, proposal.MessageId, cancellationToken, mayRoute: false);
        response.Message = $"Okay, formularen er stoppet.\n\n{response.Message}";
        return response;
    }

    private static List<Suggestion> ToGraphSuggestions(IEnumerable<GraphCatalogEntry> graphs) =>
        graphs.Select(g => new Suggestion { EventId = g.GraphId, Label = g.Title }).ToList();

    // ---- Ny besked: tolk den og lav en kladde ----

    // Tolkningen af en besked: hvilket event den gælder, med hvilken værdi,
    // om den matchede et emne, og de afledte svar på andre åbne spørgsmål.
    private sealed record Interpretation(
        DcrEvent Event, string? Value, bool IsEventMatch, List<PendingAnswer> InferredDrafts);

    // mayRoute: passer beskeden ikke til den aktuelle graf, må der skiftes
    // til en anden (én gang pr. tur, så et skift ikke kan gentage sig selv).
    private async Task<ChatResponse> CreateDraftAsync(
        ChatSession session, string message, string? messageId, CancellationToken cancellationToken, bool mayRoute = true)
    {
        await simulation.EnsureFreshStateAsync(session, cancellationToken);

        // Har botten stillet et spørgsmål, er beskeden et svar på det; ellers
        // matches den til et af grafens emner.
        var pendingEvent = FaqGraph.GetNextAnswerablePendingEvent(session.CurrentGraphState, session.RecommendedTopicIds);
        var candidates = FaqGraph.GetTopicEvents(session.CurrentGraphState);
        if (pendingEvent is null && candidates.Count == 0)
        {
            if (mayRoute && await TrySwitchGraphAsync(session, message, messageId, formIsOpen: false, cancellationToken) == GraphSwitch.Switched)
            {
                return await CreateDraftAsync(session, message, messageId, cancellationToken, mayRoute: false);
            }

            trace.RecordOutcome("no_candidates");
            return ToResponse(session, "Der er ingen tilgængelige spørgsmål lige nu.");
        }

        Interpretation interpretation;
        if (pendingEvent is not null)
        {
            AddCheckpoint(session, messageId);
            interpretation = await InterpretAnswerAsync(session, pendingEvent, candidates, message, messageId, cancellationToken);
        }
        else
        {
            var topic = await MatchTopicAsync(message, candidates, cancellationToken);
            if (topic is null)
            {
                // Handler beskeden om en anden graf (fx alkohol midt i SU),
                // fortsætter samtalen dér med det samme.
                if (mayRoute && await TrySwitchGraphAsync(session, message, messageId, formIsOpen: false, cancellationToken) == GraphSwitch.Switched)
                {
                    return await CreateDraftAsync(session, message, messageId, cancellationToken, mayRoute: false);
                }

                // En rettelse efter at formularen er udfyldt ("nej vent, min
                // adresse er …") bliver en rettelses-kladde (FR-HITL-2).
                var revisions = await FindRevisionsAsync(session, message, messageId, cancellationToken);
                if (revisions.Count > 0)
                {
                    DraftQueue.QueueInferredDrafts(session, revisions);
                    trace.RecordOutcome("draft_created");
                    return ToResponse(session, DescribeDraft(session.PendingAnswersQueue[0]));
                }

                // Fx "hvad kan jeg få hjælp til?" eller noget, grafen ikke
                // dækker: vis grafens emner i stedet for blot at afvise. Også
                // i DcrGuided: et svar, DCR ikke har valgt, kunne føre
                // samtalen ud på et sidespor, som grafen ikke kender.
                trace.RecordOutcome("no_match");
                return HelpResponse(session);
            }

            // En event-match beskæftiger sig kun med spørgsmålet. For choice-
            // events bruges grafens svarværdi; der kaldes ingen value extractor.
            interpretation = new Interpretation(topic, FaqGraph.GetYesValue(topic), IsEventMatch: true, []);
        }

        var (matchedEvent, value, isEventMatch, inferredDrafts) = interpretation;
        trace.RecordEvent(matchedEvent.Id, value);

        // Svaret på det stillede spørgsmål kommer først i køen. Kan det ikke
        // bruges, men har borgeren svaret på andre åbne spørgsmål, bekræftes
        // de i stedet, og spørgsmålet stilles igen bagefter.
        if (string.IsNullOrWhiteSpace(value))
        {
            if (inferredDrafts.Count == 0)
            {
                // Midt i en formular kan borgeren spørge om noget helt
                // andet. Så spørges de først, om formularen skal stoppes.
                if (mayRoute && !isEventMatch &&
                    await TrySwitchGraphAsync(session, message, messageId, formIsOpen: true, cancellationToken) == GraphSwitch.Proposed)
                {
                    return ProposeStoppingForm(session);
                }

                // Botten har stillet et spørgsmål; den bedste hjælp er at
                // minde om det i stedet for blot at bede om en omformulering.
                trace.RecordOutcome("no_value");
                return ToResponse(session, $"Jeg mangler stadig et svar på: {matchedEvent.Label}");
            }
        }
        else
        {
            value = AnswerValues.ToCanonicalValue(matchedEvent, value);
            var validation = EventValidator.Validate(matchedEvent, value);
            trace.RecordEvent(matchedEvent.Id, value);
            trace.RecordValidation(matchedEvent.Id, value, validation, isInferred: false);
            if (validation.IsValid)
            {
                session.PendingAnswersQueue.Add(new PendingAnswer
                {
                    EventId = matchedEvent.Id,
                    Question = matchedEvent.Label,
                    ProposedValue = value,
                    SourceMessageId = messageId,
                    IsAutoInferred = false,
                    IsEventMatch = isEventMatch,
                    UserMessage = message
                });
            }
            else if (inferredDrafts.Count == 0)
            {
                trace.RecordOutcome("validation_failed");
                return ToResponse(
                    session,
                    isEventMatch
                        ? ToCitizenMessage(validation.Error)
                        : $"Det svar passer ikke til spørgsmålet: {matchedEvent.Label}");
            }
        }

        DraftQueue.QueueInferredDrafts(session, inferredDrafts);
        if (session.PendingAnswersQueue.Count == 0)
        {
            trace.RecordOutcome("answers_parked");
            return ToResponse(session, $"Jeg mangler stadig et svar på: {pendingEvent?.Label ?? matchedEvent.Label}");
        }

        trace.RecordOutcome("draft_created");

        // Kladderne vises ét ad gangen; beskeden beskriver den første.
        return ToResponse(session, DescribeDraft(session.PendingAnswersQueue[0]));
    }

    private static string DescribeDraft(PendingAnswer draft) =>
        draft.PreviousValue is not null
            ? $"Vil du ændre dit svar på '{draft.Question}' fra '{draft.PreviousValue}' til '{draft.ProposedValue}'?"
            : $"Jeg har forstået '{draft.Question}' som '{draft.ProposedValue}'. Er det korrekt?";

    // Rettelser af udfyldte svar i en besked, der ikke besvarer et stillet
    // spørgsmål. Det første rettelige svar er hovedfeltet i udtrækningen;
    // en værdi til det tæller også som en rettelse. Kun ændrede, gyldige
    // værdier bliver til kladder (se AnswerRevision.BuildRevisionDrafts).
    private async Task<List<PendingAnswer>> FindRevisionsAsync(
        ChatSession session, string message, string? messageId, CancellationToken cancellationToken)
    {
        var correctableAnswers = FaqGraph.GetCorrectableAnswers(session.CurrentGraphState);
        if (correctableAnswers.Count == 0)
        {
            return [];
        }

        var main = correctableAnswers[0];
        var (extracted, _) = await llmService.ExtractValueAsync(
            message, main, correctableAnswers.Skip(1).ToList(), llmOptions, cancellationToken);
        var replies = new Dictionary<string, string>(extracted.InferredReplies, StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(extracted.ExtractedValue))
        {
            replies.TryAdd(main.Id, extracted.ExtractedValue);
        }

        return AnswerRevision.BuildRevisionDrafts(session, replies, correctableAnswers, messageId, trace);
    }

    // Beskeden er et svar på det spørgsmål, botten har stillet, og måske på
    // flere åbne spørgsmål på én gang (FR-DCR-2).
    private async Task<Interpretation> InterpretAnswerAsync(
        ChatSession session,
        DcrEvent pendingEvent,
        IReadOnlyList<DcrEvent> candidates,
        string message,
        string? messageId,
        CancellationToken cancellationToken)
    {
        // Et tryk på en svar-knap sender præcis et af grafens valg; det
        // kræver ingen tolkning, så LLM'en springes over.
        var chosenOption = AnswerValues.FindChoiceOptionByText(pendingEvent, message);
        if (chosenOption is not null)
        {
            return new Interpretation(pendingEvent, chosenOption, IsEventMatch: false, []);
        }

        // FR-DCR-2: de andre åbne spørgsmål sendes med, så borgeren kan
        // besvare flere af dem i samme besked; også dem, der kun venter
        // på et tidligere felt (fx adresse, mens navn spørges).
        var otherOpenEvents = FaqGraph.GetOpenQuestions(session.CurrentGraphState, session.RecommendedTopicIds)
            .Where(e => !string.Equals(e.Id, pendingEvent.Id, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // FR-HITL-2: tidligere svar sendes med (med det nuværende svar), så
        // en rettelse skrevet i beskeden ("nej vent, min adresse er …") kan
        // blive en rettelses-kladde i stedet for at blive overset.
        var correctableAnswers = FaqGraph.GetCorrectableAnswers(session.CurrentGraphState)
            .Where(e => !string.Equals(e.Id, pendingEvent.Id, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var (extracted, _) = await llmService.ExtractValueAsync(
            message,
            pendingEvent,
            otherOpenEvents.Concat(correctableAnswers).ToList(),
            llmOptions,
            cancellationToken);
        var value = extracted.ExtractedValue;

        // Med flere spørgsmål i prompten finder modellen af og til de
        // afledte svar, men ikke svaret på det stillede spørgsmål
        // ("jens, jeg bor lige her …"). Spurgt alene finder den det, så
        // i netop det tilfælde spørges der én gang til.
        // En ren rettelse af et tidligere svar er ikke et svar på det stillede
        // spørgsmål; spurgt igen uden rettelsen kunne den blive læst som ét.
        if (string.IsNullOrWhiteSpace(value) &&
            extracted.InferredReplies.Keys.Any(id => otherOpenEvents.Any(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase))))
        {
            var (alone, _) = await llmService.ExtractValueAsync(
                message, pendingEvent, [], llmOptions, cancellationToken);
            value = alone.ExtractedValue;
        }

        // Rettelser af tidligere svar; DraftQueue.QueueInferredDrafts sætter
        // dem forrest i køen.
        var inferredDrafts = AnswerRevision.BuildRevisionDrafts(
            session, extracted.InferredReplies, correctableAnswers, messageId, trace);
        inferredDrafts.AddRange(DraftQueue.BuildInferredDrafts(
            session, extracted.InferredReplies, otherOpenEvents, pendingEvent.Id, messageId, trace));

        // Er beskeden hverken et svar eller et afledt svar, kan den
        // handle om et af grafens emner, fx "jeg vil ikke ansøge
        // alligevel" midt i formularen.
        if (inferredDrafts.Count == 0 && !AnswerValues.IsUsableAnswer(pendingEvent, value))
        {
            var topic = await MatchTopicAsync(message, candidates, cancellationToken);
            if (topic is not null)
            {
                return new Interpretation(topic, FaqGraph.GetYesValue(topic), IsEventMatch: true, inferredDrafts);
            }
        }

        return new Interpretation(pendingEvent, value, IsEventMatch: false, inferredDrafts);
    }

    // Et tilbagegangspunkt før svaret på et formularspørgsmål, så borgeren
    // kan gå tilbage hertil og svare igen.
    private static void AddCheckpoint(ChatSession session, string? messageId)
    {
        if (string.IsNullOrWhiteSpace(messageId) || session.Checkpoints.Any(c => c.MessageId == messageId))
        {
            return;
        }

        session.Checkpoints.Add(new ConversationCheckpoint
        {
            MessageId = messageId,
            GraphId = session.GraphId,
            ExecutedEvents = session.ExecutedEvents
                .Select(e => new ExecutedEvent { EventId = e.EventId, Value = e.Value })
                .ToList()
        });
    }

    // Et emne matches på præcis tekst (fx fra en emne-knap) og ellers af
    // LLM'en; null, hvis beskeden ikke handler om et af grafens emner.
    private async Task<DcrEvent?> MatchTopicAsync(
        string message, IReadOnlyList<DcrEvent> topics, CancellationToken cancellationToken)
    {
        if (topics.Count == 0)
        {
            return null;
        }

        var matchedEventId = topics.FirstOrDefault(e => AnswerValues.IsSameText(e.Label, message))?.Id
            ?? (await llmService.MatchEventAsync(message, topics, llmOptions, cancellationToken)).MatchedEventId;
        return string.IsNullOrWhiteSpace(matchedEventId)
            ? null
            : topics.FirstOrDefault(e => string.Equals(e.Id, matchedEventId, StringComparison.OrdinalIgnoreCase));
    }

    // ---- Kladde bekræftet eller afvist ----

    // Grafens tilstand lige før kladden blev udført; svaret bagefter
    // beskrives ud fra, hvad udførslen ændrede.
    private sealed record StateBeforeExecution(
        List<string> PendingLabels,
        Dictionary<string, DcrEvent> AnswersInEffect,
        List<string> OpenQuestions,
        bool WasExecuted,
        List<string> AvailableTopics);

    private async Task<ChatResponse> ResolveDraftAsync(
        string sessionId,
        string? pendingAnswerId,
        bool confirm,
        CancellationToken cancellationToken)
    {
        return await sessionStore.ExecuteAsync(
            sessionId,
            session =>
            {
                trace.Attach(session);
                return ResolveDraftCoreAsync(
                    session, DraftQueue.FindDraft(session, pendingAnswerId), confirm, cancellationToken);
            },
            cancellationToken);
    }

    private async Task<ChatResponse> ResolveDraftCoreAsync(
        ChatSession session,
        PendingAnswer draft,
        bool confirm,
        CancellationToken cancellationToken)
    {
        trace.RecordEvent(draft.EventId, draft.ProposedValue);
        return confirm
            ? await HandleConfirmedDraftAsync(session, draft, cancellationToken)
            : await HandleRejectedDraftAsync(session, draft, cancellationToken);
    }

    private async Task<ChatResponse> HandleRejectedDraftAsync(
        ChatSession session, PendingAnswer draft, CancellationToken cancellationToken)
    {
        trace.RecordOutcome("draft_rejected");
        session.PendingAnswersQueue.Remove(draft);
        await simulation.RefreshStateAsync(session, cancellationToken);

        // Afledte svar til felter, der ventede på det afviste svar, kan
        // ikke udføres nu (fx adresse, når navnet blev afvist).
        DraftQueue.DropQueuedDraftsThatNoLongerApply(session);

        // Et afvist svar i et formularforløb: stil det spørgsmål igen,
        // botten stadig mangler svar på, frem for at bede om en ny formulering.
        // Det gælder også et emne, botten troede, borgeren skiftede til.
        var openQuestion = FaqGraph.GetNextAnswerablePendingEvent(session.CurrentGraphState, session.RecommendedTopicIds);
        List<Suggestion>? suggestions = null;
        string rejected;
        if (session.PendingAnswersQueue.Count > 0)
        {
            rejected = "Okay, det svar springer jeg over.";
        }
        else if (draft.PreviousValue is not null)
        {
            // Er formularen i gang, fortsætter den med sit spørgsmål.
            rejected = $"Okay, dit svar på '{draft.Question}' er stadig '{draft.PreviousValue}'." +
                       (openQuestion is null ? string.Empty : $"\n\n{openQuestion.Label}");
        }
        else if (openQuestion is not null)
        {
            rejected = $"Okay, så spørger jeg igen: {openQuestion.Label}";
        }
        else if (draft.IsEventMatch)
        {
            // Botten gættede forkert på emnet. Grafens øvrige emner hjælper
            // borgeren videre; en ny formulering ville måske give samme gæt.
            suggestions = GetHelpSuggestions(session.CurrentGraphState)
                .Where(s => !string.Equals(s.EventId, draft.EventId, StringComparison.OrdinalIgnoreCase))
                .ToList();
            rejected = suggestions.Count > 0
                ? "Okay, så har jeg misforstået dig. Jeg kan hjælpe dig med disse emner:"
                : "Okay. Prøv at omformulere dit spørgsmål.";
        }
        else
        {
            rejected = "Okay. Prøv at omformulere dit spørgsmål.";
        }

        session.History.Add(new ChatMessage { Sender = "Bot", Content = rejected });
        return ToResponse(session, rejected, suggestions: suggestions);
    }

    private async Task<ChatResponse> HandleConfirmedDraftAsync(
        ChatSession session, PendingAnswer draft, CancellationToken cancellationToken)
    {
        if (draft.ExecutionStatus is "Executing" or "Executed")
        {
            throw new ChatConflictException("Denne kladde er allerede sendt til DCR og kan ikke udføres igen.");
        }

        // FR-HITL-1: intet event når DCR uden at borgeren først har bekræftet.
        var simulationId = RequireValue(session.SimulationId, "Sessionen mangler en DCR-simulation.");
        var before = await ExecuteDraftAsync(session, draft, simulationId, cancellationToken);

        var answers = FaqGraph.FindNewAnswers(session.CurrentGraphState, before.PendingLabels);
        session.PendingLabelsBeforeExecution = null;

        // Et emne, som det bekræftede emne gør pending, er en anbefaling og
        // må ikke stilles som næste spørgsmål.
        SimulationSync.RecordRecommendations(session);
        var droppedDrafts = DraftQueue.DropQueuedDraftsThatNoLongerApply(session);

        // FR-HITL-2: en rettelse bekræftes med de konsekvenser, den fik.
        var revisionParts = draft.PreviousValue is null
            ? []
            : AnswerRevision.DescribeRevision(draft, droppedDrafts, before.AnswersInEffect, session.CurrentGraphState);

        // Er der flere kladder i køen (FR-DCR-2), vises den næste i stedet
        // for et nyt spørgsmål eller en konklusion.
        var hasQueuedDrafts = session.PendingAnswersQueue.Count > 0;
        var nextPendingEvent = hasQueuedDrafts ? null : FaqGraph.GetNextAnswerablePendingEvent(session.CurrentGraphState, session.RecommendedTopicIds);
        var replyParts = answers.Select(FaqGraph.GetAnswerText).ToList();

        // DCR har valgt svaret; tilstanden afgør, hvordan det formuleres.
        if (draft.IsEventMatch && replyParts.Count > 0)
        {
            replyParts = [await RepliesFor(session).FormulateAnswerAsync(
                draft, string.Join("\n\n", replyParts), cancellationToken)];
        }

        if (nextPendingEvent is not null)
        {
            // Beder grafen om et tidligere svar igen (fx adressen efter en
            // rettelse af navnet), foreslås det tidligere svar til bekræftelse.
            var reconfirmation = FaqGraph.IsAnsweredBefore(nextPendingEvent)
                ? AnswerRevision.QueueReconfirmation(session, nextPendingEvent)
                : null;
            replyParts.Add(reconfirmation is null
                ? nextPendingEvent.Label
                : AnswerRevision.DescribeReconfirmation(reconfirmation));
        }

        if (draft.IsEventMatch && !hasQueuedDrafts && replyParts.Count == 0)
        {
            replyParts.Add(DescribeTopicWithoutAnswer(session, before));
        }

        // En formular er slut, når der hverken er kladder, spørgsmål eller svar
        // tilbage. Grafens resultat-labels (fx et DMN-svar) udføres så først,
        // så konklusionen kun bygger på udførte events (FR-DCR-5).
        var isFinished = !draft.IsEventMatch && !hasQueuedDrafts && nextPendingEvent is null && replyParts.Count == 0;
        var resultLabels = isFinished ? FaqGraph.FindResultLabels(session.CurrentGraphState) : [];
        await ExecuteAnswerLabelsAsync(session, simulationId, answers.Concat(resultLabels), cancellationToken);

        // Et svar-label kan også anbefale et emne (fx svaret om "første gang"
        // → "hjælp til at søge SU"); det ses først, når svaret er udført.
        // Kunne grafens nye tilstand ikke hentes, huskes anbefalingen i
        // stedet, når den hentes ved næste handling (SimulationSync).
        if (!session.IsGraphStateStale)
        {
            SimulationSync.RecordRecommendations(session);
            session.AvailableTopicsBeforeExecution = null;
        }

        var recommendations = FaqGraph.FindRecommendedTopics(session.CurrentGraphState, before.AvailableTopics);

        if (isFinished)
        {
            var conclusionText = ConclusionBuilder.Build(session.CurrentGraphState).ToText();
            replyParts.Add(conclusionText.Length > 0
                ? conclusionText
                : "Tak for dine svar. Forløbet er nu afsluttet.");
        }

        // Anbefalingerne vises kun, når botten ikke venter på et svar; ellers
        // ville borgeren få både et spørgsmål og forslag til noget andet.
        var suggestions = hasQueuedDrafts || nextPendingEvent is not null
            ? []
            : recommendations.Select(ToSuggestion).ToList();
        if (suggestions.Count > 0)
        {
            replyParts.Add("Jeg kan også hjælpe dig med:");
        }

        var reply = string.Join("\n\n", revisionParts.Concat(replyParts));
        if (reply.Length > 0)
        {
            session.History.Add(new ChatMessage { Sender = "Bot", Content = reply });
        }

        // FAQ-match er ikke et svar, borgeren kan rette; det er alt andet.
        var confirmedAnswer = draft.IsEventMatch
            ? null
            : new AnsweredQuestion
            {
                EventId = draft.EventId,
                Question = draft.Question ?? draft.EventId,
                Value = draft.ProposedValue,
                IsAutoInferred = draft.IsAutoInferred,
                SourceMessageId = draft.SourceMessageId
            };
        return ToResponse(session, reply, confirmedAnswer, suggestions);
    }

    // Udfører kladden i DCR og henter grafens nye tilstand. Returnerer
    // tilstanden fra lige før, så svaret kan beskrive, hvad der ændrede sig.
    private async Task<StateBeforeExecution> ExecuteDraftAsync(
        ChatSession session, PendingAnswer draft, string simulationId, CancellationToken cancellationToken)
    {
        // "Pending før" skal beregnes ud fra grafens faktiske tilstand. Svar
        // fra en tidligere bekræftelse, som ikke nåede at blive udført,
        // ryddes først, så de ikke tæller med som "allerede pending".
        await simulation.EnsureFreshStateAsync(session, cancellationToken);
        if (session.AnswerLabelsToExecute.Count > 0)
        {
            await simulation.ExecuteQueuedAnswerLabelsAsync(session, simulationId, cancellationToken);
            await simulation.EnsureFreshStateAsync(session, cancellationToken);
        }

        var state = session.CurrentGraphState;
        var before = new StateBeforeExecution(
            FaqGraph.GetPendingLabels(state).Select(e => e.Id).ToList(),
            FaqGraph.GetAnswersInEffect(state),
            FaqGraph.GetOpenQuestions(state, session.RecommendedTopicIds).Select(e => e.Id).ToList(),
            state?.GetEvent(draft.EventId)?.IsExecuted == true,
            FaqGraph.GetAvailableTopicIds(state));
        session.PendingLabelsBeforeExecution = before.PendingLabels;
        session.AvailableTopicsBeforeExecution = before.AvailableTopics;
        draft.ExecutionStatus = "Executing";
        await sessionStore.SaveSessionAsync(session, cancellationToken);
        try
        {
            await simulation.ExecuteEventAsync(
                session, simulationId, draft.EventId, draft.ProposedValue, cancellationToken);
        }
        catch
        {
            draft.ExecutionStatus = "Pending";
            session.PendingLabelsBeforeExecution = null;
            session.AvailableTopicsBeforeExecution = null;
            await sessionStore.SaveSessionAsync(session, cancellationToken);
            throw;
        }

        // Choice-eventet er nu udført i DCR. Gem det med det samme, så en
        // senere fejl ikke efterlader kladden som "Executing" for evigt.
        // Tilstanden markeres som forældet, indtil den nye er hentet.
        draft.ExecutionStatus = "Executed";
        trace.RecordOutcome("event_executed");
        session.PendingAnswersQueue.Remove(draft);
        session.IsGraphStateStale = true;
        await sessionStore.SaveSessionAsync(session, cancellationToken);
        await simulation.RefreshStateAsync(session, cancellationToken);
        return before;
    }

    // Et emne, der ikke gør et svar pending, er ikke slutningen på et
    // forløb. Det kan have stoppet en formular (fx "jeg vil ikke ansøge
    // alligevel"), føre ind i en formular, der allerede er udfyldt, eller
    // også mangler grafen bare et svar.
    private static string DescribeTopicWithoutAnswer(ChatSession session, StateBeforeExecution before)
    {
        var openQuestionsAfter = FaqGraph.GetOpenQuestions(session.CurrentGraphState, session.RecommendedTopicIds).Select(e => e.Id).ToList();
        var stoppedQuestions = before.OpenQuestions.Except(openQuestionsAfter).Any();
        return stoppedQuestions
            ? "Okay, så stopper vi der."
            : before.WasExecuted && FaqGraph.HasFormAnswers(session.CurrentGraphState)
                ? "Det har du allerede været igennem. Du kan rette dine svar med blyanten ✎ ved dem."
                : "Jeg har desværre ikke et svar på det spørgsmål endnu.";
    }

    // Svarene udføres, så samme spørgsmål kan stilles igen og svaret vises
    // på ny. De sættes i kø og gemmes først: fejler udførslen, har borgeren
    // stadig fået svaret, og køen prøves igen ved næste bekræftelse.
    private async Task ExecuteAnswerLabelsAsync(
        ChatSession session, string simulationId, IEnumerable<DcrEvent> labels, CancellationToken cancellationToken)
    {
        session.AnswerLabelsToExecute.AddRange(labels.Select(e => e.Id));
        await sessionStore.SaveSessionAsync(session, cancellationToken);
        try
        {
            await simulation.ExecuteQueuedAnswerLabelsAsync(session, simulationId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(
                exception,
                "Kunne ikke udføre svar-labels {LabelIds} i session {SessionId}; prøves igen ved næste bekræftelse.",
                session.AnswerLabelsToExecute,
                session.SessionId);
        }

        // Borgeren har fået svaret; kan den nye tilstand ikke hentes nu,
        // forbliver den markeret som forældet og hentes ved næste handling.
        try
        {
            await simulation.EnsureFreshStateAsync(session, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(
                exception,
                "Kunne ikke hente grafens tilstand i session {SessionId}; hentes ved næste handling.",
                session.SessionId);
        }
    }

    // ---- Fælles ----

    // FR-TEST-1: det eneste, DcrStrict og DcrGuided gør forskelligt.
    private IDcrReplyStrategy RepliesFor(ChatSession session) =>
        session.Mode == ExecutionMode.DcrGuided ? guidedReplies : strictReplies;

    private IDisposable? BeginSessionScope(ChatSession session) =>
        logger.BeginScope(new Dictionary<string, object>
        {
            ["SessionId"] = session.SessionId,
            ["Mode"] = session.Mode.ToString()
        });

    private static string ToCitizenMessage(EventValidationError error) => error switch
    {
        EventValidationError.EventNotEnabled => "Det spørgsmål kan ikke besvares lige nu.",
        _ => "Jeg kunne ikke finde et spørgsmål der matcher det. Prøv at omformulere."
    };

    private static string RequireValue(string? value, string error) =>
        string.IsNullOrWhiteSpace(value) ? throw new ArgumentException(error) : value.Trim();
}

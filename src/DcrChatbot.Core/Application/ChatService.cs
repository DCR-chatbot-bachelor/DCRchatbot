using DcrChatbot.Core.Application.DcrEngine;
using DcrChatbot.Core.Application.Drafts;
using DcrChatbot.Core.Application.Dtos;
using DcrChatbot.Core.Application.Modes;
using DcrChatbot.Core.Application.Routing;
using DcrChatbot.Core.Application.Tracing;
using DcrChatbot.Core.Domain.Entities;
using DcrChatbot.Core.Domain.Enums;
using DcrChatbot.Core.Interfaces;
using DcrChatbot.Core.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using static DcrChatbot.Core.Application.ChatResponses;

namespace DcrChatbot.Core.Application;

/// <summary>
/// Styrer samtalen: borgerens besked tolkes, bliver til en kladde, som
/// borgeren bekræfter (FR-HITL-1), og først derefter udføres den i DCR.
/// Klassen er orkestratoren; arbejdet ligger i tre hjælpeklasser:
/// GraphNavigation (hvilken graf), MessageInterpreter (hvad betyder
/// beskeden) og DraftExecution (udfør den bekræftede kladde).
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
    public const string StopFormQuestion = GraphNavigation.StopFormQuestion;

    private readonly LlmOptions llmOptions = llmOptions.Value;
    private readonly SimulationSync simulation = new(dcrRepository, sessionStore);
    private readonly GraphActivation graphActivation = new(dcrRepository, sessionStore);
    private readonly LlmOnlyConversation llmOnly = new(llmService, llmOptions.Value, trace);
    private readonly MessageInterpreter interpreter = new(llmService, llmOptions.Value, trace);
    private readonly DraftExecution draftExecution = new(
        new SimulationSync(dcrRepository, sessionStore), sessionStore, llmService, llmOptions.Value, trace, logger);
    private readonly GraphNavigation navigation = new(
        dcrRepository,
        llmService,
        llmOptions.Value,
        new SimulationSync(dcrRepository, sessionStore),
        new GraphActivation(dcrRepository, sessionStore),
        graphCatalog,
        trace,
        logger);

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
        return await RunInSessionAsync(sessionId, async session =>
        {
            var message = userMessage;

            // Er grafen netop valgt ud fra denne besked, routes der ikke
            // igen i samme tur.
            var mayRoute = GraphNavigation.HasGraph(session);
            if (!mayRoute)
            {
                var routing = await navigation.RouteFirstMessageAsync(session, message, cancellationToken);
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
                    await navigation.TrySwitchAsync(session, message, null, formIsOpen: false, cancellationToken) == GraphSwitch.Switched)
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

                return await draftExecution.ResolveAsync(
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
        return await RunInSessionAsync(sessionId, async session =>
        {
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
        return await RunInSessionAsync(sessionId, async session =>
        {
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
        return await RunInSessionAsync(sessionId, async session =>
        {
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

    // ---- Generel chatbot: grafen findes ud fra borgerens besked ----

    private const string GeneralGreeting = "Hej! Hvad kan jeg hjælpe dig med?";

    // Sessionen oprettes uden graf og simulation; de oprettes først, når
    // borgerens første besked er routet til en graf.
    private async Task<ChatResponse> StartWithoutGraphAsync(ExecutionMode mode, CancellationToken cancellationToken)
    {
        var session = new ChatSession { Mode = mode };
        await sessionStore.SaveSessionAsync(session, cancellationToken);
        trace.Attach(session);
        trace.RecordOutcome("started");

        var suggestions = await navigation.GetGraphSuggestionsAsync(session, cancellationToken);
        return ToResponse(session, GeneralGreeting, suggestions: suggestions);
    }

    // Borgerens svar på StopFormQuestion. Ja: spørgsmålet, der fik botten
    // til at spørge, besvares i den nye graf. Nej: formularen fortsætter.
    // Et svar, der hverken er ja eller nej, behandles som en almindelig besked.
    private async Task<ChatResponse> ResolveGraphSwitchAsync(
        ChatSession session, string message, string? messageId, CancellationToken cancellationToken)
    {
        var result = await navigation.ResolveStopFormAsync(session, message, cancellationToken);
        if (result.Response is not null)
        {
            return result.Response;
        }

        if (result.StoppedFor is null)
        {
            return await CreateDraftAsync(session, message, messageId, cancellationToken);
        }

        var response = await CreateDraftAsync(
            session, result.StoppedFor.Message, result.StoppedFor.MessageId, cancellationToken, mayRoute: false);
        response.Message = $"Okay, formularen er stoppet.\n\n{response.Message}";
        return response;
    }

    // ---- Ny besked: tolk den og lav en kladde ----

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
            if (mayRoute && await navigation.TrySwitchAsync(session, message, messageId, formIsOpen: false, cancellationToken) == GraphSwitch.Switched)
            {
                return await CreateDraftAsync(session, message, messageId, cancellationToken, mayRoute: false);
            }

            trace.RecordOutcome("no_candidates");
            return ToResponse(session, "Der er ingen tilgængelige spørgsmål lige nu.");
        }

        MessageInterpreter.Interpretation interpretation;
        if (pendingEvent is not null)
        {
            MessageInterpreter.AddCheckpoint(session, messageId);
            interpretation = await interpreter.InterpretAnswerAsync(session, pendingEvent, candidates, message, messageId, cancellationToken);
        }
        else
        {
            var topic = await interpreter.MatchTopicAsync(message, candidates, cancellationToken);
            if (topic is null)
            {
                // Handler beskeden om en anden graf (fx alkohol midt i SU),
                // fortsætter samtalen dér med det samme.
                if (mayRoute && await navigation.TrySwitchAsync(session, message, messageId, formIsOpen: false, cancellationToken) == GraphSwitch.Switched)
                {
                    return await CreateDraftAsync(session, message, messageId, cancellationToken, mayRoute: false);
                }

                // En rettelse efter at formularen er udfyldt ("nej vent, min
                // adresse er …") bliver en rettelses-kladde (FR-HITL-2).
                var revisions = await interpreter.FindRevisionsAsync(session, message, messageId, cancellationToken);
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
            interpretation = new MessageInterpreter.Interpretation(topic, FaqGraph.GetYesValue(topic), IsEventMatch: true, []);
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
                    await navigation.TrySwitchAsync(session, message, messageId, formIsOpen: true, cancellationToken) == GraphSwitch.Proposed)
                {
                    return navigation.ProposeStoppingForm(session);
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

    // ---- Kladde bekræftet eller afvist ----

    private Task<ChatResponse> ResolveDraftAsync(
        string sessionId,
        string? pendingAnswerId,
        bool confirm,
        CancellationToken cancellationToken) =>
        RunInSessionAsync(
            sessionId,
            session => draftExecution.ResolveAsync(
                session, DraftQueue.FindDraft(session, pendingAnswerId), confirm, cancellationToken),
            cancellationToken);

    // ---- Fælles ----

    // Kører en handling på sessionen under dens lås. NFR-4: alle LLM-kald
    // herunder får SessionId og Mode på loglinjen, og turen spores.
    private Task<ChatResponse> RunInSessionAsync(
        string sessionId, Func<ChatSession, Task<ChatResponse>> handle, CancellationToken cancellationToken) =>
        sessionStore.ExecuteAsync(sessionId, async session =>
        {
            using var scope = BeginSessionScope(session);
            trace.Attach(session);
            return await handle(session);
        }, cancellationToken);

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

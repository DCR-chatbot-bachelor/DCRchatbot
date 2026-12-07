using DcrChatbot.Core.Application.DcrEngine;
using DcrChatbot.Core.Application.Dtos;
using DcrChatbot.Core.Application.Modes;
using DcrChatbot.Core.Application.Tracing;
using DcrChatbot.Core.Domain.Entities;
using DcrChatbot.Core.Domain.Enums;
using DcrChatbot.Core.Interfaces;
using DcrChatbot.Core.Options;
using Microsoft.Extensions.Logging;
using static DcrChatbot.Core.Application.ChatResponses;

namespace DcrChatbot.Core.Application.Drafts;

/// <summary>
/// Det, der sker, når borgeren har bekræftet eller afvist en kladde: først
/// nu udføres eventet i DCR (FR-HITL-1), og svaret bygges ud fra, hvad
/// udførslen ændrede i grafen (svar, næste spørgsmål, konklusion, forslag).
/// </summary>
internal sealed class DraftExecution(
    SimulationSync simulation,
    ISessionStore sessionStore,
    ILlmService llmService,
    LlmOptions llmOptions,
    TurnTrace trace,
    ILogger logger)
{
    private readonly IDcrReplyStrategy strictReplies = new StrictReplies();
    private readonly IDcrReplyStrategy guidedReplies = new GuidedReplies(llmService, llmOptions, logger);

    // Grafens tilstand lige før kladden blev udført; svaret bagefter
    // beskrives ud fra, hvad udførslen ændrede.
    private sealed record StateBeforeExecution(
        List<string> PendingLabels,
        Dictionary<string, DcrEvent> AnswersInEffect,
        List<string> OpenQuestions,
        bool WasExecuted,
        List<string> AvailableTopics);

    public async Task<ChatResponse> ResolveAsync(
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

        session.History.Add(new ChatMessage { Sender = ChatMessage.Bot, Content = rejected });
        return ToResponse(session, rejected, suggestions: suggestions);
    }

    private async Task<ChatResponse> HandleConfirmedDraftAsync(
        ChatSession session, PendingAnswer draft, CancellationToken cancellationToken)
    {
        if (draft.ExecutionStatus is not ExecutionStatus.Pending)
        {
            throw new ChatConflictException("Denne kladde er allerede sendt til DCR og kan ikke udføres igen.");
        }

        // FR-HITL-1: intet event når DCR uden at borgeren først har bekræftet.
        var simulationId = string.IsNullOrWhiteSpace(session.SimulationId)
            ? throw new ArgumentException("Sessionen mangler en DCR-simulation.")
            : session.SimulationId.Trim();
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
            session.History.Add(new ChatMessage { Sender = ChatMessage.Bot, Content = reply });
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
        draft.ExecutionStatus = ExecutionStatus.Executing;
        await sessionStore.SaveSessionAsync(session, cancellationToken);
        try
        {
            await simulation.ExecuteEventAsync(
                session, simulationId, draft.EventId, draft.ProposedValue, cancellationToken);
        }
        catch
        {
            draft.ExecutionStatus = ExecutionStatus.Pending;
            session.PendingLabelsBeforeExecution = null;
            session.AvailableTopicsBeforeExecution = null;
            await sessionStore.SaveSessionAsync(session, cancellationToken);
            throw;
        }

        // Choice-eventet er nu udført i DCR. Gem det med det samme, så en
        // senere fejl ikke efterlader kladden som "Executing" for evigt.
        // Tilstanden markeres som forældet, indtil den nye er hentet.
        draft.ExecutionStatus = ExecutionStatus.Executed;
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

    // FR-TEST-1: det eneste, DcrStrict og DcrGuided gør forskelligt.
    private IDcrReplyStrategy RepliesFor(ChatSession session) =>
        session.Mode == ExecutionMode.DcrGuided ? guidedReplies : strictReplies;
}

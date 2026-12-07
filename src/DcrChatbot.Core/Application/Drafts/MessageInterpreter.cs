using DcrChatbot.Core.Application.DcrEngine;
using DcrChatbot.Core.Application.Tracing;
using DcrChatbot.Core.Domain.Entities;
using DcrChatbot.Core.Interfaces;
using DcrChatbot.Core.Options;

namespace DcrChatbot.Core.Application.Drafts;

/// <summary>
/// Forstår borgerens besked i forhold til grafen: er det et svar på det
/// stillede spørgsmål, svar på andre åbne spørgsmål, en rettelse af et
/// tidligere svar, eller et af grafens emner? Træffer ingen beslutninger og
/// udfører intet; ChatService afgør, hvad tolkningen fører til.
/// </summary>
internal sealed class MessageInterpreter(ILlmService llmService, LlmOptions llmOptions, TurnTrace trace)
{
    // Tolkningen af en besked: hvilket event den gælder, med hvilken værdi,
    // om den matchede et emne, og de afledte svar på andre åbne spørgsmål.
    public sealed record Interpretation(
        DcrEvent Event, string? Value, bool IsEventMatch, List<PendingAnswer> InferredDrafts);

    // Beskeden er et svar på det spørgsmål, botten har stillet, og måske på
    // flere åbne spørgsmål på én gang (FR-DCR-2).
    public async Task<Interpretation> InterpretAnswerAsync(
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

    // Rettelser af udfyldte svar i en besked, der ikke besvarer et stillet
    // spørgsmål. Det første rettelige svar er hovedfeltet i udtrækningen;
    // en værdi til det tæller også som en rettelse. Kun ændrede, gyldige
    // værdier bliver til kladder (se AnswerRevision.BuildRevisionDrafts).
    public async Task<List<PendingAnswer>> FindRevisionsAsync(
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

    // Et emne matches på præcis tekst (fx fra en emne-knap) og ellers af
    // LLM'en; null, hvis beskeden ikke handler om et af grafens emner.
    public async Task<DcrEvent?> MatchTopicAsync(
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

    // Et tilbagegangspunkt før svaret på et formularspørgsmål, så borgeren
    // kan gå tilbage hertil og svare igen.
    public static void AddCheckpoint(ChatSession session, string? messageId)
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
}

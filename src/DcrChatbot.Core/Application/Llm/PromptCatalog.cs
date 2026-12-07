namespace DcrChatbot.Core.Application.Llm;

/// <summary>
/// Versionen af alle prompts: fortolkning (LlmIntentPrompt) og dialog
/// (ModePrompts) (FR-LLM-1). Versionen logges på hvert LLM-kald, så et
/// testresultat altid kan knyttes til de prompts, der lavede det.
/// Ændres en prompt, skal versionen hæves; PromptSnapshotTests fejler ellers.
/// </summary>
public static class PromptCatalog
{
    // v2: LlmOnly fik faste regler i stedet for frie tøjler.
    // v3: LlmOnly oversætter tydelige svar til et valg og bekræfter rettelser;
    //     DcrGuided har ikke længere en prompt til beskeder uden emne; æøå
    //     i events skrives som de er i stedet for som escape-koder.
    // v4: ny prompt til routing af borgerens besked til en graf (MatchGraph).
    // v5: rettelser efter testbatteriet: matchningen går efter hvad borgeren
    //     vil vide frem for fælles ord, en besked der ikke er et svar giver
    //     ingen værdi, tidligere svar kan rettes i en besked, og DcrGuided
    //     beholder alle relevante fakta. LlmOnly er uændret.
    // v6: en rettelse af en del af et svar (fx kun efternavnet) giver hele
    //     det rettede svar, ikke kun den rettede del.
    //     Senere er den ubrugte intent-prompt (ExtractIntent) fjernet. Den blev
    //     aldrig sendt, så de prompts, modellen får, er uændrede, og
    //     versionen er stadig v6; kun hashen i PromptSnapshotTests er ny.
    public const string Version = "v6";
}

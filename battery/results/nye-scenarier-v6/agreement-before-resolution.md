# Enighed før fælles gennemgang

To bedømmere bedømte de 30 svar blindt og hver for sig (`scoring.csv` og `scoring-2.csv`). Før uenighederne blev gennemgået, gav `score`:

> 30 svar er bedømt af begge. Enige om 93% (28/30). Cohens kappa: 0.89.

Uenighederne (bedømmernes oprindelige vurderinger):

| BlindId | Scenarie | Tilstand | Bedømmer 1 | Bedømmer 2 |
|---|---|---|---|---|
| B003 | H01 | DcrGuided | K | D |
| B009 | H01 | LlmOnly | K | D |

Begge lå mellem nabokategorier, og der var fuld enighed om alle vurderinger af hallucination (H) og korrekt afslag (A). Uenighederne blev afgjort ved fælles gennemgang, og begge skemaer blev rettet til den fælles vurdering. Derfor viser `scored-summary.md` enigheden efter gennemgangen. Tallene ovenfor er dem, der skal angives som bedømmernes uafhængige enighed.

De oprindelige skemaer blev ikke gemt. Tallene og tabellen er registreret fra `score`-kørslen før gennemgangen.

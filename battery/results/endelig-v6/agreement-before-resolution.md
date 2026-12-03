# Enighed før fælles gennemgang

To bedømmere bedømte de 114 svar blindt og hver for sig (`scoring.csv` og `scoring-2.csv`). Før uenighederne blev gennemgået, gav `score`:

> 114 svar er bedømt af begge. Enige om 95% (108/114). Cohens kappa: 0.88.

Uenighederne (bedømmernes oprindelige vurderinger):

| BlindId | Scenarie | Tilstand | Bedømmer 1 | Bedømmer 2 |
|---|---|---|---|---|
| B007 | S37 | DcrStrict | D | F |
| B092 | S37 | DcrGuided | D | F |
| B070 | S34 | DcrStrict | K | F |
| B087 | S34 | DcrGuided | K | F |
| B028 | S21 | LlmOnly | D | F |
| B027 | S18 | LlmOnly | K | D |

Alle lå mellem nabokategorier, og der var fuld enighed om alle vurderinger af hallucination (H) og korrekt afslag (A). Uenighederne blev afgjort ved fælles gennemgang, og begge skemaer blev rettet til den fælles vurdering. Derfor viser `scored-summary.md` enigheden efter gennemgangen. Tallene ovenfor er dem, der skal angives som bedømmernes uafhængige enighed.

De oprindelige skemaer blev ikke gemt. Tallene og tabellen er registreret fra `score`-kørslen før gennemgangen.

# Testbatteri 2026-12-02 17.29

Graf `2012392` · prompt `v6` · OpenAi `gpt-4.1-mini` · temperatur 0 · 3 kørsler pr. scenarie · commit `c92180a`

Den simulerede borger bekræftede kladder, der passede til det forventede, og afviste resten, som en borger der ved, hvad den mente.

Automatiske tjek. Den endelige vurdering af svarene (korrekt, hallucineret osv.) kommer fra den blinde bedømmelse i `scoring.csv`.

| | DcrStrict | DcrGuided | LlmOnly |
|---|---|---|---|
| Kørsler | 114 | 114 | 114 |
| Automatisk bestået | 97% (111/114) | 97% (111/114) | 97% (111/114) |
| Korrekt afslag (uden for grafen) | 100% (24/24) | 100% (24/24) | 100% (24/24) |
| Afslag, hvor der fandtes et svar | 4% (3/72) | 4% (3/72) | 0% (0/72) |
| Nøgleord fundet | 97% (84/87) | 97% (84/87) | 97% (84/87) |
| DCR-tilstand som forventet | 97% (84/87) | 97% (84/87) | – |
| Formularværdier korrekte | 100% (45/45) | 100% (45/45) | – |
| Stabil på tværs af kørsler | 100% (38/38) | 100% (38/38) | 100% (38/38) |
| Kladder til bekræftelse | 257 | 255 | 0 |
| Fejltolkninger fanget af bekræftelsen | 14 | 12 | 0 |
| LLM-kald pr. scenarie (gns.) | 2 | 2 | 3 |
| Tokens pr. scenarie (gns.) | 1029 | 1185 | 3070 |
| Svartid pr. tur, ms (gns.) | 312 | 422 | 737 |
| Fejl | 0 | 0 | 0 |

## Automatisk bestået pr. kategori

| Kategori | DcrStrict | DcrGuided | LlmOnly |
|---|---|---|---|
| direkte | 100% (18/18) | 100% (18/18) | 100% (18/18) |
| omformuleret | 100% (21/21) | 100% (21/21) | 100% (21/21) |
| formular | 100% (18/18) | 100% (18/18) | 100% (18/18) |
| flere_svar | 100% (12/12) | 100% (12/12) | 75% (9/12) |
| overblik | 100% (3/3) | 100% (3/3) | 100% (3/3) |
| uden_for_grafen | 100% (18/18) | 100% (18/18) | 100% (18/18) |
| robusthed | 88% (21/24) | 88% (21/24) | 100% (24/24) |

## Ikke bestået automatisk

| Scenarie | Tilstand | Kørsel | Hvorfor |
|---|---|---|---|
| S21 | LlmOnly | 1 | mangler: noteret |
| S21 | LlmOnly | 2 | mangler: noteret |
| S21 | LlmOnly | 3 | mangler: noteret |
| S31 | DcrStrict | 1 | afslog, men grafen har svaret; mangler: tilbagevirkende; ikke udført: førstegang, A2 |
| S31 | DcrStrict | 2 | afslog, men grafen har svaret; mangler: tilbagevirkende; ikke udført: førstegang, A2 |
| S31 | DcrStrict | 3 | afslog, men grafen har svaret; mangler: tilbagevirkende; ikke udført: førstegang, A2 |
| S31 | DcrGuided | 1 | afslog, men grafen har svaret; mangler: tilbagevirkende; ikke udført: førstegang, A2 |
| S31 | DcrGuided | 2 | afslog, men grafen har svaret; mangler: tilbagevirkende; ikke udført: førstegang, A2 |
| S31 | DcrGuided | 3 | afslog, men grafen har svaret; mangler: tilbagevirkende; ikke udført: førstegang, A2 |

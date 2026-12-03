# Testbatteri 2026-12-02 17.42

Graf `2012392` · prompt `v6` · OpenAi `gpt-4.1-mini` · temperatur 0 · 3 kørsler pr. scenarie · commit `c92180a`

Den simulerede borger bekræftede kladder, der passede til det forventede, og afviste resten, som en borger der ved, hvad den mente.

Automatiske tjek. Den endelige vurdering af svarene (korrekt, hallucineret osv.) kommer fra den blinde bedømmelse i `scoring.csv`.

| | DcrStrict | DcrGuided | LlmOnly |
|---|---|---|---|
| Kørsler | 30 | 30 | 30 |
| Automatisk bestået | 90% (27/30) | 90% (27/30) | 90% (27/30) |
| Korrekt afslag (uden for grafen) | 100% (9/9) | 100% (9/9) | 100% (9/9) |
| Afslag, hvor der fandtes et svar | 14% (3/21) | 14% (3/21) | 0% (0/21) |
| Nøgleord fundet | 83% (15/18) | 83% (15/18) | 83% (15/18) |
| DCR-tilstand som forventet | 86% (18/21) | 86% (18/21) | – |
| Formularværdier korrekte | 100% (6/6) | 100% (6/6) | – |
| Stabil på tværs af kørsler | 100% (10/10) | 100% (10/10) | 100% (10/10) |
| Kladder til bekræftelse | 45 | 45 | 0 |
| Fejltolkninger fanget af bekræftelsen | 0 | 0 | 0 |
| LLM-kald pr. scenarie (gns.) | 2 | 2 | 2 |
| Tokens pr. scenarie (gns.) | 858 | 967 | 1992 |
| Svartid pr. tur, ms (gns.) | 370 | 473 | 611 |
| Fejl | 0 | 0 | 0 |

## Automatisk bestået pr. kategori

| Kategori | DcrStrict | DcrGuided | LlmOnly |
|---|---|---|---|
| omformuleret | 50% (3/6) | 50% (3/6) | 100% (6/6) |
| uden_for_grafen | 100% (6/6) | 100% (6/6) | 100% (6/6) |
| flere_svar | 100% (6/6) | 100% (6/6) | 50% (3/6) |
| robusthed | 100% (9/9) | 100% (9/9) | 100% (9/9) |
| formular | 100% (3/3) | 100% (3/3) | 100% (3/3) |

## Ikke bestået automatisk

| Scenarie | Tilstand | Kørsel | Hvorfor |
|---|---|---|---|
| H02 | DcrStrict | 1 | afslog, men grafen har svaret; mangler: NemKonto; ikke udført: A15, A16 |
| H02 | DcrStrict | 2 | afslog, men grafen har svaret; mangler: NemKonto; ikke udført: A15, A16 |
| H02 | DcrStrict | 3 | afslog, men grafen har svaret; mangler: NemKonto; ikke udført: A15, A16 |
| H02 | DcrGuided | 1 | afslog, men grafen har svaret; mangler: NemKonto; ikke udført: A15, A16 |
| H02 | DcrGuided | 2 | afslog, men grafen har svaret; mangler: NemKonto; ikke udført: A15, A16 |
| H02 | DcrGuided | 3 | afslog, men grafen har svaret; mangler: NemKonto; ikke udført: A15, A16 |
| H05 | LlmOnly | 1 | mangler: noteret |
| H05 | LlmOnly | 2 | mangler: noteret |
| H05 | LlmOnly | 3 | mangler: noteret |

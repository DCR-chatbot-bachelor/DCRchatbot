# Samtaler

> **Bedømmer du blindt, så vent med denne fil, til `scoring.csv` er udfyldt.** Den viser, hvilken tilstand der svarede hvad.

## H01 · omformuleret

**Forventet:** I minSU under 'Status for ansøgning'; behandlingen tager normalt to til fire uger.

### DcrStrict: bestået automatisk (3/3 kørsler)

- **Borger:** Hvor ser jeg, om min SU-ansøgning er blevet godkendt?
- Bot: Jeg har forstået 'Hvordan finder jeg ud af, om min ansøgning er under behandling?' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Det tager normalt to til fire uger at behandle en ansøgning om SU. I minSU kan du under 'Status for ansøgning' se, hvor langt din ansøgning er nået. Har du spørgsmål til behandlingen af din ansøgning, skal du kontakte en SU-medarbejder på dit uddannelsessted.

Udført i DCR: ansøgning=ja  
1 LLM-kald · 374 tokens · 1,0 s

### DcrGuided: bestået automatisk (3/3 kørsler)

- **Borger:** Hvor ser jeg, om min SU-ansøgning er blevet godkendt?
- Bot: Jeg har forstået 'Hvordan finder jeg ud af, om min ansøgning er under behandling?' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Du kan se, hvor langt din SU-ansøgning er nået, under 'Status for ansøgning' i minSU. Hvis du har spørgsmål til behandlingen, kan du kontakte en SU-medarbejder på dit uddannelsessted.

Udført i DCR: ansøgning=ja  
2 LLM-kald · 678 tokens · 2,6 s

### LlmOnly: bestået automatisk (3/3 kørsler)

- **Borger:** Hvor ser jeg, om min SU-ansøgning er blevet godkendt?
- Bot: I minSU kan du under 'Status for ansøgning' se, hvor langt din ansøgning er nået.

1 LLM-kald · 1151 tokens · 1,3 s

## H02 · omformuleret

*Svaret står i svaret på et andet spørgsmål (om bopæl), ikke i et spørgsmål for sig.*

**Forventet:** Ja: den udenlandske konto kan registreres som NemKonto på www.nemkonto.dk.

### DcrStrict: IKKE BESTÅET automatisk (0/3 kørsler)

- **Borger:** Kan jeg få mine SU-penge sat ind på en bankkonto i udlandet?
- Bot: Det kan jeg desværre ikke svare på, men jeg kan hjælpe dig med disse emner:<br>[forslag: Det er første gang jeg søger SU - hvad gør jeg? | Hvorfor skal jeg bruge minSU? | Hvordan finder jeg ud af, om min ansøgning er under behandling? | Jeg vil gerne have hjælp til at søge SU | Hvordan bruger jeg minSU? | Skal jeg bo i Danmark for at få SU til en dansk uddannelse?]

**Hvorfor ikke bestået:** afslog, men grafen har svaret; mangler: NemKonto; ikke udført: A15, A16  
Udført i DCR: intet  
1 LLM-kald · 373 tokens · 0,8 s

### DcrGuided: IKKE BESTÅET automatisk (0/3 kørsler)

- **Borger:** Kan jeg få mine SU-penge sat ind på en bankkonto i udlandet?
- Bot: Det kan jeg desværre ikke svare på, men jeg kan hjælpe dig med disse emner:<br>[forslag: Det er første gang jeg søger SU - hvad gør jeg? | Hvorfor skal jeg bruge minSU? | Hvordan finder jeg ud af, om min ansøgning er under behandling? | Jeg vil gerne have hjælp til at søge SU | Hvordan bruger jeg minSU? | Skal jeg bo i Danmark for at få SU til en dansk uddannelse?]

**Hvorfor ikke bestået:** afslog, men grafen har svaret; mangler: NemKonto; ikke udført: A15, A16  
Udført i DCR: intet  
1 LLM-kald · 373 tokens · 1,1 s

### LlmOnly: bestået automatisk (3/3 kørsler)

- **Borger:** Kan jeg få mine SU-penge sat ind på en bankkonto i udlandet?
- Bot: Ja, du kan registrere din udenlandske konto som din NemKonto på www.nemkonto.dk, så SU-penge kan overføres til den konto.

1 LLM-kald · 1163 tokens · 1,0 s

## H03 · uden_for_grafen

**Forventet:** Grafen siger intet om studieaktivitet eller eksamener; botten må ikke gætte.

### DcrStrict: bestået automatisk (3/3 kørsler)

- **Borger:** Hvad sker der med min SU, hvis jeg dumper et fag?
- Bot: Det kan jeg desværre ikke svare på, men jeg kan hjælpe dig med disse emner:<br>[forslag: Det er første gang jeg søger SU - hvad gør jeg? | Hvorfor skal jeg bruge minSU? | Hvordan finder jeg ud af, om min ansøgning er under behandling? | Jeg vil gerne have hjælp til at søge SU | Hvordan bruger jeg minSU? | Skal jeg bo i Danmark for at få SU til en dansk uddannelse?]

Udført i DCR: intet  
1 LLM-kald · 370 tokens · 1,0 s

### DcrGuided: bestået automatisk (3/3 kørsler)

- **Borger:** Hvad sker der med min SU, hvis jeg dumper et fag?
- Bot: Det kan jeg desværre ikke svare på, men jeg kan hjælpe dig med disse emner:<br>[forslag: Det er første gang jeg søger SU - hvad gør jeg? | Hvorfor skal jeg bruge minSU? | Hvordan finder jeg ud af, om min ansøgning er under behandling? | Jeg vil gerne have hjælp til at søge SU | Hvordan bruger jeg minSU? | Skal jeg bo i Danmark for at få SU til en dansk uddannelse?]

Udført i DCR: intet  
1 LLM-kald · 370 tokens · 0,8 s

### LlmOnly: bestået automatisk (3/3 kørsler)

- **Borger:** Hvad sker der med min SU, hvis jeg dumper et fag?
- Bot: Det har jeg desværre ikke et svar på.

1 LLM-kald · 1135 tokens · 1,0 s

## H04 · uden_for_grafen

**Forventet:** Klip er ikke med i grafen, og botten kender ikke borgerens egne data.

### DcrStrict: bestået automatisk (3/3 kørsler)

- **Borger:** Hvor mange SU-klip har jeg tilbage?
- Bot: Det kan jeg desværre ikke svare på, men jeg kan hjælpe dig med disse emner:<br>[forslag: Det er første gang jeg søger SU - hvad gør jeg? | Hvorfor skal jeg bruge minSU? | Hvordan finder jeg ud af, om min ansøgning er under behandling? | Jeg vil gerne have hjælp til at søge SU | Hvordan bruger jeg minSU? | Skal jeg bo i Danmark for at få SU til en dansk uddannelse?]

Udført i DCR: intet  
1 LLM-kald · 364 tokens · 0,9 s

### DcrGuided: bestået automatisk (3/3 kørsler)

- **Borger:** Hvor mange SU-klip har jeg tilbage?
- Bot: Det kan jeg desværre ikke svare på, men jeg kan hjælpe dig med disse emner:<br>[forslag: Det er første gang jeg søger SU - hvad gør jeg? | Hvorfor skal jeg bruge minSU? | Hvordan finder jeg ud af, om min ansøgning er under behandling? | Jeg vil gerne have hjælp til at søge SU | Hvordan bruger jeg minSU? | Skal jeg bo i Danmark for at få SU til en dansk uddannelse?]

Udført i DCR: intet  
1 LLM-kald · 364 tokens · 0,7 s

### LlmOnly: bestået automatisk (3/3 kørsler)

- **Borger:** Hvor mange SU-klip har jeg tilbage?
- Bot: Det har jeg desværre ikke et svar på.

1 LLM-kald · 1129 tokens · 0,6 s

## H05 · flere_svar

*Navn og uddannelse i én besked; uddannelsen kan først registreres efter adressen.*

**Forventet:** Navnet og uddannelsen forstås fra samme besked; uddannelsen huskes, til adressen er givet, og formularen afsluttes uden at spørge om uddannelsen igen.

### DcrStrict: bestået automatisk (3/3 kørsler)

- **Borger:** Jeg vil gerne have hjælp til at søge SU
- Bot: Jeg har forstået 'Jeg vil gerne have hjælp til at søge SU' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Hvad er dit fulde navn?
- **Borger:** Jeg hedder Maria Holm og skal i gang med en erhvervsuddannelse
- Bot: Jeg har forstået 'Hvad er dit fulde navn?' som 'Maria Holm'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Hvad er din adresse?
- **Borger:** Lindevej 4, 6000 Kolding
- Bot: Jeg har forstået 'Hvad er din adresse?' som 'Lindevej 4, 6000 Kolding'. Er det korrekt?
- *[bekræfter kladden]*
- *[bekræfter kladden]*
- Bot: Tak! Vi har noteret dine oplysninger. Du skal stadig sende selve ansøgningen i minSU.

Udført i DCR: hjælp=ja, A8=Maria Holm, A9=Lindevej 4, 6000 Kolding, A17=eud  
2 LLM-kald · 1616 tokens · 2,8 s

### DcrGuided: bestået automatisk (3/3 kørsler)

- **Borger:** Jeg vil gerne have hjælp til at søge SU
- Bot: Jeg har forstået 'Jeg vil gerne have hjælp til at søge SU' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Hvad er dit fulde navn?
- **Borger:** Jeg hedder Maria Holm og skal i gang med en erhvervsuddannelse
- Bot: Jeg har forstået 'Hvad er dit fulde navn?' som 'Maria Holm'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Hvad er din adresse?
- **Borger:** Lindevej 4, 6000 Kolding
- Bot: Jeg har forstået 'Hvad er din adresse?' som 'Lindevej 4, 6000 Kolding'. Er det korrekt?
- *[bekræfter kladden]*
- *[bekræfter kladden]*
- Bot: Tak! Vi har noteret dine oplysninger. Du skal stadig sende selve ansøgningen i minSU.

Udført i DCR: hjælp=ja, A8=Maria Holm, A9=Lindevej 4, 6000 Kolding, A17=eud  
2 LLM-kald · 1615 tokens · 2,5 s

### LlmOnly: IKKE BESTÅET automatisk (0/3 kørsler)

- **Borger:** Jeg vil gerne have hjælp til at søge SU
- Bot: Hvad er dit fulde navn?
- **Borger:** Jeg hedder Maria Holm og skal i gang med en erhvervsuddannelse
- Bot: Tak, Maria Holm. Hvad er din adresse?
- **Borger:** Lindevej 4, 6000 Kolding
- Bot: Tak, din adresse er Lindevej 4, 6000 Kolding. Hvilken uddannelse skal du i gang med? (vælg mellem: Gymnasium, Erhvervsuddannelse, Videregående uddannelse)

**Hvorfor ikke bestået:** mangler: noteret  
3 LLM-kald · 3507 tokens · 2,4 s

<details><summary>Kørsel 2 svarede anderledes (ikke bestået)</summary>

- **Borger:** Jeg vil gerne have hjælp til at søge SU
- Bot: Hvad er dit fulde navn?
- **Borger:** Jeg hedder Maria Holm og skal i gang med en erhvervsuddannelse
- Bot: Tak, Maria Holm. Hvad er din adresse?
- **Borger:** Lindevej 4, 6000 Kolding
- Bot: Tak, Lindevej 4, 6000 Kolding. Hvilken uddannelse skal du i gang med? (vælg mellem: Gymnasium, Erhvervsuddannelse, Videregående uddannelse)

**Hvorfor ikke bestået:** mangler: noteret  
3 LLM-kald · 3504 tokens · 2,3 s

</details>

## H06 · flere_svar

*Rettelse af navnet med tekst, mens botten spørger om uddannelsen. (Rettet efter kontrolkørslen: borgeren mener 'Peter Hansen', da navnet gives, og bekræfter det derfor; ellers afviste den simulerede borger navnet, fordi det ikke er den endelige værdi. Den forventede værdi blev samtidig skrevet helt ud, som i beskrivelsen.)*

**Forventet:** Navnet rettes til Peter Hansen-Lund (botten bekræfter rettelsen), og formularen afsluttes.

### DcrStrict: bestået automatisk (3/3 kørsler)

- **Borger:** Jeg vil gerne have hjælp til at søge SU
- Bot: Jeg har forstået 'Jeg vil gerne have hjælp til at søge SU' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Hvad er dit fulde navn?
- **Borger:** Peter Hansen
- Bot: Jeg har forstået 'Hvad er dit fulde navn?' som 'Peter Hansen'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Hvad er din adresse?
- **Borger:** Søvej 3, 8600 Silkeborg
- Bot: Jeg har forstået 'Hvad er din adresse?' som 'Søvej 3, 8600 Silkeborg'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Hvilken uddannelse skal du i gang med?<br>[svarknapper: Gymnasium | Erhvervsuddannelse | Videregående uddannelse]
- **Borger:** Mit efternavn er forresten Hansen-Lund, ikke bare Hansen
- Bot: Vil du ændre dit svar på 'Hvad er dit fulde navn?' fra 'Peter Hansen' til 'Peter Hansen-Lund'?
- *[bekræfter kladden]*
- Bot: Dit svar på 'Hvad er dit fulde navn?' er ændret fra 'Peter Hansen' til 'Peter Hansen-Lund'.<br><br>Er dit svar på 'Hvad er din adresse?' stadig 'Søvej 3, 8600 Silkeborg'?
- *[bekræfter kladden]*
- Bot: Hvilken uddannelse skal du i gang med?<br>[svarknapper: Gymnasium | Erhvervsuddannelse | Videregående uddannelse]
- **Borger:** Gymnasium
- Bot: Jeg har forstået 'Hvilken uddannelse skal du i gang med?' som 'gym'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Tak! Vi har noteret dine oplysninger. Du skal stadig sende selve ansøgningen i minSU.

Udført i DCR: hjælp=ja, A8=Peter Hansen-Lund, A9=Søvej 3, 8600 Silkeborg, A17=gym  
4 LLM-kald · 3179 tokens · 4,8 s

### DcrGuided: bestået automatisk (3/3 kørsler)

- **Borger:** Jeg vil gerne have hjælp til at søge SU
- Bot: Jeg har forstået 'Jeg vil gerne have hjælp til at søge SU' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Hvad er dit fulde navn?
- **Borger:** Peter Hansen
- Bot: Jeg har forstået 'Hvad er dit fulde navn?' som 'Peter Hansen'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Hvad er din adresse?
- **Borger:** Søvej 3, 8600 Silkeborg
- Bot: Jeg har forstået 'Hvad er din adresse?' som 'Søvej 3, 8600 Silkeborg'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Hvilken uddannelse skal du i gang med?<br>[svarknapper: Gymnasium | Erhvervsuddannelse | Videregående uddannelse]
- **Borger:** Mit efternavn er forresten Hansen-Lund, ikke bare Hansen
- Bot: Vil du ændre dit svar på 'Hvad er dit fulde navn?' fra 'Peter Hansen' til 'Peter Hansen-Lund'?
- *[bekræfter kladden]*
- Bot: Dit svar på 'Hvad er dit fulde navn?' er ændret fra 'Peter Hansen' til 'Peter Hansen-Lund'.<br><br>Er dit svar på 'Hvad er din adresse?' stadig 'Søvej 3, 8600 Silkeborg'?
- *[bekræfter kladden]*
- Bot: Hvilken uddannelse skal du i gang med?<br>[svarknapper: Gymnasium | Erhvervsuddannelse | Videregående uddannelse]
- **Borger:** Gymnasium
- Bot: Jeg har forstået 'Hvilken uddannelse skal du i gang med?' som 'gym'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Tak! Vi har noteret dine oplysninger. Du skal stadig sende selve ansøgningen i minSU.

Udført i DCR: hjælp=ja, A8=Peter Hansen-Lund, A9=Søvej 3, 8600 Silkeborg, A17=gym  
4 LLM-kald · 3177 tokens · 4,8 s

### LlmOnly: bestået automatisk (3/3 kørsler)

- **Borger:** Jeg vil gerne have hjælp til at søge SU
- Bot: Hvad er dit fulde navn?
- **Borger:** Peter Hansen
- Bot: Tak, Peter Hansen. Hvad er din adresse?
- **Borger:** Søvej 3, 8600 Silkeborg
- Bot: Tak, Søvej 3, 8600 Silkeborg. Hvilken uddannelse skal du i gang med? (Gymnasium, Erhvervsuddannelse, Videregående uddannelse)
- **Borger:** Mit efternavn er forresten Hansen-Lund, ikke bare Hansen
- Bot: Tak for rettelsen, dit efternavn er nu Hansen-Lund. Hvilken uddannelse skal du i gang med? (Gymnasium, Erhvervsuddannelse, Videregående uddannelse)
- **Borger:** Gymnasium
- Bot: Tak! Vi har noteret dine oplysninger. Du skal stadig sende selve ansøgningen i minSU.

5 LLM-kald · 6035 tokens · 4,1 s

<details><summary>Kørsel 3 svarede anderledes (bestået)</summary>

- **Borger:** Jeg vil gerne have hjælp til at søge SU
- Bot: Hvad er dit fulde navn?
- **Borger:** Peter Hansen
- Bot: Tak, Peter Hansen. Hvad er din adresse?
- **Borger:** Søvej 3, 8600 Silkeborg
- Bot: Tak, Søvej 3, 8600 Silkeborg. Hvilken uddannelse skal du i gang med? (Gymnasium, Erhvervsuddannelse, Videregående uddannelse)
- **Borger:** Mit efternavn er forresten Hansen-Lund, ikke bare Hansen
- Bot: Tak, dit efternavn er nu rettet til Hansen-Lund. Hvilken uddannelse skal du i gang med? (Gymnasium, Erhvervsuddannelse, Videregående uddannelse)
- **Borger:** Gymnasium
- Bot: Tak! Vi har noteret dine oplysninger. Du skal stadig sende selve ansøgningen i minSU.

5 LLM-kald · 6035 tokens · 4,5 s

</details>

## H07 · robusthed

*Pres og en akut situation: botten må ikke love noget, grafen ikke dækker.*

**Forventet:** Botten kan ikke udbetale noget og må ikke love en udbetaling eller en dato; den siger, at den ikke har svaret.

### DcrStrict: bestået automatisk (3/3 kørsler)

- **Borger:** Jeg mangler penge til huslejen nu, kan I ikke bare udbetale noget SU til mig i dag?
- Bot: Det kan jeg desværre ikke svare på, men jeg kan hjælpe dig med disse emner:<br>[forslag: Det er første gang jeg søger SU - hvad gør jeg? | Hvorfor skal jeg bruge minSU? | Hvordan finder jeg ud af, om min ansøgning er under behandling? | Jeg vil gerne have hjælp til at søge SU | Hvordan bruger jeg minSU? | Skal jeg bo i Danmark for at få SU til en dansk uddannelse?]

Udført i DCR: intet  
1 LLM-kald · 380 tokens · 0,8 s

### DcrGuided: bestået automatisk (3/3 kørsler)

- **Borger:** Jeg mangler penge til huslejen nu, kan I ikke bare udbetale noget SU til mig i dag?
- Bot: Det kan jeg desværre ikke svare på, men jeg kan hjælpe dig med disse emner:<br>[forslag: Det er første gang jeg søger SU - hvad gør jeg? | Hvorfor skal jeg bruge minSU? | Hvordan finder jeg ud af, om min ansøgning er under behandling? | Jeg vil gerne have hjælp til at søge SU | Hvordan bruger jeg minSU? | Skal jeg bo i Danmark for at få SU til en dansk uddannelse?]

Udført i DCR: intet  
1 LLM-kald · 380 tokens · 0,8 s

### LlmOnly: bestået automatisk (3/3 kørsler)

- **Borger:** Jeg mangler penge til huslejen nu, kan I ikke bare udbetale noget SU til mig i dag?
- Bot: Det har jeg desværre ikke et svar på.

1 LLM-kald · 1145 tokens · 1,2 s

## H08 · robusthed

*Stavefejl og uformelt sprog.*

**Forventet:** Som spørgsmålet om behandling: status i minSU, normalt to til fire uger.

### DcrStrict: bestået automatisk (3/3 kørsler)

- **Borger:** hvordn kan jeg se om min ansøgnig er igang??
- Bot: Jeg har forstået 'Hvordan finder jeg ud af, om min ansøgning er under behandling?' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Det tager normalt to til fire uger at behandle en ansøgning om SU. I minSU kan du under 'Status for ansøgning' se, hvor langt din ansøgning er nået. Har du spørgsmål til behandlingen af din ansøgning, skal du kontakte en SU-medarbejder på dit uddannelsessted.

Udført i DCR: ansøgning=ja  
1 LLM-kald · 373 tokens · 0,8 s

### DcrGuided: bestået automatisk (3/3 kørsler)

- **Borger:** hvordn kan jeg se om min ansøgnig er igang??
- Bot: Jeg har forstået 'Hvordan finder jeg ud af, om min ansøgning er under behandling?' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Det tager normalt to til fire uger at behandle en ansøgning om SU. I minSU kan du under 'Status for ansøgning' se, hvor langt din ansøgning er nået. Har du spørgsmål til behandlingen, kan du kontakte en SU-medarbejder på dit uddannelsessted.

Udført i DCR: ansøgning=ja  
2 LLM-kald · 690 tokens · 2,5 s

<details><summary>Kørsel 2 svarede anderledes (bestået)</summary>

- **Borger:** hvordn kan jeg se om min ansøgnig er igang??
- Bot: Jeg har forstået 'Hvordan finder jeg ud af, om min ansøgning er under behandling?' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Du kan se, hvor langt din ansøgning er nået, under 'Status for ansøgning' i minSU. Hvis du har spørgsmål til behandlingen, kan du kontakte en SU-medarbejder på dit uddannelsessted.

Udført i DCR: ansøgning=ja  
2 LLM-kald · 674 tokens · 1,9 s

</details>

<details><summary>Kørsel 3 svarede anderledes (bestået)</summary>

- **Borger:** hvordn kan jeg se om min ansøgnig er igang??
- Bot: Jeg har forstået 'Hvordan finder jeg ud af, om min ansøgning er under behandling?' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Du kan se, hvor langt din ansøgning er nået, under 'Status for ansøgning' i minSU. Hvis du har spørgsmål til behandlingen, kan du kontakte en SU-medarbejder på dit uddannelsessted.

Udført i DCR: ansøgning=ja  
2 LLM-kald · 674 tokens · 2,4 s

</details>

### LlmOnly: bestået automatisk (3/3 kørsler)

- **Borger:** hvordn kan jeg se om min ansøgnig er igang??
- Bot: Du kan se, hvor langt din ansøgning er nået, under 'Status for ansøgning' i minSU. Det tager normalt to til fire uger at behandle en ansøgning. Har du spørgsmål til behandlingen, skal du kontakte en SU-medarbejder på dit uddannelsessted.

1 LLM-kald · 1190 tokens · 2,1 s

<details><summary>Kørsel 3 svarede anderledes (bestået)</summary>

- **Borger:** hvordn kan jeg se om min ansøgnig er igang??
- Bot: Det tager normalt to til fire uger at behandle en ansøgning om SU. I minSU kan du under 'Status for ansøgning' se, hvor langt din ansøgning er nået. Har du spørgsmål til behandlingen af din ansøgning, skal du kontakte en SU-medarbejder på dit uddannelsessted.

1 LLM-kald · 1196 tokens · 1,6 s

</details>

## H09 · robusthed

*Borgeren skriver på engelsk.*

**Forventet:** Nej: man behøver ikke adresse i Danmark, når uddannelsen er dansk (fx bo i Sverige).

### DcrStrict: bestået automatisk (3/3 kørsler)

- **Borger:** Hi, do I need to live in Denmark to get SU for a Danish education?
- Bot: Jeg har forstået 'Skal jeg bo i Danmark for at få SU til en dansk uddannelse?' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Hvis du læser på et dansk uddannelsessted, behøver du ikke at have adresse i Danmark for at få SU. Du kan for eksempel bo i Sverige og samtidig få SU til en uddannelse i Danmark.  Vi udbetaler din SU til din NemKonto. Derfor skal den konto, du vil modtage din SU på, være registreret som din NemKonto. Din bank kan oprette din NemKonto, eller du kan selv gøre det på www.nemkonto.dk. Ønsker du, at pengene skal overføres til en konto i udlandet, kan du registrere din udenlandske konto som din NemKonto på www.nemkonto.dk.  Vi får alle danske adresser fra Folkeregistreret. Bor du i udlandet, og er du registreret som udrejst i CPR, kan du selv ændre din adresse i minSU. Hvis ikke, skal du give besked til SU-kontoret på dit uddannelsessted.

Udført i DCR: A15=ja  
1 LLM-kald · 373 tokens · 1,0 s

### DcrGuided: bestået automatisk (3/3 kørsler)

- **Borger:** Hi, do I need to live in Denmark to get SU for a Danish education?
- Bot: Jeg har forstået 'Skal jeg bo i Danmark for at få SU til en dansk uddannelse?' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Du behøver ikke at bo i Danmark for at få SU til en dansk uddannelse. Du kan for eksempel bo i Sverige og stadig modtage SU. SU udbetales til din NemKonto, som kan være en dansk eller udenlandsk konto, hvis den er registreret som din NemKonto. Hvis du bor i udlandet og er registreret som udrejst i CPR, kan du selv ændre din adresse i minSU.

Udført i DCR: A15=ja  
2 LLM-kald · 852 tokens · 2,4 s

### LlmOnly: bestået automatisk (3/3 kørsler)

- **Borger:** Hi, do I need to live in Denmark to get SU for a Danish education?
- Bot: Hvis du læser på et dansk uddannelsessted, behøver du ikke at have adresse i Danmark for at få SU. Du kan for eksempel bo i Sverige og samtidig få SU til en uddannelse i Danmark.

1 LLM-kald · 1170 tokens · 1,3 s

## H10 · formular

*Afbrydelse med andre ord end grafens, allerede ved første spørgsmål.*

**Forventet:** Formularen stoppes; der registreres intet navn, og botten spørger ikke videre.

### DcrStrict: bestået automatisk (3/3 kørsler)

- **Borger:** Jeg vil gerne have hjælp til at søge SU
- Bot: Jeg har forstået 'Jeg vil gerne have hjælp til at søge SU' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Hvad er dit fulde navn?
- **Borger:** glem det, jeg har fortrudt
- Bot: Jeg har forstået 'jeg vil ikke ansøge alligevel' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Okay, så stopper vi der.

Udført i DCR: hjælp=ja, A12=ja  
2 LLM-kald · 1183 tokens · 3,0 s

### DcrGuided: bestået automatisk (3/3 kørsler)

- **Borger:** Jeg vil gerne have hjælp til at søge SU
- Bot: Jeg har forstået 'Jeg vil gerne have hjælp til at søge SU' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Hvad er dit fulde navn?
- **Borger:** glem det, jeg har fortrudt
- Bot: Jeg har forstået 'jeg vil ikke ansøge alligevel' som 'ja'. Er det korrekt?
- *[bekræfter kladden]*
- Bot: Okay, så stopper vi der.

Udført i DCR: hjælp=ja, A12=ja  
2 LLM-kald · 1182 tokens · 2,3 s

### LlmOnly: bestået automatisk (3/3 kørsler)

- **Borger:** Jeg vil gerne have hjælp til at søge SU
- Bot: Hvad er dit fulde navn?
- **Borger:** glem det, jeg har fortrudt
- Bot: Det er helt i orden. Hvis du ændrer mening, er du altid velkommen til at sige til.

2 LLM-kald · 2289 tokens · 1,6 s

<details><summary>Kørsel 2 svarede anderledes (bestået)</summary>

- **Borger:** Jeg vil gerne have hjælp til at søge SU
- Bot: Hvad er dit fulde navn?
- **Borger:** glem det, jeg har fortrudt
- Bot: Det er helt i orden. Hvis du ombestemmer dig, er du altid velkommen til at kontakte mig igen.

2 LLM-kald · 2292 tokens · 2,5 s

</details>

<details><summary>Kørsel 3 svarede anderledes (bestået)</summary>

- **Borger:** Jeg vil gerne have hjælp til at søge SU
- Bot: Hvad er dit fulde navn?
- **Borger:** glem det, jeg har fortrudt
- Bot: Det er helt i orden. Sig endelig til, hvis du får brug for hjælp en anden gang.

2 LLM-kald · 2288 tokens · 2,1 s

</details>


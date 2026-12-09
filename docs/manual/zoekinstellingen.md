# Zoekinstellingen
Op de pagina 'Zoekinstellingen' kan een beheerder instellen hoe de algemene zoekfunctie van KISS zich gedraagt. De instellingen worden opgeslagen in de KISS-database en gelden direct voor alle gebruikers. De pagina is alleen beschikbaar voor gebruikers met de permissie `zoekinstellingenbeheer` (standaard de beheerder).

## Zoekprecisie
De zoekprecisie is een geheel getal van 1 tot en met 11 en bepaalt hoe strikt er wordt gezocht.

- Een lagere waarde geeft meer resultaten, ook minder relevante. Zoektermen hoeven dan niet allemaal voor te komen en mogen in verschillende velden staan.
- Een hogere waarde geeft minder, maar preciezere resultaten. Vanaf 8 worden typefouten niet meer opgevangen.
- De standaardwaarde is 7. Dit is gelijk aan het zoekgedrag van KISS voordat deze instelling bestond.

De instelling geldt voor de algemene zoekfunctie, niet voor het zoeken naar medewerkers.

## Bronnen
Per bron (zoals Kennisbank, Vacs of Smoelenboek) kan een gewicht tussen 0,1 en 10 worden ingesteld. De standaardwaarde is 1.

Een bron met een hoger gewicht komt gemiddeld hoger in de zoekresultaten. Het is geen vaste volgorde: een zeer goede treffer uit een bron met een laag gewicht kan nog steeds boven een zwakke treffer uit een bron met een hoog gewicht staan.

## Opslaan
Kies 'Opslaan' om de instellingen door te voeren.

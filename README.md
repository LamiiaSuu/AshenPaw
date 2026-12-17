# Ashen Paw

Ein 2D-Soulslike in Pixel Art mit einem Wolfshund als Hauptcharakter, inspiriert von Hollow Knight und Blasphemous.

Im Mittelpunkt stehen präzises Movement, Nahkampf und Bosskämpfe. Geplant ist ein Schwert mit der Seele des Meisters, mit dem Dämonen dauerhaft besiegt werden können. Die Geschichte soll vor allem über die Umgebung erzählt werden.

## v0.4.3 Return to Ash - Ashen Paths

Mit **v0.4** kamen die Teststage mit timed Parcours und Trainingsarena, Death-Animation, Respawn und neue Settings dazu.

Mit **v0.4.3** kamen Grabstein-Checkpoints mit Level-ups und Ashen Paths dazu, plus neue Skelett-SFX.

## Steuerung

| Aktion | Tastatur / Maus | Xbox-Controller |
| --- | --- | --- |
| Bewegen | A / D oder Pfeiltasten | Linker Stick / Steuerkreuz |
| Springen / Walljump | Leertaste | A |
| Ducken | S / Pfeil runter / linke Strg | Stick / Steuerkreuz runter |
| Kamera hoch | W / Pfeil hoch halten | Linken Stick / Steuerkreuz hoch halten |
| Kamera runter | Geduckt bleiben | Geduckt bleiben |
| Kamera frei schwenken | Nicht belegt | Rechter Stick |
| Dash | Linke Shift / K | LT |
| Light Attack / Combo | Linksklick, für die Combo erneut klicken | RB, für die Combo erneut drücken |
| Parieren | E | LB |
| Konterbiss / Visceral Attack | Linksklick nah am parierten Gegner | RB nah am parierten Gegner |
| Heavy-Biss am Boden | Rechtsklick kurz tippen | RT kurz tippen |
| Heavy Pounce am Boden | Rechtsklick halten | RT halten |
| Schnappbiss nach Light Attack | Rechtsklick kurz tippen | RT kurz tippen |
| Biss mit Seitenwechsel nach Light Attack | Rechtsklick halten | RT halten |
| Dash-Strike | Im Dash Linksklick | Im Dash RB |
| Schnappbiss im Dash | Im Dash Rechtsklick kurz tippen | Im Dash RT kurz tippen |
| Biss mit Seitenwechsel im Dash | Im Dash Rechtsklick halten | Im Dash RT halten |
| Rundumangriff in der Luft | In der Luft Linksklick | In der Luft RB |
| Luftbiss zum nächsten Gegner, ohne Ziel Luftdash | In der Luft Rechtsklick | In der Luft RT |
| Sturzangriff | Beim Luft-Rechtsklick nach unten drücken | Beim Luft-RT Stick / Steuerkreuz runter |
| Dummy / Skelett wechseln | G | Nicht belegt |
| Waves links zurücksetzen | R im linken Kampfbereich | Nicht belegt |
| Debug-Modus ein- / ausblenden | H | Nicht belegt |
| Am Grabstein rasten | F | X |
| Pausenmenü | Esc | Start / Menü-Taste |

Beim Heavy Charge bleibt man stehen und kann sich weiter nach links oder rechts drehen. Bei voller Ladung startet der Pounce nach 1,1 s automatisch.

Rundumangriff und Luft-Rechtsklick sind jeweils einmal pro Sprung möglich. Im Debug-Modus sieht man Werte, Gegner-HP und Hitboxen. Dort kann man auch Max HP und Max Stamina einstellen, Unverwundbarkeit, Unsichtbarkeit für Gegner und Unlimited Stamina einschalten oder zum Startpunkt zurück.

Am Grabstein kann man unter **Kindle Strength** Ash für **Strength** (+15 % Damage), **Health** (+20 Max HP) oder **Stamina** (+10 Max Stamina) ausgeben. Jedes fünfte gekaufte Level-up ist ein **Special** und gibt der gewählten Karte 50 % mehr Bonus.

## Fight Courtyard - Waves

Links im Fight Courtyard werden die Gegner pro Wave neu ausgewürfelt. Skelett, Rat, Bat und Evil Wizard können auch mehrfach in derselben Wave kommen. Die Levels sind fix: 1 → 2 → 1 + 3 → 2 + 4 → 1 + 3 + 5 usw. HP und Damage skalieren mit dem Level. Wenn man stirbt oder im Courtyard R drückt, geht es wieder bei Wave 1 los.

Links im 6. Stockwerk steht **NightBorne** als Miniboss zum Testen. Beim Sprung-Slam sind die violetten Klone Finten. Sobald das orange Feld am Boden auftaucht, muss man schnell raus.

## Combos

Pfeile zeigen die Reihenfolge. Die meisten Inputs können gebuffered werden.

| Combo | Tastatur / Maus | Xbox | Description |
| --- | --- | --- | --- |
| 3er Light Combo | Linksklick → Linksklick → Linksklick | RB → RB → RB | Der dritte Schlag macht am meisten Schaden und springt ein Stück nach vorne. |
| Any Lights → Schnappbiss | Linksklick(e) → kurz tippen | RB → RT kurz tippen | Schneller Biss als alternativer Finisher. |
| Light → Biss mit Seitenwechsel | Linksklick → während des Schlags Rechtsklick halten | RB → während des Schlags RT halten | Am Gegner vorbeiziehen und beim Umdrehen zurückbeißen. Dabei können Movement-Inputs die Seite bestimmen. |
| Dash → Dash-Strike | Shift / K → im Dash Linksklick | LT → im Dash RB | Früh drücken, wenn man den Gegner beim Durchdashen treffen will. Die Hitbox reicht auch nach vorne. |
| Dash → Heavy | Shift / K → im Dash Rechtsklick kurz tippen | LT → im Dash RT kurz tippen | Bricht den Dash früh für einen kurzen Biss nach vorne ab. |
| Dash → Biss mit Seitenwechsel | Shift / K → im Dash Rechtsklick halten | LT → im Dash RT halten | Früh halten, um noch während des Dashs in den Seitenwechsel zu gehen. Dabei können Movement-Inputs die Seite bestimmen. |
| Heavy Pounce → Dash | Rechtsklick laden → nach einem Whiff Shift / K | RT laden → nach einem Whiff LT | Wenn man ins Leere beißt, kann man ohne Recovery direkt weiter dashen. |

## UI-Fonts

| Bereich | Fonts |
| --- | --- |
| Menüs | Gelasio Regular |
| Grave Stone Menu | Pirata One für Optionen, Gelasio Regular für Kosten |
| HUD | Source Sans 3 Semibold |
| Debug | Source Code Pro Regular |
| Schadenszahlen | Gelasio Bold |

Gold steht für die Auswahl und ausgeteilten Schaden, Rot für Schaden am Wolf und blasses Grün für einen erfolgreichen Dodge. Die Fonts und ihre OFL-Lizenzen sind im Projekt dabei.

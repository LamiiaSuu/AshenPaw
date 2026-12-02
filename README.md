# Ashen Paw

Ein 2D-Soulslike in Pixel Art mit einem Wolfshund als Hauptcharakter, inspiriert von Hollow Knight und Blasphemous.

Im Mittelpunkt stehen präzises Movement, Nahkampf und Bosskämpfe. Geplant ist ein Schwert mit der Seele des Meisters, mit dem Dämonen dauerhaft besiegt werden können. Die Geschichte soll vor allem über die Umgebung erzählt werden.

## Steuerung

| Aktion | Tastatur / Maus | Xbox-Controller |
| --- | --- | --- |
| Bewegen | A / D oder Pfeiltasten | Linker Stick / Steuerkreuz |
| Springen / Walljump | Leertaste | A |
| Ducken | S / Pfeil runter / linke Strg | Stick / Steuerkreuz runter |
| Kamera hoch | W / Pfeil hoch halten | Linken Stick / Steuerkreuz hoch halten |
| Kamera runter | Geduckt bleiben | Geduckt bleiben |
| Kamera frei schwenken | Nicht belegt | Rechter Stick |
| Dash | Linke Shift / K | B |
| Light Attack / Combo | Linksklick, für die Combo erneut klicken | X, für die Combo erneut drücken |
| Parieren | E | RB |
| Konterbiss / Visceral Attack | Linksklick nah am parierten Gegner | X nah am parierten Gegner |
| Heavy-Biss am Boden | Rechtsklick kurz tippen | Y kurz tippen |
| Heavy Pounce am Boden | Rechtsklick halten und loslassen | Y halten und loslassen |
| Schnappbiss nach Light Attack | Rechtsklick kurz tippen | Y kurz tippen |
| Biss mit Seitenwechsel nach Light Attack | Rechtsklick halten | Y halten |
| Dash-Strike | Im Dash Linksklick | Im Dash X |
| Schnappbiss im Dash | Im Dash Rechtsklick kurz tippen | Im Dash Y kurz tippen |
| Biss mit Seitenwechsel im Dash | Im Dash Rechtsklick halten | Im Dash Y halten |
| Rundumangriff in der Luft | In der Luft Linksklick | In der Luft X |
| Luftbiss zum nächsten Gegner, ohne Ziel Luftdash | In der Luft Rechtsklick | In der Luft Y |
| Sturzangriff | Beim Luft-Rechtsklick nach unten drücken | Beim Luft-Y Stick / Steuerkreuz runter |
| Dummy / Skelett wechseln | G | Nicht belegt |
| Waves links zurücksetzen | R im linken Kampfbereich | Nicht belegt |
| Debug-Modus ein- / ausblenden | H | Nicht belegt |
| Pausenmenü | Esc | Start / Menü-Taste |

Rundumangriff und Luft-Rechtsklick sind jeweils einmal pro Sprung möglich. Im Debug-Modus siehst du Werte, Gegner-HP und Hitboxen. Dort kannst du auch Max HP und Max Stamina einstellen, Unverwundbarkeit, Unsichtbarkeit für Gegner und Unlimited Stamina einschalten oder zum Startpunkt zurück.

## Fight Courtyard - Waves

Im linken Kampfbereich startet ein Skelett auf Level 1. Sobald alle Skelette der Wave besiegt sind, leveln sie hoch. Alle zwei Waves kommt ein neues Skelett auf Level 1 dazu, also erst Level 1, dann 2, dann 3 + 1, dann 4 + 2 usw. HP und Schaden steigen mit höheren Levels stärker. Dein Tod oder R im Kampfbereich setzt die Waves zurück.

## Combos

Pfeile zeigen die Reihenfolge. Die meisten Inputs können gebuffered werden.

| Combo | Tastatur / Maus | Xbox | Description |
| --- | --- | --- | --- |
| 3er Light Combo | Linksklick → Linksklick → Linksklick | X → X → X | Der dritte Schlag macht am meisten Schaden und springt ein Stück nach vorne. |
| Any Lights → Schnappbiss | Linksklick(e) → kurz tippen | X → Y kurz tippen | Schneller Biss als alternativer Finisher. |
| Light → Biss mit Seitenwechsel | Linksklick → während des Schlags Rechtsklick halten | X → während des Schlags Y halten | Am Gegner vorbeiziehen und beim Umdrehen zurückbeißen. Dabei können Movement-Inputs die Seite bestimmen. |
| Dash → Dash-Strike | Shift / K → im Dash Linksklick | B → im Dash X | Früh drücken, wenn du den Gegner auf dem Weg durch ihn treffen willst. Die Hitbox reicht auch nach vorne. |
| Dash → Heavy | Shift / K → im Dash Rechtsklick kurz tippen | B → im Dash Y kurz tippen | Bricht den Dash früh für einen kurzen Biss nach vorne ab. |
| Dash → Biss mit Seitenwechsel | Shift / K → im Dash Rechtsklick halten | B → im Dash Y halten | Früh halten, um noch während des Dashs in den Seitenwechsel zu gehen. Dabei können Movement-Inputs die Seite bestimmen. |
| Heavy Pounce → Dash | Rechtsklick laden → nach einem Whiff Shift / K | Y laden → nach einem Whiff B | Wenn du ins Leere beißt, kannst du ohne Recovery direkt weiter dashen. |

## UI-Fonts

| Bereich | Fonts |
| --- | --- |
| Menüs | Gelasio Regular |
| HUD | Source Sans 3 Semibold |
| Debug | Source Code Pro Regular |
| Schadenszahlen | Gelasio Bold |

Gold steht für die Auswahl und ausgeteilten Schaden, Rot für Schaden am Wolf und blasses Grün für einen erfolgreichen Dodge. Die Fonts und ihre OFL-Lizenzen sind im Projekt dabei.

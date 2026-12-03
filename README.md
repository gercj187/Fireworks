# NewYearFireworks

Derail-Valley-Mod: Silvesterfeuerwerk über den Bahnhöfen und Orten – in der **echten** Silvesternacht.

## Ablauf
- **Zeitraum:** 31.12. ab „Beginn vor Mitternacht“ (Standard 15 min) bis „Ende nach Mitternacht“ (Standard 30 min), nach der Uhr des Rechners. Langsam steigend, kurz vor zwölf 8 s Ruhe, dann 90 s Großfeuerwerk, danach abklingend (`Schedule.Curve`).
- **Abschussorte:** jeder Bahnhof im Umkreis (Gewicht 1) plus je 5 verstreute Orte 0,7–3,3 km drumherum (Gewicht 0,3). Orte hängen am Bahnhof (`StationController.allStations`, Id aus `stationInfo.YardID`) → im Multiplayer überall an derselben Stelle. Bodenhöhe per Raycast.
- **Raketen:** pro Ort und Sekunde entscheidet `Hash(Ort, Sekunde)`, ob und welche Raketen starten (0,22/s an einem Bahnhof bei Stärke 1, im Großfeuerwerk ×2,5 × „Menge“). Pool von 64 Raketen.
- **Explosionsarten** (`Shell.cs`): Peony (Kugel), Chrysanthemum (Kugel mit Spuren), Ring, Willow (goldene Trauerweide), Crackle (Gold + Knistern), Palm (dicke Goldarme). 9 Farben, teils zweifarbig. Partikel mit linearem Luftwiderstand und Schwerkraft, ab 1,5 km Entfernung größere Sterne.
- **Licht:** pro Explosion ein Punktlicht (Reichweite 340–420 m, kurzer Blitz, dann abklingend), höchstens 10 gleichzeitig, nur bis 4,5 km.
- **Sound:** `Sounds/<art>_<nr>.wav` (launch, whistle, boom, crackle; PCM 16 bit), selbst synthetisiert (`scripts/make_sounds.py`). 3D-Audio mit Schallverzögerung (343 m/s) und Tiefpass in der Ferne, Ausgabe über die Mischpult-Gruppe des Spiels. Eigene WAVs können die Dateien ersetzen/ergänzen.
- **Partikel-Shader:** zur Laufzeit gesucht (Legacy Additive → Standard Unlit additiv → additives Material des Spiels → Sprites/Default), Ergebnis im Log.

## Multiplayer
Host gibt Einstellungen vor und schickt alle 5 s seine Silvester-Mitternacht (UTC) und ggf. den Start eines Testfeuerwerks → alle sehen dasselbe Feuerwerk zur selben Zeit, auch in anderen Zeitzonen. Lautstärke, Debug-Log und eigenes Log sind persönlich.

## Einstellungen
Menge (x0,5–x3), Beginn vor Mitternacht (5–60 min), Ende nach Mitternacht (10–120 min), Reichweite (2–15 km), farbiges Licht, Lautstärke (0–150 %, persönlich). Mit Debug-Log: eigenes Log (`NewYearFireworks.log` neben Player.log) und „Testfeuerwerk starten“ (4 min, Mitternacht nach 30 s).

## Aufbau
2 Projekte / 2 DLLs (`NewYearFireworks.dll` + `NewYearFireworks.Multiplayer.dll`, nur mit Multiplayer-Mod geladen), keine Harmony-Patches, 26 Sprachen (`Loc.cs`/`LocLanguages.cs`).
